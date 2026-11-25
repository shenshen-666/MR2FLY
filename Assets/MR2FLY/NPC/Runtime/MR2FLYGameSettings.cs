using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 玩家設定（存在 PlayerPrefs，重開遊戲仍保留）：
    /// 遊戲聲音＝主音量（AudioListener.volume，影響全部聲音）、介面音效、音樂音量、AI 視覺辨識開關。
    /// </summary>
    public static class MR2FLYGameSettings
    {
        private const string MasterKey = "Rotor.Settings.MasterVolume";
        private const string InterfaceKey = "Rotor.Settings.InterfaceVolume";
        private const string MusicKey = "Rotor.Settings.MusicVolume";
        private const string AiKey = "Rotor.Settings.AiRecognition";
        private const string FeedsKey = "Rotor.Settings.ThirdPersonFeeds";

        public const float DefaultMaster = 1f, DefaultInterface = .8f, DefaultMusic = .7f;
        public const bool DefaultAi = true, DefaultFeeds = true;

        private static bool loaded;
        private static float master, ui, music;
        private static bool ai, feeds;

        /// <summary>遊戲聲音（主音量，0–1）。</summary>
        public static float MasterVolume { get { Load(); return master; } set { Load(); master = Mathf.Clamp01(value); Apply(); } }
        /// <summary>介面音效音量（0–1），乘在 MR2FLYUISound 的基礎音量上。</summary>
        public static float InterfaceVolume { get { Load(); return ui; } set { Load(); ui = Mathf.Clamp01(value); } }
        /// <summary>音樂音量（0–1）：主選單背景音樂與開場過場配樂。</summary>
        public static float MusicVolume { get { Load(); return music; } set { Load(); music = Mathf.Clamp01(value); } }
        /// <summary>無人機 AI 視覺辨識（人形框選與目標判定）。</summary>
        public static bool AiRecognition { get { Load(); return ai; } set { Load(); ai = value; } }
        /// <summary>飛行畫面右側的兩個第三人稱監看畫面（關閉可提升效能）。</summary>
        public static bool ThirdPersonFeeds { get { Load(); return feeds; } set { Load(); feeds = value; } }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            master = PlayerPrefs.GetFloat(MasterKey,DefaultMaster);
            ui = PlayerPrefs.GetFloat(InterfaceKey,DefaultInterface);
            music = PlayerPrefs.GetFloat(MusicKey,DefaultMusic);
            ai = PlayerPrefs.GetInt(AiKey,DefaultAi ? 1 : 0) != 0;
            feeds = PlayerPrefs.GetInt(FeedsKey,DefaultFeeds ? 1 : 0) != 0;
        }

        /// <summary>套用到引擎（主音量）。場景載入時與數值變更時呼叫。</summary>
        public static void Apply()
        {
            Load();
            AudioListener.volume = master;
        }

        public static void Save()
        {
            Load();
            PlayerPrefs.SetFloat(MasterKey,master);
            PlayerPrefs.SetFloat(InterfaceKey,ui);
            PlayerPrefs.SetFloat(MusicKey,music);
            PlayerPrefs.SetInt(AiKey,ai ? 1 : 0);
            PlayerPrefs.SetInt(FeedsKey,feeds ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void ResetToDefaults()
        {
            Load();
            master = DefaultMaster; ui = DefaultInterface; music = DefaultMusic; ai = DefaultAi; feeds = DefaultFeeds;
            Apply();
        }
    }
}
