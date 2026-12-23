using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace MR2FLY
{
    /// <summary>
    /// VR 中顯示玩家手上的 Touch 控制器模型，並在每個按鍵旁標示目前的用途（飛行中與選單中不同）。
    /// 低頭看手就看得到，不會擋住平常的視野。由 MR2FLYVRPresenter 自動加入，電腦版不作用。
    /// 位置以「頭部 → 手」的相對位置換算到目前出畫面的鏡頭，所以飛行時（無人機鏡頭沒有位置追蹤）手也在正確位置。
    /// </summary>
    public sealed class MR2FLYVRControllers : MonoBehaviour
    {
        private const int UILayer = 5;

        [Tooltip("是否在控制器按鍵旁顯示用途文字。")]
        [SerializeField] private bool showLabels = true;
        [Tooltip("按鍵說明文字的大小（公尺／字級單位）；0.0004 時 24 級字約 1 公分高，手伸到 40 公分處剛好可讀。")]
        [Range(.0002f, .001f)] [SerializeField] private float labelScale = .0004f;
        [Tooltip("說明文字離按鍵多遠（公尺），往控制器外側推開，避免和模型重疊。")]
        [Range(0f, .08f)] [SerializeField] private float labelOffset = .035f;
        [Tooltip("說明文字顏色。")]
        [SerializeField] private Color labelColor = new Color(.9f, .745f, .21f, 1f);

        private enum Key { A, B, X, Y, Menu, Stick, Trigger, Grip }

        private sealed class Label
        {
            public Key key;
            public Transform node;
            public Text text;
            public Transform root;
            public bool isLeft;
        }

        private sealed class Hand
        {
            public XRNode node;
            public Transform model;
            public readonly List<Label> labels = new List<Label>();
        }

        private Hand left, right;
        private Font font;
        private MR2FLYDroneController drone;
        private bool loaded;

        private void LateUpdate()
        {
            if (!MR2FLYVR.Active) { SetVisible(left, false); SetVisible(right, false); return; }
            if (!loaded) Load();
            var presenter = MR2FLYVRPresenter.Instance;
            Camera cam = presenter != null ? presenter.ActiveCamera : null;
            if (cam == null || left == null) return;
            if (drone == null) drone = FindFirstObjectByType<MR2FLYDroneController>();
            bool flight = MR2FLYVR.FlightHudVisible || (drone != null && drone.IsFlying);
            bool paused = Time.timeScale <= 0f;

            InputDevices.GetDeviceAtXRNode(XRNode.CenterEye).TryGetFeatureValue(XRCommonUsages.devicePosition, out Vector3 head);
            Transform space = cam.transform.parent;
            Quaternion spaceRotation = space != null ? space.rotation : Quaternion.identity;
            Place(left, cam, head, spaceRotation, flight && !paused);
            Place(right, cam, head, spaceRotation, flight && !paused);
        }

        private void Place(Hand hand, Camera cam, Vector3 head, Quaternion spaceRotation, bool flight)
        {
            var device = InputDevices.GetDeviceAtXRNode(hand.node);
            if (!device.isValid
                || !device.TryGetFeatureValue(XRCommonUsages.devicePosition, out Vector3 position)
                || !device.TryGetFeatureValue(XRCommonUsages.deviceRotation, out Quaternion rotation))
            {
                SetVisible(hand, false);
                return;
            }
            SetVisible(hand, true);
            hand.model.SetPositionAndRotation(cam.transform.position + spaceRotation * (position - head), spaceRotation * rotation);

            if (!showLabels) return;
            Vector3 center = hand.model.position;
            Vector3 eye = cam.transform.position;
            foreach (var label in hand.labels)
            {
                string text = Describe(label.key, flight, label.isLeft);
                bool show = text.Length > 0;
                if (label.root.gameObject.activeSelf != show) label.root.gameObject.SetActive(show);
                if (!show) continue;
                label.text.text = text;
                Vector3 outward = label.node.position - center;
                outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : hand.model.up;
                label.root.position = label.node.position + outward * labelOffset;
                label.root.rotation = Quaternion.LookRotation(label.root.position - eye, cam.transform.up);   // 永遠面向眼睛
            }
        }

        /// <summary>按鍵用途：與 MR2FLYQuestGamepad 的對應及各選單的手把操作一致。空字串 = 此狀態下沒有用途，不顯示。</summary>
        private static string Describe(Key key, bool flight, bool isLeft)
        {
            switch (key)
            {
                case Key.A: return flight ? "A 起飛" : "A 確認";
                case Key.B: return flight ? "B 降落" : "B 返回";
                case Key.X: return flight ? "" : "X 自動選點";
                case Key.Y: return flight ? "" : "Y 部署";
                case Key.Menu: return flight ? "☰ 暫停" : "";
                case Key.Trigger: return flight && !isLeft ? "扳機 俯衝" : "";
                case Key.Stick: return isLeft ? (flight ? "搖桿 移動" : "搖桿 選擇") : (flight ? "搖桿 快速轉向" : "");
                case Key.Grip: return isLeft ? (flight ? "握把 下降" : "握把 上一個") : (flight ? "握把 上升" : "握把 下一個");
                default: return "";
            }
        }

        private void Load()
        {
            loaded = true;
            var models = Resources.Load<MR2FLYVRControllerModels>("MR2FLY/VR/VRControllerModels");
            if (models == null || models.left == null || models.right == null)
            {
                Debug.LogWarning("[MR2FLY] 找不到 VR 控制器模型（Resources/MR2FLY/VR/VRControllerModels），VR 中不顯示手把。");
                return;
            }
            font = MR2FLYMissionHUD.CreateChineseFont();
            left = Build(models.left, XRNode.LeftHand, true);
            right = Build(models.right, XRNode.RightHand, false);
        }

        private Hand Build(GameObject prefab, XRNode node, bool isLeft)
        {
            var hand = new Hand { node = node };
            hand.model = Instantiate(prefab, transform).transform;
            hand.model.name = isLeft ? "VR Left Controller" : "VR Right Controller";
            foreach (var t in hand.model.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = UILayer;   // VR 呈現鏡頭（主選單、過場）與飛行鏡頭都看得到 UI 圖層
                if (t.name.Contains("batteryIndicator")) t.gameObject.SetActive(false);
            }
            foreach (var r in hand.model.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var animator = hand.model.GetComponentInChildren<Animator>();
            if (animator != null) animator.enabled = false;

            var keys = new (string part, Key key)[]
            {
                ("button_a", Key.A), ("button_b", Key.B), ("button_x", Key.X), ("button_y", Key.Y),
                ("button_oculus", Key.Menu), ("thumbstick", Key.Stick), ("trigger_front", Key.Trigger), ("trigger_grip", Key.Grip),
            };
            foreach (var t in hand.model.GetComponentsInChildren<Transform>(true))
                foreach (var (part, key) in keys)
                    if (t.name.EndsWith(part) && (key != Key.Menu || isLeft))   // 右手的 Meta 鍵是系統鍵，不標示
                        hand.labels.Add(MakeLabel(t, key, isLeft));
            return hand;
        }

        private Label MakeLabel(Transform node, Key key, bool isLeft)
        {
            var canvas = new GameObject("Label " + key, typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.gameObject.layer = UILayer;
            canvas.transform.SetParent(transform, false);
            canvas.transform.localScale = Vector3.one * labelScale;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(260f, 40f);
            var text = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.gameObject.layer = UILayer;
            text.transform.SetParent(canvas.transform, false);
            var r = text.rectTransform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            text.font = font;
            text.fontSize = 24;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.color = labelColor;
            text.raycastTarget = false;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, .85f);
            return new Label { key = key, node = node, text = text, root = canvas.transform, isLeft = isLeft };
        }

        private void SetVisible(Hand hand, bool visible)
        {
            if (hand == null || hand.model.gameObject.activeSelf == visible) return;
            hand.model.gameObject.SetActive(visible);
            foreach (var label in hand.labels) label.root.gameObject.SetActive(visible && showLabels);
        }
    }
}
