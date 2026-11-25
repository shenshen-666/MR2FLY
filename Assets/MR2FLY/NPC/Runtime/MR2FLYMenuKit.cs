using UnityEngine;
using UnityEngine.UI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 主選單、設定與暫停選單共用的介面元件與色票（與部署畫面 MR2FLYBattlefieldUI 相同的戰術 HUD 風格）。
    /// 全部以 1920x1080 參考座標、中心錨點排版。
    /// </summary>
    public static class MR2FLYMenuKit
    {
        public static readonly Color Background = new Color(.035f,.05f,.06f,1);
        public static readonly Color Surface = new Color(.09f,.12f,.135f,.94f);
        public static readonly Color Line = new Color(.36f,.41f,.43f,.8f);
        public static readonly Color White = new Color(.91f,.93f,.91f,1);
        public static readonly Color Muted = new Color(.62f,.66f,.67f,1);
        public static readonly Color Yellow = new Color(.9f,.745f,.21f,1);
        public static readonly Color Red = new Color(.85f,.4f,.36f,1);
        public static readonly Color Ink = new Color(.09f,.08f,.05f,1);
        /// <summary>全息地球與資料線的青色（取自無人機鏡頭 HUD 的 Cyan，略降飽和）。</summary>
        public static readonly Color Signal = new Color(.45f,.82f,.86f,1);

        public static Color Alpha(Color c,float a) { c.a = a; return c; }

        public static Canvas Canvas(string name,Transform parent,int order)
        {
            var go = new GameObject(name,typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            go.transform.SetParent(parent,false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            Scale(go.GetComponent<CanvasScaler>());
            return canvas;
        }

        public static void Scale(CanvasScaler scaler)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.matchWidthOrHeight = .5f;
        }

        public static RectTransform Root(string name,Transform parent,Vector2 position,Vector2 size)
        {
            var root = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent,false); Place(root,position,size); return root;
        }

        public static Image Panel(string name,Transform parent,Vector2 position,Vector2 size,Color color)
        {
            var image = new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent,false); Place(image.rectTransform,position,size);
            image.color = color; image.raycastTarget = false; return image;
        }

        public static MR2FLYTacticalGraphic Frame(string name,Transform parent,Vector2 position,Vector2 size,Color fill,Color edge,float stroke = 1.5f)
        {
            var graphic = new GameObject(name,typeof(RectTransform),typeof(MR2FLYTacticalGraphic)).GetComponent<MR2FLYTacticalGraphic>();
            graphic.transform.SetParent(parent,false); Place(graphic.rectTransform,position,size);
            graphic.Configure(MR2FLYTacticalGraphic.GraphicShape.Panel,fill,edge,stroke); return graphic;
        }

        public static Text Label(string text,Transform parent,Vector2 position,Vector2 size,int fontSize,Font face,TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var label = new GameObject(text.Length>24 ? text.Substring(0,24) : text,typeof(RectTransform),typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent,false);
            label.font = face; label.fontSize = fontSize; label.alignment = anchor; label.color = White; label.text = text;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Overflow;
            Place(label.rectTransform,position,size); return label;
        }

        /// <summary>四角黃色 L 形角標。</summary>
        public static void Corners(Transform parent,Vector2 size,Color tint,float arm = 16)
        {
            for (int x=-1;x<=1;x+=2)
                for (int y=-1;y<=1;y+=2)
                {
                    Vector2 p = new Vector2(x*(size.x*.5f-2),y*(size.y*.5f-2));
                    Panel("Corner",parent,p-new Vector2(x*(arm*.5f-1),0),new Vector2(arm,2),tint);
                    Panel("Corner",parent,p-new Vector2(0,y*(arm*.5f-1)),new Vector2(2,arm),tint);
                }
        }

        /// <summary>主要按鈕：黃底深字＋右側箭頭；次要按鈕（primary=false）：深色切角框＋白字。</summary>
        public static Button Button(string text,Transform parent,Vector2 position,Vector2 size,Font face,UnityEngine.Events.UnityAction action,
                                    bool primary,int fontSize = 30,MR2FLYUISound.Cue cue = MR2FLYUISound.Cue.Confirm)
        {
            var graphic = Frame(text,parent,position,size,primary ? Yellow : Surface,primary ? Yellow : Line);
            graphic.raycastTarget = true;
            var button = graphic.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic; button.transition = Selectable.Transition.None;
            button.onClick.AddListener(action);
            var glow = Panel("Hover Highlight",graphic.transform,Vector2.zero,size-Vector2.one*6,new Color(1,1,1,0));
            var caption = Label(text,graphic.transform,Vector2.zero,size,fontSize,face,TextAnchor.MiddleCenter);
            caption.color = primary ? Ink : White; caption.gameObject.name = "Caption";
            if (primary)
            {
                var arrow = Label("›",graphic.transform,new Vector2(size.x*.5f-36,2),new Vector2(30,size.y),fontSize+14,face,TextAnchor.MiddleCenter);
                arrow.color = Ink; arrow.gameObject.name = "Arrow";
            }
            button.gameObject.AddComponent<MR2FLYUIFeedback>().Initialize(glow,cue);
            return button;
        }

        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        public static void Place(RectTransform rect,Vector2 position,Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one*.5f;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }
    }
}
