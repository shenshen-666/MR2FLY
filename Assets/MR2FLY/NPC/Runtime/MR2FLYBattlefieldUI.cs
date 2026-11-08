using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYBattlefieldUI : MonoBehaviour
    {
        [Header("飛行 HUD")]
        [Tooltip("一般飛行時的準星顏色。")]
        [SerializeField] private Color normalReticleColor = new Color(.91f,.93f,.91f,1);
        [Tooltip("真正進入俯衝攻擊時的準星顏色。")]
        [SerializeField] private Color strikeReticleColor = new Color(.95f,.15f,.2f,1);
        [Tooltip("準星收束及放鬆的反應速度，數值越大切換越快。")]
        [Min(.1f)] [SerializeField] private float reticleResponse = 9f;
        [Tooltip("速度感動畫達到最大強度時的實際飛行速度，單位為公尺／秒；只影響介面。")]
        [Min(1)] [SerializeField] private float reticleFullSpeed = 40f;
        [Tooltip("準星的整體放大倍率；不改變瞄準位置與操作靈敏度。")]
        [Min(.5f)] [SerializeField] private float reticleScale = 1.4f;
        [Tooltip("俯衝加速時畫面邊緣的放射模糊強度；0為關閉，只影響電腦畫面。")]
        [Range(0,.08f)] [SerializeField] private float peripheralBlurStrength = .035f;
        private static readonly Color Background = new Color(.055f,.075f,.09f,1);
        private static readonly Color Surface = new Color(.09f,.12f,.135f,.97f);
        private static readonly Color Line = new Color(.36f,.41f,.43f,.8f);
        private static readonly Color White = new Color(.91f,.93f,.91f,1);
        private static readonly Color Muted = new Color(.62f,.66f,.67f,1);
        private static readonly Color Yellow = new Color(.9f,.745f,.21f,1);
        private static readonly Color Red = new Color(.85f,.4f,.36f,1);
        private MR2FLYBattlefieldMission mission;
        private Font font;
        private GameObject planning, flight, resultPanel;
        private RectTransform mapRect, marker, crosshair;
        private MR2FLYTacticalGraphic areaGraphic;
        private UnityEngine.UI.Text message, traits, timer, result, resultStatus, summary;
        private UnityEngine.UI.Text targetValue, collateralValue, penaltyValue, elapsedValue;
        private UnityEngine.UI.Text statusSymbol;
        private UnityEngine.UI.Text hullValue;
        private float hullFlashUntil, hullFraction = 1;
        private MR2FLYDroneDamageFeedback damageFeedback;
        public MR2FLYDroneDamageFeedback DamageFeedback => damageFeedback;
        private MR2FLYTacticalGraphic statusRing;
        private UnityEngine.UI.RawImage flightPhoto;
        private UnityEngine.UI.Text flightTraits;
        private UnityEngine.UI.Button begin;
        private MR2FLYTacticalGraphic[] cards;
        private MR2FLYTacticalGraphic flightReticle;
        private RectTransform[] compassTicks;
        private UnityEngine.UI.Text headingValue;
        private Camera flightCamera;
        private Rigidbody flightBody;
        private float heading, reticleFocus, reticleMotion;
        private Material peripheralBlur;
        private GameObject peripheralBlurObject;
        private float blurAmount;
        private UnityEngine.Rendering.Universal.UniversalAdditionalCameraData flightCameraData;
        private UnityEngine.Rendering.Universal.CameraOverrideOption originalColorOption;
        private bool colorCopyEnabled;
        private MR2FLYDroneOptics optics;

        public void Build(MR2FLYBattlefieldMission owner,Texture2D map,MR2FLYNpcAppearance[] appearances)
        {
            mission = owner;
            font = MR2FLYMissionHUD.CreateChineseFont();
            var canvas = new GameObject("Battlefield Briefing UI",typeof(RectTransform),typeof(Canvas),typeof(UnityEngine.UI.CanvasScaler),typeof(UnityEngine.UI.GraphicRaycaster));
            canvas.transform.SetParent(transform,false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            scaler.matchWidthOrHeight = .5f;
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;
            if (EventSystem.current == null) new GameObject("Battlefield Event System",typeof(EventSystem),typeof(InputSystemUIInputModule));

            planning = Panel("Deployment",canvas.transform,Vector2.zero,new Vector2(1920,1080),Background).gameObject;
            Stretch((RectTransform)planning.transform);
            var root = Root("Deployment Content",planning.transform,Vector2.zero,new Vector2(1920,1080));
            Header(root,"戰場部署");
            var mapFrame = Frame("Map Frame",root,new Vector2(-370,-18),new Vector2(1078,856),Surface,Line);
            Corners(mapFrame.transform,new Vector2(1078,856),Yellow);
            var mapObject = new GameObject("Actual Battlefield Map",typeof(RectTransform),typeof(UnityEngine.UI.RawImage),typeof(UnityEngine.UI.RectMask2D),typeof(MR2FLYNpcDeploymentMap));
            mapObject.transform.SetParent(root,false);
            mapRect = (RectTransform)mapObject.transform;
            Place(mapRect,new Vector2(-370,-18),new Vector2(1060,840));
            var mapArt = Resources.Load<Texture2D>("MR2FLY/UI/DeploymentMapArt");
            mapObject.GetComponent<UnityEngine.UI.RawImage>().texture = mapArt != null ? mapArt : map;
            mapObject.GetComponent<MR2FLYNpcDeploymentMap>().Initialize(mission);
            Panel("Map Tint",mapRect,Vector2.zero,new Vector2(1060,840),new Color(.03f,.045f,.05f,.08f));
            for (int i=1;i<9;i++)
            {
                Panel("Map Grid Vertical",mapRect,new Vector2(-530+i*1060f/9,0),new Vector2(1,840),new Color(.7f,.75f,.72f,.075f));
                Panel("Map Grid Horizontal",mapRect,new Vector2(0,-420+i*840f/9),new Vector2(1060,1),new Color(.7f,.75f,.72f,.075f));
            }
            areaGraphic = Frame("Approximate Deployment Area",mapRect,Vector2.zero,new Vector2(100,100),new Color(Yellow.r,Yellow.g,Yellow.b,.1f),Yellow);
            areaGraphic.Configure(MR2FLYTacticalGraphic.GraphicShape.Area,areaGraphic.color,Yellow,2);
            marker = areaGraphic.rectTransform;
            marker.gameObject.SetActive(false);
            Label("N ↑",mapRect,new Vector2(420,365),new Vector2(160,40),30,MR2FLYFonts.Label).alignment = TextAnchor.MiddleRight;
            float scaleLength = 200f/mission.DeploymentMapSize.x*1060;
            Panel("Map Scale",mapRect,new Vector2(410,327),new Vector2(scaleLength,1),White);
            for (int i=0;i<3;i++) Panel("Scale Tick",mapRect,new Vector2(410+(i-1)*scaleLength*.5f,327),new Vector2(1,10),White);
            Label("0          100          200 m",mapRect,new Vector2(410,305),new Vector2(190,30),16,MR2FLYFonts.Numeric).alignment = TextAnchor.MiddleCenter;
            Location(mapRect,"北部哨站",Vector2.Scale(new Vector2(-75,282),new Vector2(1060f/840,1)),0);
            Location(mapRect,"東部觀測區",Vector2.Scale(new Vector2(279,87),new Vector2(1060f/840,1)),1);
            Location(mapRect,"補給營地",Vector2.Scale(new Vector2(-66,-294),new Vector2(1060f/840,1)),2);
            Location(mapRect,"南部入口",Vector2.Scale(new Vector2(-8,-372),new Vector2(1060f/840,1)),3);
            Label("AREA OF OPERATIONS",root,new Vector2(-370,-480),new Vector2(1060,44),24,MR2FLYFonts.Label).color = Muted;
            var selectionTitle = Frame("Appearance Heading",root,new Vector2(560,386),new Vector2(730,78),Color.clear,Line);
            Corners(selectionTitle.transform,new Vector2(730,78),Yellow);
            Label("目標識別",selectionTitle.transform,new Vector2(-95,0),new Vector2(490,64),42,MR2FLYFonts.Heading);
            Label("TARGET ID",selectionTitle.transform,new Vector2(260,0),new Vector2(180,48),22,MR2FLYFonts.Label).color = Muted;

            var scrollObject = new GameObject("Appearance List",typeof(RectTransform),typeof(UnityEngine.UI.ScrollRect));
            scrollObject.transform.SetParent(root,false);
            Place((RectTransform)scrollObject.transform,new Vector2(560,57),new Vector2(730,550));
            var viewport = Panel("Viewport",scrollObject.transform,Vector2.zero,new Vector2(730,550),Color.white);
            viewport.gameObject.AddComponent<UnityEngine.UI.Mask>().showMaskGraphic = false;
            var content = new GameObject("Content",typeof(RectTransform),typeof(UnityEngine.UI.VerticalLayoutGroup),typeof(UnityEngine.UI.ContentSizeFitter)).GetComponent<RectTransform>();
            content.SetParent(viewport,false);
            content.anchorMin = new Vector2(0,1); content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f,1); content.anchoredPosition = Vector2.zero; content.sizeDelta = Vector2.zero;
            var layout = content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            layout.spacing = 18;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            content.GetComponent<UnityEngine.UI.ContentSizeFitter>().verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            var scroll = scrollObject.GetComponent<UnityEngine.UI.ScrollRect>();
            scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false;
            scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 45;
            cards = new MR2FLYTacticalGraphic[appearances.Length];
            for (int i=0;i<appearances.Length;i++)
            {
                int index = i;
                var card = Frame("Appearance " + i,content,Vector2.zero,new Vector2(730,124),Surface,Line);
                Corners(card.transform,new Vector2(730,124),Line);
                card.raycastTarget = true;
                var element = card.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                element.minHeight = element.preferredHeight = 124;
                cards[i] = card;
                var button = card.gameObject.AddComponent<UnityEngine.UI.Button>();
                button.targetGraphic = card; button.transition = UnityEngine.UI.Selectable.Transition.None;
                button.onClick.AddListener(()=>mission.SelectAppearance(index));
                Label((i+1).ToString("00"),card.transform,new Vector2(-318,0),new Vector2(42,50),27,MR2FLYFonts.Numeric).color = Muted;
                Photo(card.transform,appearances[i].Portrait,new Vector2(-210,0),new Vector2(116,120));
                Panel("Portrait Divider",card.transform,new Vector2(-143,0),new Vector2(1,124),Line);
                Label(appearances[i].DisplayName,card.transform,new Vector2(105,24),new Vector2(470,48),32,MR2FLYFonts.Heading);
                Label(appearances[i].VisualTraits,card.transform,new Vector2(105,-24),new Vector2(470,42),24).color = Muted;
            }
            var instruction = Frame("Identification Rules",root,new Vector2(560,-333),new Vector2(730,172),Color.clear,Line);
            Corners(instruction.transform,new Vector2(730,172),Yellow);
            Label("▤",instruction.transform,new Vector2(-315,42),new Vector2(44,54),35).color = Muted;
            traits = Label("目視確認",instruction.transform,new Vector2(35,42),new Vector2(630,54),31,MR2FLYFonts.Heading);
            message = Label("標定部署區域",root,new Vector2(560,-232),new Vector2(730,26),18);
            message.color = Muted;
            var targetIcon = Frame("Target Rule Icon",instruction.transform,new Vector2(-315,-30),new Vector2(34,34),Yellow,Color.clear);
            targetIcon.Configure(MR2FLYTacticalGraphic.GraphicShape.Reticle,Yellow,Color.clear);
            Label("目標",instruction.transform,new Vector2(-203,-30),new Vector2(150,44),25).color = Muted;
            Label("+"+mission.TargetScore,instruction.transform,new Vector2(-65,-30),new Vector2(140,50),36,MR2FLYFonts.Numeric).color = Yellow;
            Label("⊗",instruction.transform,new Vector2(50,-30),new Vector2(48,50),40).color = Red;
            Label("誤傷／人",instruction.transform,new Vector2(163,-30),new Vector2(150,44),25).color = Muted;
            Label("-"+mission.CollateralPenalty,instruction.transform,new Vector2(301,-30),new Vector2(108,50),36,MR2FLYFonts.Numeric).color = Red;
            begin = Button("部署",root,new Vector2(560,-442),new Vector2(730,94),()=>mission.BeginMission());
            begin.interactable = false;

            flight = Root("Flight Briefing",canvas.transform,Vector2.zero,new Vector2(1920,1080)).gameObject;
            var blur = Panel("Peripheral Speed Blur",canvas.transform,Vector2.zero,Vector2.zero,Color.white);
            Stretch(blur); blur.SetAsFirstSibling();
            peripheralBlurObject = blur.gameObject;
            peripheralBlur = new Material(Resources.Load<Shader>("MR2FLY/UI/PeripheralSpeedBlur"));
            blur.GetComponent<UnityEngine.UI.Image>().material = peripheralBlur;
            peripheralBlurObject.SetActive(false);
            var clock = Frame("Mission Clock",flight.transform,new Vector2(-672,468),new Vector2(480,84),Surface,Line);
            Accent(clock.transform,new Vector2(-226,28),new Vector2(28,3));
            Label("搜索",clock.transform,new Vector2(-150,0),new Vector2(140,50),30,MR2FLYFonts.Heading);
            Label("T+",clock.transform,new Vector2(-40,0),new Vector2(60,50),26,MR2FLYFonts.Label).color = Muted;
            timer = Label("00:00.0",clock.transform,new Vector2(114,0),new Vector2(220,54),40,MR2FLYFonts.Numeric); timer.color = Yellow;
            var hull = Frame("Drone Hull",flight.transform,new Vector2(-672,388),new Vector2(480,52),Surface,Line);
            Label("HULL",hull.transform,new Vector2(-110,0),new Vector2(220,44),24,MR2FLYFonts.Label).color = Muted;
            hullValue = Label("100%",hull.transform,new Vector2(150,0),new Vector2(140,44),30,MR2FLYFonts.Numeric);
            hullValue.alignment = TextAnchor.MiddleRight; hullValue.color = Yellow;
            damageFeedback = gameObject.AddComponent<MR2FLYDroneDamageFeedback>();
            damageFeedback.Build(flight.transform,font);
            var dossier = Frame("Target Dossier",flight.transform,new Vector2(692,364),new Vector2(440,292),Surface,Line);
            Accent(dossier.transform,new Vector2(-205,132),new Vector2(28,3));
            Label("目標",dossier.transform,new Vector2(0,106),new Vector2(394,42),28,MR2FLYFonts.Heading);
            Label("TGT",dossier.transform,new Vector2(150,106),new Vector2(90,42),22,MR2FLYFonts.Label).color = Muted;
            Rule(dossier.transform,77,394);
            Corners(dossier.transform,new Vector2(440,292),Yellow);
            flightPhoto = Photo(dossier.transform,null,new Vector2(-122,-25),new Vector2(132,190));
            flightTraits = Label("",dossier.transform,new Vector2(85,-25),new Vector2(230,220),24);
            // 操作提示只留按鍵與動詞，縮成一行貼在左下角，不加底框
            var help = Root("Flight Controls",flight.transform,new Vector2(-520,-500),new Vector2(820,40));
            Label("T 起飛   WASD 移動   SPACE/CTRL 升降   SHIFT 俯衝   ESC 游標",help,Vector2.zero,new Vector2(820,40),20).color = new Color(Muted.r,Muted.g,Muted.b,.8f);
            BuildCompass();
            optics = gameObject.AddComponent<MR2FLYDroneOptics>();
            optics.Build((RectTransform)flight.transform,font,mission);
            var aim = Frame("Flight Reticle",flight.transform,Vector2.zero,new Vector2(180,90),normalReticleColor,Color.clear);
            aim.Configure(MR2FLYTacticalGraphic.GraphicShape.FlightReticle,normalReticleColor,Color.clear,1.7f);
            flightReticle = aim;
            aim.rectTransform.localScale = Vector3.one*reticleScale;
            crosshair = aim.rectTransform; flight.SetActive(false);

            resultPanel = Panel("Result Background",canvas.transform,Vector2.zero,new Vector2(1920,1080),new Color(Background.r,Background.g,Background.b,.5f)).gameObject;   // 半透明：透出結算時的現場畫面
            Stretch((RectTransform)resultPanel.transform);
            var resultRoot = Root("Result Content",resultPanel.transform,Vector2.zero,new Vector2(1920,1080));
            Header(resultRoot,"任務結算");
            var sheet = Frame("Result Sheet",resultRoot,new Vector2(0,-30),new Vector2(1080,860),Surface,Line);
            Corners(sheet.transform,new Vector2(1080,860),Yellow);
            statusRing = Frame("Result Status Ring",sheet.transform,new Vector2(-365,290),new Vector2(130,130),Color.clear,White);
            statusRing.Configure(MR2FLYTacticalGraphic.GraphicShape.Area,Color.clear,White,7);
            statusSymbol = Label("",statusRing.transform,Vector2.zero,new Vector2(124,124),80);
            statusSymbol.alignment = TextAnchor.MiddleCenter;
            resultStatus = Label("",sheet.transform,new Vector2(100,295),new Vector2(760,118),80,MR2FLYFonts.Heading);
            resultStatus.alignment = TextAnchor.MiddleCenter;
            summary = Label("",sheet.transform,new Vector2(0,205),new Vector2(960,52),30,MR2FLYFonts.Label); summary.alignment = TextAnchor.MiddleCenter;
            summary.color = Muted;
            Rule(sheet.transform,153,930);
            targetValue = ResultRow(sheet.transform,"目標",95);
            collateralValue = ResultRow(sheet.transform,"誤傷",20);
            penaltyValue = ResultRow(sheet.transform,"扣分",-55); penaltyValue.color = Red;
            elapsedValue = ResultRow(sheet.transform,"用時",-130);
            Rule(sheet.transform,-185,930);
            Label("總分",sheet.transform,new Vector2(-260,-250),new Vector2(360,74),36,MR2FLYFonts.Heading);
            result = Label("",sheet.transform,new Vector2(285,-250),new Vector2(340,110),88,MR2FLYFonts.Numeric);
            result.alignment = TextAnchor.MiddleRight; result.color = Yellow;
            Button("重新部署",sheet.transform,new Vector2(0,-355),new Vector2(930,90),()=>mission.Restart());
            resultPanel.SetActive(false);
        }

        public void ShowAppearance(int index,MR2FLYNpcAppearance appearance)
        {
            for (int i=0;i<cards.Length;i++)
            {
                cards[i].color = i==index ? new Color(.16f,.17f,.115f,.98f) : Surface;
                cards[i].BorderColor = i==index ? Yellow : Line;
                foreach (var accent in cards[i].GetComponentsInChildren<UnityEngine.UI.Image>())
                    if (accent.name == "Corner") accent.color = i==index ? Yellow : Line;
                cards[i].transform.Find((i+1).ToString("00")).GetComponent<UnityEngine.UI.Text>().color = i==index ? Yellow : Muted;
            }
        }
        public void ShowRegion(Vector2 uv,bool valid,string text)
        {
            marker.gameObject.SetActive(true);
            marker.anchoredPosition = Vector2.Scale(uv-Vector2.one*.5f,mapRect.rect.size);
            var worldSize = mission.DeploymentMapSize;
            marker.sizeDelta = new Vector2(mapRect.rect.width*mission.DeploymentRadius*2/worldSize.x,mapRect.rect.height*mission.DeploymentRadius*2/worldSize.y);
            Color tint = valid ? Yellow : Red;
            areaGraphic.BorderColor = tint; areaGraphic.color = new Color(tint.r,tint.g,tint.b,.1f);
            begin.interactable = valid; SetMessage(text);
        }
        public void SetMessage(string text) { message.text = text; }
        /// <summary>開場過場期間隱藏部署介面。</summary>
        public void HidePlanning() { planning.SetActive(false); }
        public void EnterFlight(MR2FLYNpcAppearance appearance)
        {
            planning.SetActive(false); flight.SetActive(true);
            flightCamera = mission.Drone.GetComponentInChildren<Camera>();
            flightBody = mission.Drone.GetComponent<Rigidbody>();
            flightCameraData = flightCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            originalColorOption = flightCameraData.requiresColorOption;
            reticleFocus = reticleMotion = 0;
            optics.Begin(flightCamera);
            if (damageFeedback != null) damageFeedback.Begin(flightCamera);
            flightPhoto.texture = appearance.Portrait;
            flightTraits.text = appearance.DisplayName+"\n\n"+appearance.VisualTraits.Replace("＋","\n").Replace(" + ","\n");
        }
        public void SetFlight(float elapsed,Vector2 aim)
        {
            timer.text = FormatTime(elapsed); crosshair.anchoredPosition = aim*180;
            if (hullValue != null) hullValue.color = Time.time<hullFlashUntil ? (Mathf.Repeat(Time.time*8,1)<.5f ? Red : White) : hullFraction<.35f ? Red : Yellow;
        }
        /// <summary>更新無人機機體完整度；被擊中時閃爍提示。</summary>
        public void SetDroneHealth(float fraction,bool hit)
        {
            hullFraction = Mathf.Clamp01(fraction);
            if (hullValue != null) hullValue.text = Mathf.CeilToInt(hullFraction*100)+"%";
            if (hit) hullFlashUntil = Time.time+.6f;
            if (damageFeedback != null) damageFeedback.SetHull(hullFraction);
        }
        /// <summary>無人機被擊中：更新耐久並觸發紅閃、方向箭頭、震動與音效。</summary>
        public void DroneHit(float fraction,Vector3 shooter)
        {
            SetDroneHealth(fraction,true);
            if (damageFeedback != null) damageFeedback.Hit(fraction,shooter);
        }
        private void BuildCompass()
        {
            var compass = Root("Flight Compass",flight.transform,new Vector2(0,490),new Vector2(520,92));
            compassTicks = new RectTransform[72];
            string[] directions = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            for (int i=0;i<72;i++)
            {
                bool major = i%9==0;
                var tick = Root("Bearing " + i*5,compass,Vector2.zero,new Vector2(50,70));
                Panel("Tick",tick,new Vector2(0,-4),new Vector2(major ? 2 : 1,major ? 17 : i%3==0 ? 12 : 7),White);
                if (major)
                {
                    var text = Label(directions[i/9],tick,new Vector2(0,23),new Vector2(50,28),22,MR2FLYFonts.Label);
                    text.alignment = TextAnchor.MiddleCenter;
                }
                compassTicks[i] = tick;
            }
            Panel("Heading Index",compass,new Vector2(0,-21),new Vector2(2,10),Yellow);
            headingValue = Label("000°",compass,new Vector2(0,-36),new Vector2(90,24),18,MR2FLYFonts.Numeric);
            headingValue.alignment = TextAnchor.MiddleCenter; headingValue.color = Yellow;
        }
        private void LateUpdate()
        {
            if (flight == null || !flight.activeSelf || flightCamera == null) return;
            Vector3 forward = flightCamera.transform.forward;
            // 垂直向下看時保留最近方位，避免微小浮點誤差令羅盤亂轉。
            if (forward.x*forward.x+forward.z*forward.z>.0001f)
                heading = Mathf.Repeat(Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,360);
            for (int i=0;i<compassTicks.Length;i++)
            {
                float delta = Mathf.DeltaAngle(heading,i*5);
                bool visible = Mathf.Abs(delta)<=60;
                compassTicks[i].gameObject.SetActive(visible);
                if (visible) compassTicks[i].anchoredPosition = new Vector2(delta*4,0);
            }
            headingValue.text = (Mathf.RoundToInt(heading)%360).ToString("000")+"°";
            bool strike = mission.Drone.IsStrikeMode;
            float speed = Mathf.Clamp01(flightBody.linearVelocity.magnitude/reticleFullSpeed);
            float blend = 1-Mathf.Exp(-reticleResponse*Time.deltaTime);
            reticleFocus = Mathf.Lerp(reticleFocus,strike ? Mathf.Lerp(.35f,1,speed) : 0,blend);
            flightReticle.color = Color.Lerp(flightReticle.color,strike ? strikeReticleColor : normalReticleColor,blend);
            reticleMotion += Time.deltaTime*Mathf.Lerp(1.5f,4.5f,speed);
            flightReticle.SetFlightAnimation(reticleFocus,reticleMotion);
            optics.Tick(crosshair.anchoredPosition);
            bool desktop = Application.platform != RuntimePlatform.Android && !UnityEngine.XR.XRSettings.isDeviceActive;
            float targetBlur = desktop && strike ? peripheralBlurStrength*Mathf.SmoothStep(0,1,speed) : 0;
            blurAmount = Mathf.Lerp(blurAmount,targetBlur,blend);
            bool showBlur = blurAmount>.0001f;
            peripheralBlurObject.SetActive(showBlur);
            peripheralBlur.SetFloat("_Strength",blurAmount);
            if (showBlur != colorCopyEnabled)
            {
                flightCameraData.requiresColorOption = showBlur ? UnityEngine.Rendering.Universal.CameraOverrideOption.On : originalColorOption;
                colorCopyEnabled = showBlur;
            }
        }
        private void StopPeripheralBlur()
        {
            if (colorCopyEnabled && flightCameraData != null) flightCameraData.requiresColorOption = originalColorOption;
            colorCopyEnabled = false; blurAmount = 0;
            if (peripheralBlurObject != null) peripheralBlurObject.SetActive(false);
        }
        private void OnDisable() { StopPeripheralBlur(); }
        private void OnDestroy() { StopPeripheralBlur(); if (peripheralBlur != null) Destroy(peripheralBlur); }
        /// <summary>爆炸後的現場鏡頭：先收起飛行 HUD，結算稍後再顯示。</summary>
        public void HideFlight()
        {
            StopPeripheralBlur();
            if (damageFeedback != null) damageFeedback.End();
            flight.SetActive(false);
        }
        public void ShowResult(bool success,int collateral,int score,float elapsed,string failure = null)
        {
            StopPeripheralBlur();
            if (damageFeedback != null) damageFeedback.End();
            flight.SetActive(false); planning.SetActive(false); resultPanel.SetActive(true);
            resultStatus.text = success ? "目標清除" : "任務失敗";
            resultStatus.color = White;
            statusRing.BorderColor = success ? new Color(.56f,.71f,.6f) : Red;
            statusSymbol.text = success ? "✓" : "!";
            statusSymbol.color = statusRing.BorderColor;
            summary.text = success ? "TARGET ELIMINATED" : failure ?? "TARGET ALIVE";
            targetValue.text = success ? "+"+mission.TargetScore : "0";
            collateralValue.text = collateral.ToString(); penaltyValue.text = collateral==0 ? "0" : "-"+(collateral*mission.CollateralPenalty);
            elapsedValue.text = FormatTime(elapsed); result.text = score.ToString();
        }
        private static string FormatTime(float elapsed)
        {
            int tenths = Mathf.FloorToInt(Mathf.Max(0,elapsed)*10);
            return $"{tenths/600:00}:{tenths/10%60:00}.{tenths%10}";
        }
        private void Header(Transform parent,string title)
        {
            if (title != "任務結算")
            {
                Artwork("Header Artwork",parent,new Vector2(0,482.6f),new Vector2(1920,114.8f),"DeploymentChrome",new Rect(0,0,1672,100));
                return;
            }
            // 結算畫面背景是現場畫面，原本的美術圖連背景一起烘進去顯得突兀：改用文字排出、背景透明
            var bar = Root("Result Header",parent,new Vector2(0,482.6f),new Vector2(1920,114.8f));
            var mr2 = Label("MR2",bar,Vector2.zero,new Vector2(400,80),46,MR2FLYFonts.Wide);
            float mr2Width = mr2.preferredWidth;
            Place(mr2.rectTransform,new Vector2(-890+200,0),new Vector2(400,80));
            var fly = Label("FLY",bar,new Vector2(-890+mr2Width+200,0),new Vector2(400,80),46,MR2FLYFonts.Wide);
            fly.color = Yellow;
            float logoEnd = -890+mr2Width+fly.preferredWidth;
            Panel("Header Divider",bar,new Vector2(logoEnd+28,0),new Vector2(2,46),new Color(White.r,White.g,White.b,.55f));
            var heading = Label(title,bar,new Vector2(logoEnd+56+200,0),new Vector2(400,70),40,MR2FLYFonts.Heading);
            Panel("Header Rule",bar,new Vector2(0,-46),new Vector2(1800,1),new Color(White.r,White.g,White.b,.18f));
            foreach (var text in new[] { mr2,fly,heading })
            {
                var shadow = text.gameObject.AddComponent<UnityEngine.UI.Shadow>();
                shadow.effectColor = new Color(0,0,0,.6f); shadow.effectDistance = new Vector2(2,-2);
            }
        }
        private void Location(Transform parent,string text,Vector2 position,int order)
        {
            var hit = Panel("Location " + text,parent,position,new Vector2(216,56),Color.clear);
            hit.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            var visual = Root("Animated Label",hit,Vector2.zero,new Vector2(216,56));
            Frame("Location Square",visual,new Vector2(-86,0),new Vector2(22,22),Color.clear,White);
            Panel("Location Center",visual,new Vector2(-86,0),new Vector2(10,10),White);
            Panel("Location Underline",visual,new Vector2(14,-19),new Vector2(174,1),White);
            var name = Label(text,visual,new Vector2(14,0),new Vector2(174,44),24,MR2FLYFonts.Heading);
            hit.gameObject.AddComponent<MR2FLYMapLocationLabel>().Initialize(visual,name,order*.09f);
        }
        private UnityEngine.UI.Text ResultRow(Transform parent,string name,float y)
        {
            Label(name,parent,new Vector2(-230,y),new Vector2(420,60),32).color = Muted;
            var value = Label("",parent,new Vector2(280,y),new Vector2(340,60),38,MR2FLYFonts.Numeric);
            value.gameObject.name = name+" Value"; value.alignment = TextAnchor.MiddleRight; return value;
        }
        private static void Rule(Transform parent,float y,float width) { Panel("Divider",parent,new Vector2(0,y),new Vector2(width,1),Line); }
        private static void Accent(Transform parent,Vector2 position,Vector2 size) { Panel("Yellow Accent",parent,position,size,Yellow); }
        private UnityEngine.UI.Text Label(string text,Transform parent,Vector2 position,Vector2 size,int fontSize,Font face = null)
        {
            var label = new GameObject(text,typeof(RectTransform),typeof(UnityEngine.UI.Text)).GetComponent<UnityEngine.UI.Text>();
            label.transform.SetParent(parent,false); label.font = face ?? font; label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleLeft; label.color = White; label.text = text; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Overflow;   // 英文字型行高較高，截斷會讓整行字消失
            Place(label.rectTransform,position,size); return label;
        }
        private UnityEngine.UI.Button Button(string text,Transform parent,Vector2 position,Vector2 size,UnityEngine.Events.UnityAction action)
        {
            var graphic = Frame(text,parent,position,size,Yellow,Yellow); graphic.raycastTarget = true;
            var button = graphic.gameObject.AddComponent<UnityEngine.UI.Button>(); button.targetGraphic = graphic;
            var colors = button.colors;
            colors.normalColor = Color.white; colors.highlightedColor = new Color(1.1f,1.1f,1.1f,1);
            colors.pressedColor = new Color(.74f,.74f,.74f,1); colors.selectedColor = Color.white;
            colors.disabledColor = new Color(.42f,.45f,.46f,.8f); button.colors = colors;
            button.onClick.AddListener(action);
            // 文字不再烘在美術圖裡：黃底＋思源黑體 Black，字距拉開，右側箭頭
            var caption = Label(string.Join(" ",text.ToCharArray()),graphic.transform,Vector2.zero,size,38,MR2FLYFonts.Heading);
            caption.alignment = TextAnchor.MiddleCenter; caption.color = new Color(.09f,.08f,.05f,1);
            var arrow = Label("›",graphic.transform,new Vector2(size.x*.5f-50,2),new Vector2(40,size.y),54,MR2FLYFonts.Label);
            arrow.alignment = TextAnchor.MiddleCenter; arrow.color = caption.color;
            return button;
        }
        private static UnityEngine.UI.RawImage Artwork(string name,Transform parent,Vector2 position,Vector2 size,string source,Rect pixels)
        {
            var image = new GameObject(name,typeof(RectTransform),typeof(UnityEngine.UI.RawImage)).GetComponent<UnityEngine.UI.RawImage>();
            image.transform.SetParent(parent,false);
            Place(image.rectTransform,position,size);
            var texture = Resources.Load<Texture2D>("MR2FLY/UI/"+source);
            image.texture = texture;
            image.uvRect = new Rect(pixels.x/texture.width,1-pixels.yMax/texture.height,pixels.width/texture.width,pixels.height/texture.height);
            image.raycastTarget = false;
            return image;
        }
        private static void Corners(Transform parent,Vector2 size,Color tint)
        {
            for (int x=-1;x<=1;x+=2)
                for (int y=-1;y<=1;y+=2)
                {
                    Vector2 p = new Vector2(x*(size.x*.5f-2),y*(size.y*.5f-2));
                    Panel("Corner",parent,p-new Vector2(x*7,0),new Vector2(16,2),tint);
                    Panel("Corner",parent,p-new Vector2(0,y*7),new Vector2(2,16),tint);
                }
        }
        private static UnityEngine.UI.RawImage Photo(Transform parent,Texture image,Vector2 position,Vector2 size)
        {
            var photo = new GameObject("Appearance Photo",typeof(RectTransform),typeof(UnityEngine.UI.RawImage)).GetComponent<UnityEngine.UI.RawImage>();
            photo.transform.SetParent(parent,false); Place(photo.rectTransform,position,size);
            photo.texture = image; photo.raycastTarget = false; return photo;
        }
        private static MR2FLYTacticalGraphic Frame(string name,Transform parent,Vector2 position,Vector2 size,Color fill,Color edge)
        {
            var graphic = new GameObject(name,typeof(RectTransform),typeof(MR2FLYTacticalGraphic)).GetComponent<MR2FLYTacticalGraphic>();
            graphic.transform.SetParent(parent,false); Place(graphic.rectTransform,position,size);
            graphic.Configure(MR2FLYTacticalGraphic.GraphicShape.Panel,fill,edge); return graphic;
        }
        private static RectTransform Panel(string name,Transform parent,Vector2 position,Vector2 size,Color color)
        {
            var panel = new GameObject(name,typeof(RectTransform),typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
            panel.transform.SetParent(parent,false); Place(panel.rectTransform,position,size);
            panel.color = color; panel.raycastTarget = false; return panel.rectTransform;
        }
        private static RectTransform Root(string name,Transform parent,Vector2 position,Vector2 size)
        {
            var root = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent,false); Place(root,position,size); return root;
        }
        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        private static void Place(RectTransform rect,Vector2 position,Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one*.5f;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }
    }
}
