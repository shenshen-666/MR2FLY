using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace MR2FLY
{
    public static class MR2FLYRoundResult
    {
        public static float ElapsedSeconds { get; private set; }
        public static int CompletedCheckpoints { get; private set; }
        public static int RouteScore { get; private set; }
        public static bool EnemyKilled { get; private set; }
        public static int Detections { get; private set; }
        public static int Penalty { get; private set; }
        public static int TotalScore { get; private set; }

        public static void Set(float elapsedSeconds, int completedCheckpoints, int routeScore,
            bool enemyKilled, int detections, int penalty, int totalScore)
        {
            ElapsedSeconds = elapsedSeconds;
            CompletedCheckpoints = completedCheckpoints;
            RouteScore = routeScore;
            EnemyKilled = enemyKilled;
            Detections = detections;
            Penalty = penalty;
            TotalScore = totalScore;
        }
    }

    public sealed class MR2FLYResultScreen : MonoBehaviour
    {
        private bool lastQuestTrigger;

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            BuildResultUI();
            lastQuestTrigger = ReadQuestTrigger();
        }

        private void Update()
        {
            bool questTrigger = ReadQuestTrigger();
            bool restart = Keyboard.current != null && Keyboard.current[Key.R].wasPressedThisFrame;
            if (restart || (questTrigger && !lastQuestTrigger))
                SceneManager.LoadScene(0);
            lastQuestTrigger = questTrigger;
        }

        private static void BuildResultUI()
        {
            GameObject cameraObject = new GameObject("結算攝影機", typeof(Camera), typeof(AudioListener));
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.stereoTargetEye = StereoTargetEyeMask.Both;

            GameObject canvasObject = new GameObject("全黑結算畫面", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 0.5f;
            canvas.overrideSorting = true;
            canvas.sortingOrder = short.MaxValue;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Image background = new GameObject("黑色背景", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            background.transform.SetParent(canvasObject.transform, false);
            background.rectTransform.anchorMin = Vector2.zero;
            background.rectTransform.anchorMax = Vector2.one;
            background.rectTransform.offsetMin = Vector2.zero;
            background.rectTransform.offsetMax = Vector2.zero;
            background.color = Color.black;
            background.raycastTarget = false;

            Text result = MR2FLYMissionHUD.CreateText("結算資訊", canvasObject.transform,
                MR2FLYMissionHUD.CreateChineseFont(), 32, TextAnchor.MiddleCenter);
            result.rectTransform.anchorMin = new Vector2(0.1f, 0.08f);
            result.rectTransform.anchorMax = new Vector2(0.9f, 0.92f);
            result.rectTransform.offsetMin = Vector2.zero;
            result.rectTransform.offsetMax = Vector2.zero;
            result.text =
                "任務結算\n\n" +
                $"完成時間：{MR2FLYRoundResult.ElapsedSeconds:0.0} 秒\n" +
                $"依序通過光圈：{MR2FLYRoundResult.CompletedCheckpoints} 個（+{MR2FLYRoundResult.RouteScore} 分）\n" +
                $"擊殺目標：{(MR2FLYRoundResult.EnemyKilled ? "是（+50 分）" : "否")}\n" +
                $"被敵人發現：{MR2FLYRoundResult.Detections} 次（-{MR2FLYRoundResult.Penalty} 分）\n\n" +
                $"最終得分：{MR2FLYRoundResult.TotalScore} 分\n\n" +
                "按 R／Quest 右手食指扳機重新開始";
        }

        private static bool ReadQuestTrigger()
        {
            UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            return device.TryGetFeatureValue(XRCommonUsages.triggerButton, out bool pressed) && pressed;
        }
    }
}
