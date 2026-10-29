#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYRealisticNpcVisuals
    {
        public static GameObject Create(Transform parent,NpcDuty duty)
        {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/MR2FLY/Gameplay/Prefabs/MR2FLY_SurvivalistEnemy.prefab"));
            visual.name = "Visual";
            visual.transform.SetParent(parent,false);
            Configure(visual,true,duty==NpcDuty.Logistics,duty!=NpcDuty.Rest,4,2,1,2);
            var renderers = visual.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            float scale = 1.8f/bounds.size.y;
            visual.transform.localScale *= scale;
            visual.transform.localPosition -= Vector3.up*(bounds.min.y-parent.position.y)*scale;
            return visual;
        }

        public static void Configure(GameObject actor,bool cap,bool backpack,bool vest,int capSkin,int packSkin,int shirtSkin,int vestSkin,int pantsSkin=2)
        {
            foreach (var renderer in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string part = renderer.name;
                if (part=="SK_Military_Cap1") renderer.gameObject.SetActive(cap);
                if (part=="SK_Military_Backpack1") renderer.gameObject.SetActive(backpack);
                if (part=="SK_Military_Backpack1_vest" || part=="SK_Military_Vest1_4") renderer.gameObject.SetActive(false);
                if (part=="SK_Military_Vest1") renderer.gameObject.SetActive(vest);
                string material = part=="SK_Military_Cap1" ? "Cap1_Skin"+capSkin
                    : part=="SK_Military_Backpack1" ? "Backpack1_Skin"+packSkin
                    : part=="SK_Military_Shirt3" ? "Shirt3_Skin"+shirtSkin
                    : part=="SK_Military_Pants2" ? "Pants2_Skin"+pantsSkin
                    : part=="SK_Military_Vest1" ? "Vest1_Skin"+vestSkin : null;
                if (material!=null)
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(_=>AssetDatabase.LoadAssetAtPath<Material>(
                        "Assets/Survivalist/Materials URP/URP_"+material+".mat")).ToArray();
            }
        }
    }
}
#endif
