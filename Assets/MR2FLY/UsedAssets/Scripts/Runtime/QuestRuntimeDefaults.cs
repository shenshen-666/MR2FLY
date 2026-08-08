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
            Application.targetFrameRate = 90;
        }
    }
}

