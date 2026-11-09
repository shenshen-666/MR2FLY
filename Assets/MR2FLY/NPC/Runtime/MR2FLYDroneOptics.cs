using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 無人機光學視覺：鏡頭覆蓋（暗角、掃描線、淡藍色調）、左右刻度尺（左：離地高度，右：準心測距）、
    /// 中央固定掃描圓環，以及圓環內人物掃描完成後顯示的名牌（離開圓環才消失）。
    /// 名牌只顯示所有人共通的觀測資料，不透露是否為指定目標，也不穿透遮蔽物。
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
        [Header("掃描名牌")]
        [Tooltip("畫面中央掃描圓環的半徑（1080p 畫布像素）；圓環內看得到的人物都會被掃描。")]
        [Min(20)] [SerializeField] private float scanCircleRadius = 150f;
        [Tooltip("人物進入圓環後需停留多少秒才完成掃描並顯示名牌。")]
        [Min(.05f)] [SerializeField] private float lockDwell = .5f;
        [Tooltip("可掃描人物的最遠距離，單位為公尺。")]
        [Min(10)] [SerializeField] private float maxScanRange = 260f;
        [Tooltip("已掃描的人物短暫離開圓環或被遮住時，名牌保留多少秒才消失。")]
        [Min(0)] [SerializeField] private float releaseDelay = .6f;
        [Tooltip("同時最多顯示幾個名牌；超過時優先顯示離圓心最近的人。")]
        [Range(1,12)] [SerializeField] private int maxTags = 6;

        private static readonly Color Cyan = new Color(.62f,.85f,1f,1);
        private static readonly Color LensTint = new Color(.86f,.88f,.84f,1);
        private static readonly Color Orange = new Color(.86f,.42f,.2f,1);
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
        private readonly RaycastHit[] hits = new RaycastHit[24];
        private readonly Dictionary<MR2FLYNpcDutyAgent,float> heights = new Dictionary<MR2FLYNpcDutyAgent,float>();
        private readonly Dictionary<MR2FLYNpcDutyAgent,Track> tracks = new Dictionary<MR2FLYNpcDutyAgent,Track>();
        private readonly List<MR2FLYNpcDutyAgent> expired = new List<MR2FLYNpcDutyAgent>();
        private readonly List<KeyValuePair<MR2FLYNpcDutyAgent,float>> visible = new List<KeyValuePair<MR2FLYNpcDutyAgent,float>>();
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

        private sealed class Track { public float progress, lostFor; public int seenFrame; }
        private sealed class TagView { public RectTransform root, leader; public UnityEngine.UI.Text name, data; }

        /// <summary>目前已完成掃描、正在顯示名牌的人數（供驗證使用）。</summary>
        public int VisibleTagCount { get; private set; }
        /// <summary>指定人物是否已完成掃描且仍被追蹤。</summary>
        public bool IsLocked(MR2FLYNpcDutyAgent agent) => agent != null && tracks.TryGetValue(agent,out var t) && t.progress>=1;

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

            // 中央固定圓環與四個小點，與會移動的俯衝準星分開。
            var ring = Graphic("Lens Center Ring",root,Vector2.zero,Vector2.one*scanCircleRadius*2);
            ring.Configure(MR2FLYTacticalGraphic.GraphicShape.Area,Color.clear,new Color(Cyan.r,Cyan.g,Cyan.b,.35f),1);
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
                tagView.leader = Box("Tag Leader",root,Vector2.zero,new Vector2(1,1.5f),new Color(1,1,1,.7f));
                tagView.leader.pivot = new Vector2(0,.5f);
                tagView.root = Node("Scan Tag",root,Vector2.zero,new Vector2(300,64));
                var plate = Box("Name Plate",tagView.root,new Vector2(75,10),new Vector2(150,38),Orange);
                Box("Plate Edge",plate,new Vector2(0,-19),new Vector2(150,2),new Color(1,.8f,.6f,.9f));
                tagView.name = Text("",plate,Vector2.zero,new Vector2(140,36),24,TextAnchor.MiddleCenter);
                tagView.name.fontStyle = FontStyle.Bold;
                tagView.data = Text("",tagView.root,new Vector2(0,-22),new Vector2(300,24),17,TextAnchor.MiddleLeft);
                tagView.data.supportRichText = true;
                tags[i] = tagView;
            }
            HideScan();
        }

        public void Begin(Camera flightCamera)
        {
            view = flightCamera; tracks.Clear();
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
            Vector2 center = new Vector2(Screen.width,Screen.height)*.5f;

            var drone = mission.Drone.transform;
            var terrain = Terrain.activeTerrain;
            float agl = terrain != null ? drone.position.y-(terrain.SampleHeight(drone.position)+terrain.transform.position.y) : drone.position.y;
            UpdateLadder(altitude,Mathf.Max(0,agl),Mathf.Max(0,agl).ToString("0")+" m");
            var aimRay = view.ScreenPointToRay(center+reticle*scale);
            bool ranged = NearestHit(aimRay,1500,out var aimHit);
            UpdateLadder(range,ranged ? aimHit.distance : 0,ranged ? aimHit.distance.ToString("0")+" m" : "---");

            UpdateTracks(center,scale);
            ShowTags(center,scale);
        }

        // 圓環內且沒被擋住的人物累積掃描進度；已掃描的人只要仍在圓環內（含少許緩衝）就持續追蹤。
        private void UpdateTracks(Vector2 center,float scale)
        {
            Vector3 eye = view.transform.position;
            int frame = Time.frameCount;
            foreach (var npc in mission.Roster)
            {
                if (npc == null || npc.IsDead) continue;
                tracks.TryGetValue(npc,out var track);
                float limit = track != null && track.progress>=1 ? scanCircleRadius*1.1f : scanCircleRadius;
                Vector3 chest = npc.transform.position+Vector3.up*1.2f;
                float worldDistance = Vector3.Distance(eye,chest);
                if (worldDistance>maxScanRange) continue;
                Vector3 s = view.WorldToScreenPoint(chest);
                if (s.z<=0 || Vector2.Distance((Vector2)s,center)/scale>limit) continue;
                if (!Visible(eye,chest,npc.transform,worldDistance)) continue;
                if (track == null) tracks[npc] = track = new Track();
                track.progress = Mathf.Min(1,track.progress+Time.deltaTime/lockDwell);
                track.lostFor = 0; track.seenFrame = frame;
            }
            expired.Clear();
            foreach (var pair in tracks)
            {
                if (pair.Key == null || pair.Key.IsDead) { expired.Add(pair.Key); continue; }
                if (pair.Value.seenFrame == frame) continue;
                pair.Value.lostFor += Time.deltaTime;
                // 尚未掃完就離開圓環則重新計算；已掃完的保留一小段時間再消失。
                if (pair.Value.progress<1 || pair.Value.lostFor>releaseDelay) expired.Add(pair.Key);
            }
            foreach (var agent in expired) tracks.Remove(agent);
        }

        private void ShowTags(Vector2 center,float scale)
        {
            visible.Clear();
            foreach (var pair in tracks)
            {
                if (pair.Value.progress<1) continue;
                Vector3 s = view.WorldToScreenPoint(pair.Key.transform.position+Vector3.up*1.2f);
                if (s.z<=0) continue;
                visible.Add(new KeyValuePair<MR2FLYNpcDutyAgent,float>(pair.Key,Vector2.Distance((Vector2)s,center)));
            }
            visible.Sort((a,b)=>a.Value.CompareTo(b.Value));
            VisibleTagCount = Mathf.Min(visible.Count,tags.Length);
            for (int i=0;i<tags.Length;i++)
            {
                bool show = i<VisibleTagCount;
                tags[i].root.gameObject.SetActive(show); tags[i].leader.gameObject.SetActive(show);
                if (show) PlaceTag(tags[i],visible[i].Key,center,scale);
            }
        }

        private void PlaceTag(TagView tagView,MR2FLYNpcDutyAgent agent,Vector2 center,float scale)
        {
            float height = MeasuredHeight(agent);
            Vector3 feet = agent.transform.position, head = feet+Vector3.up*height;
            Vector3 sFeet = view.WorldToScreenPoint(feet), sHead = view.WorldToScreenPoint(head);
            Vector2 body = ((Vector2)(sFeet+sHead)*.5f-center)/scale;
            float bodySize = Mathf.Max(36,Mathf.Abs(sHead.y-sFeet.y)/scale*1.15f);
            Vector2 anchor = body+new Vector2(-bodySize*.5f-40,bodySize*.2f);
            tagView.root.anchoredPosition = anchor-new Vector2(150,0);
            Vector2 from = body+new Vector2(-bodySize*.35f,bodySize*.15f);
            tagView.leader.anchoredPosition = from;
            tagView.leader.sizeDelta = new Vector2(Vector2.Distance(from,anchor),1.5f);
            tagView.leader.localRotation = Quaternion.Euler(0,0,Mathf.Atan2(anchor.y-from.y,anchor.x-from.x)*Mathf.Rad2Deg);
            float distance = Vector3.Distance(view.transform.position,head);
            var nav = agent.GetComponent<NavMeshAgent>();
            var sense = agent.GetComponent<MR2FLYNpcAwareness>();
            string state = (sense != null ? sense.ReactionLabel : null) ?? agent.ActivityLabel;
            tagView.name.text = "人員 "+DisplayCode(agent);
            tagView.data.text = $"<color=#E07A3A>距離</color> {distance:0} m   <color=#E07A3A>身高</color> {height:0.00} m   <color=#E07A3A>狀態</color> {state}";
        }

        // 從鏡頭到人物胸口之間若有其他物體擋住，就不能掃描（避免透視）。
        private bool Visible(Vector3 eye,Vector3 chest,Transform npc,float distance)
        {
            var ray = new Ray(eye,(chest-eye)/distance);
            int count = Physics.RaycastNonAlloc(ray,hits,distance-.4f,~0,QueryTriggerInteraction.Ignore);
            var drone = mission.Drone.transform;
            for (int i=0;i<count;i++)
            {
                var t = hits[i].transform;
                if (t.IsChildOf(drone) || t.IsChildOf(npc)) continue;
                return false;
            }
            return true;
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

        private float MeasuredHeight(MR2FLYNpcDutyAgent agent)
        {
            if (heights.TryGetValue(agent,out float h)) return h;
            h = 1.75f;
            var renderers = agent.GetComponentsInChildren<Renderer>();
            if (renderers.Length>0)
            {
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                h = Mathf.Clamp(b.max.y-agent.transform.position.y,1.4f,2.2f);
            }
            heights[agent] = h; return h;
        }

        // 以物件編號雜湊出兩位數代號，不依名單順序，避免後加入的指定目標有固定代號。
        private static string DisplayCode(Object agent)
        {
            uint hash = unchecked((uint)agent.GetInstanceID()*2654435761u);
            return (hash%90+10).ToString("00");
        }

        private void HideScan()
        {
            VisibleTagCount = 0;
            if (tags == null) return;
            foreach (var tagView in tags) { tagView.root.gameObject.SetActive(false); tagView.leader.gameObject.SetActive(false); }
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
            float halfWidth = 960-60;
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
