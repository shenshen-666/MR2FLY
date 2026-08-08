using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.XR;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace MR2FLY.Geospatial
{
    public readonly struct MR2FLYMapSelection
    {
        public MR2FLYMapSelection(double longitude, double latitude, float sizeMeters, string label)
        {
            Longitude = longitude;
            Latitude = latitude;
            SizeMeters = sizeMeters;
            Label = label;
        }

        public double Longitude { get; }
        public double Latitude { get; }
        public float SizeMeters { get; }
        public string Label { get; }
    }

    public sealed class MR2FLYMapSelectionPanel : MonoBehaviour
    {
        private const int TileSize = 256;
        private const int TileColumns = 5;
        private const int TileRows = 4;
        private const double EarthCircumferenceMeters = 40075016.68557849;

        [Header("Google Maps 測試設定")]
        [Tooltip("Google Cloud 測試用 API 金鑰，需啟用 Map Tiles API 與 Geocoding API。正式版不可把無限制金鑰直接放進 APK；請使用受限金鑰與配額，之後改接安全代理。")]
        [SerializeField] private string googleMapsApiKey = "";
        [Header("預設選區")]
        [Tooltip("沒有搜尋時的預設緯度；目前指向南臺科技大學。")]
        [SerializeField] private double initialLatitude = 23.0232396;
        [Tooltip("沒有搜尋時的預設經度；目前指向南臺科技大學。")]
        [SerializeField] private double initialLongitude = 120.2244536;
        [Tooltip("2D 地圖初始縮放層級；Google Roadmap 支援 0 到 22。")]
        [Range(2, 22)] [SerializeField] private int initialZoom = 16;
        [Tooltip("玩家預設選取的正方形邊長，單位為公尺。")]
        [SerializeField] private float initialSelectionSizeMeters = 600f;
        [Tooltip("玩家可選取的最小正方形邊長，單位為公尺。")]
        [SerializeField] private float minimumSelectionSizeMeters = 250f;
        [Tooltip("玩家可選取的最大正方形邊長，單位為公尺；Quest 初版建議不要超過 1000 公尺。")]
        [SerializeField] private float maximumSelectionSizeMeters = 1000f;

        private readonly TileView[] tileViews = new TileView[TileColumns * TileRows];
        private Canvas canvas;
        private GameObject canvasRoot;
        private RectTransform mapViewport;
        private RectTransform selectionOutline;
        private Text queryText;
        private Text coordinateText;
        private Text statusText;
        private Keyboard subscribedKeyboard;
        private string apiKey;
        private string sessionToken;
        private string searchQuery = "";
        private string selectedLabel = "南臺科技大學";
        private double centerLatitude;
        private double centerLongitude;
        private int zoom;
        private float selectionSizeMeters;
        private int tileGeneration;
        private bool searchMode;
        private bool draggingMap;
        private bool lastQuestTrigger;
        private bool lastQuestPrimary;
        private bool lastQuestSecondary;
        private float nextQuestZoomTime;

        public event Action<MR2FLYMapSelection> SelectionConfirmed;

        private void Start()
        {
            centerLatitude = initialLatitude;
            centerLongitude = initialLongitude;
            zoom = Mathf.Clamp(initialZoom, 2, 22);
            selectionSizeMeters = Mathf.Clamp(initialSelectionSizeMeters,
                minimumSelectionSizeMeters, maximumSelectionSizeMeters);
            apiKey = ResolveApiKey();
            BuildUI();
            SubscribeKeyboard();
            RefreshMapVisuals();
            if (string.IsNullOrWhiteSpace(apiKey))
                SetStatus("尚未設定 Google Maps API 金鑰。可先用南臺科大預設中心測試 3D；2D 圖磚與地名搜尋會保持停用。");
            else
                StartCoroutine(CreateMapSession());
        }

        private void OnDestroy()
        {
            if (subscribedKeyboard != null)
                subscribedKeyboard.onTextInput -= HandleTextInput;
            foreach (TileView tile in tileViews)
                if (tile != null && tile.texture != null)
                    Destroy(tile.texture);
        }

        private void Update()
        {
            if (canvasRoot == null || !canvasRoot.activeSelf)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != subscribedKeyboard)
                SubscribeKeyboard();

            if (searchMode)
            {
                if (keyboard != null && keyboard.backspaceKey.wasPressedThisFrame && searchQuery.Length > 0)
                    searchQuery = searchQuery.Substring(0, searchQuery.Length - 1);
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                {
                    searchMode = false;
                    SetStatus("已離開搜尋輸入。");
                }
                else if (keyboard != null &&
                         (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                {
                    searchMode = false;
                    if (!string.IsNullOrWhiteSpace(searchQuery))
                        StartCoroutine(SearchPlace(searchQuery));
                }
                RefreshText();
                return;
            }

            HandleDesktopInput(keyboard);
            HandleQuestInput();
        }

        public void SetVisible(bool visible)
        {
            if (canvasRoot != null)
                canvasRoot.SetActive(visible);
        }

        private void HandleDesktopInput(Keyboard keyboard)
        {
            if (keyboard != null && keyboard.slashKey.wasPressedThisFrame)
            {
                searchMode = true;
                searchQuery = "";
                SetStatus("搜尋輸入中；輸入地名後按 Enter，Esc 取消。");
                RefreshText();
                return;
            }

            Vector2 pan = Vector2.zero;
            if (keyboard != null)
            {
                if (keyboard.aKey.isPressed) pan.x -= 1f;
                if (keyboard.dKey.isPressed) pan.x += 1f;
                if (keyboard.wKey.isPressed) pan.y -= 1f;
                if (keyboard.sKey.isPressed) pan.y += 1f;
                if (keyboard.qKey.wasPressedThisFrame) ChangeZoom(-1);
                if (keyboard.eKey.wasPressedThisFrame) ChangeZoom(1);
                if (keyboard.leftBracketKey.wasPressedThisFrame) ChangeSelectionSize(-100f);
                if (keyboard.rightBracketKey.wasPressedThisFrame) ChangeSelectionSize(100f);
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                    ConfirmSelection();
            }
            if (pan.sqrMagnitude > 0f)
                PanMap(pan.normalized * 360f * Time.unscaledDeltaTime);

            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;
            Vector2 mousePosition = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame &&
                RectTransformUtility.RectangleContainsScreenPoint(mapViewport, mousePosition, canvas.worldCamera))
                draggingMap = true;
            if (!mouse.leftButton.isPressed)
                draggingMap = false;
            if (draggingMap)
            {
                Vector2 delta = mouse.delta.ReadValue();
                PanMap(new Vector2(-delta.x, delta.y));
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                ChangeZoom(scroll > 0f ? 1 : -1);
        }

        private void HandleQuestInput()
        {
            UnityEngine.XR.InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (left.TryGetFeatureValue(XRCommonUsages.primary2DAxis, out Vector2 axis) && axis.sqrMagnitude > 0.02f)
                PanMap(new Vector2(axis.x, -axis.y) * 360f * Time.unscaledDeltaTime);

            UnityEngine.XR.InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (right.TryGetFeatureValue(XRCommonUsages.primary2DAxis, out Vector2 zoomAxis) &&
                Mathf.Abs(zoomAxis.y) > 0.65f && Time.unscaledTime >= nextQuestZoomTime)
            {
                ChangeZoom(zoomAxis.y > 0f ? 1 : -1);
                nextQuestZoomTime = Time.unscaledTime + 0.28f;
            }

            bool trigger = ReadButton(XRNode.RightHand, XRCommonUsages.triggerButton);
            bool primary = ReadButton(XRNode.RightHand, XRCommonUsages.primaryButton);
            bool secondary = ReadButton(XRNode.RightHand, XRCommonUsages.secondaryButton);
            if (trigger && !lastQuestTrigger)
                ConfirmSelection();
            if (primary && !lastQuestPrimary)
                ChangeSelectionSize(100f);
            if (secondary && !lastQuestSecondary)
                ChangeSelectionSize(-100f);
            lastQuestTrigger = trigger;
            lastQuestPrimary = primary;
            lastQuestSecondary = secondary;
        }

        private void HandleTextInput(char character)
        {
            if (!searchMode || char.IsControl(character) || searchQuery.Length >= 80)
                return;
            searchQuery += character;
        }

        private void SubscribeKeyboard()
        {
            if (subscribedKeyboard != null)
                subscribedKeyboard.onTextInput -= HandleTextInput;
            subscribedKeyboard = Keyboard.current;
            if (subscribedKeyboard != null)
                subscribedKeyboard.onTextInput += HandleTextInput;
        }

        private IEnumerator CreateMapSession()
        {
            SetStatus("正在連線 Google 2D 地圖...");
            string url = "https://tile.googleapis.com/v1/createSession?key=" + UnityWebRequest.EscapeURL(apiKey);
            byte[] body = Encoding.UTF8.GetBytes("{\"mapType\":\"roadmap\",\"language\":\"zh-TW\",\"region\":\"TW\"}");
            using UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(body),
                downloadHandler = new DownloadHandlerBuffer()
            };
            request.SetRequestHeader("Content-Type", "application/json");
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                SetStatus("Google Map Tiles API 連線失敗。請檢查金鑰、API 啟用狀態、帳單與每日配額。");
                yield break;
            }

            TileSessionResponse response = JsonUtility.FromJson<TileSessionResponse>(request.downloadHandler.text);
            if (response == null || string.IsNullOrWhiteSpace(response.session))
            {
                SetStatus("Google Map Tiles API 沒有回傳有效工作階段。");
                yield break;
            }

            sessionToken = response.session;
            SetStatus("2D 地圖已連線。選定中心與範圍後即可載入寫實 3D。");
            RefreshTiles();
        }

        private IEnumerator SearchPlace(string query)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                SetStatus("地名搜尋需要 Google Geocoding API 金鑰。");
                yield break;
            }

            SetStatus("正在搜尋：" + query);
            string url = "https://maps.googleapis.com/maps/api/geocode/json?address=" +
                         UnityWebRequest.EscapeURL(query) +
                         "&language=zh-TW&region=tw&key=" + UnityWebRequest.EscapeURL(apiKey);
            using UnityWebRequest request = UnityWebRequest.Get(url);
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                SetStatus("Google Geocoding API 搜尋失敗。請檢查金鑰限制與配額。");
                yield break;
            }

            GeocodeResponse response = JsonUtility.FromJson<GeocodeResponse>(request.downloadHandler.text);
            if (response == null || response.status != "OK" || response.results == null || response.results.Length == 0)
            {
                SetStatus("找不到該地點；Google 狀態：" + (response != null ? response.status : "無回應"));
                yield break;
            }

            GeocodeResult result = response.results[0];
            centerLatitude = Mathf.Clamp((float)result.geometry.location.lat, -85.05112878f, 85.05112878f);
            centerLongitude = NormalizeLongitude(result.geometry.location.lng);
            selectedLabel = string.IsNullOrWhiteSpace(result.formatted_address) ? query : result.formatted_address;
            SetStatus("已定位：" + selectedLabel);
            RefreshMapVisuals();
        }

        private void ConfirmSelection()
        {
            SelectionConfirmed?.Invoke(new MR2FLYMapSelection(
                centerLongitude, centerLatitude, selectionSizeMeters, selectedLabel));
            SetVisible(false);
        }

        private void PanMap(Vector2 pixelDelta)
        {
            LongitudeLatitudeToTile(centerLongitude, centerLatitude, zoom, out double tileX, out double tileY);
            tileX += pixelDelta.x / TileSize;
            tileY += pixelDelta.y / TileSize;
            TileToLongitudeLatitude(tileX, tileY, zoom, out centerLongitude, out centerLatitude);
            RefreshMapVisuals();
        }

        private void ChangeZoom(int change)
        {
            int next = Mathf.Clamp(zoom + change, 2, 22);
            if (next == zoom)
                return;
            zoom = next;
            RefreshMapVisuals();
        }

        private void ChangeSelectionSize(float change)
        {
            selectionSizeMeters = Mathf.Clamp(selectionSizeMeters + change,
                minimumSelectionSizeMeters, maximumSelectionSizeMeters);
            RefreshText();
            RefreshSelectionOutline();
        }

        private void RefreshMapVisuals()
        {
            RefreshText();
            RefreshSelectionOutline();
            RefreshTiles();
        }

        private void RefreshText()
        {
            if (queryText != null)
                queryText.text = searchMode
                    ? "搜尋 > " + searchQuery + "▌"
                    : "按 / 輸入地名";
            if (coordinateText != null)
                coordinateText.text =
                    $"中心\n{centerLatitude:F6}, {centerLongitude:F6}\n\n選區\n{selectionSizeMeters:0} × {selectionSizeMeters:0} 公尺\n\n縮放層級\n{zoom}";
        }

        private void RefreshSelectionOutline()
        {
            if (selectionOutline == null)
                return;
            double metersPerPixel = Math.Cos(centerLatitude * Math.PI / 180.0) *
                                    EarthCircumferenceMeters / (TileSize * Math.Pow(2.0, zoom));
            float pixels = Mathf.Clamp((float)(selectionSizeMeters / Math.Max(0.01, metersPerPixel)), 24f, 850f);
            selectionOutline.sizeDelta = new Vector2(pixels, pixels);
        }

        private void RefreshTiles()
        {
            if (mapViewport == null)
                return;

            tileGeneration++;
            LongitudeLatitudeToTile(centerLongitude, centerLatitude, zoom, out double centerTileX, out double centerTileY);
            int tileCount = 1 << zoom;
            int minimumX = Mathf.FloorToInt((float)centerTileX) - TileColumns / 2;
            int minimumY = Mathf.FloorToInt((float)centerTileY) - TileRows / 2;
            int slot = 0;
            for (int row = 0; row < TileRows; row++)
                for (int column = 0; column < TileColumns; column++)
                {
                    TileView view = tileViews[slot++];
                    int rawX = minimumX + column;
                    int rawY = minimumY + row;
                    view.rect.anchoredPosition = new Vector2(
                        (float)((rawX + 0.5 - centerTileX) * TileSize),
                        (float)(-(rawY + 0.5 - centerTileY) * TileSize));
                    if (rawY < 0 || rawY >= tileCount || string.IsNullOrWhiteSpace(sessionToken))
                    {
                        view.key = "";
                        view.image.texture = null;
                        view.image.color = new Color(0.13f, 0.16f, 0.18f, 1f);
                        continue;
                    }

                    int wrappedX = ((rawX % tileCount) + tileCount) % tileCount;
                    string key = zoom + "/" + wrappedX + "/" + rawY;
                    if (view.key == key && view.image.texture != null)
                        continue;
                    view.key = key;
                    view.image.texture = null;
                    view.image.color = Color.white;
                    StartCoroutine(LoadTile(view, wrappedX, rawY, zoom, key, tileGeneration));
                }
        }

        private IEnumerator LoadTile(TileView view, int tileX, int tileY, int tileZoom, string key, int generation)
        {
            string url = $"https://tile.googleapis.com/v1/2dtiles/{tileZoom}/{tileX}/{tileY}" +
                         "?session=" + UnityWebRequest.EscapeURL(sessionToken) +
                         "&key=" + UnityWebRequest.EscapeURL(apiKey);
            using UnityWebRequest request = UnityWebRequestTexture.GetTexture(url, true);
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success || view.key != key || generation != tileGeneration)
                yield break;

            if (view.texture != null)
                Destroy(view.texture);
            view.texture = DownloadHandlerTexture.GetContent(request);
            view.image.texture = view.texture;
        }

        private void BuildUI()
        {
            Camera targetCamera = Camera.main;
            canvasRoot = new GameObject("2D 地圖選區", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasRoot.transform.SetParent(transform, false);
            canvas = canvasRoot.GetComponent<Canvas>();
            canvas.renderMode = targetCamera != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = targetCamera;
            canvas.planeDistance = targetCamera != null ? Mathf.Max(0.25f, targetCamera.nearClipPlane + 0.08f) : 0.5f;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 32000;
            CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject background = CreateImage("背景", canvasRoot.transform, new Color(0.025f, 0.035f, 0.045f, 1f)).gameObject;
            Stretch(background.GetComponent<RectTransform>());

            Image viewportImage = CreateImage("地圖視窗", canvasRoot.transform, new Color(0.13f, 0.16f, 0.18f, 1f));
            viewportImage.gameObject.AddComponent<RectMask2D>();
            mapViewport = viewportImage.rectTransform;
            mapViewport.anchorMin = mapViewport.anchorMax = new Vector2(0.5f, 0.5f);
            mapViewport.sizeDelta = new Vector2(1280f, 900f);
            mapViewport.anchoredPosition = new Vector2(-270f, 0f);

            for (int index = 0; index < tileViews.Length; index++)
            {
                GameObject tileObject = new GameObject($"Google 圖磚 {index + 1:00}", typeof(RectTransform), typeof(RawImage));
                tileObject.transform.SetParent(mapViewport, false);
                RawImage rawImage = tileObject.GetComponent<RawImage>();
                rawImage.raycastTarget = false;
                RectTransform rect = rawImage.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(TileSize + 1f, TileSize + 1f);
                tileViews[index] = new TileView { image = rawImage, rect = rect };
            }

            selectionOutline = new GameObject("選取範圍", typeof(RectTransform)).GetComponent<RectTransform>();
            selectionOutline.SetParent(mapViewport, false);
            selectionOutline.anchorMin = selectionOutline.anchorMax = new Vector2(0.5f, 0.5f);
            CreateOutline(selectionOutline, new Color(0.2f, 1f, 0.45f, 0.95f), 4f);

            Text center = MR2FLY.MR2FLYMissionHUD.CreateText("中心準星", mapViewport, MR2FLY.MR2FLYMissionHUD.CreateChineseFont(), 42, TextAnchor.MiddleCenter);
            center.text = "+";
            center.rectTransform.anchorMin = center.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            center.rectTransform.sizeDelta = new Vector2(60f, 60f);

            Image sidePanel = CreateImage("操作面板", canvasRoot.transform, new Color(0.04f, 0.065f, 0.085f, 0.96f));
            RectTransform sideRect = sidePanel.rectTransform;
            sideRect.anchorMin = sideRect.anchorMax = new Vector2(0.5f, 0.5f);
            sideRect.sizeDelta = new Vector2(500f, 900f);
            sideRect.anchoredPosition = new Vector2(650f, 0f);

            Font font = MR2FLY.MR2FLYMissionHUD.CreateChineseFont();
            Text title = CreatePanelText("標題", sideRect, font, 42, TextAnchor.UpperLeft,
                new Vector2(440f, 80f), new Vector2(0f, 380f));
            title.text = "全球場景選區";
            queryText = CreatePanelText("搜尋", sideRect, font, 30, TextAnchor.MiddleLeft,
                new Vector2(440f, 70f), new Vector2(0f, 290f));
            coordinateText = CreatePanelText("座標與範圍", sideRect, font, 28, TextAnchor.UpperLeft,
                new Vector2(440f, 260f), new Vector2(0f, 90f));
            Text controls = CreatePanelText("操作說明", sideRect, font, 25, TextAnchor.UpperLeft,
                new Vector2(440f, 300f), new Vector2(0f, -180f));
            controls.text =
                "PC\n/ 搜尋地名　WASD／拖曳 平移\nQ/E 或滾輪 縮放　[ / ] 調範圍\nEnter 載入 3D\n\nQuest\n左搖桿 平移　右搖桿上下 縮放\nA/B 調範圍　右扳機 載入 3D";
            statusText = CreatePanelText("狀態", sideRect, font, 23, TextAnchor.LowerLeft,
                new Vector2(440f, 175f), new Vector2(0f, -345f));
            statusText.color = new Color(0.62f, 0.9f, 1f, 1f);

            Text attribution = CreatePanelText("Google 標示", mapViewport, font, 18, TextAnchor.LowerLeft,
                new Vector2(400f, 35f), new Vector2(-420f, -425f));
            attribution.text = "Google Maps  © Google";
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
        }

        private string ResolveApiKey()
        {
            string environmentKey = Environment.GetEnvironmentVariable("MR2FLY_GOOGLE_MAPS_API_KEY");
            return string.IsNullOrWhiteSpace(environmentKey) ? googleMapsApiKey.Trim() : environmentKey.Trim();
        }

        private static Text CreatePanelText(string name, Transform parent, Font font, int size,
            TextAnchor anchor, Vector2 dimensions, Vector2 position)
        {
            Text text = MR2FLY.MR2FLYMissionHUD.CreateText(name, parent, font, size, anchor);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            text.rectTransform.sizeDelta = dimensions;
            text.rectTransform.anchoredPosition = position;
            return text;
        }

        private static Image CreateImage(string name, Transform parent, Color color)
        {
            GameObject imageObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            imageObject.transform.SetParent(parent, false);
            Image image = imageObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void CreateOutline(RectTransform parent, Color color, float thickness)
        {
            CreateLine("上", parent, color, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), new Vector2(0f, 0f));
            CreateLine("下", parent, color, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, thickness));
            CreateLine("左", parent, color, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(thickness, 0f));
            CreateLine("右", parent, color, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-thickness, 0f), new Vector2(0f, 0f));
        }

        private static void CreateLine(string name, RectTransform parent, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            Image line = CreateImage(name, parent, color);
            line.rectTransform.anchorMin = anchorMin;
            line.rectTransform.anchorMax = anchorMax;
            line.rectTransform.offsetMin = offsetMin;
            line.rectTransform.offsetMax = offsetMax;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static bool ReadButton(XRNode node, InputFeatureUsage<bool> usage)
        {
            UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            return device.isValid && device.TryGetFeatureValue(usage, out bool pressed) && pressed;
        }

        private static void LongitudeLatitudeToTile(double longitude, double latitude, int tileZoom,
            out double tileX, out double tileY)
        {
            double scale = Math.Pow(2.0, tileZoom);
            double clampedLatitude = Math.Max(-85.05112878, Math.Min(85.05112878, latitude));
            double latitudeRadians = clampedLatitude * Math.PI / 180.0;
            tileX = (NormalizeLongitude(longitude) + 180.0) / 360.0 * scale;
            tileY = (1.0 - Math.Log(Math.Tan(latitudeRadians) + 1.0 / Math.Cos(latitudeRadians)) / Math.PI) * 0.5 * scale;
        }

        private static void TileToLongitudeLatitude(double tileX, double tileY, int tileZoom,
            out double longitude, out double latitude)
        {
            double scale = Math.Pow(2.0, tileZoom);
            tileX %= scale;
            if (tileX < 0.0)
                tileX += scale;
            tileY = Math.Max(0.0, Math.Min(scale, tileY));
            longitude = tileX / scale * 360.0 - 180.0;
            double mercator = Math.PI * (1.0 - 2.0 * tileY / scale);
            latitude = Math.Atan(Math.Sinh(mercator)) * 180.0 / Math.PI;
        }

        private static double NormalizeLongitude(double longitude)
        {
            longitude = (longitude + 180.0) % 360.0;
            if (longitude < 0.0)
                longitude += 360.0;
            return longitude - 180.0;
        }

        private sealed class TileView
        {
            public RawImage image;
            public RectTransform rect;
            public string key;
            public Texture2D texture;
        }

        [Serializable]
        private sealed class TileSessionResponse
        {
            public string session;
        }

        [Serializable]
        private sealed class GeocodeResponse
        {
            public string status;
            public GeocodeResult[] results;
        }

        [Serializable]
        private sealed class GeocodeResult
        {
            public string formatted_address;
            public GeocodeGeometry geometry;
        }

        [Serializable]
        private sealed class GeocodeGeometry
        {
            public GeocodeLocation location;
        }

        [Serializable]
        private sealed class GeocodeLocation
        {
            public double lat;
            public double lng;
        }
    }
}
