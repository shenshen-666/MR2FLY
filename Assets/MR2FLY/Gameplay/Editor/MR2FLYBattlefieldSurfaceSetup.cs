#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MR2FLY.Editor
{
    public static class MR2FLYBattlefieldSurfaceSetup
    {
        private const string SourceRoot = "Assets/MR2FLY/Environment/SourceAssets/PolyHaven";
        private static readonly string[] AssetIds =
        {
            "leafy_grass", "dirt", "brown_mud_03", "rocky_terrain_02", "forest_ground_04", "burned_ground_01"
        };
        private static readonly string[] LayerNames = { "Grass", "Dirt", "Mud", "Rock", "Forest Ground", "Burnt Ground" };
        private static readonly float[] TileSizes = { 3.5f, 3f, 2.5f, 5f, 3.2f, 2.4f };

        public static TerrainLayer[] Build(string generatedFolder)
        {
            string layersFolder = generatedFolder + "/TerrainLayers";
            EnsureFolder(layersFolder);
            TerrainLayer[] layers = new TerrainLayer[AssetIds.Length];
            for (int index = 0; index < AssetIds.Length; index++)
            {
                string id = AssetIds[index];
                string folder = SourceRoot + "/" + id;
                string diffusePath = folder + "/" + id + "_diff_1k.jpg";
                string normalPath = folder + "/" + id + "_nor_gl_1k.jpg";
                string armPath = folder + "/" + id + "_arm_1k.jpg";
                ConfigureTexture(diffusePath, false, true, false);
                ConfigureTexture(normalPath, true, false, false);

                string maskPath = layersFolder + "/" + id + "_UnityMask.png";
                Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
                if (mask == null)
                {
                    ConfigureTexture(armPath, false, false, true);
                    Texture2D arm = Require<Texture2D>(armPath);
                    Color32[] pixels = arm.GetPixels32();
                    for (int pixel = 0; pixel < pixels.Length; pixel++)
                    {
                        Color32 source = pixels[pixel];
                        pixels[pixel] = new Color32(source.b, source.r, 128, (byte)(255 - source.g));
                    }
                    Texture2D converted = new Texture2D(arm.width, arm.height, TextureFormat.RGBA32, false, true);
                    converted.SetPixels32(pixels);
                    converted.Apply();
                    File.WriteAllBytes(maskPath, converted.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(converted);
                    AssetDatabase.ImportAsset(maskPath, ImportAssetOptions.ForceSynchronousImport);
                    ConfigureTexture(maskPath, false, false, false);
                    mask = Require<Texture2D>(maskPath);
                }

                string layerPath = layersFolder + "/" + LayerNames[index].Replace(' ', '_') + ".terrainlayer";
                TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
                if (layer == null)
                {
                    layer = new TerrainLayer();
                    AssetDatabase.CreateAsset(layer, layerPath);
                }
                layer.name = LayerNames[index];
                layer.diffuseTexture = Require<Texture2D>(diffusePath);
                layer.normalMapTexture = Require<Texture2D>(normalPath);
                layer.maskMapTexture = mask;
                layer.tileSize = Vector2.one * TileSizes[index];
                layer.diffuseRemapMin = Vector4.zero;
                layer.diffuseRemapMax = index == 0 ? new Vector4(0.74f, 0.94f, 0.62f, 1f) : Vector4.one;
                layer.normalScale = index == 3 ? 0.85f : 0.58f;
                layer.metallic = 0f;
                layer.smoothness = index == 2 ? 0.23f : 0.08f;
                // Clamp the scanned mask to an earthy rough surface, with wetter mud only.
                layer.maskMapRemapMin = new Vector4(0f, 0.5f, 0f, index == 2 ? 0.12f : 0.01f);
                layer.maskMapRemapMax = new Vector4(0f, 1f, 1f, index == 2 ? 0.38f : 0.2f);
                EditorUtility.SetDirty(layer);
                layers[index] = layer;
                ConfigureTexture(armPath, false, false, false);
            }
            AssetDatabase.SaveAssets();
            return layers;
        }

        private static void ConfigureTexture(string path, bool normal, bool srgb, bool readable)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
                throw new FileNotFoundException("Battlefield source texture was not imported.", path);
            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType == type && importer.sRGBTexture == srgb &&
                importer.isReadable == readable && importer.wrapMode == TextureWrapMode.Repeat &&
                importer.anisoLevel == 8 && importer.maxTextureSize == 1024)
                return;
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.isReadable = readable;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        private static T Require<T>(string path) where T : UnityEngine.Object
        {
            T value = AssetDatabase.LoadAssetAtPath<T>(path);
            if (value == null)
                throw new FileNotFoundException("Required battlefield surface source is missing.", path);
            return value;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
#endif
