using UnityEngine;
using UnityEngine.InputSystem;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 幀率診斷顯示：按 F3 開關。顯示目前 FPS、最近 2 秒內最慢的一幀，以及 AI 掃描在主執行緒上的耗時，
    /// 用來判斷「畫面卡」是整體幀率太低還是偶發尖峰。遊戲啟動時自動建立，編輯器與打包版都可用。
    /// </summary>
    public sealed class MR2FLYFrameMeter : MonoBehaviour
    {
        [Tooltip("開關診斷顯示的按鍵。")]
        [SerializeField] private Key toggleKey = Key.F3;
        [Tooltip("統計「最慢一幀」的時間視窗（秒）。")]
        [Min(.5f)] [SerializeField] private float window = 2f;

        private bool visible;
        private float smoothed, worst, shownWorst, windowStart;
        private MR2FLYAiVision vision;
        private GUIStyle style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var meter = new GameObject("MR2FLY Frame Meter").AddComponent<MR2FLYFrameMeter>();
            DontDestroyOnLoad(meter.gameObject);
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current[toggleKey].wasPressedThisFrame) visible = !visible;
            // 顯示中按 F4 可暫停／恢復 AI 掃描，直接比較有無 AI 的幀率。
            if (visible && vision != null && Keyboard.current != null && Keyboard.current.f4Key.wasPressedThisFrame) vision.Paused = !vision.Paused;
            float dt = Time.unscaledDeltaTime;
            smoothed = smoothed <= 0 ? dt : Mathf.Lerp(smoothed, dt, .05f);
            worst = Mathf.Max(worst, dt);
            if (Time.unscaledTime - windowStart > window) { shownWorst = worst; worst = 0; windowStart = Time.unscaledTime; }
        }

        private void OnGUI()
        {
            if (!visible) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 18, richText = true };
            if (vision == null) vision = FindFirstObjectByType<MR2FLYAiVision>();
            string text = $"FPS {1f / Mathf.Max(smoothed, 1e-4f):0}   平均 {smoothed * 1000:0.0} ms   最慢 {shownWorst * 1000:0} ms   {Screen.width}x{Screen.height}";
            if (vision != null)
            {
                var t = vision.Timing;
                string Cell(int i) => t[i, 2] > 0 ? $"{t[i, 0] / t[i, 2]:0.0}/{t[i, 1]:0}" : "-";
                text += $"\nAI（平均/最大 ms）取回 {Cell(0)}  拍攝 {Cell(1)}  送出 {Cell(2)}{(vision.Paused ? "  [AI 暫停]" : "")}   F4 暫停 AI";
            }
            GUI.color = new Color(0, 0, 0, .6f);
            GUI.DrawTexture(new Rect(10, Screen.height - 74, 760, 60), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(18, Screen.height - 70, 750, 56), text, style);
        }
    }
}
