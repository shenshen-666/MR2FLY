using UnityEngine;

namespace MR2FLY
{
    /// <summary>
    /// 全專案介面字型（「冷硬軍規」組，皆為 SIL OFL 授權，授權檔放在同資料夾）。
    /// 字型檔位於 UI/Resources/MR2FLYFonts；找不到時退回系統微軟正黑體。
    /// </summary>
    public static class MR2FLYFonts
    {
        private static Font body, heading, label, numeric, display, displayLight, mono, wide;

        /// <summary>標題副標等寬小字：Share Tech Mono。</summary>
        public static Font Mono => mono ??= Load("ShareTechMono-Regular") ?? Label;

        /// <summary>中文內文、按鈕、說明：思源黑體 Medium。</summary>
        public static Font Body => body ??= Load("NotoSansTC-Medium") ?? Fallback();
        /// <summary>中文標題與重點：思源黑體 Black。</summary>
        public static Font Heading => heading ??= Load("NotoSansTC-Black") ?? Body;
        /// <summary>英文標籤（只放英數）：Saira Condensed Bold。</summary>
        public static Font Label => label ??= Load("SairaCondensed-Bold") ?? Body;
        /// <summary>數值讀數（只放英數）：Chakra Petch SemiBold。</summary>
        public static Font Numeric => numeric ??= Load("ChakraPetch-SemiBold") ?? Body;
        /// <summary>遊戲標題主字：Big Shoulders Stencil Display Black（軍用模板字）。</summary>
        public static Font Display => display ??= Load("BigShouldersStencilDisplay-Black") ?? Load("Saira-ExpandedBlack") ?? Label;
        /// <summary>介面上的 MR2FLY 字標：Saira 超寬 Black（與部署畫面標題列字標同風格）。</summary>
        public static Font Wide => wide ??= Load("Saira-ExpandedBlack") ?? Label;
        /// <summary>遊戲標題小字：Saira 超寬 Regular。</summary>
        public static Font DisplayLight => displayLight ??= Load("Saira-Expanded") ?? Label;

        private static Font Load(string name)
        {
            var font = Resources.Load<Font>("MR2FLYFonts/" + name);
            return font != null ? font : null;
        }

        private static Font Fallback() =>
            Font.CreateDynamicFontFromOSFont(new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "Noto Sans CJK TC", "Arial Unicode MS" }, 32)
            ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
