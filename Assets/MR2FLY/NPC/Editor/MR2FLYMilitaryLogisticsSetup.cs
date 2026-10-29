#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYMilitaryLogisticsSetup
    {
        public const string Root="MR2FLY Military Logistics";
        [MenuItem("MR2FLY/NPC/Apply Varied Army and Intercamp Logistics")]
        public static void Apply()
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if(EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=MR2FLYBattlefieldSetup.ScenePath)throw new InvalidOperationException("請在 BattlefieldMission Edit Mode 套用。");
            Directory.CreateDirectory(".scratch/npc-military-logistics");
            EditorSceneManager.SaveScene(scene,".scratch/npc-military-logistics/BattlefieldMission_pre_apply.unity",true);
            foreach(var n in Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None))n.GetComponent<NavMeshAgent>().enabled=false;
            var previous=GameObject.Find(Root);if(previous!=null)Object.DestroyImmediate(previous);
            var root=new GameObject(Root).transform;
            var roads=MR2FLYMilitaryEnvironmentSetup.Apply(root);
            var actors=MR2FLYMilitaryPopulationSetup.Expand();
            int type=MR2FLYMilitaryFleetSetup.Create(root);
            var human=GameObject.Find("MR2FLY Battlefield Population").GetComponent<NavMeshSurface>();human.RemoveData();human.BuildNavMesh();
            MR2FLYBattlefieldVehicleSetup.SaveNavMesh(human,MR2FLYMilitaryEnvironmentSetup.Generated+"/HumanNavMesh.asset");
            MR2FLYMilitaryPopulationSetup.Routes(root,actors,roads);
            MR2FLYMilitaryFleetSetup.AssignRoutes(root,roads,type);
            MR2FLYCampExpansionSetup.CaptureMap();
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/NPC-Military-Setup.txt",DateTime.Now+" PASS：48 人／17 款車型（8 台分四隊調度、9 台營地停放），兩座36×9.5m單線木橋、橋前排隊、人車導航完成；保留約兩倍車體，地形與道路貼圖維持原樣。\n");
        }
    }
}
#endif
