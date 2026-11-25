using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 主選單的全息地球（純程式網格，不需貼圖）：點陣陸地、經緯網、掃描經線、據點連線弧、
    /// 作戰區標記、大氣光暈、傾斜軌道環與外圈刻度環。每幀重建網格（約 1.2 萬頂點）。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MR2FLYMenuGlobe : MaskableGraphic
    {
        [Tooltip("地球半徑占圖形短邊一半的比例；其餘空間留給軌道環與刻度環。")]
        [Range(.3f,.8f)] [SerializeField] private float globeScale = .615f;
        [Tooltip("自轉速度（度／秒）。")]
        [Range(0,30)] [SerializeField] private float spinSpeed = 4f;
        [Tooltip("地軸前傾角度（度），讓北半球多露出一些。")]
        [Range(-45,45)] [SerializeField] private float tilt = 18f;
        [Tooltip("點陣密度（球面總點數）；越多越細緻，網格也越重。")]
        [Range(800,5000)] [SerializeField] private int dotCount = 2800;
        [Tooltip("陸地點大小（介面參考像素）。")]
        [Range(1,8)] [SerializeField] private float landDot = 4.2f;
        [Tooltip("海洋點大小（介面參考像素）。")]
        [Range(0,5)] [SerializeField] private float oceanDot = 1.6f;
        [Tooltip("掃描經線繞一圈所需秒數。")]
        [Range(2,60)] [SerializeField] private float scanPeriod = 9f;
        [Tooltip("作戰區標記的緯度、經度（度）。")]
        [SerializeField] private Vector2 operationArea = new Vector2(47f,96f);

        private Vector3[] dots;
        private bool[] land;
        private float spin, clock;
        private static readonly Vector3 LightDir = new Vector3(-.62f,.38f,.68f).normalized;

        /// <summary>作戰區標記在本圖形中的位置（相對中心）與可見度（0 在背面、1 正對）。</summary>
        public Vector2 MarkerPosition { get; private set; }
        public float MarkerVisibility { get; private set; }
        public float Radius => Mathf.Min(rectTransform.rect.width,rectTransform.rect.height)*.5f*globeScale;
        /// <summary>額外加快自轉的倍率（開始訓練的衝刺動畫用）。</summary>
        public float SpinBoost { get; set; } = 1;

        // 據點（緯度、經度）與連線：只是網路裝飾，不代表任何實際設施
        private static readonly Vector2[] Nodes =
        {
            new Vector2(38,-77), new Vector2(51,0), new Vector2(35,139), new Vector2(-33,151), new Vector2(25,55),
            new Vector2(1,104), new Vector2(-23,-46), new Vector2(30,31), new Vector2(55,37), new Vector2(19,72), new Vector2(47,96),
        };
        private static readonly int[] Links = { 0,1, 1,8, 8,10, 10,2, 2,5, 5,3, 9,5, 4,9, 7,4, 1,7, 0,6, 6,7, 9,10 };

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
            BuildDots();
        }

        private void BuildDots()
        {
            dots = new Vector3[dotCount];
            land = new bool[dotCount];
            float golden = Mathf.PI*(3-Mathf.Sqrt(5));
            for (int i=0;i<dotCount;i++)
            {
                float y = 1-(i+.5f)*2f/dotCount, r = Mathf.Sqrt(1-y*y), a = golden*i;
                dots[i] = new Vector3(Mathf.Cos(a)*r,y,Mathf.Sin(a)*r);
                float lat = Mathf.Asin(y)*Mathf.Rad2Deg, lon = Mathf.Atan2(dots[i].x,dots[i].z)*Mathf.Rad2Deg;
                land[i] = IsLand(lat,lon);
            }
        }

        private void Update()
        {
            spin += spinSpeed*SpinBoost*Time.unscaledDeltaTime;
            clock += Time.unscaledDeltaTime;
            SetVerticesDirty();
        }

        // 經緯度 → 球面單位向量（自轉 + 前傾後，z 朝向觀看者）
        private Vector3 Project(float lat,float lon,float lift = 1)
        {
            float la = lat*Mathf.Deg2Rad, lo = (lon+spin)*Mathf.Deg2Rad;
            return Tilt(new Vector3(Mathf.Cos(la)*Mathf.Sin(lo),Mathf.Sin(la),Mathf.Cos(la)*Mathf.Cos(lo))*lift);
        }
        private Vector3 Rotate(Vector3 p)
        {
            float s = spin*Mathf.Deg2Rad, c = Mathf.Cos(s), n = Mathf.Sin(s);
            return Tilt(new Vector3(p.x*c+p.z*n,p.y,-p.x*n+p.z*c));
        }
        private Vector3 Tilt(Vector3 p)
        {
            float t = tilt*Mathf.Deg2Rad, c = Mathf.Cos(t), s = Mathf.Sin(t);
            return new Vector3(p.x,p.y*c-p.z*s,p.y*s+p.z*c);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (dots == null) BuildDots();
            Rect rect = GetPixelAdjustedRect();
            Vector2 c = rect.center;
            float R = Radius;
            Color sig = color;   // 主色由 Graphic.color 決定（青色）
            Color Tint(Color k,float a) { k.a *= a; return k; }

            // 外圈刻度環（2D，緩慢反轉）
            float tickR = R*1.42f;
            Ring(vh,c,tickR,1,Tint(sig,.18f),128);
            for (int i=0;i<72;i++)
            {
                float a = (i*5-clock*2)*Mathf.Deg2Rad;
                float len = i%6==0 ? 16 : 7;
                Vector2 d = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                Line(vh,c+d*tickR,c+d*(tickR-len),i%6==0 ? 1.6f : 1,Tint(sig,i%6==0 ? .45f : .22f));
            }
            // 刻度環上兩段亮弧
            Arc2D(vh,c,tickR+6,(20-clock*2),55,2,Tint(sig,.55f));
            Arc2D(vh,c,tickR+6,(200-clock*2),30,2,Tint(MR2FLYMenuKit.Yellow,.6f));

            // 軌道環背面半圈（被地球擋住的部分先畫）
            Orbit(vh,c,R,false,sig);

            // 大氣光暈：由內而外遞減的同心環
            for (int i=0;i<10;i++)
            {
                float t = i/9f;
                Ring(vh,c,R*(1+t*.14f),R*.016f,Tint(sig,(1-t)*(1-t)*.16f),96);
            }
            // 球體底色：中心暗、邊緣略亮（邊緣光）
            Disc(vh,c,R,new Color(.02f,.05f,.065f,.96f),new Color(.05f,.14f,.16f,.96f));

            // 經緯網（只畫正面）
            for (int lat=-60;lat<=60;lat+=30) Polyline(vh,c,R,i => Project(lat,i*7.5f),49,Tint(sig,lat==0 ? .28f : .14f),1);
            for (int lon=0;lon<360;lon+=30) Polyline(vh,c,R,i => Project(-90+i*3.75f,lon),49,Tint(sig,.12f),1);
            // 掃描經線：亮線掃過球面
            float scanLon = -spin+Mathf.Repeat(clock/scanPeriod,1)*360f;
            Polyline(vh,c,R,i => Project(-90+i*3.75f,scanLon),49,Tint(MR2FLYMenuKit.Yellow,.5f),1.6f);

            // 點陣：陸地亮、海洋暗；依光照與邊緣角度調整亮度
            for (int i=0;i<dots.Length;i++)
            {
                Vector3 p = Rotate(dots[i]);
                if (p.z<=.02f) continue;
                float light = .4f+.6f*Mathf.Max(0,Vector3.Dot(p,LightDir));
                float limb = Mathf.Sqrt(p.z);
                Vector2 s = c+new Vector2(p.x,p.y)*R;
                if (land[i])
                {
                    float near = Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(dots[i].x,dots[i].z)*Mathf.Rad2Deg,scanLon))<4 ? 1.6f : 1;
                    Square(vh,s,landDot*(.6f+.4f*limb),Tint(sig,Mathf.Clamp01((.55f+.6f*light)*limb*near)));
                }
                else if (oceanDot>0) Square(vh,s,oceanDot,Tint(sig,.1f*limb*light));   // 海洋點較暗，讓陸地輪廓浮現
            }

            // 據點連線弧：沿大圓、離地抬升，光點沿線移動
            for (int l=0;l<Links.Length;l+=2)
            {
                Vector2 a = Nodes[Links[l]], b = Nodes[Links[l+1]];
                Vector3 pa = LatLon(a), pb = LatLon(b);
                float angle = Vector3.Angle(pa,pb);
                float lift = .06f+angle/180f*.22f;
                Polyline(vh,c,R,i =>
                {
                    float t = i/24f;
                    return Rotate(Vector3.Slerp(pa,pb,t)*(1+Mathf.Sin(t*Mathf.PI)*lift));
                },25,Tint(sig,.42f),1.2f,true);
                float run = Mathf.Repeat(clock*.35f+l*.137f,1);
                Vector3 pulse = Rotate(Vector3.Slerp(pa,pb,run)*(1+Mathf.Sin(run*Mathf.PI)*lift));
                if (Visible(pulse)) Square(vh,c+new Vector2(pulse.x,pulse.y)*R,4,Tint(MR2FLYMenuKit.White,.85f));
            }
            foreach (var n in Nodes)
            {
                Vector3 p = Project(n.x,n.y);
                if (p.z<=0) continue;
                Vector2 s = c+new Vector2(p.x,p.y)*R;
                Ring(vh,s,6,1.2f,Tint(sig,.7f*p.z),16);
                Square(vh,s,2.6f,Tint(MR2FLYMenuKit.White,.9f*p.z));
            }

            // 作戰區標記：黃色方框＋擴散脈衝
            Vector3 ao = Project(operationArea.x,operationArea.y);
            MarkerPosition = new Vector2(ao.x,ao.y)*R;
            MarkerVisibility = Mathf.Clamp01(ao.z*4);
            if (ao.z>0)
            {
                Vector2 s = c+MarkerPosition;
                Color y = Tint(MR2FLYMenuKit.Yellow,MarkerVisibility);
                for (int k=0;k<2;k++)
                {
                    float phase = Mathf.Repeat(clock*.6f+k*.5f,1);
                    Ring(vh,s,8+phase*46,1.6f,Tint(y,(1-phase)*.9f),40);
                }
                Box(vh,s,22,1.8f,y);
                Square(vh,s,5,y);
            }

            // 軌道環正面半圈與衛星
            Orbit(vh,c,R,true,sig);
        }

        private static Vector3 LatLon(Vector2 v)
        {
            float la = v.x*Mathf.Deg2Rad, lo = v.y*Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(la)*Mathf.Sin(lo),Mathf.Sin(la),Mathf.Cos(la)*Mathf.Cos(lo));
        }
        private static bool Visible(Vector3 p) => p.z>0 || new Vector2(p.x,p.y).sqrMagnitude>1;

        // 傾斜軌道：半徑 1.28R，扁平橢圓；front=true 只畫前半圈（在地球前面）
        private void Orbit(VertexHelper vh,Vector2 c,float R,bool front,Color sig)
        {
            const float Incline = -16f*Mathf.Deg2Rad;
            float orbitR = R*1.28f, flat = .26f;
            Vector2 Point(float a,out bool near)
            {
                float x = Mathf.Cos(a), z = Mathf.Sin(a);
                near = z>0;
                Vector2 p = new Vector2(x*orbitR,z*orbitR*flat);
                return c+new Vector2(p.x*Mathf.Cos(Incline)-p.y*Mathf.Sin(Incline),p.x*Mathf.Sin(Incline)+p.y*Mathf.Cos(Incline));
            }
            Color k = sig; k.a *= front ? .5f : .18f;
            const int Steps = 96;
            for (int i=0;i<Steps;i++)
            {
                float a0 = i*Mathf.PI*2/Steps, a1 = (i+1)*Mathf.PI*2/Steps;
                Vector2 p0 = Point(a0,out bool n0), p1 = Point(a1,out _);
                // 前半圈在地球前方；後半圈先畫，被隨後的球體底色蓋住
                if (n0 != front) continue;
                if (i%2==0) Line(vh,p0,p1,1.2f,k);
            }
            float sat = clock*.22f;
            Vector2 s = Point(-sat,out bool satNear);
            if (satNear == front)
            {
                Square(vh,s,6,MR2FLYMenuKit.White);
                Ring(vh,s,11,1,new Color(sig.r,sig.g,sig.b,.6f),16);
            }
        }

        private void Polyline(VertexHelper vh,Vector2 c,float R,System.Func<int,Vector3> point,int count,Color tint,float width,bool lifted = false)
        {
            Vector3 prev = point(0);
            for (int i=1;i<count;i++)
            {
                Vector3 p = point(i);
                bool show = lifted ? Visible(prev) && Visible(p) : prev.z>0 && p.z>0;
                if (show)
                {
                    float fade = lifted ? 1 : Mathf.Sqrt(Mathf.Min(prev.z,p.z));
                    Color k = tint; k.a *= fade;
                    Line(vh,c+new Vector2(prev.x,prev.y)*R,c+new Vector2(p.x,p.y)*R,width,k);
                }
                prev = p;
            }
        }

        private static void Line(VertexHelper vh,Vector2 a,Vector2 b,float width,Color k)
        {
            Vector2 d = b-a;
            if (d.sqrMagnitude<.0001f) return;
            Vector2 n = new Vector2(-d.y,d.x).normalized*width*.5f;
            int i = vh.currentVertCount;
            vh.AddVert(a-n,k,Vector2.zero); vh.AddVert(a+n,k,Vector2.zero);
            vh.AddVert(b+n,k,Vector2.zero); vh.AddVert(b-n,k,Vector2.zero);
            vh.AddTriangle(i,i+1,i+2); vh.AddTriangle(i,i+2,i+3);
        }

        private static void Square(VertexHelper vh,Vector2 p,float size,Color k)
        {
            float h = size*.5f;
            int i = vh.currentVertCount;
            vh.AddVert(p+new Vector2(-h,-h),k,Vector2.zero); vh.AddVert(p+new Vector2(h,-h),k,Vector2.zero);
            vh.AddVert(p+new Vector2(h,h),k,Vector2.zero); vh.AddVert(p+new Vector2(-h,h),k,Vector2.zero);
            vh.AddTriangle(i,i+1,i+2); vh.AddTriangle(i,i+2,i+3);
        }

        private static void Box(VertexHelper vh,Vector2 p,float size,float width,Color k)
        {
            float h = size*.5f;
            Line(vh,p+new Vector2(-h,-h),p+new Vector2(h,-h),width,k);
            Line(vh,p+new Vector2(h,-h),p+new Vector2(h,h),width,k);
            Line(vh,p+new Vector2(h,h),p+new Vector2(-h,h),width,k);
            Line(vh,p+new Vector2(-h,h),p+new Vector2(-h,-h),width,k);
        }

        private static void Ring(VertexHelper vh,Vector2 c,float radius,float width,Color k,int steps)
        {
            for (int i=0;i<steps;i++)
            {
                float a0 = i*Mathf.PI*2/steps, a1 = (i+1)*Mathf.PI*2/steps;
                Vector2 d0 = new Vector2(Mathf.Cos(a0),Mathf.Sin(a0)), d1 = new Vector2(Mathf.Cos(a1),Mathf.Sin(a1));
                int n = vh.currentVertCount;
                vh.AddVert(c+d0*(radius-width*.5f),k,Vector2.zero); vh.AddVert(c+d0*(radius+width*.5f),k,Vector2.zero);
                vh.AddVert(c+d1*(radius+width*.5f),k,Vector2.zero); vh.AddVert(c+d1*(radius-width*.5f),k,Vector2.zero);
                vh.AddTriangle(n,n+1,n+2); vh.AddTriangle(n,n+2,n+3);
            }
        }

        private static void Arc2D(VertexHelper vh,Vector2 c,float radius,float startDeg,float spanDeg,float width,Color k)
        {
            int steps = Mathf.Max(2,Mathf.CeilToInt(spanDeg/3));
            for (int i=0;i<steps;i++)
            {
                float a0 = (startDeg+spanDeg*i/steps)*Mathf.Deg2Rad, a1 = (startDeg+spanDeg*(i+1)/steps)*Mathf.Deg2Rad;
                Line(vh,c+new Vector2(Mathf.Cos(a0),Mathf.Sin(a0))*radius,c+new Vector2(Mathf.Cos(a1),Mathf.Sin(a1))*radius,width,k);
            }
        }

        private static void Disc(VertexHelper vh,Vector2 c,float radius,Color center,Color edge)
        {
            int start = vh.currentVertCount;
            vh.AddVert(c+new Vector2(-radius*.25f,radius*.2f),center,Vector2.zero);   // 亮暗中心略偏向光源反側
            const int Steps = 96;
            for (int i=0;i<=Steps;i++)
            {
                float a = i*Mathf.PI*2/Steps;
                vh.AddVert(c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius,edge,Vector2.zero);
                if (i>0) vh.AddTriangle(start,start+i,start+i+1);
            }
        }

        // ── 陸地遮罩：每 5° 緯度帶一組經度範圍（粗略世界地圖，只用於點陣裝飾）
        private static Dictionary<int,float[]> landBands;
        private static bool IsLand(float lat,float lon)
        {
            if (landBands == null) BuildBands();
            int band = Mathf.Clamp(Mathf.FloorToInt((90-lat)/5f),0,35);
            if (!landBands.TryGetValue(band,out var ranges)) return false;
            for (int i=0;i<ranges.Length;i+=2) if (lon>=ranges[i] && lon<=ranges[i+1]) return true;
            return false;
        }
        private static void BuildBands()
        {
            landBands = new Dictionary<int,float[]>();
            void B(float lat,params float[] r) => landBands[Mathf.FloorToInt((90-lat)/5f)] = r;
            B(82.5f,-75,-15);
            B(77.5f,-120,-80,-72,-18,15,28,95,110);
            B(72.5f,-165,-140,-125,-75,-58,-20,52,60,70,140);
            B(67.5f,-165,-60,-55,-25,-24,-13,14,180);
            B(62.5f,-165,-95,-78,-62,-50,-40,5,180);
            B(57.5f,-160,-95,-77,-60,-7,0,5,165);
            B(52.5f,-130,-82,-78,-57,-10,2,4,140,155,160);
            B(47.5f,-125,-53,-5,140,140,146);
            B(42.5f,-125,-70,-9,3,10,28,41,132,139,142);
            B(37.5f,-123,-76,-9,-1,8,11,21,45,54,128,130,141);
            B(32.5f,-118,-80,-10,32,34,122,130,132);
            B(27.5f,-113,-97,-82,-80,-15,34,35,50,56,122);
            B(22.5f,-106,-97,-84,-75,-17,38,39,59,68,89,92,117);
            B(17.5f,-105,-88,-16,38,42,52,73,84,94,109,120,122);
            B(12.5f,-90,-83,-17,44,75,80,98,109,122,126);
            B(7.5f,-80,-60,-12,48,98,103,122,126);
            B(2.5f,-80,-50,9,42,96,106,109,118,120,125);
            B(-2.5f,-80,-40,9,40,100,117,120,124,131,150);
            B(-7.5f,-79,-35,12,40,106,115,138,148);
            B(-12.5f,-77,-38,13,40,47,50,130,142);
            B(-17.5f,-71,-39,12,38,44,50,122,146);
            B(-22.5f,-70,-41,14,35,43,48,114,150);
            B(-27.5f,-71,-48,15,32,114,153);
            B(-32.5f,-72,-53,18,28,116,124,134,152);
            B(-37.5f,-73,-57,140,150,174,178);
            B(-42.5f,-74,-63,145,148,170,174);
            B(-47.5f,-75,-66);
            B(-52.5f,-74,-68);
            B(-67.5f,-70,-55,40,160);
            for (float lat=-72.5f;lat>-90;lat-=5) B(lat,-180,180);
        }
    }

    /// <summary>
    /// 主選單背景的速度線：自消失點（地球中心）向外放射、越外越快越長，
    /// 讓前景的無人機有「朝地球飛去」的感覺。Boost 提高時（開始訓練）速度與數量一起增加。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MR2FLYMenuStreaks : MaskableGraphic
    {
        [Tooltip("同時存在的速度線數量。")]
        [Range(10,300)] [SerializeField] private int count = 90;
        [Tooltip("速度線由消失點飛到畫面外所需秒數（越小越快）。")]
        [Range(.5f,10)] [SerializeField] private float travelSeconds = 3.2f;
        [Tooltip("速度線的最大長度（介面參考像素）。")]
        [Range(10,400)] [SerializeField] private float maxLength = 150f;
        [Tooltip("速度線最高不透明度。")]
        [Range(0,1)] [SerializeField] private float maxAlpha = .35f;

        /// <summary>消失點（相對本圖形中心）。</summary>
        public Vector2 VanishingPoint { get; set; }
        /// <summary>從消失點多遠開始出現（地球半徑，避免畫在球面上）。</summary>
        public float StartRadius { get; set; } = 200;
        /// <summary>速度倍率（1 = 平常；開始訓練時拉高）。</summary>
        public float Boost { get; set; } = 1;

        private float[] angle, phase, speed;
        private float clock;

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
            angle = new float[300]; phase = new float[300]; speed = new float[300];
            var random = new System.Random(7);
            for (int i=0;i<angle.Length;i++)
            {
                angle[i] = (float)random.NextDouble()*Mathf.PI*2;
                phase[i] = (float)random.NextDouble();
                speed[i] = .7f+(float)random.NextDouble()*.6f;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime/travelSeconds*Boost;
            for (int i=0;i<phase.Length;i++)
            {
                phase[i] += dt*speed[i];
                if (phase[i]>=1) { phase[i] -= 1; angle[i] = Random.value*Mathf.PI*2; }
            }
            clock += Time.unscaledDeltaTime;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (angle == null) return;
            Rect r = GetPixelAdjustedRect();
            float reach = r.size.magnitude*.6f;
            int n = Mathf.Min(angle.Length,Mathf.RoundToInt(count*Mathf.Lerp(1,2.2f,Mathf.Clamp01((Boost-1)/4))));
            for (int i=0;i<n;i++)
            {
                float p = phase[i];
                float eased = p*p;   // 越外越快：模擬透視
                float dist = Mathf.Lerp(StartRadius,reach,eased);
                float len = maxLength*eased*Mathf.Lerp(1,2.5f,Mathf.Clamp01((Boost-1)/4));
                Vector2 d = new Vector2(Mathf.Cos(angle[i]),Mathf.Sin(angle[i]));
                Vector2 a = r.center+VanishingPoint+d*dist, b = a+d*len;
                Color k = color; k.a *= maxAlpha*Mathf.Sin(p*Mathf.PI)*Mathf.Lerp(1,1.8f,Mathf.Clamp01((Boost-1)/4));
                Vector2 nrm = new Vector2(-d.y,d.x)*Mathf.Lerp(.6f,1.6f,eased);
                int v = vh.currentVertCount;
                Color tail = k; tail.a = 0;
                vh.AddVert(a-nrm,tail,Vector2.zero); vh.AddVert(a+nrm,tail,Vector2.zero);
                vh.AddVert(b+nrm,k,Vector2.zero); vh.AddVert(b-nrm,k,Vector2.zero);
                vh.AddTriangle(v,v+1,v+2); vh.AddTriangle(v,v+2,v+3);
            }
        }
    }
}
