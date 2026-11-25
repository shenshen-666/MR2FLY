using UnityEngine;

namespace MR2FLY
{
    /// <summary>
    /// Small device-safe defaults that should apply before the first scene loads.
    /// Keep gameplay-specific tuning out of this class.
    /// </summary>
    internal static class QuestRuntimeDefaults
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            QualitySettings.vSyncCount = 0;
            // Quest 等行動裝置維持 90；電腦版上限 144（配合 144Hz 螢幕）。
            Application.targetFrameRate = Application.isMobilePlatform ? 90 : 144;
        }
    }
}

