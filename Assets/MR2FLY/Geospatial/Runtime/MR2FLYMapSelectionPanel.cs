using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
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
        [Header("無金鑰測試備援")]
        [Tooltip("未設定 Google 2D 金鑰時使用的 OpenStreetMap 圖磚網址範本。這只供低流量互動測試，正式發行前應換成有 SLA 的地圖供應商。")]
        [SerializeField] private string fallbackTileUrlTemplate = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
        [Tooltip("未設定 Google Geocoding 金鑰時使用的 Nominatim 搜尋端點。程式只會在玩家明確送出搜尋時呼叫，且限制為每秒一次。")]
        [SerializeField] private string fallbackGeocodingUrl = "https://nominatim.openstreetmap.org/search";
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
        private GameObject createdEventSystem;
        private RectTransform selectionOutline;
        private InputField searchInput;
        private InputField latitudeInput;
        private InputField longitudeInput;
        private InputField sizeInput;
        private Text zoomText;
        private Text statusText;
        private Text attributionText;
        private string apiKey;
        private string sessionToken;
        private string selectedLabel = "南臺科技大學";
        private double centerLatitude;
        private double centerLongitude;
        private int zoom;
        private float selectionSizeMeters;
        private bool draggingMap;
        private bool useOpenStreetMapFallback;
        private bool searchInProgress;
        private bool fallbackTileErrorReported;
        private bool imeEnabled;
        private float nextFallbackSearchTime;
        private bool lastQuestTrigger;
        private bool lastQuestPrimary;
        private bool lastQuestSecondary;
        private float nextQuestZoomTime;

        public event Action<MR2FLYMapSelection> SelectionConfirmed;

        public MR2FLYMapSelection CurrentSelection => new MR2FLYMapSelection(
            centerLongitude, centerLatitude, selectionSizeMeters, selectedLabel);

        private void Start()
        {
            centerLatitude = initialLatitude;
            centerLongitude = initialLongitude;
            zoom = Mathf.Clamp(initialZoom, 2, 22);
            selectionSizeMeters = Mathf.Clamp(initialSelectionSizeMeters,
                minimumSelectionSizeMeters, maximumSelectionSizeMeters);
            apiKey = ResolveApiKey();
            useOpenStreetMapFallback = string.IsNullOrWhiteSpace(apiKey) && !Application.isBatchMode;
            BuildUI();
            RefreshMapVisuals();
            if (string.IsNullOrWhiteSpace(apiKey))
                SetStatus(Application.isBatchMode
                    ? "自動測試模式：略過外部 2D 地圖連線。"
                    : "未設定 Google 2D 金鑰，已使用 OpenStreetMap／Nominatim 測試備援；3D 仍由 Google Photorealistic 3D Tiles 提供。");
            else
                StartCoroutine(CreateMapSession());
        }

        private void OnDestroy()
        {
            foreach (TileView tile in tileViews)
                if (tile != null && tile.texture != null)
                    Destroy(tile.texture);
            SetImeEnabled(false);
            if (createdEventSystem != null)
                Destroy(createdEventSystem);
        }
        private void Update()
        {
            if (canvasRoot == null || !canvasRoot.activeSelf)
                return;

            Keyboard keyboard = Keyboard.current;
            bool editingText = IsEditingText();
            SetImeEnabled(editingText);
            if (editingText)
            {
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                {
                    EventSystem.current?.SetSelectedGameObject(null);
                    SetStatus("已離開文字輸入。");
                }
                else if (keyboard != null &&
                         string.IsNullOrEmpty(Input.compositionString) &&
                         (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                {
                    if (searchInput != null && searchInput.isFocused)
                        BeginPlaceSearch();
                    else
                        ApplyCoordinateInputs();
                }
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
                searchInput.Select();
                searchInput.ActivateInputField();
                SetStatus("請輸入地名；按 Enter 或「搜尋定位」。");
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


        private void SetImeEnabled(bool enabled)
        {
            if (imeEnabled == enabled)
                return;
            Keyboard.current?.SetIMEEnabled(enabled);
            imeEnabled = enabled;
        }
        private bool IsEditingText()
        {
            return (searchInput != null && searchInput.isFocused) ||
                   (latitudeInput != null && latitudeInput.isFocused) ||
                   (longitudeInput != null && longitudeInput.isFocused) ||
                   (sizeInput != null && sizeInput.isFocused);
        }

        private void BeginPlaceSearch()
        {
            if (searchInProgress)
            {
                SetStatus("地名搜尋仍在進行中，請稍候。");
                return;
            }

            string query = searchInput != null ? searchInput.text.Trim() : "";
            if (string.IsNullOrWhiteSpace(query))
            {
                SetStatus("請先輸入地名，例如：南臺科技大學。");
                searchInput?.ActivateInputField();
                return;
            }

            EventSystem.current?.SetSelectedGameObject(null);
            StartCoroutine(SearchPlace(query));
        }

        private bool ApplyCoordinateInputs()
        {
            if (!TryParseNumber(latitudeInput?.text, out double latitude) ||
                !TryParseNumber(longitudeInput?.text, out double longitude) ||
                !TryParseNumber(sizeInput?.text, out double sizeMeters))
            {
                SetStatus("座標與範圍只能輸入數字；例如緯度 23.023240、經度 120.224454、範圍 600。");
                return false;
            }

            if (latitude < -85.05112878 || latitude > 85.05112878)
            {
                SetStatus("緯度需介於 -85.051129 到 85.051129。");
                return false;
            }

            if (longitude < -180.0 || longitude > 180.0)
            {
                SetStatus("經度需介於 -180 到 180。");
                return false;
            }

            if (sizeMeters < minimumSelectionSizeMeters || sizeMeters > maximumSelectionSizeMeters)
            {
                SetStatus($"範圍邊長需介於 {minimumSelectionSizeMeters:0} 到 {maximumSelectionSizeMeters:0} 公尺。");
                return false;
            }

            bool changed = Math.Abs(centerLatitude - latitude) > 0.0000005 ||
                           Math.Abs(centerLongitude - longitude) > 0.0000005 ||
                           Math.Abs(selectionSizeMeters - sizeMeters) > 0.05;
            centerLatitude = latitude;
            centerLongitude = NormalizeLongitude(longitude);
            selectionSizeMeters = (float)sizeMeters;
            if (changed)
                selectedLabel = $"自訂座標 {centerLatitude:F6}, {centerLongitude:F6}";

            EventSystem.current?.SetSelectedGameObject(null);
            RefreshMapVisuals();
            SetStatus($"已套用中心與範圍：{centerLatitude:F6}, {centerLongitude:F6}；{selectionSizeMeters:0} × {selectionSizeMeters:0} 公尺。");
            return true;
        }

        private void ConfirmSelectionFromInputs()
        {
            if (ApplyCoordinateInputs())
                ConfirmSelection();
        }

        private static bool TryParseNumber(string value, out double result)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ||
                   double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out result);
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
                SwitchToOpenStreetMapFallback(
                    "Google Map Tiles API 連線失敗；請檢查金鑰、API 啟用狀態、帳單與配額。");
                yield break;
            }

            TileSessionResponse response = JsonUtility.FromJson<TileSessionResponse>(request.downloadHandler.text);
            if (response == null || string.IsNullOrWhiteSpace(response.session))
            {
                SwitchToOpenStreetMapFallback("Google Map Tiles API 沒有回傳有效工作階段。");
                yield break;
            }

            sessionToken = response.session;
            useOpenStreetMapFallback = false;
            if (attributionText != null)
                attributionText.text = "Google Maps  © Google";
            SetStatus("Google 2D 地圖已連線。請搜尋、輸入座標或拖曳地圖後載入寫實 3D。");
            RefreshTiles();
        }

        private void SwitchToOpenStreetMapFallback(string reason)
        {
            sessionToken = null;
            useOpenStreetMapFallback = !Application.isBatchMode;
            if (attributionText != null)
                attributionText.text = "© OpenStreetMap contributors";
            foreach (TileView view in tileViews)
            {
                if (view == null)
                    continue;
                view.key = null;
                view.requestVersion++;
            }

            if (useOpenStreetMapFallback)
            {
                SetStatus(reason + "\n已切換 OpenStreetMap／Nominatim 低流量測試備援。");
                RefreshTiles();
            }
            else
            {
                SetStatus(reason);
            }
        }

        private IEnumerator SearchPlace(string query)
        {
            searchInProgress = true;
            SetStatus("正在搜尋：" + query);
            if (useOpenStreetMapFallback || string.IsNullOrWhiteSpace(apiKey))
                yield return SearchOpenStreetMapPlace(query);
            else
                yield return SearchGooglePlace(query);
            searchInProgress = false;
        }

        private IEnumerator SearchGooglePlace(string query)
        {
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
            if (response == null || response.status != "OK" || response.results == null ||
                response.results.Length == 0 || response.results[0].geometry == null)
            {
                SetStatus("找不到該地點；Google 狀態：" + (response != null ? response.status : "無回應"));
                yield break;
            }

            GeocodeResult result = response.results[0];
            ApplyLocatedCenter(
                result.geometry.location.lat,
                result.geometry.location.lng,
                string.IsNullOrWhiteSpace(result.formatted_address) ? query : result.formatted_address);
        }

        private IEnumerator SearchOpenStreetMapPlace(string query)
        {
            float waitSeconds = nextFallbackSearchTime - Time.unscaledTime;
            if (waitSeconds > 0f)
                yield return new WaitForSecondsRealtime(waitSeconds);
            nextFallbackSearchTime = Time.unscaledTime + 1f;

            string separator = fallbackGeocodingUrl.Contains("?") ? "&" : "?";
            string url = fallbackGeocodingUrl + separator +
                         "format=jsonv2&limit=1&accept-language=zh-TW&q=" +
                         UnityWebRequest.EscapeURL(query);
            using UnityWebRequest request = UnityWebRequest.Get(url);
            request.SetRequestHeader("User-Agent", "MR2FLY/0.1 (Unity interactive map prototype)");
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                SetStatus("OpenStreetMap 地名搜尋失敗；請檢查網路，或改用座標直接定位。");
                yield break;
            }

            string wrappedJson = "{\"results\":" + request.downloadHandler.text + "}";
            NominatimResponse response = JsonUtility.FromJson<NominatimResponse>(wrappedJson);
            if (response == null || response.results == null || response.results.Length == 0)
            {
                SetStatus("找不到該地點；請加上城市、國家或改用座標定位。");
                yield break;
            }

            NominatimResult result = response.results[0];
            if (!double.TryParse(result.lat, NumberStyles.Float, CultureInfo.InvariantCulture, out double latitude) ||
                !double.TryParse(result.lon, NumberStyles.Float, CultureInfo.InvariantCulture, out double longitude))
            {
                SetStatus("地名服務回傳的座標格式無法解析，請改用座標定位。");
                yield break;
            }

            ApplyLocatedCenter(latitude, longitude,
                string.IsNullOrWhiteSpace(result.display_name) ? query : result.display_name);
        }

        private void ApplyLocatedCenter(double latitude, double longitude, string label)
        {
            centerLatitude = Math.Max(-85.05112878, Math.Min(85.05112878, latitude));
            centerLongitude = NormalizeLongitude(longitude);
            selectedLabel = label;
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
            if (latitudeInput != null && !latitudeInput.isFocused)
                latitudeInput.text = centerLatitude.ToString("F6", CultureInfo.InvariantCulture);
            if (longitudeInput != null && !longitudeInput.isFocused)
                longitudeInput.text = centerLongitude.ToString("F6", CultureInfo.InvariantCulture);
            if (sizeInput != null && !sizeInput.isFocused)
                sizeInput.text = selectionSizeMeters.ToString("0", CultureInfo.InvariantCulture);
            if (zoomText != null)
                zoomText.text = $"目前縮放層級：{zoom}　｜　綠框：{selectionSizeMeters:0} × {selectionSizeMeters:0} 公尺";
        }

        private void RefreshSelectionOutline()
        {
            if (selectionOutline == null)
                return;
            double metersPerPixel = Math.Cos(centerLatitude * Math.PI / 180.0) *
                                    EarthCircumferenceMeters / (TileSize * Math.Pow(2.0, zoom));
            float pixels = Mathf.Clamp((float)(selectionSizeMeters / Math.Max(0.01, metersPerPixel)), 24f, 850f);
            selectionOutline.anchoredPosition = Vector2.zero;
            selectionOutline.sizeDelta = new Vector2(pixels, pixels);
        }

        private void RefreshTiles()
        {
            if (mapViewport == null)
                return;

            bool providerReady = useOpenStreetMapFallback || !string.IsNullOrWhiteSpace(sessionToken);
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
                    if (rawY < 0 || rawY >= tileCount || !providerReady)
                    {
                        if (!string.IsNullOrEmpty(view.key))
                        {
                            view.key = null;
                            view.requestVersion++;
                        }
                        view.image.texture = null;
                        view.image.color = new Color(0.13f, 0.16f, 0.18f, 1f);
                        continue;
                    }

                    int wrappedX = ((rawX % tileCount) + tileCount) % tileCount;
                    string provider = useOpenStreetMapFallback ? "osm" : "google";
                    string key = provider + "/" + zoom + "/" + wrappedX + "/" + rawY;
                    if (view.key == key)
                        continue;

                    view.key = key;
                    view.requestVersion++;
                    view.image.texture = null;
                    view.image.color = Color.white;
                    StartCoroutine(LoadTile(view, wrappedX, rawY, zoom, key, view.requestVersion));
                }
        }

        private IEnumerator LoadTile(
            TileView view, int tileX, int tileY, int tileZoom, string key, int requestVersion)
        {
            if (useOpenStreetMapFallback)
            {
                yield return LoadOpenStreetMapTile(view, tileX, tileY, tileZoom, key, requestVersion);
                yield break;
            }

            string url = $"https://tile.googleapis.com/v1/2dtiles/{tileZoom}/{tileX}/{tileY}" +
                         "?session=" + UnityWebRequest.EscapeURL(sessionToken) +
                         "&key=" + UnityWebRequest.EscapeURL(apiKey);
            using UnityWebRequest request = UnityWebRequestTexture.GetTexture(url, true);
            yield return request.SendWebRequest();
            if (view.key != key || view.requestVersion != requestVersion)
                yield break;
            if (request.result != UnityWebRequest.Result.Success)
            {
                if (!fallbackTileErrorReported)
                {
                    fallbackTileErrorReported = true;
                    SetStatus("Google 2D 圖磚下載失敗；請檢查金鑰限制、網路與配額。");
                }
                yield break;
            }

            AssignTileTexture(view, DownloadHandlerTexture.GetContent(request));
        }

        private IEnumerator LoadOpenStreetMapTile(
            TileView view, int tileX, int tileY, int tileZoom, string key, int requestVersion)
        {
            string cachePath = Path.Combine(
                Application.persistentDataPath,
                "MR2FLYMapCache",
                "osm",
                tileZoom.ToString(CultureInfo.InvariantCulture),
                tileX.ToString(CultureInfo.InvariantCulture),
                tileY.ToString(CultureInfo.InvariantCulture) + ".png");
            byte[] imageBytes = null;
            bool cacheExists = File.Exists(cachePath);
            if (cacheExists && DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath) <= TimeSpan.FromDays(7))
            {
                try
                {
                    imageBytes = File.ReadAllBytes(cachePath);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[MR2FLY] Unable to read cached OpenStreetMap tile: " + exception.Message);
                }
            }

            if (imageBytes == null)
            {
                string url = fallbackTileUrlTemplate
                    .Replace("{z}", tileZoom.ToString(CultureInfo.InvariantCulture))
                    .Replace("{x}", tileX.ToString(CultureInfo.InvariantCulture))
                    .Replace("{y}", tileY.ToString(CultureInfo.InvariantCulture));
                using UnityWebRequest request = UnityWebRequest.Get(url);
                request.SetRequestHeader("User-Agent", "MR2FLY/0.1 (Unity interactive map prototype)");
                yield return request.SendWebRequest();

                if (view.key != key || view.requestVersion != requestVersion)
                    yield break;
                if (request.result == UnityWebRequest.Result.Success)
                {
                    imageBytes = request.downloadHandler.data;
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                        File.WriteAllBytes(cachePath, imageBytes);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("[MR2FLY] Unable to cache OpenStreetMap tile: " + exception.Message);
                    }
                }
                else if (cacheExists)
                {
                    try
                    {
                        imageBytes = File.ReadAllBytes(cachePath);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("[MR2FLY] Unable to read stale OpenStreetMap tile: " + exception.Message);
                    }
                }
            }

            if (view.key != key || view.requestVersion != requestVersion)
                yield break;
            if (imageBytes == null || imageBytes.Length == 0)
            {
                if (!fallbackTileErrorReported)
                {
                    fallbackTileErrorReported = true;
                    SetStatus("OpenStreetMap 2D 圖磚下載失敗；請檢查網路後再拖曳或縮放一次。");
                }
                yield break;
            }

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = $"OSM {tileZoom}/{tileX}/{tileY}",
                wrapMode = TextureWrapMode.Clamp
            };
            if (!texture.LoadImage(imageBytes, true))
            {
                Destroy(texture);
                yield break;
            }

            AssignTileTexture(view, texture);
        }

        private static void AssignTileTexture(TileView view, Texture2D texture)
        {
            if (view.texture != null && view.texture != texture)
                Destroy(view.texture);
            view.texture = texture;
            view.image.texture = texture;
            view.image.color = Color.white;
        }
        private void BuildUI()
        {
            EnsureEventSystem();
            Camera targetCamera = Camera.main;
            canvasRoot = new GameObject(
                "2D 地圖選區", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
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

            GameObject background = CreateImage(
                "背景", canvasRoot.transform, new Color(0.025f, 0.035f, 0.045f, 1f)).gameObject;
            Stretch(background.GetComponent<RectTransform>());

            Image viewportImage = CreateImage("地圖視窗", canvasRoot.transform, new Color(0.13f, 0.16f, 0.18f, 1f));
            viewportImage.gameObject.AddComponent<RectMask2D>();
            mapViewport = viewportImage.rectTransform;
            mapViewport.anchorMin = mapViewport.anchorMax = new Vector2(0.5f, 0.5f);
            mapViewport.pivot = new Vector2(0.5f, 0.5f);
            mapViewport.sizeDelta = new Vector2(900f, 900f);
            mapViewport.anchoredPosition = new Vector2(-265f, 0f);

            for (int index = 0; index < tileViews.Length; index++)
            {
                GameObject tileObject = new GameObject(
                    $"2D 圖磚 {index + 1:00}", typeof(RectTransform), typeof(RawImage));
                tileObject.transform.SetParent(mapViewport, false);
                RawImage rawImage = tileObject.GetComponent<RawImage>();
                rawImage.raycastTarget = false;
                RectTransform rect = rawImage.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(TileSize + 1f, TileSize + 1f);
                tileViews[index] = new TileView { image = rawImage, rect = rect };
            }

            selectionOutline = new GameObject("選取範圍", typeof(RectTransform)).GetComponent<RectTransform>();
            selectionOutline.SetParent(mapViewport, false);
            selectionOutline.anchorMin = selectionOutline.anchorMax = new Vector2(0.5f, 0.5f);
            selectionOutline.pivot = new Vector2(0.5f, 0.5f);
            selectionOutline.anchoredPosition = Vector2.zero;
            CreateOutline(selectionOutline, new Color(0.2f, 1f, 0.45f, 0.95f), 4f);

            Font font = MR2FLY.MR2FLYMissionHUD.CreateChineseFont();
            Text center = MR2FLY.MR2FLYMissionHUD.CreateText(
                "中心準星", mapViewport, font, 42, TextAnchor.MiddleCenter);
            center.text = "+";
            center.rectTransform.anchorMin = center.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            center.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            center.rectTransform.anchoredPosition = Vector2.zero;
            center.rectTransform.sizeDelta = new Vector2(60f, 60f);

            Image sidePanel = CreateImage("操作面板", canvasRoot.transform, new Color(0.04f, 0.065f, 0.085f, 0.96f));
            RectTransform sideRect = sidePanel.rectTransform;
            sideRect.anchorMin = sideRect.anchorMax = new Vector2(0.5f, 0.5f);
            sideRect.pivot = new Vector2(0.5f, 0.5f);
            sideRect.sizeDelta = new Vector2(500f, 900f);
            sideRect.anchoredPosition = new Vector2(465f, 0f);

            Text title = CreatePanelText(
                "標題", sideRect, font, 36, TextAnchor.MiddleLeft, new Vector2(440f, 55f), new Vector2(0f, 405f));
            title.text = "全球場景選區";

            Text searchLabel = CreatePanelText(
                "搜尋標籤", sideRect, font, 23, TextAnchor.MiddleLeft, new Vector2(440f, 32f), new Vector2(0f, 352f));
            searchLabel.text = "搜尋地點";
            searchInput = CreateInputField(
                "地名輸入", sideRect, font, 22, new Vector2(305f, 52f), new Vector2(-67.5f, 306f),
                "例如：南臺科技大學");
            searchInput.characterLimit = 80;
            CreateButton(
                "搜尋定位", sideRect, font, 21, new Vector2(120f, 52f), new Vector2(167.5f, 306f),
                "搜尋定位", BeginPlaceSearch);
            Text searchHint = CreatePanelText(
                "搜尋提示", sideRect, font, 18, TextAnchor.MiddleLeft, new Vector2(440f, 32f), new Vector2(0f, 263f));
            searchHint.text = "支援中文；地名可加上城市或國家提高準確度";

            Text centerLabel = CreatePanelText(
                "中心與範圍標題", sideRect, font, 23, TextAnchor.MiddleLeft, new Vector2(440f, 32f), new Vector2(0f, 220f));
            centerLabel.text = "中心座標與正方形範圍";

            CreateFieldLabel("緯度標籤", "緯度", sideRect, font, new Vector2(-165f, 175f));
            latitudeInput = CreateInputField(
                "緯度輸入", sideRect, font, 21, new Vector2(300f, 46f), new Vector2(70f, 175f), "例：23.023240");
            latitudeInput.contentType = InputField.ContentType.DecimalNumber;

            CreateFieldLabel("經度標籤", "經度", sideRect, font, new Vector2(-165f, 123f));
            longitudeInput = CreateInputField(
                "經度輸入", sideRect, font, 21, new Vector2(300f, 46f), new Vector2(70f, 123f), "例：120.224454");
            longitudeInput.contentType = InputField.ContentType.DecimalNumber;

            CreateFieldLabel("範圍標籤", "邊長（m）", sideRect, font, new Vector2(-165f, 71f));
            sizeInput = CreateInputField(
                "範圍輸入", sideRect, font, 21, new Vector2(300f, 46f), new Vector2(70f, 71f),
                $"{minimumSelectionSizeMeters:0}–{maximumSelectionSizeMeters:0}");
            sizeInput.contentType = InputField.ContentType.DecimalNumber;

            CreateButton(
                "套用座標與範圍", sideRect, font, 21, new Vector2(440f, 46f), new Vector2(0f, 18f),
                "套用座標與範圍", () => ApplyCoordinateInputs());

            zoomText = CreatePanelText(
                "縮放與選區摘要", sideRect, font, 18, TextAnchor.MiddleLeft,
                new Vector2(440f, 34f), new Vector2(0f, -27f));

            CreateButton(
                "載入選區 3D", sideRect, font, 23, new Vector2(440f, 50f), new Vector2(0f, -73f),
                "載入此選區的寫實 3D", ConfirmSelectionFromInputs);

            Text controls = CreatePanelText(
                "操作說明", sideRect, font, 18, TextAnchor.UpperLeft,
                new Vector2(440f, 125f), new Vector2(0f, -170f));
            controls.text =
                "地圖：滑鼠拖曳／WASD 移動，滾輪／Q E 縮放\n" +
                "範圍：[ ] 調整，Enter 載入 3D\n" +
                "Quest：左搖桿移動、右搖桿縮放\n" +
                "A／B 調整範圍、右扳機載入 3D";

            statusText = CreatePanelText(
                "狀態", sideRect, font, 19, TextAnchor.UpperLeft,
                new Vector2(440f, 155f), new Vector2(0f, -347f));
            statusText.color = new Color(0.62f, 0.9f, 1f, 1f);

            attributionText = CreatePanelText(
                "地圖標示", mapViewport, font, 18, TextAnchor.LowerLeft,
                new Vector2(420f, 35f), new Vector2(-235f, -425f));
            attributionText.text = useOpenStreetMapFallback
                ? "© OpenStreetMap contributors"
                : "Google Maps  © Google";
        }

        private void EnsureEventSystem()
        {
            EventSystem eventSystem = FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
            if (eventSystem == null)
            {
                createdEventSystem = new GameObject(
                    "地圖 UI EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                createdEventSystem.transform.SetParent(transform, false);
                return;
            }

            if (eventSystem.GetComponent<BaseInputModule>() == null)
                eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
        }

        private InputField CreateInputField(
            string name, Transform parent, Font font, int fontSize,
            Vector2 dimensions, Vector2 position, string placeholderValue)
        {
            Image background = CreateImage(name, parent, new Color(0.09f, 0.13f, 0.16f, 1f));
            background.raycastTarget = true;
            RectTransform rect = background.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = dimensions;
            rect.anchoredPosition = position;

            InputField input = background.gameObject.AddComponent<InputField>();
            input.targetGraphic = background;
            input.lineType = InputField.LineType.SingleLine;
            input.caretColor = new Color(0.2f, 1f, 0.65f, 1f);
            input.selectionColor = new Color(0.1f, 0.65f, 1f, 0.45f);

            Text valueText = MR2FLY.MR2FLYMissionHUD.CreateText(
                "輸入內容", rect, font, fontSize, TextAnchor.MiddleLeft);
            valueText.color = Color.white;
            StretchWithPadding(valueText.rectTransform, 14f, 8f);
            input.textComponent = valueText;

            Text placeholder = MR2FLY.MR2FLYMissionHUD.CreateText(
                "輸入提示", rect, font, fontSize, TextAnchor.MiddleLeft);
            placeholder.text = placeholderValue;
            placeholder.color = new Color(0.65f, 0.72f, 0.77f, 0.8f);
            StretchWithPadding(placeholder.rectTransform, 14f, 8f);
            input.placeholder = placeholder;



            return input;
        }

        private static void CreateFieldLabel(
            string name, string value, Transform parent, Font font, Vector2 position)
        {
            Text label = CreatePanelText(
                name, parent, font, 20, TextAnchor.MiddleLeft, new Vector2(120f, 46f), position);
            label.text = value;
        }

        private static Button CreateButton(
            string name, Transform parent, Font font, int fontSize,
            Vector2 dimensions, Vector2 position, string label, Action onClick)
        {
            Image background = CreateImage(name, parent, new Color(0.08f, 0.42f, 0.28f, 1f));
            background.raycastTarget = true;
            RectTransform rect = background.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = dimensions;
            rect.anchoredPosition = position;

            Button button = background.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(0.12f, 0.62f, 0.4f, 1f);
            colors.pressedColor = new Color(0.05f, 0.3f, 0.2f, 1f);
            button.colors = colors;
            button.onClick.AddListener(() => onClick());

            Text text = MR2FLY.MR2FLYMissionHUD.CreateText(
                "按鈕文字", rect, font, fontSize, TextAnchor.MiddleCenter);
            text.text = label;
            Stretch(text.rectTransform);
            return button;
        }

        private static void StretchWithPadding(RectTransform rect, float horizontal, float vertical)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(horizontal, vertical);
            rect.offsetMax = new Vector2(-horizontal, -vertical);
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
            public int requestVersion;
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

        [Serializable]
        private sealed class NominatimResponse
        {
            public NominatimResult[] results;
        }

        [Serializable]
        private sealed class NominatimResult
        {
            public string display_name;
            public string lat;
            public string lon;
        }
    }
}
