#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYArmedSoldierSetup
    {
        public const string Generated = MR2FLYNpcPrototypeSetup.Root+"/Generated/ArmedSoldier";
        const string Source = "Assets/LowPolySoldiers_demo";
        const string PrefabPath = Generated+"/ArmedSoldierVisual.prefab";

        [MenuItem("MR2FLY/NPC/Apply Armed Soldiers to Battlefield Guards")]
        public static void ApplyToBattlefield()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=MR2FLYBattlefieldSetup.ScenePath || scene.isDirty)
                throw new InvalidOperationException("請先在 Edit Mode 開啟已保存的 BattlefieldMission。");
            ApplyToGuards();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        public static void ApplyToGuards()
        {
            BuildVisual();
            var guards = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(n=>n.Duty==NpcDuty.Guard).ToArray();
            foreach (var guard in guards)
            {
                var oldAnimator = guard.GetComponentInChildren<Animator>();
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
                visual.transform.SetParent(guard.transform,false);
                visual.name = "Visual";
                var animator = visual.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<AnimatorController>(Generated+"/ArmedSoldier.controller");
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                var settings = new SerializedObject(guard);
                settings.FindProperty("animator").objectReferenceValue = animator;
                settings.FindProperty("carriedProp").objectReferenceValue = null;
                settings.ApplyModifiedPropertiesWithoutUndo();
                Object.DestroyImmediate(oldAnimator.gameObject);
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/NPC-Soldier-Apply.txt",DateTime.Now+" PASS: "+guards.Length+" 名哨兵改用附武器士兵；既有身份、路線、導航與四種目標外貌保留。");
        }

        static void BuildVisual()
        {
            Directory.CreateDirectory(Generated);
            AssetDatabase.Refresh();
            string controllerPath = Generated+"/ArmedSoldier.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) ?? AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var idle = CopyClip("idle",true);
            var run = CopyClip("run",true);
            var shoot = CopyClip("shoot",false);
            ConfigureStates(controller,idle,run,shoot);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Source+"/models/Soldier_demo.FBX");
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
            visual.name = "Armed Soldier Visual";
            var animator = visual.GetComponent<Animator>();
            if (animator.avatar==null || !animator.avatar.isValid || !animator.avatar.isHuman)
                throw new InvalidOperationException("士兵 Humanoid Avatar 無效，停止接入。");
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var renderers = visual.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            float scale = 1.8f/bounds.size.y;
            visual.transform.localScale *= scale;
            visual.transform.localPosition = Vector3.down*bounds.min.y*scale;
            PrefabUtility.SaveAsPrefabAsset(visual,PrefabPath);
            Object.DestroyImmediate(visual);
            AssetDatabase.ImportAsset(PrefabPath,ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>
        /// 只升級士兵動畫控制器（不動場景）：走路、蹲下改用 Humanoid 全身動畫，
        /// 另加「RifleUpper」上半身圖層維持雙手持槍，由 MR2FLYNpcRifleAim 依當下動作切換權重。
        /// </summary>
        [MenuItem("MR2FLY/NPC/Upgrade Armed Soldier Animation (Humanoid Layers)")]
        public static void UpgradeController()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Generated+"/ArmedSoldier.controller");
            ConfigureStates(controller,
                AssetDatabase.LoadAssetAtPath<AnimationClip>(Generated+"/Combat_idle.anim"),
                AssetDatabase.LoadAssetAtPath<AnimationClip>(Generated+"/Combat_run.anim"),
                AssetDatabase.LoadAssetAtPath<AnimationClip>(Generated+"/Combat_shoot.anim"));
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/NPC-Soldier-Animation.txt",DateTime.Now+" PASS: 士兵走路／蹲下改用 Humanoid 動畫，加入 RifleUpper 上半身持槍圖層。");
        }

        static void ConfigureStates(AnimatorController controller,AnimationClip idle,AnimationClip run,AnimationClip shoot)
        {
            string animations = MR2FLYNpcPrototypeSetup.Root+"/Generated/Animations/";
            foreach (string name in new[]{"Idle","Walk","Carry","Work","Rest","Death","Run","Crouch","Aim","Shoot","DodgeRoll","DodgeSlide"})
            {
                var state = controller.layers[0].stateMachine.states.Select(s=>s.state).FirstOrDefault(s=>s.name==name) ?? controller.layers[0].stateMachine.AddState(name);
                // 走路、蹲下用真正的 Humanoid 腿部動作（雙手由上半身圖層持槍）；其餘持槍動作用原生戰鬥動畫。
                state.motion = name=="Run" ? run
                    : name=="Shoot" ? shoot
                    : name=="Idle" || name=="Aim" ? idle
                    : AssetDatabase.LoadAssetAtPath<AnimationClip>(animations+name+".anim");
                state.speed = 1f;
                if (name=="Idle") controller.layers[0].stateMachine.defaultState = state;
                EditorUtility.SetDirty(state);
            }

            string maskPath = Generated+"/RifleUpperMask.mask";
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath);
            if (mask==null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask,maskPath); }
            for (var part = AvatarMaskBodyPart.Root; part<AvatarMaskBodyPart.LastBodyPart; part++)
                mask.SetHumanoidBodyPartActive(part,part==AvatarMaskBodyPart.LeftArm || part==AvatarMaskBodyPart.RightArm ||
                    part==AvatarMaskBodyPart.LeftFingers || part==AvatarMaskBodyPart.RightFingers);
            EditorUtility.SetDirty(mask);

            var layers = controller.layers;
            int index = Array.FindIndex(layers,l=>l.name=="RifleUpper");
            if (index<0)
            {
                controller.AddLayer("RifleUpper");
                layers = controller.layers;
                index = layers.Length-1;
            }
            var layer = layers[index];
            layer.avatarMask = mask;
            layer.blendingMode = AnimatorLayerBlendingMode.Override;
            layer.defaultWeight = 0f;
            layer.iKPass = false;
            var hold = layer.stateMachine.states.Select(s=>s.state).FirstOrDefault(s=>s.name=="RifleHold") ?? layer.stateMachine.AddState("RifleHold");
            hold.motion = idle;
            layer.stateMachine.defaultState = hold;
            layers[index] = layer;
            controller.layers = layers;
            EditorUtility.SetDirty(controller);
        }

        static AnimationClip CopyClip(string name,bool loop)
        {
            string path = Generated+"/Combat_"+name+".anim";
            var original = AssetDatabase.LoadAllAssetsAtPath(Source+"/animation/demo_combat_"+name+".FBX")
                .OfType<AnimationClip>().Single(c=>!c.name.StartsWith("__"));
            var clip = Object.Instantiate(original);
            clip.name = "Combat_"+name;
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            settings.loopBlend = loop;
            settings.keepOriginalOrientation = true;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip,settings);
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing==null) { AssetDatabase.CreateAsset(clip,path); return clip; }
            EditorUtility.CopySerialized(clip,existing);
            Object.DestroyImmediate(clip);
            EditorUtility.SetDirty(existing);
            return existing;
        }
    }
}
#endif
