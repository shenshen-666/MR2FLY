#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace MR2FLY.Editor
{
    public static class MR2FLYBattlefieldAtmosphereSetup
    {
        private const string SourceSkyPath = "Assets/InnerverseInteractive/Ultimate Nature – Starter/Environment/Sky/Materials/UNS_Skybox_Procedural.mat";
        private const string FirePrefabPath = "Assets/JMO Assets/WarFX/_Effects/Fire/No Smoke/WFX_Fire SmallFlame (No Smoke).prefab";
        private const string GraySmokePrefabPath = "Assets/JMO Assets/WarFX/_Effects/Smoke/WFX_SmokeGrenade AlphaBlend Gray.prefab";
        private const string BlackSmokePrefabPath = "Assets/JMO Assets/WarFX/_Effects/Smoke/WFX_SmokeGrenade AlphaBlend Black.prefab";
        private const string DustSourceMaterialPath = "Assets/JMO Assets/WarFX/Desktop/Materials/Smoke/WFX_M_SmokeGrenade AB.mat";
        private const string ProfileFileName = "QuestDev_Battlefield_Atmosphere.asset";
        private const string SkyFileName = "QuestDev_Battlefield_Sky.mat";
        private const string ParticleShaderName = "Universal Render Pipeline/Particles/Unlit";

        private static readonly Vector2[] DamageSites =
        {
            new Vector2(-145f, -70f),
            new Vector2(95f, 35f),
            new Vector2(165f, -85f),
            new Vector2(-410f, 90f)
        };

        public static void Build(Scene scene, Terrain terrain, Transform environment, string generatedFolder)
        {
            if (!scene.IsValid() || terrain == null || environment == null)
                throw new InvalidOperationException("Battlefield atmosphere requires a valid scene, Terrain and environment root.");
            if (!AssetDatabase.IsValidFolder(generatedFolder))
                throw new DirectoryNotFoundException(generatedFolder);
            UniversalRenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null || !pipeline.supportsHDR)
                throw new InvalidOperationException("Battlefield atmosphere requires the active URP asset to support HDR.");

            Transform lighting = environment.Find("Lighting");
            if (lighting == null)
                lighting = NewChild(scene, environment, "Lighting");

            ConfigureSun(scene, lighting);
            ConfigureSkyAndFog(generatedFolder);
            ConfigureVolume(scene, lighting, generatedFolder);
            ConfigureGameCamera(scene);
            BuildBattlefieldVfx(scene, terrain, environment, generatedFolder);
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureSun(Scene scene, Transform lighting)
        {
            Light sun = null;
            foreach (Light candidate in lighting.GetComponentsInChildren<Light>(true))
                if (candidate.type == LightType.Directional)
                {
                    sun = candidate;
                    break;
                }
            if (sun == null)
                sun = NewChild(scene, lighting, "Late Afternoon Sun").gameObject.AddComponent<Light>();

            sun.gameObject.SetActive(true);
            sun.enabled = true;
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(24f, -38f, 0f);
            sun.color = new Color(1f, 0.945f, 0.86f);
            sun.intensity = 1.55f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.shadowBias = 0.05f;
            sun.shadowNormalBias = 0.25f;
            RenderSettings.sun = sun;
            EditorUtility.SetDirty(sun);
        }

        private static void ConfigureSkyAndFog(string generatedFolder)
        {
            Material source = RequireAsset<Material>(SourceSkyPath);
            string path = generatedFolder + "/" + SkyFileName;
            Material sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (sky == null)
            {
                sky = new Material(source);
                AssetDatabase.CreateAsset(sky, path);
            }
            else
                EditorUtility.CopySerialized(source, sky);

            sky.name = "Natural Battlefield Late Afternoon Sky";
            if (sky.HasProperty("_SkyTint"))
                sky.SetColor("_SkyTint", new Color(0.54f, 0.53f, 0.51f));
            // 地平線以下的天空盒顏色與霧色一致：遠處地形淡入霧中後直接接上，不會露出地圖外的空白
            if (sky.HasProperty("_GroundColor"))
                sky.SetColor("_GroundColor", MR2FLY.Gameplay.Editor.MR2FLYOuterLandscapeSetup.FogColor);
            if (sky.HasProperty("_AtmosphereThickness"))
                sky.SetFloat("_AtmosphereThickness", 1.1f);
            if (sky.HasProperty("_Exposure"))
                sky.SetFloat("_Exposure", 1.15f);
            if (sky.HasProperty("_SunSize"))
                sky.SetFloat("_SunSize", 0.035f);
            EditorUtility.SetDirty(sky);

            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1.05f;
            RenderSettings.reflectionIntensity = 0.65f;
            RenderSettings.fog = true;
            // 線性霧在無人機遠裁切面（1000m）前完全遮蔽，搭配地圖外圍遠景（MR2FLYOuterLandscapeSetup）
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = MR2FLY.Gameplay.Editor.MR2FLYOuterLandscapeSetup.FogColor;
            RenderSettings.fogStartDistance = MR2FLY.Gameplay.Editor.MR2FLYOuterLandscapeSetup.FogStart;
            RenderSettings.fogEndDistance = MR2FLY.Gameplay.Editor.MR2FLYOuterLandscapeSetup.FogEnd;
        }

        private static void ConfigureVolume(Scene scene, Transform lighting, string generatedFolder)
        {
            string path = generatedFolder + "/" + ProfileFileName;
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "Natural Battlefield Atmosphere";
                AssetDatabase.CreateAsset(profile, path);
            }

            Tonemapping tonemapping = GetOrAdd<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            ColorAdjustments colors = GetOrAdd<ColorAdjustments>(profile);
            colors.postExposure.Override(0.1f);
            colors.contrast.Override(10f);
            colors.saturation.Override(-10f);
            colors.colorFilter.Override(Color.white);

            Bloom bloom = GetOrAdd<Bloom>(profile);
            bloom.intensity.Override(0.15f);
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(0.55f);
            bloom.clamp.Override(8f);
            bloom.highQualityFiltering.Override(false);

            WhiteBalance balance = GetOrAdd<WhiteBalance>(profile);
            balance.temperature.Override(5f);
            balance.tint.Override(0f);

            Vignette vignette = GetOrAdd<Vignette>(profile);
            vignette.intensity.Override(0.1f);
            vignette.smoothness.Override(0.6f);
            vignette.rounded.Override(false);

            Volume volume = null;
            foreach (Volume candidate in lighting.GetComponentsInChildren<Volume>(true))
            {
                if (volume == null)
                    volume = candidate;
                else
                    candidate.enabled = false;
            }
            if (volume == null)
                volume = NewChild(scene, lighting, "Natural Battlefield Global Volume").gameObject.AddComponent<Volume>();
            volume.name = "Natural Battlefield Global Volume";
            volume.gameObject.layer = 0;
            volume.gameObject.SetActive(true);
            volume.enabled = true;
            volume.isGlobal = true;
            volume.weight = 1f;
            volume.priority = 10f;
            volume.sharedProfile = profile;

            foreach (VolumeComponent component in profile.components)
                EditorUtility.SetDirty(component);
            EditorUtility.SetDirty(profile);
            EditorUtility.SetDirty(volume);
        }

        private static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T component))
            {
                component.active = true;
                return component;
            }
            component = profile.Add<T>(true);
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        private static void ConfigureGameCamera(Scene scene)
        {
            Camera camera = FindGameCamera(scene);
            UniversalAdditionalCameraData data = camera.GetComponent<UniversalAdditionalCameraData>();
            if (data == null)
                data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.volumeLayerMask = data.volumeLayerMask.value | 1;
            camera.allowHDR = true;
            EditorUtility.SetDirty(data);
            EditorUtility.SetDirty(camera);
        }

        private static Camera FindGameCamera(Scene scene)
        {
            Camera result = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Camera candidate in root.GetComponentsInChildren<Camera>(true))
                    if (candidate.enabled && candidate.gameObject.activeInHierarchy)
                    {
                        if (result != null)
                            throw new InvalidOperationException("Battlefield atmosphere expects exactly one active game camera.");
                        result = candidate;
                    }
            if (result == null)
                throw new InvalidOperationException("Battlefield atmosphere could not find an active game camera.");
            return result;
        }

        private static void BuildBattlefieldVfx(Scene scene, Terrain terrain, Transform environment,
            string generatedFolder)
        {
            Transform previous = environment.Find("BattlefieldVFX");
            if (previous != null)
                UnityEngine.Object.DestroyImmediate(previous.gameObject);
            Transform effects = NewChild(scene, environment, "BattlefieldVFX");
            Transform smokeGroup = NewChild(scene, effects, "Smoke");
            Transform fireGroup = NewChild(scene, effects, "Fire");
            Transform dustGroup = NewChild(scene, effects, "Dust");
            Dictionary<string, Material> materials = new Dictionary<string, Material>();

            for (int site = 0; site < DamageSites.Length; site++)
            {
                bool forest = site == DamageSites.Length - 1;
                Vector2 location = DamageSites[site];
                Vector3 ground = new Vector3(location.x,
                    terrain.SampleHeight(new Vector3(location.x, 0f, location.y)) + terrain.transform.position.y + 0.15f,
                    location.y);
                float scale = forest ? 0.7f : site == 1 ? 1.35f : 1f;
                GameObject fire = InstantiateEffect(scene, fireGroup, FirePrefabPath,
                    forest ? "West Forest Small Burn" : $"Central Small Fire {site + 1:00}", ground, scale);
                PrepareSourceParticles(fire, false, site, generatedFolder, materials);

                string smokeSource = site == 0 || site == 2 ? BlackSmokePrefabPath : GraySmokePrefabPath;
                GameObject smoke = InstantiateEffect(scene, smokeGroup, smokeSource,
                    forest ? "West Forest Light Smoke" : $"Central Smoke Column {site + 1:00}",
                    ground + Vector3.up * 0.4f, forest ? 0.72f : 1.15f);
                PrepareSourceParticles(smoke, true, site, generatedFolder, materials);
            }

            Material dustSource = RequireAsset<Material>(DustSourceMaterialPath);
            Material dustMaterial = ConvertParticleMaterial(dustSource, false, generatedFolder, materials);
            CreateDust(scene, terrain, dustGroup, "South Road Light Dust", 75f, -370f, dustMaterial, 68341u);
            CreateDust(scene, terrain, dustGroup, "Central Road Light Dust", 135f, -90f, dustMaterial, 68342u);
        }

        private static GameObject InstantiateEffect(Scene scene, Transform parent, string sourcePath, string name,
            Vector3 position, float scale)
        {
            GameObject source = RequireAsset<GameObject>(sourcePath);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
            instance.name = name;
            instance.transform.SetParent(parent, true);
            instance.transform.position = position;
            instance.transform.localScale *= scale;
            foreach (MonoBehaviour behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null)
                    UnityEngine.Object.DestroyImmediate(behaviour);
            foreach (Light light in instance.GetComponentsInChildren<Light>(true))
                UnityEngine.Object.DestroyImmediate(light);
            foreach (AudioSource audio in instance.GetComponentsInChildren<AudioSource>(true))
                UnityEngine.Object.DestroyImmediate(audio);
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(collider);
            instance.SetActive(true);
            return instance;
        }

        private static void PrepareSourceParticles(GameObject root, bool smoke, int site, string generatedFolder,
            Dictionary<string, Material> materials)
        {
            int index = 0;
            foreach (ParticleSystem particles in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                particles.gameObject.SetActive(true);
                ParticleSystem.MainModule main = particles.main;
                bool spark = particles.name.IndexOf("spark", StringComparison.OrdinalIgnoreCase) >= 0;
                main.loop = true;
                main.playOnAwake = true;
                main.prewarm = true;
                main.startDelay = 0f;
                main.stopAction = ParticleSystemStopAction.None;
                main.cullingMode = ParticleSystemCullingMode.Automatic;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = spark ? 24 : smoke ? 96 : 128;
                particles.useAutoRandomSeed = false;
                particles.randomSeed = (uint)(68200 + site * 100 + index++);

                ParticleSystem.EmissionModule emission = particles.emission;
                emission.enabled = true;
                emission.SetBursts(Array.Empty<ParticleSystem.Burst>());
                emission.rateOverTime = spark ? 1.5f : smoke ? 1.7f : 8f;
                emission.rateOverDistance = 0f;
                ParticleSystem.CollisionModule collision = particles.collision;
                collision.enabled = false;
                ParticleSystem.LightsModule particleLights = particles.lights;
                particleLights.enabled = false;

                if (smoke)
                {
                    main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 12f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
                    main.startSize3D = false;
                    main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
                    bool black = site == 0 || site == 2;
                    main.startColor = black
                        ? new Color(0.2f, 0.19f, 0.175f, 0.42f)
                        : new Color(0.43f, 0.42f, 0.395f, site == 3 ? 0.2f : 0.32f);
                    ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
                    velocity.enabled = true;
                    velocity.space = ParticleSystemSimulationSpace.World;
                    velocity.x = 0.35f;
                    velocity.y = 0.65f;
                    velocity.z = 0.15f;
                    ParticleSystem.NoiseModule noise = particles.noise;
                    noise.enabled = true;
                    noise.strength = 0.18f;
                    noise.frequency = 0.12f;
                    noise.scrollSpeed = 0.1f;
                }
                else
                {
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
                    if (spark)
                    {
                        main.startSize3D = false;
                        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.09f);
                    }
                }

                ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                {
                    List<Material> converted = new List<Material>();
                    foreach (Material source in renderer.sharedMaterials)
                        if (source != null)
                            converted.Add(ConvertParticleMaterial(source, !smoke, generatedFolder, materials));
                    if (converted.Count == 0)
                        converted.Add(ConvertParticleMaterial(RequireAsset<Material>(DustSourceMaterialPath),
                            !smoke, generatedFolder, materials));
                    renderer.sharedMaterials = converted.ToArray();
                    if (renderer.trailMaterial != null)
                        renderer.trailMaterial = ConvertParticleMaterial(renderer.trailMaterial, !smoke,
                            generatedFolder, materials);
                    ConfigureParticleRenderer(renderer);
                }
            }
        }

        private static Material ConvertParticleMaterial(Material source, bool additive, string generatedFolder,
            Dictionary<string, Material> materials)
        {
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
            string key = guid + (additive ? "_Add" : "_Alpha");
            if (materials.TryGetValue(key, out Material cached))
                return cached;
            string path = generatedFolder + "/BattlefieldParticle_" + key + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(ParticleShaderName);
            if (shader == null)
                throw new InvalidOperationException("URP Particles/Unlit shader is unavailable.");
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.name = "Battlefield " + source.name + (additive ? " URP Add" : " URP Alpha");
            material.shaderKeywords = Array.Empty<string>();
            ReadSourceTexture(source, out Texture texture, out Vector2 tiling, out Vector2 offset);
            if (texture == null)
                throw new InvalidOperationException("Particle source material has no texture: " + source.name);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", tiling);
            material.SetTextureOffset("_BaseMap", offset);
            Color tint = source.HasProperty("_TintColor") ? source.GetColor("_TintColor") : Color.white;
            if (additive)
            {
                tint.r *= 1.6f;
                tint.g *= 1.6f;
                tint.b *= 1.6f;
            }
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_BlendOp", (float)BlendOp.Add);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_ColorMode", 0f);
            material.SetFloat("_SoftParticlesEnabled", 1f);
            material.SetFloat("_SoftParticlesNearFadeDistance", 0.1f);
            material.SetFloat("_SoftParticlesFarFadeDistance", 1.6f);
            material.SetVector("_SoftParticleFadeParams", new Vector4(0.1f, 1f / 1.5f, 0f, 0f));
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_SOFTPARTICLES_ON");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(material);
            materials.Add(key, material);
            return material;
        }

        private static void ReadSourceTexture(Material source, out Texture texture, out Vector2 tiling,
            out Vector2 offset)
        {
            texture = null;
            tiling = Vector2.one;
            offset = Vector2.zero;
            SerializedObject serialized = new SerializedObject(source);
            SerializedProperty textures = serialized.FindProperty("m_SavedProperties.m_TexEnvs");
            if (textures == null)
                return;
            for (int index = 0; index < textures.arraySize; index++)
            {
                SerializedProperty entry = textures.GetArrayElementAtIndex(index);
                string propertyName = entry.FindPropertyRelative("first").stringValue;
                if (propertyName != "_BaseMap" && propertyName != "_MainTex")
                    continue;
                SerializedProperty value = entry.FindPropertyRelative("second");
                Texture candidate = value.FindPropertyRelative("m_Texture").objectReferenceValue as Texture;
                if (candidate == null)
                    continue;
                texture = candidate;
                tiling = value.FindPropertyRelative("m_Scale").vector2Value;
                offset = value.FindPropertyRelative("m_Offset").vector2Value;
                return;
            }
        }

        private static void CreateDust(Scene scene, Terrain terrain, Transform parent, string name, float x,
            float z, Material material, uint seed)
        {
            Transform root = NewChild(scene, parent, name);
            root.position = new Vector3(x, terrain.SampleHeight(new Vector3(x, 0f, z)) +
                terrain.transform.position.y + 0.25f, z);
            ParticleSystem particles = root.gameObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particles.main;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.duration = 8f;
            main.stopAction = ParticleSystemStopAction.None;
            main.maxParticles = 24;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.18f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.64f, 0.57f, 0.46f, 0.14f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.Automatic;
            particles.useAutoRandomSeed = false;
            particles.randomSeed = seed;
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = 0.7f;
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(14f, 0.1f, 8f);
            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = 0.4f;
            velocity.y = 0.06f;
            velocity.z = 0.15f;
            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f, 0.22f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            ParticleSystem.TextureSheetAnimationModule sheet = particles.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 4;
            sheet.numTilesY = 4;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            ConfigureParticleRenderer(renderer);
        }

        private static void ConfigureParticleRenderer(ParticleSystemRenderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.maxParticleSize = 0.18f;
        }

        public static void Validate(Transform environment, List<string> errors)
        {
            Transform lighting = environment == null ? null : environment.Find("Lighting");
            Volume volume = lighting == null ? null : lighting.GetComponentInChildren<Volume>(true);
            VolumeProfile profile = volume == null ? null : volume.sharedProfile;
            if (volume == null || !volume.enabled || !volume.isGlobal || volume.weight < 0.99f || profile == null)
                errors.Add("Battlefield global atmosphere Volume is missing or inactive.");
            else
            {
                if (!AssetDatabase.GetAssetPath(profile).EndsWith("/" + ProfileFileName, StringComparison.Ordinal))
                    errors.Add("Battlefield atmosphere must use its independent generated VolumeProfile.");
                if (!profile.TryGet(out Tonemapping tone) || !tone.mode.overrideState || tone.mode.value != TonemappingMode.ACES)
                    errors.Add("Battlefield ACES tonemapping is not configured.");
                if (!profile.TryGet(out ColorAdjustments colors) || !colors.contrast.overrideState ||
                    !colors.saturation.overrideState || !colors.postExposure.overrideState ||
                    Mathf.Abs(colors.contrast.value - 10f) > 0.01f ||
                    Mathf.Abs(colors.saturation.value + 10f) > 0.01f ||
                    Mathf.Abs(colors.postExposure.value - 0.1f) > 0.01f)
                    errors.Add("Battlefield color adjustments differ from the agreed bright semi-realistic setup.");
                if (!profile.TryGet(out Bloom bloom) || !bloom.intensity.overrideState ||
                    Mathf.Abs(bloom.intensity.value - 0.15f) > 0.01f)
                    errors.Add("Battlefield subtle bloom is not configured.");
                if (!profile.TryGet(out WhiteBalance balance) || !balance.temperature.overrideState ||
                    Mathf.Abs(balance.temperature.value - 5f) > 0.01f)
                    errors.Add("Battlefield warm white balance is not configured.");
                if (!profile.TryGet(out Vignette vignette) || !vignette.intensity.overrideState ||
                    Mathf.Abs(vignette.intensity.value - 0.1f) > 0.01f)
                    errors.Add("Battlefield subtle vignette is not configured.");
            }

            if (environment != null)
            {
                try
                {
                    Camera camera = FindGameCamera(environment.gameObject.scene);
                    UniversalAdditionalCameraData data = camera.GetComponent<UniversalAdditionalCameraData>();
                    if (data == null || !data.renderPostProcessing || (data.volumeLayerMask.value & 1) == 0 || !camera.allowHDR)
                        errors.Add("The active game camera must enable HDR, post-processing and the Default Volume layer.");
                }
                catch (InvalidOperationException exception)
                {
                    errors.Add(exception.Message);
                }
            }

            if (RenderSettings.skybox == null ||
                !AssetDatabase.GetAssetPath(RenderSettings.skybox).EndsWith("/" + SkyFileName, StringComparison.Ordinal))
                errors.Add("Battlefield sky must use its independent generated sky material.");
            if (!RenderSettings.fog || RenderSettings.sun == null || RenderSettings.sun.shadows != LightShadows.Soft)
                errors.Add("Battlefield fog or soft late-afternoon sunlight is missing.");

            Transform effects = environment == null ? null : environment.Find("BattlefieldVFX");
            foreach (string groupName in new[] { "Smoke", "Fire", "Dust" })
            {
                Transform group = effects == null ? null : effects.Find(groupName);
                int expected = groupName == "Dust" ? 2 : 4;
                if (group == null || group.childCount != expected)
                    errors.Add($"Battlefield VFX/{groupName} requires {expected} restrained effect sites.");
            }
            if (effects == null)
                return;
            foreach (ParticleSystem particles in effects.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                if (!main.loop || !main.playOnAwake || main.stopAction != ParticleSystemStopAction.None || main.maxParticles > 128)
                    errors.Add("Battlefield particles must loop with a bounded particle count: " + particles.name);
                ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
                if (renderer == null || renderer.shadowCastingMode != ShadowCastingMode.Off)
                    errors.Add("Battlefield particle renderer must disable shadow casting: " + particles.name);
                else
                    foreach (Material material in renderer.sharedMaterials)
                        if (material == null || material.shader == null || material.shader.name != ParticleShaderName ||
                            material.GetTexture("_BaseMap") == null)
                            errors.Add("Battlefield particle material must retain its texture using URP Particles/Unlit: " + particles.name);
            }
            if (effects.GetComponentsInChildren<MonoBehaviour>(true).Length != 0)
                errors.Add("Battlefield VFX must not retain source auto-destruction or demo behaviours.");
        }

        private static Transform NewChild(Scene scene, Transform parent, string name)
        {
            GameObject gameObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            gameObject.transform.SetParent(parent, false);
            return gameObject.transform;
        }

        private static T RequireAsset<T>(string path) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
                throw new FileNotFoundException("Required battlefield atmosphere asset is missing.", path);
            return asset;
        }
    }
}
#endif
