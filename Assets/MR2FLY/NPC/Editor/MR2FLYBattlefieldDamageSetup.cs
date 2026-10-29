#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYBattlefieldDamageSetup
    {
        public static void Apply()
        {
            var environment = GameObject.Find("Environment_NaturalBattlefield").transform;
            var original = environment.Find("BattlefieldVFX");
            if (original==null) throw new InvalidOperationException("缺少已轉 URP 的原戰場煙火效果。");
            var fire = original.Find("Fire").GetChild(0).gameObject;
            var smoke = original.Find("Smoke").GetChild(0).gameObject;
            var previous = environment.Find("Battlefield Damage Expansion");
            if (previous!=null) Object.DestroyImmediate(previous.gameObject);
            var root = new GameObject("Battlefield Damage Expansion").transform;
            root.SetParent(environment,false);
            Vector3[] offsets = {new Vector3(-55,0,-25),new Vector3(30,0,60),new Vector3(-65,0,50)};
            for (int camp=0;camp<MR2FLYCampExpansionSetup.Camps.Length;camp++)
                for (int site=0;site<offsets.Length;site++)
                {
                    Vector3 position = MR2FLYCampExpansionSetup.Camps[camp]+offsets[site];
                    position.y = Terrain.activeTerrain.SampleHeight(position)+Terrain.activeTerrain.transform.position.y+.15f;
                    Add(fire,root,position,2.2f+site*.25f,false,camp*10+site);
                    Add(smoke,root,position+Vector3.up*.5f,2.5f+site*.35f,true,camp*10+site);
                }
            EditorUtility.SetDirty(root.gameObject);
        }

        static void Add(GameObject source,Transform parent,Vector3 position,float scale,bool smoke,int seed)
        {
            var effect = Object.Instantiate(source,parent);
            effect.name = (smoke ? "Heavy Smoke " : "Burning Wreckage ")+seed;
            effect.transform.position = position;
            effect.transform.localScale = Vector3.one*scale;
            foreach (var particle in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                particle.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                bool spark = particle.name.IndexOf("spark",StringComparison.OrdinalIgnoreCase)>=0;
                var main = particle.main;
                main.loop = true;
                main.prewarm = true;
                main.playOnAwake = true;
                main.stopAction = ParticleSystemStopAction.None;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.cullingMode = ParticleSystemCullingMode.Automatic;
                main.maxParticles = spark ? 48 : smoke ? 128 : 192;
                main.startSize3D = false;
                main.startSize = spark ? new ParticleSystem.MinMaxCurve(.045f,.10f)
                    : smoke ? new ParticleSystem.MinMaxCurve(1.8f,3.4f) : new ParticleSystem.MinMaxCurve(.65f,1.3f);
                main.startLifetime = smoke ? new ParticleSystem.MinMaxCurve(10f,16f) : new ParticleSystem.MinMaxCurve(.9f,1.8f);
                if (smoke)
                {
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.1f,1.8f);
                    main.startColor = seed%2==0 ? new Color(.20f,.19f,.18f,.46f) : new Color(.38f,.36f,.33f,.36f);
                    var wind = particle.velocityOverLifetime;
                    wind.enabled = true;
                    wind.space = ParticleSystemSimulationSpace.World;
                    wind.x = .65f;
                    wind.y = 1.2f;
                    wind.z = .3f;
                }
                var emission = particle.emission;
                emission.rateOverTime = spark ? 4f : smoke ? 3.2f : 12f;
                emission.rateOverDistance = 0;
                emission.SetBursts(Array.Empty<ParticleSystem.Burst>());
                var lights = particle.lights;
                lights.enabled = false;
                var collision = particle.collision;
                collision.enabled = false;
                particle.useAutoRandomSeed = false;
                particle.randomSeed = (uint)(92100+seed*10+(spark?1:0));
                foreach (var material in particle.GetComponent<ParticleSystemRenderer>().sharedMaterials)
                    if (material==null || material.shader.name!="Universal Render Pipeline/Particles/Unlit")
                        throw new InvalidOperationException("新增戰場粒子未使用既有 URP 材質。");
                particle.gameObject.SetActive(true);
            }
            effect.SetActive(true);
        }
    }
}
#endif
