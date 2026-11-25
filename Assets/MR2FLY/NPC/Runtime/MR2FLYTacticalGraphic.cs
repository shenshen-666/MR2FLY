using UnityEngine;
using UnityEngine.UI;

namespace MR2FLY.NPC
{
    // 直接以 UI 網格畫邊框，避免把概念圖的文字、人物或透明雜邊烘焙進介面。
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MR2FLYTacticalGraphic : MaskableGraphic
    {
        public enum GraphicShape { Panel, Area, Reticle, FlightReticle, Arrow }
        [Tooltip("圖形種類：切角面板、部署範圍、開放式準星或實心箭頭（小地圖無人機標記）。")]
        [SerializeField] private GraphicShape shape;
        [Tooltip("邊框顏色；部署無效時可由介面切換警示色。")]
        [SerializeField] private Color border = new Color(.36f,.41f,.43f,1);
        [Tooltip("邊框寬度，單位為介面參考像素。")]
        [Min(.5f)] [SerializeField] private float stroke = 1.5f;
        [Tooltip("面板切角尺寸，單位為介面參考像素。")]
        [Min(0)] [SerializeField] private float corner = 10f;
        private float focus, motion;

        public void SetFlightAnimation(float contraction,float travel)
        {
            focus = Mathf.Clamp01(contraction); motion = travel; SetVerticesDirty();
        }

        public Color BorderColor { get => border; set { border = value; SetVerticesDirty(); } }
        public void Configure(GraphicShape kind,Color fill,Color edge,float line = 1.5f)
        {
            shape = kind;
            color = fill;
            border = edge;
            stroke = line;
            raycastTarget = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            if (shape == GraphicShape.FlightReticle)
            {
                Quad(vh,new Rect(-1.5f,-1.5f,3,3),color);
                float gap = Mathf.Lerp(18,9,focus);
                for (int side=-1;side<=1;side+=2)
                {
                    // 內側菱形括號與外側刻度同步向中心收束。
                    Segment(vh,new Vector2(side*(gap+7),-8),new Vector2(side*gap,0),color);
                    Segment(vh,new Vector2(side*gap,0),new Vector2(side*(gap+7),8),color);
                    Segment(vh,new Vector2(side*(gap+18),0),new Vector2(side*(gap+49),0),color);
                    for (int i=0;i<4;i++)
                        Segment(vh,new Vector2(side*(gap+20+i*9),0),new Vector2(side*(gap+20+i*9),4),color);
                    Segment(vh,new Vector2(0,side*(gap+4)),new Vector2(0,side*(gap+12)),color);
                    if (focus>.01f)
                    {
                        float phase = Mathf.Repeat(motion,1);
                        float distance = Mathf.Lerp(76,40,phase);
                        Color streak = color; streak.a *= focus*Mathf.Sin(phase*Mathf.PI)*.65f;
                        Segment(vh,new Vector2(side*distance,-side*distance*.4f),new Vector2(side*(distance+11),-side*(distance+11)*.4f),streak);
                        Segment(vh,new Vector2(side*distance,side*distance*.4f),new Vector2(side*(distance+11),side*(distance+11)*.4f),streak);
                    }
                }
                return;
            }
            if (shape == GraphicShape.Arrow)
            {
                // 實心箭頭三角形（底部內凹），先畫放大的邊框色作描邊，再疊上填色
                Arrow(vh,r,border,1);
                Arrow(vh,r,color,1-stroke*2/Mathf.Max(1,r.height));
                return;
            }
            if (shape == GraphicShape.Reticle)
            {
                Quad(vh,new Rect(-1.5f,-1.5f,3,3),color);
                Quad(vh,new Rect(-17,-1,9,2),color);
                Quad(vh,new Rect(8,-1,9,2),color);
                Quad(vh,new Rect(-1,-17,2,9),color);
                Quad(vh,new Rect(-1,8,2,9),color);
                return;
            }
            int count = shape == GraphicShape.Area ? 96 : 8;
            float cut = Mathf.Min(corner,Mathf.Min(r.width,r.height)*.2f);
            Rect inset = new Rect(r.xMin+stroke,r.yMin+stroke,Mathf.Max(0,r.width-2*stroke),Mathf.Max(0,r.height-2*stroke));
            for (int i=0;i<count;i++)
            {
                Vector2 a = Point(r,cut,i,count), b = Point(r,cut,(i+1)%count,count);
                Vector2 c = Point(inset,Mathf.Max(0,cut-stroke*.5f),(i+1)%count,count), d = Point(inset,Mathf.Max(0,cut-stroke*.5f),i,count);
                int n = vh.currentVertCount;
                vh.AddVert(r.center,color,Vector2.zero);
                vh.AddVert(d,color,Vector2.zero);
                vh.AddVert(c,color,Vector2.zero);
                vh.AddTriangle(n,n+1,n+2);
                n = vh.currentVertCount;
                vh.AddVert(a,border,Vector2.zero); vh.AddVert(b,border,Vector2.zero);
                vh.AddVert(c,border,Vector2.zero); vh.AddVert(d,border,Vector2.zero);
                vh.AddTriangle(n,n+1,n+2); vh.AddTriangle(n,n+2,n+3);
            }
        }

        private Vector2 Point(Rect r,float cut,int i,int count)
        {
            if (shape == GraphicShape.Area)
            {
                float angle = i*Mathf.PI*2/count;
                return r.center+new Vector2(Mathf.Cos(angle)*r.width*.5f,Mathf.Sin(angle)*r.height*.5f);
            }
            switch (i)
            {
                case 0: return new Vector2(r.xMin+cut,r.yMin);
                case 1: return new Vector2(r.xMax-cut,r.yMin);
                case 2: return new Vector2(r.xMax,r.yMin+cut);
                case 3: return new Vector2(r.xMax,r.yMax-cut);
                case 4: return new Vector2(r.xMax-cut,r.yMax);
                case 5: return new Vector2(r.xMin+cut,r.yMax);
                case 6: return new Vector2(r.xMin,r.yMax-cut);
                default: return new Vector2(r.xMin,r.yMin+cut);
            }
        }

        private static void Arrow(VertexHelper vh,Rect r,Color tint,float scale)
        {
            Vector2 c = r.center, half = r.size*.5f*scale;
            Vector2 tip = c+new Vector2(0,half.y), left = c+new Vector2(-half.x,-half.y);
            Vector2 right = c+new Vector2(half.x,-half.y), notch = c+new Vector2(0,-half.y*.55f);
            int n = vh.currentVertCount;
            vh.AddVert(tip,tint,Vector2.zero); vh.AddVert(left,tint,Vector2.zero);
            vh.AddVert(notch,tint,Vector2.zero); vh.AddVert(right,tint,Vector2.zero);
            vh.AddTriangle(n,n+1,n+2); vh.AddTriangle(n,n+2,n+3);
        }

        private void Segment(VertexHelper vh,Vector2 a,Vector2 b,Color tint)
        {
            Vector2 normal = new Vector2(-(b-a).y,(b-a).x).normalized*stroke*.5f;
            int n = vh.currentVertCount;
            vh.AddVert(a-normal,tint,Vector2.zero); vh.AddVert(a+normal,tint,Vector2.zero);
            vh.AddVert(b+normal,tint,Vector2.zero); vh.AddVert(b-normal,tint,Vector2.zero);
            vh.AddTriangle(n,n+1,n+2); vh.AddTriangle(n,n+2,n+3);
        }

        private static void Quad(VertexHelper vh,Rect r,Color tint)
        {
            int n = vh.currentVertCount;
            vh.AddVert(new Vector2(r.xMin,r.yMin),tint,Vector2.zero);
            vh.AddVert(new Vector2(r.xMax,r.yMin),tint,Vector2.zero);
            vh.AddVert(new Vector2(r.xMax,r.yMax),tint,Vector2.zero);
            vh.AddVert(new Vector2(r.xMin,r.yMax),tint,Vector2.zero);
            vh.AddTriangle(n,n+1,n+2); vh.AddTriangle(n,n+2,n+3);
        }
    }
}
