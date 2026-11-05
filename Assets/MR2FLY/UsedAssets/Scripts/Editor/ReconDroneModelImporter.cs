using UnityEditor;

namespace MR2FLY
{
    /// <summary>
    /// ReconDrone.fbx 匯入設定：Generic 骨架、烘焙軸向轉換（根節點不帶 -90° X）、
    /// 清理動畫名稱（"Drone_Rig|Props_Fly" → "Props_Fly"）並讓所有 Props_* 片段循環。
    /// 遊戲中的槳葉轉速由 MR2FLYDroneController 的 rotors 直接旋轉 Propeller_* 骨頭；
    /// 片段保留給預覽或其他用途。
    /// </summary>
    internal sealed class ReconDroneModelImporter : AssetPostprocessor
    {
        private const string ModelName = "ReconDrone";

        private bool IsReconDrone => System.IO.Path.GetFileNameWithoutExtension(assetPath) == ModelName;

        private void OnPreprocessModel()
        {
            if (!IsReconDrone)
                return;

            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.bakeAxisConversion = true;
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.importCameras = false;
            importer.importLights = false;
        }

        private void OnPreprocessAnimation()
        {
            if (!IsReconDrone)
                return;

            var importer = (ModelImporter)assetImporter;
            if (importer.clipAnimations != null && importer.clipAnimations.Length > 0)
                return;

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                int bar = clip.name.LastIndexOf('|');
                if (bar >= 0)
                    clip.name = clip.name.Substring(bar + 1);
                clip.loopTime = true;
                clip.loopPose = false;
            }
            importer.clipAnimations = clips;
        }
    }
}
