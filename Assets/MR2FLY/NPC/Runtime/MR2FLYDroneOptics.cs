using System.Collections.Generic;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 無人機光學視覺：鏡頭覆蓋（暗角、掃描線、淡藍色調）、左右刻度尺（左：離地高度，右：準心測距）、
    /// 中央固定掃描圓環（AI 感測鏡頭的拍攝範圍），以及 AI 視覺辨識出的人形框與名牌。
    /// 名牌資料全部來自影像辨識（距離、姿勢、移動），不讀取人物物件，因此不會透露目標也無法透視。
    /// </summary>
    public sealed class MR2FLYDroneOptics : MonoBehaviour
    {
        [Header("鏡頭覆蓋")]
        [Tooltip("邊緣暗角與左右刻度的半徑，以畫面高度為單位。")]
        [Range(.5f,1.2f)] [SerializeField] private float lensRadius = .84f;
        [Tooltip("整體淡藍色調的透明度；0 為不染色。")]
        [Range(0,.4f)] [SerializeField] private float tintAlpha = .02f;
        [Tooltip("橫向掃描線的強度；0 為關閉。")]
        [Range(0,.3f)] [SerializeField] private float scanlineStrength = .06f;
        [Header("AI 辨識名牌")]
        [Tooltip("同時最多顯示幾個名牌；超過時優先顯示離圓心最近的人。")]
        [Range(1,12)] [SerializeField] private int maxTags = 6;

        private static readonly Color Cyan = new Color(.62f,.85f,1f,1);
        private static readonly Color LensTint = new Color(.86f,.88f,.84f,1);
        private static readonly Color Orange = new Color(.86f,.42f,.2f,1);
        private static readonly Color TargetGreen = new Color(.2f,1f,.3f,1);
        private const float LadderMetersPerPixel = .5f;
        private const int LadderTicks = 12;

        private MR2FLYBattlefieldMission mission;
        private Font font;
        private Canvas canvas;
        private Camera view;
        private Material lens;
        private RectTransform root;
        private Ladder altitude, range;
        private TagView[] tags;
        private MR2FLYAiVision vision;
        private readonly RaycastHit[] hits = new RaycastHit[24];
        private readonly List<KeyValuePair<AiVisionTrack,float>> visible = new List<KeyValuePair<AiVisionTrack,float>>();
        private readonly List<Rect> keepOut = new List<Rect>();
        private const float KeepOutPadding = 14f;

        /// <summary>登記不可被刻度蓋住的 HUD 面板（需與光學層同一個父節點、置中錨點）。</summary>
        public void AddKeepOut(RectTransform panel)
        {
            Vector2 size = panel.sizeDelta+Vector2.one*KeepOutPadding*2;
            keepOut.Add(new Rect(panel.anchoredPosition-size*.5f,size));
        }
        private bool Blocked(Rect footprint)
        {
            foreach (var area in keepOut) if (area.Overlaps(footprint)) return true;
            return false;
        }

        private sealed class TagView { public RectTransform frame; public RectTransform[] edges; public UnityEngine.UI.Text status; }

        /// <summary>目前已確認、正在顯示名牌的人數（供驗證使用）。</summary>
        public int VisibleTagCount { get; private set; }
        /// <summary>AI 視覺追蹤器。</summary>
        public MR2FLYAiVision Vision => vision;
        private MR2FLYTacticalGraphic scanRing;
        private UnityEngine.UI.Text aiOffLabel;
        private bool? ringAiState;
        /// <summary>第 i 個顯示中名牌的人形框（畫面中心為原點的 1080p 畫布座標）。</summary>
        public Rect TagFrame(int i) => new Rect(tags[i].frame.anchoredPosition-tags[i].frame.sizeDelta*.5f,tags[i].frame.sizeDelta);
        /// <summary>第 i 個顯示中名牌的文字。</summary>
        public string TagText(int i) => tags[i].status.text;
        /// <summary>第 i 個顯示中名牌的框色是否為任務目標的螢光綠。</summary>
        public bool TagIsTarget(int i) => tags[i].edges[0].GetComponent<UnityEngine.UI.Image>().color == TargetGreen;

        private sealed class Ladder
        {
            public RectTransform[] ticks; public UnityEngine.UI.Text[] labels; public UnityEngine.UI.Text readout; public float side;
        }

        public void Build(RectTransform flight,Font chineseFont,MR2FLYBattlefieldMission owner)
        {
            mission = owner; font = chineseFont;
            canvas = flight.GetComponentInParent<Canvas>();
            root = Node("Drone Optics",flight,Vector2.zero,new Vector2(1920,1080));
            root.SetAsFirstSibling();

            var overlay = new GameObject("Drone Lens",typeof(RectTransform),typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
            overlay.transform.SetParent(root,false);
            overlay.rectTransform.anchorMin = Vector2.zero; overlay.rectTransform.anchorMax = Vector2.one;
            overlay.rectTransform.offsetMin = new Vector2(-2000,-2000); overlay.rectTransform.offsetMax = new Vector2(2000,2000);
            overlay.raycastTarget = false;
            lens = new Material(Resources.Load<Shader>("MR2FLY/UI/DroneLens"));
            overlay.material = lens;

            // 中央固定圓環代表 AI 感測鏡頭的拍攝範圍，與會移動的俯衝準星分開。
            vision = gameObject.AddComponent<MR2FLYAiVision>();
            float scanCircleRadius = vision.SensorRadius;
            var ring = Graphic("Lens Center Ring",root,Vector2.zero,Vector2.one*scanCircleRadius*2);
            ring.Configure(MR2FLYTacticalGraphic.GraphicShape.Area,Color.clear,new Color(Cyan.r,Cyan.g,Cyan.b,.35f),1);
            scanRing = ring;
            // AI 辨識關閉時圓圈仍保留（轉灰），下方標示「AI 辨識關閉」
            aiOffLabel = Text("AI 辨識關閉",root,new Vector2(0,-scanCircleRadius-18),new Vector2(200,24),16,TextAnchor.MiddleCenter);
            aiOffLabel.color = new Color(1,1,1,.55f);
            aiOffLabel.gameObject.SetActive(false);
            for (int i=0;i<4;i++)
            {
                float a = (45+i*90)*Mathf.Deg2Rad;
                Box("Ring Dot",root,new Vector2(Mathf.Cos(a),Mathf.Sin(a))*scanCircleRadius,new Vector2(4,4),new Color(1,1,1,.8f));
            }
            Box("Center Dot",root,Vector2.zero,new Vector2(3,3),new Color(1,1,1,.7f));

            altitude = BuildLadder("Altitude Ladder",-1,"高度");
            range = BuildLadder("Range Ladder",1,"測距");

            tags = new TagView[maxTags];
            for (int i=0;i<maxTags;i++)
            {
                var tagView = new TagView();
                // 人形框：四邊細線。
                tagView.frame = Node("Detect Frame",root,Vector2.zero,new Vector2(40,80));
                tagView.edges = new RectTransform[4];
                for (int e=0;e<4;e++) tagView.edges[e] = Box("Frame Edge",tagView.frame,Vector2.zero,Vector2.one,Orange);
                // 框上方只顯示狀態（移動中／靜止）。
                tagView.status = Text("",tagView.frame,Vector2.zero,new Vector2(120,24),17,TextAnchor.LowerCenter);
                tags[i] = tagView;
            }
            HideScan();
        }

        public void Begin(Camera flightCamera)
        {
            view = flightCamera;
            vision.Begin(flightCamera,mission.SelectedAppearance);
            lens.SetFloat("_LensRadius",lensRadius);
            lens.SetFloat("_TintAlpha",tintAlpha);
            lens.SetFloat("_ScanStrength",scanlineStrength);
            lens.SetColor("_Tint",LensTint);   // 中性灰綠，不讓畫面偏藍
            HideScan();
        }

        /// <param name="reticle">俯衝準星在 1080p 畫布上相對畫面中心的位置。</param>
        public void Tick(Vector2 reticle)
        {
            if (view == null || mission == null) return;
            float scale = canvas != null ? canvas.scaleFactor : 1;
            Vector2 center = view.pixelRect.center;   // 第一人稱畫面只佔左側時，以其中心為準

            var drone = mission.Drone.transform;
            var terrain = Terrain.activeTerrain;
            float agl = terrain != null ? drone.position.y-(terrain.SampleHeight(drone.position)+terrain.transform.position.y) : drone.position.y;
            UpdateLadder(altitude,Mathf.Max(0,agl),Mathf.Max(0,agl).ToString("0")+" m");
            var aimRay = view.ScreenPointToRay(center+reticle*scale);
            bool ranged = NearestHit(aimRay,1500,out var aimHit);
            UpdateLadder(range,ranged ? aimHit.distance : 0,ranged ? aimHit.distance.ToString("0")+" m" : "---");

            // 設定中關閉 AI 辨識：不掃描、不畫人形框，也收起感測範圍圈（飛行中切換立即生效）
            bool aiOn = MR2FLYGameSettings.AiRecognition;
            if (scanRing != null && ringAiState != aiOn)
            {
                ringAiState = aiOn;
                scanRing.BorderColor = aiOn ? new Color(Cyan.r,Cyan.g,Cyan.b,.35f) : new Color(1,1,1,.18f);
                aiOffLabel.gameObject.SetActive(!aiOn);
            }
            if (!aiOn)
            {
                VisibleTagCount = 0;
                foreach (var tagView in tags) tagView.frame.gameObject.SetActive(false);
                return;
            }
            vision.Tick(scale);
            ShowTags(center,scale);
        }

        // 只顯示 AI 已確認的人形；名牌位置以估計的腳下位置每幀重新投影，跟著鏡頭移動。
        private void ShowTags(Vector2 center,float scale)
        {
            visible.Clear();
            foreach (var track in vision.Tracks)
            {
                if (!track.Confirmed) continue;
                Vector3 s = view.WorldToScreenPoint(track.Predict(Time.time));
                if (s.z<=0) continue;
                visible.Add(new KeyValuePair<AiVisionTrack,float>(track,Vector2.Distance((Vector2)s,center)));
            }
            visible.Sort((a,b)=>a.Value.CompareTo(b.Value));
            VisibleTagCount = Mathf.Min(visible.Count,tags.Length);
            for (int i=0;i<tags.Length;i++)
            {
                bool show = i<VisibleTagCount;
                tags[i].frame.gameObject.SetActive(show);
                if (show) PlaceTag(tags[i],visible[i].Key,center,scale);
            }
        }

        private void PlaceTag(TagView tagView,AiVisionTrack track,Vector2 center,float scale)
        {
            // 框底部中心對齊估計的腳下位置，框大小沿用最後一次偵測的人形框。
            Vector2 feet = ((Vector2)view.WorldToScreenPoint(track.Predict(Time.time))-center)/scale;
            Vector2 size = Vector2.Max(track.screenSize/scale,new Vector2(12,20));
            Vector2 body = feet+new Vector2(0,size.y*.5f);
            tagView.frame.anchoredPosition = body; tagView.frame.sizeDelta = size;
            Edge(tagView.edges[0],new Vector2(0,size.y*.5f),new Vector2(size.x,2));
            Edge(tagView.edges[1],new Vector2(0,-size.y*.5f),new Vector2(size.x,2));
            Edge(tagView.edges[2],new Vector2(-size.x*.5f,0),new Vector2(2,size.y));
            Edge(tagView.edges[3],new Vector2(size.x*.5f,0),new Vector2(2,size.y));
            // 一般人員橘框；任務目標螢光綠框。
            Color color = track.isTarget ? TargetGreen : Orange;
            foreach (var edge in tagView.edges) edge.GetComponent<UnityEngine.UI.Image>().color = color;
            tagView.status.color = color;
            tagView.status.text = track.Moving ? "移動中" : "靜止";
            tagView.status.rectTransform.anchoredPosition = new Vector2(0,size.y*.5f+14);
        }

        private static void Edge(RectTransform edge,Vector2 position,Vector2 size)
        {
            edge.anchoredPosition = position; edge.sizeDelta = size;
        }

        private bool NearestHit(Ray ray,float max,out RaycastHit nearest)
        {
            nearest = default; float best = float.MaxValue;
            int count = Physics.RaycastNonAlloc(ray,hits,max,~0,QueryTriggerInteraction.Ignore);
            var drone = mission.Drone.transform;
            for (int i=0;i<count;i++)
                if (hits[i].distance<best && !hits[i].transform.IsChildOf(drone)) { best = hits[i].distance; nearest = hits[i]; }
            return best<float.MaxValue;
        }

        private void HideScan()
        {
            VisibleTagCount = 0;
            if (tags == null) return;
            foreach (var tagView in tags) tagView.frame.gameObject.SetActive(false);
        }

        private Ladder BuildLadder(string name,float side,string caption)
        {
            var ladder = new Ladder { side = side, ticks = new RectTransform[LadderTicks], labels = new UnityEngine.UI.Text[LadderTicks] };
            var node = Node(name,root,Vector2.zero,new Vector2(1920,1080));
            for (int i=0;i<LadderTicks;i++)
            {
                ladder.ticks[i] = Box("Tick",node,Vector2.zero,new Vector2(30,1.5f),new Color(1,1,1,.75f));
                ladder.labels[i] = Text("",node,Vector2.zero,new Vector2(80,30),22,side<0 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                ladder.labels[i].fontStyle = FontStyle.Italic;
            }
            // 中央水平指示（對應參考圖的「| 0 |———」）。
            float x = EdgeX(0)*side;
            Box("Index Bracket",node,new Vector2(x-side*12,0),new Vector2(2,18),Cyan);
            Box("Index Bar",node,new Vector2(x-side*120,0),new Vector2(190,1.5f),new Color(1,1,1,.8f));
            Box("Index Cap",node,new Vector2(x-side*228,0),new Vector2(28,6),new Color(1,1,1,.5f));
            ladder.readout = Text("",node,new Vector2(x-side*120,20),new Vector2(190,30),24,TextAnchor.MiddleCenter);
            ladder.readout.color = Cyan;
            Text(caption,node,new Vector2(x-side*120,-18),new Vector2(190,24),17,TextAnchor.MiddleCenter).color = new Color(1,1,1,.8f);
            return ladder;
        }

        private void UpdateLadder(Ladder ladder,float value,string readout)
        {
            ladder.readout.text = readout;
            float step = 50, window = 540*LadderMetersPerPixel;
            float first = Mathf.Floor((value-window)/step)*step;
            for (int i=0;i<LadderTicks;i++)
            {
                float mark = first+i*step;
                float y = (mark-value)/LadderMetersPerPixel;
                float x = EdgeX(y)*ladder.side;
                // 刻度與數字落在目標卡、任務計時等面板內時不畫，避免疊字
                bool show = mark>=0 && Mathf.Abs(y)<470 && Mathf.Abs(y)>14
                    && !Blocked(new Rect(x-ladder.side*15-17,y-15,34,30)) && !Blocked(new Rect(x+ladder.side*28-40,y-15,80,30));
                ladder.ticks[i].gameObject.SetActive(show); ladder.labels[i].gameObject.SetActive(show);
                if (!show) continue;
                bool labelled = Mathf.RoundToInt(mark)%100==50;
                float fade = 1-Mathf.Clamp01((Mathf.Abs(y)-330)/140);
                ladder.ticks[i].anchoredPosition = new Vector2(x-ladder.side*15,y);
                ladder.ticks[i].sizeDelta = new Vector2(labelled ? 34 : 16,1.5f);
                ladder.ticks[i].GetComponent<UnityEngine.UI.Image>().color = new Color(1,1,1,.75f*fade);
                ladder.labels[i].text = labelled ? mark.ToString("0") : "";
                ladder.labels[i].color = new Color(1,1,1,.85f*fade);
                ladder.labels[i].rectTransform.anchoredPosition = new Vector2(x+ladder.side*28,y);
            }
        }

        // 刻度沿著圓形鏡框內側排列。
        private float EdgeX(float y)
        {
            float r = lensRadius*1080-70;
            float halfWidth = MR2FLYBattlefieldUI.FlightAreaHalfWidth-60;   // 右側欄之外的第一人稱畫面
            return Mathf.Min(halfWidth,Mathf.Sqrt(Mathf.Max(0,r*r-y*y)));
        }

        private void OnDestroy() { if (lens != null) Destroy(lens); }

        private static RectTransform Node(string name,Transform parent,Vector2 position,Vector2 size)
        {
            var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false); Place(rect,position,size); return rect;
        }
        private static RectTransform Box(string name,Transform parent,Vector2 position,Vector2 size,Color color)
        {
            var image = new GameObject(name,typeof(RectTransform),typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
            image.transform.SetParent(parent,false); Place(image.rectTransform,position,size);
            image.color = color; image.raycastTarget = false; return image.rectTransform;
        }
        private static MR2FLYTacticalGraphic Graphic(string name,Transform parent,Vector2 position,Vector2 size)
        {
            var graphic = new GameObject(name,typeof(RectTransform),typeof(MR2FLYTacticalGraphic)).GetComponent<MR2FLYTacticalGraphic>();
            graphic.transform.SetParent(parent,false); Place(graphic.rectTransform,position,size);
            graphic.raycastTarget = false; return graphic;
        }
        private UnityEngine.UI.Text Text(string text,Transform parent,Vector2 position,Vector2 size,int fontSize,TextAnchor alignment)
        {
            var label = new GameObject("Label",typeof(RectTransform),typeof(UnityEngine.UI.Text)).GetComponent<UnityEngine.UI.Text>();
            label.transform.SetParent(parent,false); Place(label.rectTransform,position,size);
            label.font = font; label.fontSize = fontSize; label.alignment = alignment; label.color = Color.white;
            label.text = text; label.raycastTarget = false;
            var outline = label.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(0,.02f,.05f,.75f); outline.effectDistance = new Vector2(1.2f,-1.2f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow; label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }
        private static void Place(RectTransform rect,Vector2 position,Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one*.5f;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }
    }
}
