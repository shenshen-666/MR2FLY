using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace MR2FLY.Geospatial
{
    public sealed class MR2FLYEnemyPlacementEditor : MonoBehaviour
    {
        [Header("可放置的敵人")]
        [Tooltip("玩家可切換的敵人種類。在 Project 以 Create > MR2FLY > 敵人種類建立資產後加入此清單；空白或未指定 Prefab 的項目會略過。清單為空時沿用 Mission 的敵人。")]
        [SerializeField] private MR2FLYEnemyDefinition[] enemyTypes = new MR2FLYEnemyDefinition[0];
        [Header("編輯視角移動")]
        [Tooltip("電腦配置視角每秒移動的公尺數；與無人機飛行速度分開。")]
        [Min(0.1f)] [SerializeField] private float desktopMoveSpeed = 20f;
        [Tooltip("電腦按住 Shift 時的移動倍率。")]
        [Min(1f)] [SerializeField] private float desktopFastMultiplier = 3f;
        [Tooltip("按住滑鼠中鍵觀看時，每像素滑鼠位移對應的旋轉角度。")]
        [Min(0.01f)] [SerializeField] private float mouseSensitivity = 0.12f;
        [Tooltip("Quest 配置視角每秒移動的公尺數。頭部追蹤維持即時，搖桿只移動玩家根節點。")]
        [Min(0.1f)] [SerializeField] private float questMoveSpeed = 3f;
        [Tooltip("Quest 搖桿忽略微小偏移的範圍，避免放開後仍持續移動。")]
        [Range(0.05f, 0.5f)] [SerializeField] private float stickDeadzone = 0.2f;
        [Tooltip("每次旋轉敵人的水平角度；PC 使用 Q/E，Quest 使用右搖桿左右。")]
        [Range(1f, 90f)] [SerializeField] private float rotationStep = 15f;

        private readonly List<MR2FLYEnemyDefinition> availableTypes = new List<MR2FLYEnemyDefinition>();
        private MR2FLYGlobalScenarioFlowController flow;
        private MR2FLYDroneController drone;
        private Camera viewCamera;
        private Transform viewPivot;
        private Rigidbody body;
        private GameObject fallbackPrefab;
        private GameObject previewRoot;
        private GameObject uiRoot;
        private RectTransform panelRect;
        private Text detailsText;
        private Text reticle;
        private Button startButton;
        private Vector3 overviewPosition;
        private Quaternion overviewViewRotation;
        private float halfSize;
        private float yaw;
        private float pitch;
        private float nextRotationTime;
        private int typeIndex;
        private bool editing;
        private bool looking;
        private bool lastTrigger;
        private bool lastPrimary;
        private bool lastDelete;
        private bool lastType;
        private bool lastOverview;
        private bool restoreNavigationEvents;
        private EventSystem eventSystem;

        public bool HasPlacement { get; private set; }
        public Vector3 EnemyPosition { get; private set; }
        public Quaternion EnemyRotation { get; private set; } = Quaternion.identity;
        public GameObject SelectedPrefab => availableTypes.Count > 0 ? availableTypes[typeIndex].Prefab : fallbackPrefab;
        private string SelectedName => availableTypes.Count > 0 ? availableTypes[typeIndex].DisplayName : "預設士兵";
        private bool IsXR => Application.platform == RuntimePlatform.Android || XRSettings.isDeviceActive;

        internal void BeginEditing(MR2FLYGlobalScenarioFlowController owner, MR2FLYDroneController player,
            Camera camera, float areaSize, GameObject defaultPrefab)
        {
            flow = owner;
            drone = player;
            viewCamera = camera;
            viewPivot = drone.transform.Find("FPSView");
            body = drone.GetComponent<Rigidbody>();
            fallbackPrefab = defaultPrefab;
            halfSize = areaSize * 0.5f;
            availableTypes.Clear();
            foreach (MR2FLYEnemyDefinition definition in enemyTypes)
                if (definition != null && definition.Prefab != null && !availableTypes.Contains(definition))
                    availableTypes.Add(definition);
            typeIndex = 0;
            overviewPosition = drone.transform.position;
            overviewViewRotation = viewPivot != null ? viewPivot.rotation : drone.transform.rotation;
            if (!IsXR && viewPivot != null)
            {
                body.rotation = Quaternion.identity;
                drone.transform.rotation = Quaternion.identity;
                viewPivot.rotation = overviewViewRotation;
                SyncLookAngles();
            }
            lastTrigger = ReadButton(XRNode.RightHand, XRCommonUsages.triggerButton);
            lastPrimary = ReadButton(XRNode.RightHand, XRCommonUsages.primaryButton);
            lastDelete = ReadButton(XRNode.RightHand, XRCommonUsages.secondaryButton);
            lastType = ReadButton(XRNode.LeftHand, XRCommonUsages.primaryButton);
            lastOverview = ReadButton(XRNode.LeftHand, XRCommonUsages.secondaryButton);
            editing = true;
            eventSystem = EventSystem.current;
            if (eventSystem != null)
            {
                restoreNavigationEvents = eventSystem.sendNavigationEvents;
                eventSystem.sendNavigationEvents = false;
                eventSystem.SetSelectedGameObject(null);
            }
            ReleaseLook();
            BuildUI();
            ShowMessage("移動視角，在已載入的平坦表面放置敵人。");
        }

        private void Update()
        {
            if (!editing || viewCamera == null)
                return;

            if (IsXR)
                UpdateQuestInput();
            else
                UpdateDesktopInput();
            reticle.gameObject.SetActive(IsXR || looking);
        }

        private void UpdateDesktopInput()
        {
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            if (mouse != null)
            {
                bool overPanel = RectTransformUtility.RectangleContainsScreenPoint(
                    panelRect, mouse.position.ReadValue(), viewCamera);
                if (mouse.middleButton.wasPressedThisFrame && !overPanel)
                {
                    looking = true;
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                if (!mouse.middleButton.isPressed || (keyboard != null && keyboard.escapeKey.wasPressedThisFrame))
                    ReleaseLook();
                if (looking && viewPivot != null)
                {
                    Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;
                    yaw += delta.x;
                    pitch = Mathf.Clamp(pitch - delta.y, -85f, 85f);
                    viewPivot.rotation = Quaternion.Euler(pitch, yaw, 0f);
                }
                if (mouse.leftButton.wasPressedThisFrame && (looking || !overPanel))
                {
                    Ray ray = looking ? new Ray(viewCamera.transform.position, viewCamera.transform.forward)
                        : viewCamera.ScreenPointToRay(mouse.position.ReadValue());
                    TryPlace(ray);
                }
            }
            if (keyboard == null)
                return;
            Vector3 input = new Vector3(
                (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.spaceKey.isPressed ? 1f : 0f) - (keyboard.leftCtrlKey.isPressed || keyboard.cKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
            MoveView(input, desktopMoveSpeed * (keyboard.leftShiftKey.isPressed ? desktopFastMultiplier : 1f), false);
            if (keyboard.qKey.wasPressedThisFrame) RotateEnemy(-1);
            if (keyboard.eKey.wasPressedThisFrame) RotateEnemy(1);
            if (keyboard.tabKey.wasPressedThisFrame) CycleType(1);
            if (keyboard.deleteKey.wasPressedThisFrame) DeletePlacement();
            if (keyboard.homeKey.wasPressedThisFrame) ReturnToOverview();
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                flow.ConfirmEnemyPlacement();
        }

        private void UpdateQuestInput()
        {
            Vector2 move = ReadStick(XRNode.LeftHand);
            Vector2 right = ReadStick(XRNode.RightHand);
            MoveView(new Vector3(move.x, right.y, move.y), questMoveSpeed, true);
            if (Mathf.Abs(right.x) > 0.7f && Time.unscaledTime >= nextRotationTime)
            {
                RotateEnemy(right.x > 0f ? 1 : -1);
                nextRotationTime = Time.unscaledTime + 0.25f;
            }
            bool trigger = ReadButton(XRNode.RightHand, XRCommonUsages.triggerButton);
            bool primary = ReadButton(XRNode.RightHand, XRCommonUsages.primaryButton);
            bool delete = ReadButton(XRNode.RightHand, XRCommonUsages.secondaryButton);
            bool type = ReadButton(XRNode.LeftHand, XRCommonUsages.primaryButton);
            bool overview = ReadButton(XRNode.LeftHand, XRCommonUsages.secondaryButton);
            if (type && !lastType) CycleType(1);
            if (delete && !lastDelete) DeletePlacement();
            if (overview && !lastOverview) ReturnToOverview();
            if (trigger && !lastTrigger) TryPlace(new Ray(viewCamera.transform.position, viewCamera.transform.forward));
            if (primary && !lastPrimary) flow.ConfirmEnemyPlacement();
            lastTrigger = trigger;
            lastPrimary = primary;
            lastDelete = delete;
            lastType = type;
            lastOverview = overview;
        }

        private void MoveView(Vector3 input, float speed, bool horizontalForward)
        {
            Vector3 forward = viewCamera.transform.forward;
            if (horizontalForward)
                forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(viewCamera.transform.right, Vector3.up).normalized;
            Vector3 velocity = Vector3.ClampMagnitude(forward * input.z + right * input.x + Vector3.up * input.y, 1f);
            Vector3 displacement = velocity * speed * Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Vector3 position = drone.transform.position + displacement;
            position.x = Mathf.Clamp(position.x, -halfSize + 1f, halfSize - 1f);
            position.z = Mathf.Clamp(position.z, -halfSize + 1f, halfSize - 1f);
            displacement = position - drone.transform.position;
            float distance = displacement.magnitude;
            if (distance < 0.0001f)
                return;
            // 只讓已載入的地圖幾何阻擋視角，預覽模型與無人機本身不參與。
            foreach (RaycastHit hit in Physics.SphereCastAll(viewCamera.transform.position, 0.35f,
                         displacement.normalized, distance, ~0, QueryTriggerInteraction.Ignore))
                if (flow.IsTilesetCollider(hit.collider))
                    distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - 0.05f));
            SetViewPosition(drone.transform.position + displacement.normalized * distance);
        }

        private void SetViewPosition(Vector3 position)
        {
            body.position = position;
            drone.transform.position = position;
        }

        internal bool TryPlace(Ray ray)
        {
            if (!flow.TryTilesetHit(ray, out RaycastHit hit))
            {
                ShowMessage("請選擇已載入且未被牆壁遮擋的平坦表面。");
                return false;
            }
            if (Mathf.Abs(hit.point.x) > halfSize || Mathf.Abs(hit.point.z) > halfSize)
            {
                ShowMessage("位置超出地圖選區，請在選區內放置。");
                return false;
            }
            EnemyPosition = hit.point;
            HasPlacement = true;
            RebuildPreview();
            ShowMessage("已放置；再次點擊可移動敵人，Q/E 或右搖桿左右可旋轉。");
            return true;
        }

        internal bool ValidatePlacement()
        {
            if (!HasPlacement)
            {
                ShowMessage("請先放置一名敵人，再開始任務。");
                return false;
            }
            Ray ray = new Ray(EnemyPosition + Vector3.up * 0.5f, Vector3.down);
            if (!flow.TryTilesetHit(ray, out RaycastHit hit) || Vector3.Distance(hit.point, EnemyPosition) > 0.6f)
            {
                ShowMessage("放置表面的圖磚已改變或卸載，請移近敵人並重新放置。");
                return false;
            }
            EnemyPosition = hit.point;
            return true;
        }

        private void CycleType(int direction)
        {
            if (availableTypes.Count > 0)
                typeIndex = (typeIndex + direction + availableTypes.Count) % availableTypes.Count;
            if (HasPlacement) RebuildPreview();
            ShowMessage("已選擇敵人種類；位置與朝向會保留。");
        }

        private void RotateEnemy(int direction)
        {
            EnemyRotation *= Quaternion.Euler(0f, direction * rotationStep, 0f);
            if (previewRoot != null) previewRoot.transform.rotation = EnemyRotation;
            ShowMessage("已調整敵人朝向。");
        }

        private void DeletePlacement()
        {
            HasPlacement = false;
            DestroyPreview();
            ShowMessage("已移除敵人；重新選點即可放置。");
        }

        private void ReturnToOverview()
        {
            SetViewPosition(overviewPosition);
            if (!IsXR && viewPivot != null)
            {
                viewPivot.rotation = overviewViewRotation;
                SyncLookAngles();
            }
            ShowMessage("已回到選區概覽，敵人配置保留。");
        }

        private void SyncLookAngles()
        {
            yaw = viewPivot.eulerAngles.y;
            pitch = Mathf.DeltaAngle(0f, viewPivot.eulerAngles.x);
        }

        private void RebuildPreview()
        {
            DestroyPreview();
            previewRoot = new GameObject("敵人配置預覽");
            previewRoot.SetActive(false);
            previewRoot.transform.SetPositionAndRotation(EnemyPosition, EnemyRotation);
            if (SelectedPrefab != null)
            {
                GameObject model = Instantiate(SelectedPrefab, previewRoot.transform, false);
                model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            else
            {
                GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.transform.SetParent(previewRoot.transform, false);
                capsule.transform.localPosition = Vector3.up;
            }
            foreach (Behaviour behaviour in previewRoot.GetComponentsInChildren<Behaviour>(true))
                behaviour.enabled = false;
            foreach (Collider collider in previewRoot.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            foreach (Rigidbody previewBody in previewRoot.GetComponentsInChildren<Rigidbody>(true))
            {
                previewBody.isKinematic = true;
                previewBody.detectCollisions = false;
            }
            foreach (ParticleSystem particles in previewRoot.GetComponentsInChildren<ParticleSystem>(true))
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            previewRoot.SetActive(true);
        }

        private void DestroyPreview()
        {
            if (previewRoot != null)
            {
                previewRoot.SetActive(false);
                Destroy(previewRoot);
                previewRoot = null;
            }
        }

        internal void ShowMessage(string message)
        {
            if (detailsText == null) return;
            string position = HasPlacement
                ? $"位置 ({EnemyPosition.x:0.0}, {EnemyPosition.y:0.0}, {EnemyPosition.z:0.0}) m"
                : "尚未放置";
            detailsText.text = $"敵人配置　{SelectedName}　{position}　朝向 {EnemyRotation.eulerAngles.y:0}°\n{message}";
            startButton.interactable = HasPlacement;
        }

        internal void EndEditing()
        {
            editing = false;
            if (eventSystem != null)
            {
                eventSystem.SetSelectedGameObject(null);
                eventSystem.sendNavigationEvents = restoreNavigationEvents;
            }
            ReleaseLook();
            DestroyPreview();
            if (uiRoot != null) uiRoot.SetActive(false);
        }

        private void OnDisable() { if (editing) EndEditing(); }
        private void OnDestroy() { DestroyPreview(); }
        private void OnApplicationFocus(bool focused) { if (!focused && editing) ReleaseLook(); }
        private void ReleaseLook()
        {
            looking = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void BuildUI()
        {
            uiRoot = new GameObject("敵人配置操作", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            uiRoot.transform.SetParent(transform, false);
            Canvas canvas = uiRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = viewCamera;
            canvas.planeDistance = Mathf.Max(0.25f, viewCamera.nearClipPlane + 0.06f);
            canvas.overrideSorting = true;
            canvas.sortingOrder = 32100;
            CanvasScaler scaler = uiRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            Font font = MR2FLYMissionHUD.CreateChineseFont();
            Image panel = new GameObject("配置面板", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            panel.transform.SetParent(uiRoot.transform, false);
            panel.color = new Color(0.02f, 0.035f, 0.05f, 0.92f);
            panelRect = panel.rectTransform;
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0f);
            panelRect.pivot = new Vector2(0.5f, 0f);
            panelRect.anchoredPosition = new Vector2(0f, 24f);
            panelRect.sizeDelta = new Vector2(1480f, IsXR ? 200f : 250f);
            detailsText = CreateLabel("配置狀態", panelRect, font, 28, new Vector2(20f, -14f), new Vector2(1440f, 78f));
            Text help = CreateLabel("配置操作說明", panelRect, font, 25, new Vector2(20f, -96f), new Vector2(1440f, 74f));
            help.text = IsXR
                ? "左搖桿：水平移動　右搖桿上下：升降／左右：旋轉敵人　頭部中央＋右扳機：放置\nX：切換種類　Y：返回概覽　B：刪除　A：開始任務"
                : "WASD：移動　Space / Ctrl：升降　Shift：加速　按住中鍵：觀看　左鍵：放置／移動敵人\nQ / E：旋轉　Tab：切換種類　Delete：刪除　Home：概覽　Enter：開始　Esc：釋放滑鼠";
            CreateButton("上一種類", 20f, () => CycleType(-1), font);
            CreateButton("下一種類", 218f, () => CycleType(1), font);
            CreateButton("向左旋轉", 416f, () => RotateEnemy(-1), font);
            CreateButton("向右旋轉", 614f, () => RotateEnemy(1), font);
            CreateButton("刪除敵人", 812f, DeletePlacement, font);
            CreateButton("返回概覽", 1010f, ReturnToOverview, font);
            startButton = CreateButton("開始任務", 1250f, () => flow.ConfirmEnemyPlacement(), font);
            reticle = MR2FLYMissionHUD.CreateText("配置準星", uiRoot.transform, font, 32, TextAnchor.MiddleCenter);
            reticle.text = "+";
            reticle.raycastTarget = false;
            reticle.rectTransform.anchorMin = reticle.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            reticle.rectTransform.sizeDelta = new Vector2(50f, 50f);
            reticle.gameObject.SetActive(IsXR);
        }

        private Button CreateButton(string label, float x, UnityEngine.Events.UnityAction action, Font font)
        {
            Image image = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Image>();
            image.transform.SetParent(panelRect, false);
            image.color = new Color(0.12f, 0.28f, 0.36f, 1f);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, 16f);
            rect.sizeDelta = new Vector2(180f, 48f);
            Text text = MR2FLYMissionHUD.CreateText(label + "文字", rect, font, 25, TextAnchor.MiddleCenter);
            text.text = label;
            text.raycastTarget = false;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            Button button = image.GetComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(action);
            image.gameObject.SetActive(!IsXR);
            return button;
        }

        private static Text CreateLabel(string name, Transform parent, Font font, int size, Vector2 position, Vector2 bounds)
        {
            Text text = MR2FLYMissionHUD.CreateText(name, parent, font, size, TextAnchor.UpperLeft);
            text.raycastTarget = false;
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0f, 1f);
            text.rectTransform.pivot = new Vector2(0f, 1f);
            text.rectTransform.anchoredPosition = position;
            text.rectTransform.sizeDelta = bounds;
            return text;
        }

        private Vector2 ReadStick(XRNode node)
        {
            UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid || !device.TryGetFeatureValue(XRCommonUsages.primary2DAxis, out Vector2 value))
                return Vector2.zero;
            value.x = Mathf.Abs(value.x) < stickDeadzone ? 0f : value.x;
            value.y = Mathf.Abs(value.y) < stickDeadzone ? 0f : value.y;
            return value;
        }

        private static bool ReadButton(XRNode node, InputFeatureUsage<bool> usage)
        {
            UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            return device.isValid && device.TryGetFeatureValue(usage, out bool pressed) && pressed;
        }
    }
}
