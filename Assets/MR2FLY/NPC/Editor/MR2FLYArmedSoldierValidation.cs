#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    [InitializeOnLoad]
    public static class MR2FLYArmedSoldierValidation
    {
        const string Key = "MR2FLY.ArmedSoldier.Proof";
        const string Report = "Logs/NPC-Soldier-PlayMode.txt";
        static double opened;
        static int phase;
        static float next;
        static MR2FLYNpcDutyAgent[] guards;
        static Animator animator;
        static Quaternion[] feet;
        static Camera camera;
        static Vector3 origin;
        static bool background;
        static readonly string[] States = {"Idle","Walk","Run","Shoot","Death"};

        static MR2FLYArmedSoldierValidation()
        {
            EditorApplication.playModeStateChanged += state=>
            {
                if (!SessionState.GetBool(Key,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup;
                    phase = -1;
                    background = Application.runInBackground;
                    Application.runInBackground = true;
                    EditorApplication.update += Poll;
                }
                if (state==PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.SetBool(Key,false);
                    EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
                }
            };
        }

        [MenuItem("MR2FLY/NPC/Validate Armed Soldier Animations")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                throw new InvalidOperationException("請先在 Edit Mode 開啟 BattlefieldMission。");
            File.WriteAllText(Report,DateTime.Now+" 持槍士兵實際導航／姿態驗證\n");
            SessionState.SetBool(Key,true);
            EditorApplication.isPlaying = true;
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>80) throw new Exception("士兵驗證逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                if (phase==-1)
                {
                    guards = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(n=>n.Duty==NpcDuty.Guard).ToArray();
                    Check(guards.Length==8,"八名武裝哨兵皆已載入");
                    feet = new Quaternion[guards.Length];
                    for (int i=0;i<guards.Length;i++)
                    {
                        var rig = guards[i].GetComponentInChildren<Animator>();
                        Check(rig.isHuman && rig.avatar.isValid && rig.GetBoneTransform(HumanBodyBones.Head).name=="Bip001 Head",guards[i].NpcId+" 使用有效新士兵骨架");
                        Check(rig.GetComponentsInChildren<Renderer>().All(r=>r.sharedMaterials.All(m=>m!=null && m.shader.name=="Universal Render Pipeline/Lit" && m.GetTexture("_BaseMap")!=null)),guards[i].NpcId+" 迷彩與武器 URP 材質有貼圖");
                        feet[i] = rig.GetBoneTransform(HumanBodyBones.LeftFoot).localRotation;
                    }
                    next = Time.time+14;
                    phase = 0;
                    return;
                }
                if (Time.time<next) return;
                if (phase==0)
                {
                    Check(guards.All(n=>n.TravelledMeters>0.3f && n.GetComponent<NavMeshAgent>().isOnNavMesh),"全部八名哨兵在導航區實際移動");
                    Check(guards.Where((n,i)=>Quaternion.Angle(feet[i],n.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.LeftFoot).localRotation)>1).Any(),"持槍移動時實際腿部骨架有變化");
                    var guard = guards[0];
                    guard.enabled = false;
                    guard.GetComponent<MR2FLYNpcAwareness>().enabled = false;
                    guard.GetComponent<NavMeshAgent>().isStopped = true;
                    guard.GetComponent<NavMeshAgent>().enabled = false;
                    origin = guard.transform.position;
                    guard.transform.rotation = Quaternion.identity;
                    animator = guard.GetComponentInChildren<Animator>();
                    animator.speed = 1;
                    camera = new GameObject("Soldier Validation Camera",typeof(Camera)).GetComponent<Camera>();
                    camera.transform.position = origin+new Vector3(2.8f,1.65f,3.8f);
                    camera.transform.LookAt(origin+Vector3.up*.95f);
                    camera.fieldOfView = 28;
                    foreach (var part in guard.GetComponentsInChildren<Transform>()) part.gameObject.layer = 31;
                    camera.cullingMask = 1<<31;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.15f,.19f,.21f);
                    animator.Play(States[0],0,0);
                    next = Time.time+.7f;
                    phase = 1;
                    return;
                }
                string state = States[phase-1];
                Check(animator.GetCurrentAnimatorStateInfo(0).IsName(state),state+" 狀態實際播放");
                Check(Vector3.Distance(origin,guards[0].transform.position)<.05f,state+" 無 Root Motion 位移衝突");
                Capture(state);
                if (phase==States.Length)
                {
                    File.AppendAllText(Report,"PASS\n");
                    Finish();
                    return;
                }
                animator.Play(States[phase],0,0);
                next = Time.time+(States[phase]=="Death" ? 1.1f : States[phase]=="Shoot" ? .25f : .4f);
                phase++;
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL: "+error+"\n");
                Debug.LogException(error);
                Finish();
            }
        }

        static void Capture(string name)
        {
            var target = RenderTexture.GetTemporary(540,700,24);
            var previous = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(540,700,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,540,700),0,0);
            image.Apply();
            File.WriteAllBytes("Logs/NPC-Soldier-"+name+".png",image.EncodeToPNG());
            camera.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(image);
        }
        static void Check(bool condition,string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            File.AppendAllText(Report,"通過："+text+"\n");
        }
        static void Finish()
        {
            Application.runInBackground = background;
            EditorApplication.update -= Poll;
            EditorApplication.isPlaying = false;
        }
    }
}
#endif
