using System.Linq;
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
        [Header("介面回饋")]
        [Tooltip("介面音效（移入、選取、確認、拒絕）的音量；0 為關閉。")]
        [Range(0,1)] [SerializeField] private float feedbackVolume = .35f;
        [Tooltip("標定部署區域時，範圍圈從多大縮回原尺寸（倍率）。")]
        [Range(1,2)] [SerializeField] private float markerPopScale = 1.35f;
        [Tooltip("範圍圈彈出／無效時左右抖動的時間（秒）。")]
        [Range(.05f,1)] [SerializeField] private float markerAnimSeconds = .35f;
        [Tooltip("無效部署時範圍圈左右抖動的幅度（介面參考像素）。")]
        [Range(0,30)] [SerializeField] private float markerShakeDistance = 10f;
        private static readonly Color Ink = new Color(.09f,.08f,.05f,1);
        private MR2FLYUIFeedback[] cardFeedback;
        private MR2FLYTacticalGraphic beginGraphic;
        private UnityEngine.UI.Text beginCaption, beginArrow;
        private UnityEngine.UI.Image statusLight;
        private Vector2 markerHome;
        private float markerAnimAt = -10;
        private bool markerValid, deployReady;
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
        /// <summary>飛行 HUD 的根節點（飛行範圍警告掛在這裡，隨飛行畫面一起顯示／隱藏）。</summary>
        public RectTransform FlightRoot => (RectTransform)flight.transform;
        public Font UIFont => font;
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

            MR2FLYUISound.Attach(canvas);
            MR2FLYUISound.Volume = feedbackVolume;
            planning = Panel("Deployment",canvas.transform,Vector2.zero,new Vector2(1920,1080),Background).gameObject;
            Stretch((RectTransform)planning.transform);
            var root = Root("Deployment Content",planning.transform,Vector2.zero,new Vector2(1920,1080));
            Header(root,"戰場部署","MISSION\nPREPARATION");

            // ── 左欄：戰區地圖（正方形，與地形 1:1，不再被拉伸）
            const float MapSide = 840;
            Vector2 mapCenter = new Vector2(-440,-20);
            var mapFrame = Frame("Map Frame",root,mapCenter,new Vector2(MapSide+18,MapSide+18),Surface,Line);
            Corners(mapFrame.transform,new Vector2(MapSide+18,MapSide+18),Yellow);
            var mapObject = new GameObject("Actual Battlefield Map",typeof(RectTransform),typeof(UnityEngine.UI.RawImage),typeof(UnityEngine.UI.RectMask2D),typeof(MR2FLYNpcDeploymentMap));
            mapObject.transform.SetParent(root,false);
            mapRect = (RectTransform)mapObject.transform;
            Place(mapRect,mapCenter,new Vector2(MapSide,MapSide));
            var tactical = Resources.Load<Texture2D>("MR2FLY/UI/DeploymentTacticalMap");   // 由「MR2FLY/UI/重新烘焙戰術地圖」從實際場景產生
            mapObject.GetComponent<UnityEngine.UI.RawImage>().texture = tactical != null ? tactical : map;
            var mapInput = mapObject.GetComponent<MR2FLYNpcDeploymentMap>();
            mapInput.Initialize(mission);
            int divisions = mapInput.GridDivisions;
            var gridColor = new Color(.7f,.75f,.72f,.12f);
            for (int i=1;i<divisions;i++)
            {
                float offset = -MapSide*.5f+i*MapSide/divisions;
                Panel("Map Grid Vertical",mapRect,new Vector2(offset,0),new Vector2(1,MapSide),gridColor);
                Panel("Map Grid Horizontal",mapRect,new Vector2(0,offset),new Vector2(MapSide,1),gridColor);
            }
            for (int i=0;i<divisions;i++)
            {
                float center = -MapSide*.5f+(i+.5f)*MapSide/divisions;
                Label(((char)('A'+i)).ToString(),mapRect,new Vector2(center,MapSide*.5f-14),new Vector2(40,24),16,MR2FLYFonts.Label).alignment = TextAnchor.MiddleCenter;
                Label((i+1).ToString(),mapRect,new Vector2(-MapSide*.5f+14,-center),new Vector2(24,24),16,MR2FLYFonts.Label).alignment = TextAnchor.MiddleCenter;
            }
            areaGraphic = Frame("Approximate Deployment Area",mapRect,Vector2.zero,new Vector2(100,100),new Color(Yellow.r,Yellow.g,Yellow.b,.1f),Yellow);
            areaGraphic.Configure(MR2FLYTacticalGraphic.GraphicShape.Area,areaGraphic.color,Yellow,2);
            marker = areaGraphic.rectTransform;
            marker.gameObject.SetActive(false);
            for (int i=0;i<mission.MapLandmarks.Length;i++)
            {
                Vector2 uv = mission.WorldToMapUv(mission.MapLandmarks[i].position);
                Location(mapRect,mission.MapLandmarks[i].name,(uv-Vector2.one*.5f)*MapSide,MapSide*.5f,i);
            }
            Label("N ↑",mapRect,new Vector2(MapSide*.5f-70,MapSide*.5f-40),new Vector2(120,40),30,MR2FLYFonts.Label).alignment = TextAnchor.MiddleRight;
            float scaleLength = 200f/mission.DeploymentMapSize.x*MapSide;
            Vector2 scaleCenter = new Vector2(MapSide*.5f-40-scaleLength*.5f,MapSide*.5f-78);
            Panel("Map Scale",mapRect,scaleCenter,new Vector2(scaleLength,1.5f),White);
            for (int i=0;i<3;i++) Panel("Scale Tick",mapRect,scaleCenter+new Vector2((i-1)*scaleLength*.5f,0),new Vector2(1.5f,10),White);
            Label("0",mapRect,scaleCenter+new Vector2(-scaleLength*.5f,-18),new Vector2(40,22),15,MR2FLYFonts.Numeric).alignment = TextAnchor.MiddleCenter;
            Label("200 m",mapRect,scaleCenter+new Vector2(scaleLength*.5f,-18),new Vector2(70,22),15,MR2FLYFonts.Numeric).alignment = TextAnchor.MiddleCenter;
            // 十字線：2px 黃線＋底下 4px 深色襯線，在亮色地面與縮小的視窗中都不會消失
            var crossH = Panel("Hover Cross H",mapRect,Vector2.zero,new Vector2(MapSide,4),new Color(0,0,0,.45f));
            var crossV = Panel("Hover Cross V",mapRect,Vector2.zero,new Vector2(4,MapSide),new Color(0,0,0,.45f));
            Panel("Line",crossH,Vector2.zero,new Vector2(MapSide,2),new Color(Yellow.r,Yellow.g,Yellow.b,.9f));
            Panel("Line",crossV,Vector2.zero,new Vector2(2,MapSide),new Color(Yellow.r,Yellow.g,Yellow.b,.9f));
            Label("AREA OF OPERATIONS",root,new Vector2(mapCenter.x-MapSide*.5f+170,-470),new Vector2(340,36),24,MR2FLYFonts.Label).color = Muted;
            var coordinate = Label("HOVER MAP FOR GRID",root,new Vector2(mapCenter.x+MapSide*.5f-260,-470),new Vector2(520,36),18,MR2FLYFonts.Numeric);
            coordinate.alignment = TextAnchor.MiddleRight; coordinate.color = Muted;
            mapInput.SetHover(crossH,crossV,coordinate);

            // ── 右欄：目標識別 → 外觀清單 → 狀態列 → 規則 → 部署按鈕（由上而下，不重疊）
            const float ColumnX = 470, ColumnWidth = 820;
            var selectionTitle = Frame("Appearance Heading",root,new Vector2(ColumnX,362),new Vector2(ColumnWidth,76),Color.clear,Line);
            Corners(selectionTitle.transform,new Vector2(ColumnWidth,76),Yellow);
            Label("目標識別",selectionTitle.transform,new Vector2(-135,0),new Vector2(490,64),42,MR2FLYFonts.Heading);
            var titleCode = Label("TARGET ID",selectionTitle.transform,new Vector2(290,0),new Vector2(180,48),22,MR2FLYFonts.Label);
            titleCode.color = Muted; titleCode.alignment = TextAnchor.MiddleRight;

            const float CardHeight = 110, CardGap = 12;
            float listHeight = CardHeight*4+CardGap*3;
            var scrollObject = new GameObject("Appearance List",typeof(RectTransform),typeof(UnityEngine.UI.ScrollRect));
            scrollObject.transform.SetParent(root,false);
            Place((RectTransform)scrollObject.transform,new Vector2(ColumnX,306-listHeight*.5f),new Vector2(ColumnWidth,listHeight));
            var viewport = Panel("Viewport",scrollObject.transform,Vector2.zero,new Vector2(ColumnWidth,listHeight),Color.white);
            viewport.gameObject.AddComponent<UnityEngine.UI.Mask>().showMaskGraphic = false;
            var content = new GameObject("Content",typeof(RectTransform),typeof(UnityEngine.UI.VerticalLayoutGroup),typeof(UnityEngine.UI.ContentSizeFitter)).GetComponent<RectTransform>();
            content.SetParent(viewport,false);
            content.anchorMin = new Vector2(0,1); content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f,1); content.anchoredPosition = Vector2.zero; content.sizeDelta = Vector2.zero;
            var layout = content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            layout.spacing = CardGap;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            content.GetComponent<UnityEngine.UI.ContentSizeFitter>().verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            var scroll = scrollObject.GetComponent<UnityEngine.UI.ScrollRect>();
            scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false;
            scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 45;
            cards = new MR2FLYTacticalGraphic[appearances.Length];
            cardFeedback = new MR2FLYUIFeedback[appearances.Length];
            float half = ColumnWidth*.5f;
            for (int i=0;i<appearances.Length;i++)
            {
                int index = i;
                var card = Frame("Appearance " + i,content,Vector2.zero,new Vector2(ColumnWidth,CardHeight),Surface,Line);
                Corners(card.transform,new Vector2(ColumnWidth,CardHeight),Line);
                card.raycastTarget = true;
                var element = card.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                element.minHeight = element.preferredHeight = CardHeight;
                cards[i] = card;
                var button = card.gameObject.AddComponent<UnityEngine.UI.Button>();
                button.targetGraphic = card; button.transition = UnityEngine.UI.Selectable.Transition.None;
                button.onClick.AddListener(()=>mission.SelectAppearance(index));
                var glow = Panel("Hover Highlight",card.transform,Vector2.zero,new Vector2(ColumnWidth-6,CardHeight-6),new Color(1,1,1,0));
                cardFeedback[i] = card.gameObject.AddComponent<MR2FLYUIFeedback>();
                cardFeedback[i].Initialize(glow.GetComponent<UnityEngine.UI.Image>(),MR2FLYUISound.Cue.Select,MR2FLYUISound.Cue.CardHover);
                var number = Label((i+1).ToString("00"),card.transform,new Vector2(-half+44,0),new Vector2(42,50),27,MR2FLYFonts.Numeric);
                number.color = Muted; number.gameObject.name = "Number";
                Photo(card.transform,appearances[i].Portrait,new Vector2(-half+142,0),new Vector2(104,CardHeight-4));
                Panel("Portrait Divider",card.transform,new Vector2(-half+198,0),new Vector2(1,CardHeight),Line);
                Label(appearances[i].DisplayName,card.transform,new Vector2(-half+228+260,22),new Vector2(520,46),32,MR2FLYFonts.Heading);
                Label(appearances[i].VisualTraits,card.transform,new Vector2(-half+228+260,-24),new Vector2(520,40),24).color = Muted;
            }

            // 狀態列：方塊燈號＋文字，顏色隨標定結果變化
            var status = Root("Deployment Status",root,new Vector2(ColumnX,-196),new Vector2(ColumnWidth,30));
            statusLight = Panel("Status Light",status,new Vector2(-half+6,0),new Vector2(10,10),Muted).GetComponent<UnityEngine.UI.Image>();
            message = Label("",status,new Vector2(22,0),new Vector2(ColumnWidth-12,30),20);
            SetMessage("在左側地圖點選部署區域");

            var instruction = Frame("Identification Rules",root,new Vector2(ColumnX,-276),new Vector2(ColumnWidth,116),Color.clear,Line);
            Corners(instruction.transform,new Vector2(ColumnWidth,116),Yellow);
            Label("▤",instruction.transform,new Vector2(-half+40,27),new Vector2(44,44),30).color = Muted;
            traits = Label("目視確認",instruction.transform,new Vector2(-half+76+300,27),new Vector2(600,44),30,MR2FLYFonts.Heading);
            var targetIcon = Frame("Target Rule Icon",instruction.transform,new Vector2(-half+40,-26),new Vector2(30,30),Yellow,Color.clear);
            targetIcon.Configure(MR2FLYTacticalGraphic.GraphicShape.Reticle,Yellow,Color.clear);
            Label("目標",instruction.transform,new Vector2(-half+76+60,-26),new Vector2(120,40),24).color = Muted;
            Label("+"+mission.TargetScore,instruction.transform,new Vector2(-half+196+70,-26),new Vector2(140,44),34,MR2FLYFonts.Numeric).color = Yellow;
            Label("⊗",instruction.transform,new Vector2(30,-26),new Vector2(40,44),34).color = Red;
            Label("誤傷／人",instruction.transform,new Vector2(60+75,-26),new Vector2(150,40),24).color = Muted;
            Label("-"+mission.CollateralPenalty,instruction.transform,new Vector2(220+70,-26),new Vector2(140,44),34,MR2FLYFonts.Numeric).color = Red;
            begin = Button("部署",root,new Vector2(ColumnX,-420),new Vector2(ColumnWidth,96),()=>mission.BeginMission(),MR2FLYUISound.Cue.Confirm);
            beginGraphic = (MR2FLYTacticalGraphic)begin.targetGraphic;
            beginCaption = begin.transform.Find("Caption").GetComponent<UnityEngine.UI.Text>();
            beginArrow = begin.transform.Find("Arrow").GetComponent<UnityEngine.UI.Text>();
            SetDeployReady(false);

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
            // 高度／距離刻度沿鏡框弧線排列，會穿過角落面板：登記這些面板讓刻度在其範圍內不畫
            optics.AddKeepOut(dossier.rectTransform);
            optics.AddKeepOut(clock.rectTransform);
            optics.AddKeepOut(hull.rectTransform);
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
            // 狀態圓圈與「標題＋原因」兩行文字視為一組：圓圈中心對齊文字組的垂直中心，文字一律靠左貼齊圓圈右側
            const float StatusRowY = 262, StatusTextLeft = -260, StatusTextWidth = 720;
            float statusTextX = StatusTextLeft+StatusTextWidth*.5f;
            statusRing = Frame("Result Status Ring",sheet.transform,new Vector2(-365,StatusRowY),new Vector2(130,130),Color.clear,White);
            statusRing.Configure(MR2FLYTacticalGraphic.GraphicShape.Area,Color.clear,White,7);
            statusSymbol = Label("",statusRing.transform,Vector2.zero,new Vector2(124,124),80);
            statusSymbol.alignment = TextAnchor.MiddleCenter;
            resultStatus = Label("",sheet.transform,new Vector2(statusTextX,StatusRowY+30),new Vector2(StatusTextWidth,96),80,MR2FLYFonts.Heading);
            resultStatus.alignment = TextAnchor.MiddleLeft;
            summary = Label("",sheet.transform,new Vector2(statusTextX,StatusRowY-48),new Vector2(StatusTextWidth,44),30,MR2FLYFonts.Label); summary.alignment = TextAnchor.MiddleLeft;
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
                cards[i].transform.Find("Number").GetComponent<UnityEngine.UI.Text>().color = i==index ? Yellow : Muted;
            }
            if (cardFeedback != null && index>=0 && index<cardFeedback.Length && Time.timeSinceLevelLoad>.1f) cardFeedback[index].Flash();
        }
        public void ShowRegion(Vector2 uv,bool valid,string text)
        {
            marker.gameObject.SetActive(true);
            markerHome = Vector2.Scale(uv-Vector2.one*.5f,mapRect.rect.size);
            marker.anchoredPosition = markerHome;
            var worldSize = mission.DeploymentMapSize;
            marker.sizeDelta = new Vector2(mapRect.rect.width*mission.DeploymentRadius*2/worldSize.x,mapRect.rect.height*mission.DeploymentRadius*2/worldSize.y);
            Color tint = valid ? Yellow : Red;
            areaGraphic.BorderColor = tint; areaGraphic.color = new Color(tint.r,tint.g,tint.b,.1f);
            markerValid = valid; markerAnimAt = Time.unscaledTime;
            MR2FLYUISound.Play(valid ? MR2FLYUISound.Cue.Select : MR2FLYUISound.Cue.Deny);
            SetDeployReady(valid); SetMessage(text,!valid);
        }
        public void SetMessage(string text,bool warning = false)
        {
            message.text = text;
            Color tint = warning ? Red : deployReady ? Yellow : Muted;
            message.color = warning ? Red : deployReady ? White : Muted;
            statusLight.color = tint;
        }
        /// <summary>部署按鈕：未標定時為暗色提示，標定後轉為黃色主按鈕並閃一下。</summary>
        private void SetDeployReady(bool ready)
        {
            bool changed = ready != deployReady;
            deployReady = ready;
            begin.transition = UnityEngine.UI.Selectable.Transition.None;   // 停用外觀自己畫，不用 Unity 預設的灰階染色
            begin.interactable = ready;
            beginGraphic.canvasRenderer.SetColor(Color.white);   // 清掉先前預設染色殘留的暗色
            beginGraphic.color = ready ? Yellow : Surface;
            beginGraphic.BorderColor = ready ? Yellow : Line;
            beginCaption.text = ready ? "部 署" : "先 在 地 圖 上 標 定 部 署 區 域";
            beginCaption.fontSize = ready ? 38 : 26;
            beginCaption.color = ready ? Ink : Muted;
            beginArrow.gameObject.SetActive(ready);
            if (ready && changed) begin.GetComponent<MR2FLYUIFeedback>().Flash();
        }
        private void Update()
        {
            if (planning == null || !planning.activeSelf || marker == null || !marker.gameObject.activeSelf) return;
            float t = Mathf.Clamp01((Time.unscaledTime-markerAnimAt)/markerAnimSeconds);
            float ease = (1-t)*(1-t);
            if (markerValid)
            {
                marker.localScale = Vector3.one*Mathf.Lerp(1,markerPopScale,ease);
                marker.anchoredPosition = markerHome;
            }
            else
            {
                marker.localScale = Vector3.one;
                marker.anchoredPosition = markerHome+Vector2.right*Mathf.Sin(t*Mathf.PI*6)*markerShakeDistance*ease;
            }
        }
        /// <summary>開場過場期間隱藏部署介面。</summary>
        public void HidePlanning() { planning.SetActive(false); }
        public void EnterFlight(MR2FLYNpcAppearance appearance)
        {
            planning.SetActive(false); flight.SetActive(true);
            flightCamera = mission.Drone.GetComponentInChildren<Camera>();
            flightBody = mission.Drone.GetComponent<Rigidbody>();
            flightCameraData = flightCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            // 飛行畫面不使用後製，HDR 只會白白增加畫面成本；開場過場需要時由過場自行開啟。
            flightCamera.allowHDR = false;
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
            summary.text = success ? "TARGET ELIMINATED" : (failure ?? "TARGET ALIVE").Replace("　","  ·  ");   // 多個原因用間隔點分開，靠左排列時較易讀
            // 英文標籤字型沒有中文字：失敗原因是中文（例如違反軍令）時改用中文字型、改成醒目的紅色
            bool chinese = summary.text.Any(c => c > 0x2E7F);
            summary.font = chinese ? MR2FLYFonts.Heading : MR2FLYFonts.Label;
            summary.color = chinese ? Red : Muted;
            targetValue.text = success ? "+"+mission.TargetScore : "0";
            collateralValue.text = collateral.ToString(); penaltyValue.text = collateral==0 ? "0" : "-"+(collateral*mission.CollateralPenalty);
            elapsedValue.text = FormatTime(elapsed); result.text = score.ToString();
        }
        private static string FormatTime(float elapsed)
        {
            int tenths = Mathf.FloorToInt(Mathf.Max(0,elapsed)*10);
            return $"{tenths/600:00}:{tenths/10%60:00}.{tenths%10}";
        }
        private void Header(Transform parent,string title,string subtitle = null)
        {
            // 標題列全部用介面元件排出（不再使用美術圖），部署與結算共用同一套
            var bar = Root(subtitle == null ? "Result Header" : "Deployment Header",parent,new Vector2(0,482.6f),new Vector2(1920,114.8f));
            if (subtitle != null) title = string.Join(" ",title.ToCharArray());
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
            if (subtitle == null) return;
            float headingEnd = logoEnd+56+heading.preferredWidth;
            Panel("Header Divider",bar,new Vector2(headingEnd+28,0),new Vector2(2,46),new Color(White.r,White.g,White.b,.55f));
            var code = Label(subtitle,bar,new Vector2(headingEnd+56+150,0),new Vector2(300,56),18,MR2FLYFonts.Mono);
            code.color = Muted; code.lineSpacing = .95f;
            // 右側狀態格：六格刻度，最後兩格亮黃，表示「部署準備中」
            for (int i=0;i<6;i++)
                Panel("Status Tick",bar,new Vector2(840+i*14,0),new Vector2(4,14),i>=4 ? Yellow : new Color(Muted.r,Muted.g,Muted.b,.6f));
            Panel("Header Accent",bar,new Vector2(-882,-46),new Vector2(28,3),Yellow);
        }
        private void Location(Transform parent,string text,Vector2 point,float halfSide,int order)
        {
            // 方框標在地點的實際位置，地名放右側；太靠右邊界時改放左側
            bool flip = point.x+86+108>halfSide-8;
            var position = point+new Vector2(flip ? -86 : 86,0);
            var hit = Panel("Location " + text,parent,position,new Vector2(216,56),Color.clear);
            hit.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            var visual = Root("Animated Label",hit,Vector2.zero,new Vector2(216,56));
            float side = flip ? -1 : 1;
            Frame("Location Square",visual,new Vector2(-86*side,0),new Vector2(22,22),Color.clear,White);
            Panel("Location Center",visual,new Vector2(-86*side,0),new Vector2(10,10),White);
            Panel("Location Underline",visual,new Vector2(14*side,-19),new Vector2(174,1),White);
            var name = Label(text,visual,new Vector2(14*side,0),new Vector2(174,44),24,MR2FLYFonts.Heading);
            if (flip) name.alignment = TextAnchor.MiddleRight;
            var outline = name.gameObject.AddComponent<UnityEngine.UI.Outline>();   // 地圖底色不一，地名加描邊
            outline.effectColor = new Color(0,0,0,.85f); outline.effectDistance = new Vector2(1.5f,-1.5f);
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
        private UnityEngine.UI.Button Button(string text,Transform parent,Vector2 position,Vector2 size,UnityEngine.Events.UnityAction action,MR2FLYUISound.Cue cue = MR2FLYUISound.Cue.Confirm)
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
            caption.alignment = TextAnchor.MiddleCenter; caption.color = Ink; caption.gameObject.name = "Caption";
            var arrow = Label("›",graphic.transform,new Vector2(size.x*.5f-50,2),new Vector2(40,size.y),54,MR2FLYFonts.Label);
            arrow.alignment = TextAnchor.MiddleCenter; arrow.color = caption.color; arrow.gameObject.name = "Arrow";
            // 互動回饋：移入微放大＋白色高亮、按下縮小、點擊音效
            var glow = Panel("Hover Highlight",graphic.transform,Vector2.zero,size-Vector2.one*8,new Color(1,1,1,0));
            glow.SetAsFirstSibling();
            button.gameObject.AddComponent<MR2FLYUIFeedback>().Initialize(glow.GetComponent<UnityEngine.UI.Image>(),cue);
            return button;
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
