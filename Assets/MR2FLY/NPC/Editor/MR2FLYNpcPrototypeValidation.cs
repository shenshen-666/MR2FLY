#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC.Editor
{
    [InitializeOnLoad]
    public static class MR2FLYNpcPrototypeValidation
    {
        const string Key = "MR2FLY.NPC.PrototypeProof";
        static double started;
        static MR2FLYNpcDutyAgent[] actors;
        static Quaternion[] jointPoses;
        static float[] maxJointChange;
        static int startFrame;
        static float startTime;
        static bool originalBackground;
        static StringBuilder evidence = new StringBuilder();

        static MR2FLYNpcPrototypeValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Key + ".Restore",false))
                {
                    SessionState.SetBool(Key + ".Restore",false);
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(MR2FLYNpcPrototypeSetup.PrototypeScene);
                }
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false))
                {
                    started = EditorApplication.timeSinceStartup;
                    originalBackground = Application.runInBackground;
                    Application.runInBackground = true;
                    EditorApplication.update += Poll;
                }
            };
        }
        [MenuItem("MR2FLY/NPC/Validate Camp NPC Play Mode")]
        public static void Run()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != MR2FLYNpcPrototypeSetup.PrototypeScene ||
                EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("請先在 Edit Mode 開啟 NPC 驗證場景。");
            SessionState.SetBool(Key,true);
            actors = null;
            evidence = new StringBuilder();
            EditorApplication.isPlaying = true;
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup - started < 3) return;
                if (actors == null)
                {
                    actors = UnityEngine.Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).OrderBy(a=>a.NpcId).ToArray();
                    Check(actors.Length == 12, "12 名 NPC 已載入");
                    Check(actors.Select(a=>a.NpcId).Distinct().Count() == 12, "身份識別碼皆唯一");
                    Check(actors.Select(a=>a.Duty).Distinct().Count() == 4, "四種職務皆存在");
                    Check(NavMesh.CalculateTriangulation().indices.Length > 0, "已保存導航資料在 Play Mode 生效");
                    jointPoses = actors.Select(a=>a.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.LeftLowerLeg).localRotation).ToArray();
                    maxJointChange = new float[actors.Length];
                    startFrame = Time.frameCount;
                    startTime = Time.time;
                }
                for (int i = 0; i < actors.Length; i++)
                {
                    CheckQuiet(actors[i].enabled && actors[i].GetComponent<NavMeshAgent>().isOnNavMesh, "NPC 離開導航區或執勤停用：" + actors[i].NpcId);
                    var animator = actors[i].GetComponentInChildren<Animator>();
                    CheckQuiet(animator.isHuman && animator.avatar.isValid, "重定向 Avatar 無效");
                    maxJointChange[i] = Mathf.Max(maxJointChange[i], Quaternion.Angle(jointPoses[i], animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).localRotation));
                }
                if (Time.time - startTime < 40f)
                {
                    if (EditorApplication.timeSinceStartup - started > 120) throw new Exception("遊戲未持續前進到所需模擬時間。");
                    return;
                }
                Check(Time.frameCount - startFrame > 30, "遊戲幀與模擬時間持續前進");
                for (int i = 0; i < actors.Length; i++)
                {
                    Check(actors[i].TravelledMeters > 1f, actors[i].NpcId + " 實際行走 " + actors[i].TravelledMeters.ToString("F1") + "m");
                    Check(maxJointChange[i] > 1f, actors[i].NpcId + " 骨架動作實際更新 " + maxJointChange[i].ToString("F1") + "°");
                    evidence.AppendLine($"職務 {actors[i].Duty}，已完成到點工作 {actors[i].CompletedVisits} 次");
                }
                foreach (NpcDuty role in new[]{NpcDuty.Guard,NpcDuty.Logistics,NpcDuty.Rest})
                    Check(actors.Where(a=>a.Duty==role).Any(a=>a.CompletedVisits>0), role + " 已完成移動→停留／工作循環");
                var camera = GameObject.Find("NPC Prototype Camera").GetComponent<Camera>();
                foreach (NpcDuty role in Enum.GetValues(typeof(NpcDuty)))
                {
                    var actor = actors.First(a=>a.Duty==role);
                    camera.transform.position = actor.transform.position + actor.transform.forward * 4.8f + actor.transform.right * 1.2f + Vector3.up * 2.1f;
                    camera.transform.rotation = Quaternion.LookRotation(actor.transform.position + Vector3.up * 0.95f - camera.transform.position);
                    Capture(camera, "Logs/NPC-Stage1-" + role + ".png");
                }
                evidence.AppendLine("PASS");
            }
            catch (Exception error) { evidence.AppendLine("FAIL: " + error); Debug.LogException(error); }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/NPC-Stage1-PlayMode.txt", evidence.ToString());
            Application.runInBackground = originalBackground;
            EditorApplication.update -= Poll;
            SessionState.SetBool(Key,false);
            SessionState.SetBool(Key + ".Restore",true);
            EditorApplication.isPlaying = false;
        }
        static void Check(bool condition, string message)
        {
            CheckQuiet(condition,message);
            evidence.AppendLine("通過：" + message);
        }
        static void CheckQuiet(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        static void Capture(Camera camera, string path)
        {
            var target = RenderTexture.GetTemporary(1280,720,24);
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1280,720,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,1280,720),0,0);
            image.Apply();
            File.WriteAllBytes(path,image.EncodeToPNG());
            camera.targetTexture = oldTarget;
            RenderTexture.active = oldActive;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(image);
        }
    }
}
#endif
