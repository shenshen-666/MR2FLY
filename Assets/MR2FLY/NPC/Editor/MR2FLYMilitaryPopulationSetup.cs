#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYMilitaryPopulationSetup
    {
        const string Generated=MR2FLYMilitaryEnvironmentSetup.Generated;
        public static MR2FLYNpcDutyAgent[][] Expand()
        {
            var population=GameObject.Find("MR2FLY Battlefield Population").transform;
            var camps=new MR2FLYNpcDutyAgent[4][];
            for(int camp=0;camp<4;camp++) {
                string prefix=camp==0?"camp-npc-":"station-"+(camp-1)+"-npc-";
                var current=Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(n=>n.NpcId.StartsWith(prefix) || n.NpcId.StartsWith("military-camp-"+camp+"-")).ToArray();
                var members=new List<MR2FLYNpcDutyAgent>();
                for(int role=0;role<4;role++) {
                    var group=current.Where(n=>n.Duty==(NpcDuty)role).OrderBy(n=>n.NpcId).ToList();
                    if(group.Count<2)throw new InvalidOperationException("缺少本輪營地人口基準。");
                    if(group.Count==2){var npc=Object.Instantiate(group[0],population);npc.name="Camp "+camp+" - Additional "+(NpcDuty)role;npc.ConfigureDuty("military-camp-"+camp+"-"+role,(NpcDuty)role,Array.Empty<Transform>());npc.transform.position+=new Vector3(7,0,7);group.Add(npc);}
                    members.AddRange(group);
                }
                camps[camp]=members.ToArray();
                for(int i=0;i<camps[camp].Length;i++) {
                    var npc=camps[camp][i];npc.GetComponent<NavMeshAgent>().enabled=false;
                    if(npc.Duty!=NpcDuty.Guard) Dress(npc,camp*9+i);
                    var ignore=npc.GetComponent<NavMeshModifier>() ?? npc.gameObject.AddComponent<NavMeshModifier>();ignore.ignoreFromBuild=true;
                }
            }
            return camps;
        }
        static void Dress(MR2FLYNpcDutyAgent npc,int index)
        {
            var visual=npc.GetComponentInChildren<Animator>().gameObject;
            // 四個任務目標的「帽子＋背包／褲色／背心」組合保留；普通人使用其他完整組合。
            bool cap=index%4!=0,pack=cap && index%3!=0;
            MR2FLYRealisticNpcVisuals.Configure(visual,cap,pack,true,3+index%2,1+index%4,1+index%3,1+(index/3)%3,1+(index/5)%3);
            foreach(var renderer in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
                if(renderer.name=="SK_Military_Vest1")renderer.gameObject.SetActive(index%3!=1);
                if(renderer.name=="SK_Military_Vest1_4") {renderer.gameObject.SetActive(index%3==1);renderer.sharedMaterials=new[]{Load("Vest1_Skin"+(1+(index/3)%3)),Load("Pouches1_Skin"+(1+index%3))};}
                if(renderer.name=="SK_Military_Male_Arms1")renderer.gameObject.SetActive(index%2==0);
                if(renderer.name=="SK_Military_Male_Arms1_Gloves1"){renderer.gameObject.SetActive(index%2!=0);renderer.sharedMaterials=new[]{Load("Gloves1_Skin"+(1+index%2)),Load("Hands1_Skin1")};}
                if(renderer.name=="SK_Military_Boots3")renderer.sharedMaterial=Load("Boots3_Skin"+(1+index%3));
            }
        }
        static Material Load(string name)=>AssetDatabase.LoadAssetAtPath<Material>("Assets/Survivalist/Materials URP/URP_"+name+".mat");
        public static void Routes(Transform root,MR2FLYNpcDutyAgent[][] camps,Vector3[][] roads)
        {
            for(int camp=0;camp<4;camp++) for(int i=0;i<camps[camp].Length;i++) {
                var actor=camps[camp][i];var agent=actor.GetComponent<NavMeshAgent>();
                actor.transform.position=Ground(actor.transform.position,actor.transform);
                agent.baseOffset=Terrain.activeTerrain.SampleHeight(actor.transform.position)-actor.transform.position.y;
                var points=new List<Transform>();
                bool travelling=actor.Duty==NpcDuty.Patrol && i%3==0;
                IEnumerable<Vector3> candidates=travelling ? roads[camp==0?0:camp==1?1:camp==2?2:3].Where((p,index)=>index%16==0)
                    : new[]{actor.transform.position+Vector3.right*6,actor.transform.position-Vector3.right*6,actor.transform.position+Vector3.forward*5};
                foreach(var candidate in candidates) {
                    var position=Ground(candidate,actor.transform);var path=new NavMeshPath();
                    var filter=new NavMeshQueryFilter{agentTypeID=0,areaMask=-1};
                    if(!NavMesh.CalculatePath(actor.transform.position,position,filter,path) || path.status!=NavMeshPathStatus.PathComplete)throw new InvalidOperationException("步兵調度路線未連通："+actor.NpcId);
                    var go=new GameObject(actor.NpcId+" Duty "+points.Count);go.transform.SetParent(root,false);go.transform.position=position;points.Add(go.transform);
                }
                actor.ConfigureDuty(actor.NpcId,actor.Duty,points.ToArray());
                agent.enabled=true;
            }
            AddConversations(root,camps);
        }
        static void AddConversations(Transform root,MR2FLYNpcDutyAgent[][] camps)
        {
            foreach(var item in new[]{new[]{"Talk","UAL1","Idle_Talking_Loop"},new[]{"Listen","UAL2","Idle_FoldArms_Loop"}}) {
                string path=Generated+"/"+item[0]+".anim";
                var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if(clip==null){var source=AssetDatabase.LoadAllAssetsAtPath("Assets/MR2FLY/NPC/SourceAssets/"+item[1]+"/"+item[1]+"_Standard.fbx").OfType<AnimationClip>().Single(c=>c.name=="Armature|"+item[2]);clip=Object.Instantiate(source);clip.name=item[0];var settings=AnimationUtility.GetAnimationClipSettings(clip);settings.loopTime=true;settings.loopBlend=true;AnimationUtility.SetAnimationClipSettings(clip,settings);AssetDatabase.CreateAsset(clip,path);}
                var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/MR2FLY/NPC/Generated/CampNpc.controller");var state=controller.layers[0].stateMachine.states.Select(s=>s.state).FirstOrDefault(s=>s.name==item[0]) ?? controller.layers[0].stateMachine.AddState(item[0]);state.motion=clip;EditorUtility.SetDirty(state);EditorUtility.SetDirty(controller);
            }
            for(int camp=0;camp<4;camp++) {
                var pair=camps[camp].Where(n=>n.Duty==NpcDuty.Rest).OrderBy(n=>n.NpcId).Take(2).ToArray();
                Vector3 center=Ground(pair[0].transform.position,pair[0].transform);
                for(int i=0;i<2;i++) {
                    var npc=pair[i];var agent=npc.GetComponent<NavMeshAgent>();agent.enabled=false;
                    var position=Ground(center+Vector3.right*(i==0?-1.1f:1.1f),npc.transform);npc.transform.position=position;
                    agent.baseOffset=Terrain.activeTerrain.SampleHeight(position)-position.y;
                    var point=new GameObject("Camp "+camp+" Conversation Position "+i).transform;point.SetParent(root,false);point.position=position;
                    npc.ConfigureDuty(npc.NpcId,NpcDuty.Rest,new[]{point});
                    var config=new SerializedObject(npc);config.FindProperty("conversationPartner").objectReferenceValue=pair[1-i];config.ApplyModifiedPropertiesWithoutUndo();agent.enabled=true;
                }
                if(Vector3.Distance(pair[0].transform.position,pair[1].transform.position)>3)throw new InvalidOperationException("營地雙人交談位置距離過遠："+camp);
            }
        }
        static Vector3 Ground(Vector3 point,Transform actor)
        {
            var filter=new NavMeshQueryFilter{agentTypeID=0,areaMask=-1};
            for(int ring=0;ring<12;ring++)for(int a=0;a<8;a++) {
                var p=point+new Vector3(Mathf.Cos(a*Mathf.PI/4),0,Mathf.Sin(a*Mathf.PI/4))*ring*2;p.y=MR2FLYMilitaryEnvironmentSetup.BridgeZone(point)?point.y:Terrain.activeTerrain.SampleHeight(p);
                if(!NavMesh.SamplePosition(p,out var hit,4,filter))continue;
                if(Physics.OverlapCapsule(hit.position+Vector3.up*.45f,hit.position+Vector3.up*1.5f,.3f,~0,QueryTriggerInteraction.Ignore).Any(c=>!(c is TerrainCollider) && !c.transform.IsChildOf(actor) && c.GetComponentInParent<MR2FLYNpcDutyAgent>()==null))continue;
                return hit.position;
            }
            throw new InvalidOperationException("找不到合法步兵地面："+point);
        }
    }
}
#endif
