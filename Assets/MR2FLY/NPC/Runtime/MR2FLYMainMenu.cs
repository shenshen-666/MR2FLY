using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static MR2FLY.NPC.MR2FLYMenuKit;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 遊戲主選單（Operation: Rotor）。右側全息地球、左側標題＋選單，中間是實機無人機模型朝地球飛去。
    /// 選項：任務部署（進入部署畫面）、開始訓練（直接出擊：開場過場 → 操控無人機）、設定、退出遊戲。
    ///
    /// 畫面分三層：
    ///   1. 背景畫布（Screen Space - Camera，選單攝影機 80m 處）：底色、格線、速度線、地球；
    ///   2. 無人機模型（選單攝影機在 6m 處拍攝，蓋在背景畫布前）；
    ///   3. 前景畫布（Overlay）：標題、選單、資訊面板、外框、設定與確認對話框。
    /// 選單期間停用部署攝影機，整個戰場不渲染。
    /// </summary>
    public sealed class MR2FLYMainMenu : MonoBehaviour
    {
        [Header("無人機展示")]
        [Tooltip("無人機模型在畫面上的大小（以 1920x1080 介面參考像素計的最長邊）。")]
        [Range(150,900)] [SerializeField] private float droneScreenSize = 470f;
        [Tooltip("無人機在畫面上的位置（介面參考座標，畫面中心為 0,0）。")]
        [SerializeField] private Vector2 droneScreenPosition = new Vector2(-40,70);
        [Tooltip("機頭朝向：0 = 正對畫面深處（看到機尾），正值往右轉向地球；約 50–65 度呈 3/4 側面。")]
        [Range(-90,90)] [SerializeField] private float droneYaw = 58f;
        [Tooltip("機頭下壓角度（度），呈前傾前進姿態。")]
        [Range(-30,30)] [SerializeField] private float dronePitch = 9f;
        [Tooltip("模型本身前方軸的修正角度（度）；模型機頭方向不對時調整。")]
        [Range(-180,180)] [SerializeField] private float modelYawOffset = 0f;
        [Tooltip("上下漂浮幅度（公尺，相對展示距離 6m）。")]
        [Range(0,.3f)] [SerializeField] private float bobAmount = .07f;
        [Tooltip("左右傾斜擺動的最大角度（度）。")]
        [Range(0,30)] [SerializeField] private float bankAngle = 6f;
        [Tooltip("槳葉轉速（度／秒）。")]
        [Range(0,5000)] [SerializeField] private float rotorSpeed = 2400f;
        [Tooltip("滑鼠視差：滑鼠移動時無人機與地球反向偏移的最大距離（介面參考像素）。")]
        [Range(0,40)] [SerializeField] private float parallax = 14f;
        [Tooltip("主光（暖白）強度。")]
        [Range(0,20)] [SerializeField] private float keyLight = 6f;
        [Tooltip("輪廓光（青色，來自地球方向）強度。")]
        [Range(0,20)] [SerializeField] private float rimLight = 9f;

        [Header("地球")]
        [Tooltip("地球中心位置（介面參考座標）。")]
        [SerializeField] private Vector2 globeCenter = new Vector2(545,10);
        [Tooltip("地球圖形尺寸（含軌道與刻度環；地球半徑約為其 0.31 倍）。")]
        [Range(800,2000)] [SerializeField] private float globeSize = 1400f;

        [Header("動畫與音樂")]
        [Tooltip("第一次進入主選單時，各區塊依序淡入的總秒數。")]
        [Range(0,4)] [SerializeField] private float introSeconds = 1.6f;
        [Tooltip("開始訓練時無人機衝向地球的動畫秒數。")]
        [Range(.3f,3)] [SerializeField] private float launchSeconds = 1.2f;
        [Tooltip("主選單背景音樂的基礎音量（再乘上設定中的音樂音量）。")]
        [Range(0,1)] [SerializeField] private float musicVolume = .45f;
        [Tooltip("選單展示用的圖層編號（只給選單攝影機與展示模型使用，需為空白圖層）。")]
        [Range(8,31)] [SerializeField] private int menuLayer = 31;
        [Tooltip("VR 主選單：玩家站在無人機後方幾公尺（水平距離）。")]
        [Range(1,15)] [SerializeField] private float vrStageBack = 4f;
        [Tooltip("VR 主選單：玩家的視線比無人機高幾公尺（同時保證不低於地面加這個高度）。")]
        [Range(.5f,10)] [SerializeField] private float vrStageHeight = 1.7f;

        /// <summary>下一次載入場景時略過主選單，直接進入部署畫面（結算「重新部署」用）。</summary>
        public static bool SkipNextMenu;

        private struct Item { public RectTransform root, content; public MR2FLYTacticalGraphic frame; public Image bar; public Text number, title, code, arrow; }
        private static readonly string[] Titles = { "任務部署", "開始訓練", "設定", "退出遊戲" };
        private static readonly string[] Codes = { "MISSION DEPLOYMENT", "START TRAINING", "SETTINGS", "EXIT" };
        private static readonly string[] Details =
        {
            "選擇任務，在地圖上標定起飛點。",
            "依目前部署直接出擊。",
            "調整音量與 AI 辨識。",
            "關閉遊戲。",
        };

        private MR2FLYBattlefieldMission mission;
        private GameObject rig, back, front;
        private Camera menuCam;
        private AudioListener listener;
        private AudioSource music;
        private Transform drone;
        private Transform[] rotors;
        private Quaternion[] rotorStart;
        private float droneExtent = 1, rotorAngle;
        private RectTransform droneAnchor, globeRect, calloutRoot, calloutLine, sideIndex;
        private MR2FLYMenuGlobe globe;
        private MR2FLYMenuStreaks streaks;
        private CanvasGroup frontGroup, chromeGroup, titleGroup, listGroup, infoGroup;
        private Item[] items;
        private Text infoCode, infoTitle, infoDetail, infoMission, infoLaunch, infoAi, clockText, sessionText, hintText;
        private CanvasGroup calloutGroup;
        private RawImage noise;
        private Texture2D noiseTexture;
        private Image fade;
        private MR2FLYSettingsPanel settings;
        private MR2FLYConfirmDialog confirm;
        private int selected;
        private bool shown, busy;
        private float shownAt, launch, sessionStart;
        private Vector2 mouseOffset;

        public bool IsShown => shown;

        public void Initialize(MR2FLYBattlefieldMission owner)
        {
            mission = owner;
            sessionStart = Time.unscaledTime;
            BuildRig();
            BuildBackground();
            BuildForeground();
            SetShown(false);
        }

        // ───────────────────────────── 建構 ─────────────────────────────

        private void BuildRig()
        {
            // 展示場景放在戰場正下方遠處；選單攝影機只拍選單圖層，戰場物件不會入鏡
            rig = new GameObject("Main Menu Rig");
            rig.transform.position = new Vector3(0,-4000,0);
            var camObject = new GameObject("Menu Camera",typeof(Camera));
            camObject.transform.SetParent(rig.transform,false);
            menuCam = camObject.GetComponent<Camera>();
            menuCam.clearFlags = CameraClearFlags.SolidColor;
            menuCam.backgroundColor = Background;
            menuCam.cullingMask = (1<<menuLayer)|(1<<5);
            menuCam.fieldOfView = 30; menuCam.nearClipPlane = .1f; menuCam.farClipPlane = 200;
            menuCam.depth = 10; menuCam.allowHDR = false;
            var data = camObject.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (data == null) data = camObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = false; data.renderShadows = false;
            listener = camObject.AddComponent<AudioListener>();
            music = rig.AddComponent<AudioSource>();
            music.clip = MenuMusic(); music.loop = true; music.spatialBlend = 0; music.playOnAwake = false; music.volume = 0;
            music.ignoreListenerPause = true;

            var source = mission.Drone != null ? mission.Drone.BodyVisual : null;
            if (source == null) return;
            // 先複製到停用的暫存物件下：模型上的腳本不會執行 Awake／OnEnable
            var holder = new GameObject("Menu Drone Holder");
            holder.SetActive(false);
            var clone = Instantiate(source.gameObject,holder.transform);
            clone.name = "Menu Drone";
            // 只留模型：腳本、碰撞、剛體、燈光、攝影機、聲音全部移除（腳本先移除，避免相依元件擋住刪除）
            foreach (var c in clone.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(c);
            foreach (var c in clone.GetComponentsInChildren<Component>(true))
                if (c is Collider || c is Rigidbody || c is Light || c is Camera || c is AudioSource || c is AudioListener || c is ParticleSystemRenderer) DestroyImmediate(c);
            foreach (var t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = menuLayer;
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            clone.SetActive(true);
            clone.transform.SetParent(rig.transform,false);
            Destroy(holder);
            drone = clone.transform;
            drone.localPosition = Vector3.zero; drone.localRotation = Quaternion.identity; drone.localScale = Vector3.one;
            // 依原機的槳葉在模型中的相對路徑，找到複製品上對應的槳葉
            var sourceRotors = mission.Drone.Rotors ?? Array.Empty<Transform>();
            rotors = new Transform[sourceRotors.Length]; rotorStart = new Quaternion[sourceRotors.Length];
            for (int i=0;i<sourceRotors.Length;i++)
            {
                if (sourceRotors[i] == null || !sourceRotors[i].IsChildOf(source)) continue;
                rotors[i] = drone;
                foreach (int index in PathOf(sourceRotors[i],source)) rotors[i] = rotors[i].GetChild(index);
                rotorStart[i] = rotors[i].localRotation;
            }
            // 量測模型大小（以模型自身座標，不受世界位置影響）
            var bounds = new Bounds(); bool any = false;
            foreach (var r in clone.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            if (any) droneExtent = Mathf.Max(.01f,Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z)));

            AddLight(rig.transform,"Menu Key Light",new Color(1,.95f,.86f),() => keyLight,new Vector3(-2.2f,2.4f,3.2f));
            AddLight(rig.transform,"Menu Rim Light",Signal,() => rimLight,new Vector3(3.4f,.6f,8.5f));
        }

        private readonly System.Collections.Generic.List<(Light light,Func<float> intensity)> lights = new System.Collections.Generic.List<(Light,Func<float>)>();
        private void AddLight(Transform parent,string name,Color tint,Func<float> intensity,Vector3 position)
        {
            var go = new GameObject(name,typeof(Light));
            go.transform.SetParent(parent,false); go.transform.localPosition = position;
            var light = go.GetComponent<Light>();
            light.type = LightType.Point; light.color = tint; light.range = 14; light.shadows = LightShadows.None;
            light.cullingMask = 1<<menuLayer;
            lights.Add((light,intensity));
        }

        private static int[] PathOf(Transform child,Transform root)
        {
            var path = new System.Collections.Generic.List<int>();
            for (var t = child; t != root; t = t.parent) path.Insert(0,t.GetSiblingIndex());
            return path.ToArray();
        }

        private void BuildBackground()
        {
            back = new GameObject("Menu Background Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            back.layer = 5;
            var canvas = back.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = menuCam; canvas.planeDistance = 80;
            Scale(back.GetComponent<CanvasScaler>());
            var bg = Panel("Backdrop",back.transform,Vector2.zero,Vector2.zero,Background); Stretch(bg.rectTransform);
            var glow = Raw("Globe Glow",back.transform,globeCenter,Vector2.one*globeSize*1.25f,RadialTexture(128,2.2f),Alpha(Signal,.16f));
            var grid = Raw("Grid",back.transform,Vector2.zero,Vector2.zero,GridTexture(),Alpha(White,.045f));
            Stretch(grid.rectTransform); grid.uvRect = new Rect(0,0,1920/80f,1080/80f);
            var streakObject = new GameObject("Speed Streaks",typeof(RectTransform),typeof(MR2FLYMenuStreaks));
            streakObject.transform.SetParent(back.transform,false);
            streaks = streakObject.GetComponent<MR2FLYMenuStreaks>(); Stretch(streaks.rectTransform);
            streaks.color = Signal;
            var globeObject = new GameObject("Holographic Globe",typeof(RectTransform),typeof(MR2FLYMenuGlobe));
            globeObject.transform.SetParent(back.transform,false);
            globe = globeObject.GetComponent<MR2FLYMenuGlobe>();
            globeRect = globe.rectTransform; Place(globeRect,globeCenter,Vector2.one*globeSize);
            globe.color = Signal;
            // 地球上方的網路讀數
            var net = Label("GLOBAL OPERATIONS NETWORK",back.transform,new Vector2(globeCenter.x-420,440),new Vector2(400,30),18,MR2FLYFonts.Mono,TextAnchor.MiddleRight);
            net.color = Alpha(Signal,.8f);
            var nodes = Label("NODES 11  ·  LINKS 13  ·  UPLINK 98.6%",back.transform,new Vector2(globeCenter.x-420,414),new Vector2(400,26),15,MR2FLYFonts.Mono,TextAnchor.MiddleRight);
            nodes.color = Alpha(Muted,.7f);
            // 作戰區標記的引線與標籤（跟著地球自轉移動，轉到背面時淡出）
            calloutRoot = Root("AO Callout",back.transform,Vector2.zero,Vector2.zero);
            calloutGroup = calloutRoot.gameObject.AddComponent<CanvasGroup>();
            calloutLine = Panel("Leader",calloutRoot,Vector2.zero,new Vector2(80,1.5f),Alpha(Yellow,.8f)).rectTransform;
            calloutLine.pivot = new Vector2(0,.5f);
            var box = Frame("Callout Box",calloutRoot,new Vector2(170,80),new Vector2(210,58),Alpha(Background,.75f),Alpha(Yellow,.7f));
            Label("AO-07  //  TARGET ZONE",box.transform,new Vector2(0,10),new Vector2(190,24),15,MR2FLYFonts.Mono,TextAnchor.MiddleCenter).color = Yellow;
            Label("47.00N  096.00E",box.transform,new Vector2(0,-12),new Vector2(190,22),14,MR2FLYFonts.Mono,TextAnchor.MiddleCenter).color = Muted;
        }

        private void BuildForeground()
        {
            var canvas = MR2FLYMenuKit.Canvas("Main Menu Canvas",null,40);
            front = canvas.gameObject;
            frontGroup = front.AddComponent<CanvasGroup>();
            var root = (Transform)canvas.transform;

            // 底片顆粒、掃描線與暗角（參考圖 5 的情報文件質感，強度很低）
            var vignette = Raw("Vignette",root,Vector2.zero,Vector2.zero,VignetteTexture(),Color.white); Stretch(vignette.rectTransform);
            var scan = Raw("Scanlines",root,Vector2.zero,Vector2.zero,ScanlineTexture(),Alpha(Color.black,.22f)); Stretch(scan.rectTransform);
            scan.uvRect = new Rect(0,0,1,1080/3f);
            noiseTexture = NoiseTexture();
            noise = Raw("Grain",root,Vector2.zero,Vector2.zero,noiseTexture,Alpha(White,.014f)); Stretch(noise.rectTransform);
            noise.uvRect = new Rect(0,0,1920/64f,1080/64f);   // 每個雜訊點約 0.5 參考像素，細顆粒

            droneAnchor = Root("Drone Anchor",root,droneScreenPosition,Vector2.one);

            // ── 外框：四角括號、上方系統列、下方時間碼、左側刻度尺
            chromeGroup = Group("Chrome",root);
            var chrome = (Transform)chromeGroup.transform;
            Corners(chrome,new Vector2(1872,1032),Alpha(White,.4f),44);
            var sys = Label("ROTOR-OS  //  TACTICAL FPV SIMULATION",chrome,new Vector2(-640,505),new Vector2(560,26),16,MR2FLYFonts.Mono);
            sys.color = Alpha(Muted,.85f);
            for (int i=0;i<41;i++)
                Panel("Ruler",chrome,new Vector2(-200+i*10,512),new Vector2(1,i%5==0 ? 12 : 6),Alpha(White,i%5==0 ? .35f : .18f));
            Panel("Ruler Index",chrome,new Vector2(0,500),new Vector2(10,3),Yellow);
            clockText = Label("",chrome,new Vector2(560,505),new Vector2(420,26),16,MR2FLYFonts.Mono,TextAnchor.MiddleRight);
            clockText.color = Alpha(Muted,.85f);
            var link = Label("●  LINK SECURE",chrome,new Vector2(850,505),new Vector2(160,26),16,MR2FLYFonts.Mono,TextAnchor.MiddleRight);
            link.color = Signal;
            Panel("Top Rule",chrome,new Vector2(0,486),new Vector2(1800,1),Alpha(White,.1f));
            Panel("Bottom Rule",chrome,new Vector2(0,-478),new Vector2(1800,1),Alpha(White,.1f));
            var build = Label("BUILD "+Application.version+"  ·  SECURE_MODE  ON",chrome,new Vector2(-640,-505),new Vector2(560,26),16,MR2FLYFonts.Mono);
            build.color = Alpha(Muted,.7f);
            Label("SESSION  T+",chrome,new Vector2(560,-505),new Vector2(200,26),16,MR2FLYFonts.Mono,TextAnchor.MiddleRight).color = Alpha(Muted,.7f);
            sessionText = Label("00.00.00.000",chrome,new Vector2(770,-503),new Vector2(220,40),30,MR2FLYFonts.Numeric,TextAnchor.MiddleRight);
            sessionText.color = White;
            for (int i=0;i<41;i++)
                Panel("Side Ruler",chrome,new Vector2(-922,-400+i*20),new Vector2(i%5==0 ? 14 : 7,1),Alpha(White,i%5==0 ? .3f : .15f));
            sideIndex = Panel("Side Index",chrome,new Vector2(-912,0),new Vector2(22,3),Yellow).rectTransform;

            // ── 標題：OPERATION / ROTOR（T 為琥珀色，同開場標題）/ 中文副標
            titleGroup = Group("Title",root);
            var title = (Transform)titleGroup.transform;
            var kicker = Label("O P E R A T I O N",title,new Vector2(-880+280,404),new Vector2(560,40),28,MR2FLYFonts.DisplayLight);   // 左欄所有元素左緣 = -880
            kicker.color = Alpha(White,.85f);
            float x = -880;
            for (int i=0;i<5;i++)
            {
                var glyph = Label("ROTOR"[i].ToString(),title,Vector2.zero,new Vector2(200,190),160,MR2FLYFonts.Display);
                glyph.color = i == 2 ? new Color(.886f,.635f,.231f) : new Color(.93f,.92f,.88f);
                float w = glyph.preferredWidth;
                Place(glyph.rectTransform,new Vector2(x+w*.5f,300),new Vector2(w+4,190));
                glyph.alignment = TextAnchor.MiddleCenter;
                x += w+8;
            }
            Panel("Title Accent",title,new Vector2(-866,206),new Vector2(28,4),Yellow);
            var sub = Label("旋翼行動：FPV 戰術模擬",title,new Vector2(-590,206),new Vector2(500,44),32,MR2FLYFonts.Heading);
            sub.color = White;

            // ── 選單
            listGroup = Group("Menu List",root);
            var list = (Transform)listGroup.transform;
            items = new Item[Titles.Length];
            for (int i=0;i<items.Length;i++) items[i] = MakeItem(list,i,new Vector2(-880+280,90-i*112));
            hintText = Label("↑↓ 選擇　ENTER 確認　ESC 退出",list,new Vector2(-880+280,-372),new Vector2(560,30),18,MR2FLYFonts.Body);
            hintText.color = Alpha(Muted,.75f);

            // ── 右下資訊面板：選取項目說明＋目前部署狀態
            infoGroup = Group("Brief",root);
            var info = (Transform)infoGroup.transform;
            var panelSize = new Vector2(520,220);
            var sheet = Frame("Brief Sheet",info,new Vector2(660,-342),panelSize,Alpha(new Color(.05f,.07f,.085f),.86f),Line);
            Corners(sheet.transform,panelSize,Yellow);
            float left = -panelSize.x*.5f+28, width = panelSize.x-56;
            infoCode = LeftLabel(sheet.transform,left,80,width,15,MR2FLYFonts.Mono);
            infoCode.color = Alpha(Signal,.9f);
            infoTitle = LeftLabel(sheet.transform,left,48,width,28,MR2FLYFonts.Heading);
            infoDetail = LeftLabel(sheet.transform,left,14,width,19,MR2FLYFonts.Body);
            infoDetail.color = Muted;
            Panel("Brief Rule",sheet.transform,new Vector2(0,-12),new Vector2(width,1),Alpha(Line,.6f));
            infoMission = StatusRow(sheet.transform,left,"任務",-38);
            infoLaunch = StatusRow(sheet.transform,left,"起飛點",-64);
            infoAi = StatusRow(sheet.transform,left,"AI 辨識",-90);

            settings = MR2FLYSettingsPanel.Create(root);
            confirm = MR2FLYConfirmDialog.Create(root);
            fade = Panel("Fade",root,Vector2.zero,Vector2.zero,Color.black); Stretch(fade.rectTransform);
            MR2FLYVR.RegisterFade(fade);   // VR：黑幕要遮住整個視野
            fade.raycastTarget = false;
            Select(0,false);
        }

        private Item MakeItem(Transform parent,int index,Vector2 position)
        {
            var size = new Vector2(560,96);
            var item = new Item();
            var frame = Frame(Titles[index],parent,position,size,Color.clear,Color.clear);
            frame.raycastTarget = true;
            item.frame = frame; item.root = frame.rectTransform;
            var button = frame.gameObject.AddComponent<Button>();
            button.targetGraphic = frame; button.transition = Selectable.Transition.None;
            var nav = button.navigation; nav.mode = Navigation.Mode.None; button.navigation = nav;
            button.onClick.AddListener(() => { if (CanInteract) Activate(index); });
            frame.gameObject.AddComponent<MR2FLYHoverRelay>().Entered = () => { if (CanInteract) Select(index,false); };   // 移入音效由 MR2FLYUIFeedback 播放
            frame.gameObject.AddComponent<MR2FLYUIFeedback>().Initialize(null,index == 3 ? MR2FLYUISound.Cue.Select : MR2FLYUISound.Cue.Confirm,MR2FLYUISound.Cue.CardHover);
            Panel("Divider",frame.transform,new Vector2(0,-size.y*.5f),new Vector2(size.x,1),Alpha(Line,.45f));
            item.bar = Panel("Select Bar",frame.transform,new Vector2(-size.x*.5f+2,0),new Vector2(4,size.y-16),Yellow);
            item.content = Root("Content",frame.transform,Vector2.zero,size);
            item.number = Label((index+1).ToString("00"),item.content,new Vector2(-size.x*.5f+46,0),new Vector2(60,50),30,MR2FLYFonts.Numeric);
            item.title = Label(Titles[index],item.content,new Vector2(-size.x*.5f+100+170,10),new Vector2(340,56),44,MR2FLYFonts.Heading);
            item.code = Label(Codes[index],item.content,new Vector2(-size.x*.5f+100+170,-28),new Vector2(340,24),17,MR2FLYFonts.Label);
            item.arrow = Label("›",item.content,new Vector2(size.x*.5f-40,4),new Vector2(40,80),64,MR2FLYFonts.Label,TextAnchor.MiddleCenter);
            return item;
        }

        // 狀態列：標籤欄寬 110，數值欄緊接其後，兩欄各自左對齊
        private Text StatusRow(Transform parent,float left,string name,float y)
        {
            LeftLabel(parent,left,y,110,17,MR2FLYFonts.Body,name).color = Alpha(Muted,.85f);
            return LeftLabel(parent,left+110,y,300,17,MR2FLYFonts.Body);
        }

        private static Text LeftLabel(Transform parent,float left,float y,float width,int size,Font face,string text = "")
            => Label(text,parent,new Vector2(left+width*.5f,y),new Vector2(width,size+12),size,face);

        private static CanvasGroup Group(string name,Transform parent)
        {
            var go = new GameObject(name,typeof(RectTransform),typeof(CanvasGroup));
            go.transform.SetParent(parent,false); Stretch((RectTransform)go.transform);
            return go.GetComponent<CanvasGroup>();
        }

        private static RawImage Raw(string name,Transform parent,Vector2 position,Vector2 size,Texture texture,Color tint)
        {
            var image = new GameObject(name,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent,false); Place(image.rectTransform,position,size);
            image.texture = texture; image.color = tint; image.raycastTarget = false;
            return image;
        }

        // ───────────────────────────── 顯示／離開 ─────────────────────────────

        /// <summary>顯示主選單。first = 遊戲剛開啟（黑幕淡入、各區塊依序出現）；false = 從部署畫面返回（快速淡入）。</summary>
        public void Show(bool first)
        {
            mission.UI.HidePlanning();
            if (mission.BriefingCamera != null) mission.BriefingCamera.gameObject.SetActive(false);
            SetShown(true);
            if (MR2FLYVR.Active) PlaceVRStage();
            busy = false; launch = 0;
            streaks.Boost = 1; globe.SpinBoost = 1;
            shownAt = Time.unscaledTime - (first ? 0 : introSeconds);
            fade.color = first ? Color.black : new Color(0,0,0,0);
            frontGroup.alpha = first ? 1 : 0;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (!music.isPlaying) music.Play();
            RefreshInfo();
            StartCoroutine(first ? FadeFrom(Color.black,.9f) : FrontIn(.3f));
        }

        private void SetShown(bool value)
        {
            shown = value;
            rig.SetActive(value);
            back.SetActive(value && !MR2FLYVR.Active);   // VR：不要深色背景牆，直接看見當下的戰場
            front.SetActive(value);
            listener.enabled = value;
        }

        /// <summary>
        /// VR 主選單：玩家站在實際戰場、無人機後上方，看著停在起飛點的真實無人機；選單選項浮在前方空中。
        /// 選單鏡頭改拍整個世界（電腦版仍是遠方展示台＋全息地球），複製的展示用無人機不顯示。
        /// </summary>
        private void PlaceVRStage()
        {
            var source = mission.Drone != null ? mission.Drone.transform : null;
            if (source == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(source.forward,Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 eye = source.position-forward*vrStageBack+Vector3.up*vrStageHeight;
            var ground = mission.BattlefieldTerrain;
            if (ground != null) eye.y = Mathf.Max(eye.y,ground.SampleHeight(eye)+ground.transform.position.y+vrStageHeight);
            rig.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(forward,Vector3.up));
            menuCam.transform.localPosition = Vector3.zero; menuCam.transform.localRotation = Quaternion.identity;
            menuCam.cullingMask = ~(1<<menuLayer);
            menuCam.clearFlags = CameraClearFlags.Skybox;
            menuCam.farClipPlane = 900;
            if (drone != null) drone.gameObject.SetActive(false);
        }

        private IEnumerator FadeFrom(Color from,float seconds)
        {
            for (float t=0;t<seconds;t+=Time.unscaledDeltaTime)
            {
                fade.color = Color.Lerp(from,Alpha(from,0),t/seconds);
                yield return null;
            }
            fade.color = Alpha(from,0);
        }

        private IEnumerator FrontIn(float seconds)
        {
            for (float t=0;t<seconds;t+=Time.unscaledDeltaTime) { frontGroup.alpha = t/seconds; yield return null; }
            frontGroup.alpha = 1;
        }

        private bool CanInteract => shown && !busy && !settings.IsOpen && !confirm.IsOpen;

        private void Activate(int index)
        {
            Select(index,false);
            switch (index)
            {
                case 0: StartCoroutine(ToDeployment()); break;
                case 1: StartCoroutine(StartTraining()); break;
                case 2: settings.Open(() => RefreshInfo()); break;
                case 3: confirm.Ask("退出遊戲","確定要結束遊戲？","退出",() => StartCoroutine(QuitGame())); break;
            }
        }

        // 任務部署：部署畫面先出現在選單下層，選單前景淡出後關閉選單
        private IEnumerator ToDeployment()
        {
            busy = true;
            mission.ShowDeployment();
            const float Seconds = .35f;
            for (float t=0;t<Seconds;t+=Time.unscaledDeltaTime) { frontGroup.alpha = 1-t/Seconds; yield return null; }
            Leave();
        }

        // 開始訓練：無人機加速衝向地球、速度線拉長、閃白轉黑，接著由任務接手（開場過場 → 飛行）
        private IEnumerator StartTraining()
        {
            busy = true;
            MR2FLYUISound.Play(MR2FLYUISound.Cue.Confirm);
            for (float t=0;t<launchSeconds;t+=Time.unscaledDeltaTime)
            {
                launch = t/launchSeconds;
                float e = launch*launch;
                streaks.Boost = 1+e*7; globe.SpinBoost = 1+e*6;
                frontGroup.alpha = 1-Mathf.Clamp01(launch*1.6f);
                float flash = Mathf.Clamp01((launch-.72f)/.28f);
                fade.color = new Color(1,1,1,flash*.85f);
                yield return null;
            }
            frontGroup.alpha = 1;
            for (float t=0;t<.3f;t+=Time.unscaledDeltaTime) { fade.color = Color.Lerp(new Color(1,1,1,.85f),Color.black,t/.3f); yield return null; }
            fade.color = Color.black;
            yield return null;
            Leave();
            if (!mission.QuickStart(out string problem))
            {
                // 無法自動出擊：改進入部署畫面並顯示原因，讓玩家手動選擇
                mission.ShowDeployment();
                mission.UI.SetMessage((problem ?? "無法出擊")+" · 請手動部署",true);
            }
        }

        private IEnumerator QuitGame()
        {
            busy = true;
            for (float t=0;t<.45f;t+=Time.unscaledDeltaTime)
            {
                fade.color = new Color(0,0,0,t/.45f);
                music.volume = Mathf.Lerp(music.volume,0,t/.45f);
                yield return null;
            }
            fade.color = Color.black;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Leave()
        {
            music.Stop();
            SetShown(false);
            busy = false;
            frontGroup.alpha = 1;
        }

        // ───────────────────────────── 每幀 ─────────────────────────────

        private void Select(int index,bool sound)
        {
            index = (index+items.Length)%items.Length;
            if (sound && index != selected) MR2FLYUISound.Play(MR2FLYUISound.Cue.CardHover);
            selected = index;
            RefreshInfo();
        }

        private void RefreshInfo()
        {
            if (infoTitle == null) return;
            infoCode.text = $"BRIEF  //  {selected+1:00}";
            infoTitle.text = Titles[selected];
            infoDetail.text = Details[selected];
            var op = mission.SelectedOperation;
            infoMission.text = op != null ? op.title+"　"+op.codename : "—";
            infoLaunch.text = mission.RegionSelected ? "已標定" : "自動選擇";
            infoLaunch.color = mission.RegionSelected ? Yellow : White;
            infoAi.text = MR2FLYGameSettings.AiRecognition ? "開啟" : "關閉";
            infoAi.color = MR2FLYGameSettings.AiRecognition ? Signal : Red;
        }

        private void Update()
        {
            if (!shown)
            {
                // 部署畫面按 Esc 返回主選單
                var kb = Keyboard.current;
                if (mission != null && mission.UI != null && mission.UI.PlanningVisible && !mission.IsActive && !mission.HasResult
                    && kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    MR2FLYUISound.Play(MR2FLYUISound.Cue.Select);
                    mission.BackToMenu();
                }
                return;
            }

            music.volume = Mathf.MoveTowards(music.volume,busy && launch>0 ? 0 : musicVolume*MR2FLYGameSettings.MusicVolume,Time.unscaledDeltaTime*.6f);
            foreach (var (light,intensity) in lights) light.intensity = intensity();
            Animate();
            if (CanInteract && settings.ClosedFrame != Time.frameCount && confirm.ClosedFrame != Time.frameCount) HandleInput();
            if (settings.IsOpen || confirm.IsOpen) RefreshInfo();
        }

        private void HandleInput()
        {
            var k = Keyboard.current; var pad = Gamepad.current;
            if (k == null && pad == null) return;
            bool up = MR2FLYMenuInput.Up;   // 方向鍵／WASD／十字鍵／左搖桿，按住會以固定間隔連續移動
            bool down = MR2FLYMenuInput.Down || (k != null && k.tabKey.wasPressedThisFrame);
            bool enter = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            bool back = (k != null && k.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (up) Select(selected-1,true);
            if (down) Select(selected+1,true);
            if (enter) { MR2FLYUISound.Play(selected == 3 ? MR2FLYUISound.Cue.Select : MR2FLYUISound.Cue.Confirm); Activate(selected); return; }
            if (back) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Select); Activate(3); return; }
            if (k != null)
            {
                Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4 };
                for (int i=0;i<keys.Length;i++)
                    if (k[keys[i]].wasPressedThisFrame) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Confirm); Activate(i); return; }
            }
        }

        private void Animate()
        {
            float now = Time.unscaledTime, age = now-shownAt;
            float dt = Time.unscaledDeltaTime, blend = 1-Mathf.Exp(-12*dt);

            // 依序淡入：外框 → 標題 → 選單 → 資訊面板
            Stagger(chromeGroup,age,0,.5f,0);
            Stagger(titleGroup,age,.15f,.6f,-30);
            Stagger(listGroup,age,.35f,.6f,-30);
            Stagger(infoGroup,age,.6f,.6f,30);

            // 選單項目：選取者黃色細條＋淡黃底＋文字右移＋箭頭
            for (int i=0;i<items.Length;i++)
            {
                bool on = i == selected;
                var it = items[i];
                it.content.anchoredPosition = Vector2.Lerp(it.content.anchoredPosition,new Vector2(on ? 16 : 0,0),blend);
                it.frame.color = Color.Lerp(it.frame.color,on ? Alpha(Yellow,.05f) : Color.clear,blend);
                it.frame.BorderColor = Color.Lerp(it.frame.BorderColor,on ? Alpha(Yellow,.55f) : Color.clear,blend);
                it.bar.color = Color.Lerp(it.bar.color,on ? Yellow : Alpha(Yellow,0),blend);
                it.number.color = Color.Lerp(it.number.color,on ? Yellow : Alpha(Muted,.7f),blend);
                it.title.color = Color.Lerp(it.title.color,on ? White : Alpha(White,.62f),blend);
                it.code.color = Color.Lerp(it.code.color,on ? Alpha(Yellow,.9f) : Alpha(Muted,.6f),blend);
                it.arrow.color = Color.Lerp(it.arrow.color,on ? Yellow : Alpha(Yellow,0),blend);
            }
            if (sideIndex != null)
                sideIndex.anchoredPosition = Vector2.Lerp(sideIndex.anchoredPosition,new Vector2(-912,items[selected].root.anchoredPosition.y),blend);

            // 時鐘與工作階段時間碼
            clockText.text = "UTC  "+DateTime.UtcNow.ToString("yyyy-MM-dd  HH:mm:ss");
            float session = now-sessionStart;
            sessionText.text = $"{(int)(session/3600):00}.{(int)(session/60)%60:00}.{(int)session%60:00}.{(int)(session*1000)%1000:000}";
            noise.uvRect = new Rect(UnityEngine.Random.value,UnityEngine.Random.value,noise.uvRect.width,noise.uvRect.height);

            // 滑鼠視差
            Vector2 mouse = Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(Screen.width,Screen.height)*.5f;
            Vector2 target = new Vector2(mouse.x/Mathf.Max(1,Screen.width)-.5f,mouse.y/Mathf.Max(1,Screen.height)-.5f)*2*parallax;
            if (MR2FLYVR.Active) target = Vector2.zero;   // VR 沒有滑鼠，視差由玩家實際轉頭產生
            mouseOffset = Vector2.Lerp(mouseOffset,target,1-Mathf.Exp(-3*dt));
            globeRect.anchoredPosition = globeCenter-mouseOffset*.6f;
            droneAnchor.anchoredPosition = droneScreenPosition+mouseOffset;

            // 速度線消失點＝地球中心
            streaks.VanishingPoint = globeRect.anchoredPosition;
            streaks.StartRadius = globe.Radius*1.04f;

            // 作戰區引線
            float vis = globe.MarkerVisibility*Mathf.Clamp01((age-1)/.6f);
            calloutGroup.alpha = vis;
            Vector2 marker = globeRect.anchoredPosition+globe.MarkerPosition;
            calloutRoot.anchoredPosition = marker;
            Vector2 boxEdge = new Vector2(65,80);
            calloutLine.sizeDelta = new Vector2(boxEdge.magnitude-12,1.5f);
            calloutLine.anchoredPosition = boxEdge.normalized*12;
            calloutLine.localRotation = Quaternion.Euler(0,0,Mathf.Atan2(boxEdge.y,boxEdge.x)*Mathf.Rad2Deg);

            AnimateDrone(now,dt);
        }

        private static void Stagger(CanvasGroup group,float age,float delay,float seconds,float slide)
        {
            float t = Mathf.Clamp01((age-delay)/seconds);
            float e = 1-(1-t)*(1-t)*(1-t);
            group.alpha = e;
            ((RectTransform)group.transform).anchoredPosition = new Vector2(slide*(1-e),0);
        }

        private void AnimateDrone(float now,float dt)
        {
            if (drone == null || menuCam == null || !drone.gameObject.activeSelf) return;
            const float Distance = 6f;
            var cam = menuCam.transform;
            float scale = front.GetComponent<Canvas>().scaleFactor;
            Vector3 home, earth;
            if (MR2FLYVR.Active)
            {
                // VR：介面已是 3D 空間面板（MR2FLYVRPresenter），玩家站在選單鏡頭的位置；
                // 沿「眼睛→面板上的無人機錨點／背景牆上的地球」方向，把真實 3D 無人機放在 6 公尺處，雙眼看得出立體深度
                home = cam.position+(droneAnchor.position-cam.position).normalized*Distance;
                earth = cam.position+(globeRect.position-cam.position).normalized*60;
            }
            else
            {
                Vector2 droneScreen = RectTransformUtility.WorldToScreenPoint(null,droneAnchor.position);
                Vector2 globeScreen = RectTransformUtility.WorldToScreenPoint(menuCam,globeRect.position);
                home = menuCam.ScreenToWorldPoint(new Vector3(droneScreen.x,droneScreen.y,Distance));
                earth = menuCam.ScreenToWorldPoint(new Vector3(globeScreen.x,globeScreen.y,60));
            }

            // 漂浮：上下慢波＋輕微左右
            Vector3 bob = cam.up*Mathf.Sin(now*1.3f)*bobAmount+cam.right*Mathf.Sin(now*.7f)*bobAmount*.5f;
            float e = launch*launch*launch;
            drone.position = Vector3.Lerp(home+bob,earth,e);

            // 姿態：機頭朝地球方向的 3/4 側面、前傾、緩慢左右傾斜；衝刺時轉成正對地球
            Quaternion cruise = Quaternion.LookRotation(Quaternion.AngleAxis(droneYaw,cam.up)*cam.forward,cam.up)
                                * Quaternion.Euler(dronePitch,0,Mathf.Sin(now*.9f)*bankAngle);
            Quaternion dive = Quaternion.LookRotation(earth-home,cam.up)*Quaternion.Euler(dronePitch+10,0,0);
            drone.rotation = Quaternion.Slerp(cruise,dive,Mathf.SmoothStep(0,1,Mathf.Clamp01(launch*2.5f)))*Quaternion.Euler(0,modelYawOffset,0);

            // 大小：讓模型最長邊在畫面上約為 droneScreenSize 參考像素
            float worldPerPixel = MR2FLYVR.Active ? MR2FLYVR.PanelWorldPerUnit(Distance)/Mathf.Max(.01f,scale)
                : 2*Distance*Mathf.Tan(menuCam.fieldOfView*.5f*Mathf.Deg2Rad)/Mathf.Max(1,Screen.height);
            drone.localScale = Vector3.one*(droneScreenSize*scale*worldPerPixel/droneExtent);

            rotorAngle += rotorSpeed*(1+launch*.8f)*dt;
            for (int i=0;i<rotors.Length;i++)
                if (rotors[i] != null)
                    rotors[i].localRotation = Quaternion.AngleAxis((i%2==0 ? 1f : -1f)*rotorAngle,Vector3.up)*rotorStart[i];
        }

        private void OnDestroy()
        {
            if (rig != null) Destroy(rig);
            if (back != null) Destroy(back);
            if (noiseTexture != null) Destroy(noiseTexture);
        }

        // ───────────────────────────── 程式產生的貼圖與音樂 ─────────────────────────────

        private static Texture2D RadialTexture(int size,float power)
        {
            var tex = new Texture2D(size,size,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            for (int y=0;y<size;y++)
                for (int x=0;x<size;x++)
                {
                    float d = Vector2.Distance(new Vector2(x+.5f,y+.5f),Vector2.one*size*.5f)/(size*.5f);
                    tex.SetPixel(x,y,new Color(1,1,1,Mathf.Pow(Mathf.Clamp01(1-d),power)));
                }
            tex.Apply();
            return tex;
        }

        private static Texture2D VignetteTexture()
        {
            const int Size = 128;
            var tex = new Texture2D(Size,Size,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            for (int y=0;y<Size;y++)
                for (int x=0;x<Size;x++)
                {
                    Vector2 p = new Vector2((x+.5f)/Size-.5f,(y+.5f)/Size-.5f)*2;
                    float d = Mathf.Clamp01((new Vector2(p.x*.85f,p.y).magnitude-.55f)/.75f);
                    tex.SetPixel(x,y,new Color(0,0,0,d*d*.75f));
                }
            tex.Apply();
            return tex;
        }

        private static Texture2D GridTexture()
        {
            const int Size = 64;
            var tex = new Texture2D(Size,Size,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Repeat };
            for (int y=0;y<Size;y++)
                for (int x=0;x<Size;x++)
                {
                    bool line = x == 0 || y == 0;
                    bool dot = (x == Size/2 && y == Size/2);
                    tex.SetPixel(x,y,new Color(1,1,1,line ? 1 : dot ? .8f : 0));
                }
            tex.Apply();
            return tex;
        }

        private static Texture2D ScanlineTexture()
        {
            var tex = new Texture2D(1,4,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            for (int y=0;y<4;y++) tex.SetPixel(0,y,new Color(1,1,1,y == 0 ? 1 : 0));
            tex.Apply();
            return tex;
        }

        private static Texture2D NoiseTexture()
        {
            const int Size = 128;
            var tex = new Texture2D(Size,Size,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var random = new System.Random(11);
            for (int y=0;y<Size;y++)
                for (int x=0;x<Size;x++) tex.SetPixel(x,y,new Color(1,1,1,(float)random.NextDouble()));
            tex.Apply();
            return tex;
        }

        private static AudioClip menuMusic;
        /// <summary>
        /// 主選單背景音樂（程式合成，16 秒無縫循環）：低音持續音＋小調和聲緩慢起伏＋每 4 秒一次雷達回聲。
        /// 所有頻率與起伏週期都整除 16 秒，循環接縫不會有爆音。
        /// </summary>
        private static AudioClip MenuMusic()
        {
            if (menuMusic != null) return menuMusic;
            const int Rate = 22050; const float Length = 16f;
            int n = (int)(Rate*Length);
            var data = new float[n];
            float Tri(float phase) => 1-4*Mathf.Abs(Mathf.Repeat(phase+.25f,1)-.5f);
            float[] chord = { 220f, 261.625f, 329.625f, 392f };
            for (int i=0;i<n;i++)
            {
                float t = (float)i/Rate;
                float swell = .5f-.5f*Mathf.Cos(t/Length*2*Mathf.PI*2);              // 8 秒一次起伏
                float bass = Mathf.Sin(2*Mathf.PI*55*t)*.32f+Mathf.Sin(2*Mathf.PI*82.5f*t)*.14f;
                bass *= .75f+.25f*Mathf.Sin(2*Mathf.PI*t/Length*4);
                float pad = 0;
                for (int c=0;c<chord.Length;c++)
                {
                    float detune = chord[c]+(c%2==0 ? .0625f : -.0625f);            // 輕微走音產生合唱感（仍整除 16 秒）
                    pad += (Tri(chord[c]*t)+Tri(detune*t))*.5f*(c == 3 ? swell : 1-swell*.5f);
                }
                pad *= .055f;
                float beat = Mathf.Repeat(t,4f);
                float ping = Mathf.Sin(2*Mathf.PI*1320*t)*Mathf.Exp(-beat*9)*.12f+Mathf.Sin(2*Mathf.PI*1760*t)*Mathf.Exp(-Mathf.Max(0,beat-.18f)*12)*(beat>.18f ? .05f : 0);
                float thump = Mathf.Sin(2*Mathf.PI*(48+40*Mathf.Exp(-Mathf.Repeat(t,2f)*30))*t)*Mathf.Exp(-Mathf.Repeat(t,2f)*7)*.18f;
                data[i] = Mathf.Clamp((bass+pad+ping+thump)*.8f,-1,1);
            }
            menuMusic = AudioClip.Create("Rotor Menu Ambience",n,1,Rate,false);
            menuMusic.SetData(data,0);
            return menuMusic;
        }
    }
}
