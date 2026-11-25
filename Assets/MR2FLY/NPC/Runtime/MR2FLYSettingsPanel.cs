using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static MR2FLY.NPC.MR2FLYMenuKit;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 設定面板（主選單與飛行中暫停選單共用），三個分頁：
    ///   一般：遊戲聲音、介面音效、音樂音量、AI 視覺辨識；
    ///   鍵盤滑鼠：滑鼠靈敏度、反轉垂直視角、按鍵綁定；
    ///   手把控制器：視角靈敏度、反轉垂直視角、按鍵綁定（Xbox 按鍵名稱）。
    /// 數值即時生效並存檔。操作：↑↓ 選擇、←→ 調整、Enter 切換／綁定、Q／E（LB／RB）換分頁、Esc（B）返回；
    /// 最上方的分頁列也是一列，選到後按 ←→（十字鍵／左搖桿）切換分頁，手把不必記 LB／RB。
    /// </summary>
    public sealed class MR2FLYSettingsPanel : MonoBehaviour
    {
        [Tooltip("鍵盤 ←→ 每按一次調整的音量幅度（0.05 = 5%）。")]
        [Range(.01f,.25f)] [SerializeField] private float keyboardStep = .05f;
        [Tooltip("鍵盤 ←→ 每按一次調整的靈敏度倍率幅度。")]
        [Range(.05f,.5f)] [SerializeField] private float sensitivityStep = .1f;
        [Tooltip("面板開啟／關閉的淡入淡出秒數。")]
        [Range(0,1)] [SerializeField] private float fadeSeconds = .18f;

        private const float Width = 1000, Height = 880, RowHeight = 74, BindHeight = 54;
        private static readonly string[] TabNames = { "一般", "鍵盤滑鼠", "手把控制器" };

        /// <summary>可聚焦的一列：adjust(-1/+1) 處理 ←→；activate 處理 Enter／點擊；refresh 重畫數值。</summary>
        private sealed class Entry
        {
            public Image glow, bar;
            public Action<int> adjust;
            public Action activate, refresh;
        }

        private CanvasGroup group;
        private Action closed;
        private Font heading, body, numeric;
        private RectTransform[] pages;
        private MR2FLYTacticalGraphic[] tabs;
        private Text[] tabTexts;
        private readonly List<Entry>[] entries = { new List<Entry>(), new List<Entry>(), new List<Entry>() };
        private Entry resetEntry, doneEntry, tabEntry;
        private Button resetButton, doneButton;
        private Text padStatus, hint, tabKeys;
        private int tab, focus;
        private bool open, syncing;
        private float fade, lastTick;
        private InputActionRebindingExtensions.RebindingOperation rebinding;
        private Text rebindingText;
        private int inputResumeFrame;

        public bool IsOpen => open;
        /// <summary>關閉當幀的 frameCount：同一幀的 Esc 不再讓外層選單處理（避免一次 Esc 連關兩層）。</summary>
        public int ClosedFrame { get; private set; } = -1;

        /// <summary>在 parent（全螢幕的 RectTransform）下建立面板；預設隱藏。</summary>
        public static MR2FLYSettingsPanel Create(Transform parent)
        {
            var root = new GameObject("Settings Panel",typeof(RectTransform),typeof(CanvasGroup),typeof(Image));
            root.transform.SetParent(parent,false);
            Stretch((RectTransform)root.transform);
            var dim = root.GetComponent<Image>(); dim.color = new Color(0,0,0,.62f); dim.raycastTarget = true;   // 擋住後方選單的點擊
            var panel = root.AddComponent<MR2FLYSettingsPanel>();
            panel.Build();
            root.SetActive(false);
            return panel;
        }

        // ───────────────────────────── 建構 ─────────────────────────────

        private void Build()
        {
            group = GetComponent<CanvasGroup>();
            heading = MR2FLYFonts.Heading; body = MR2FLYFonts.Body; numeric = MR2FLYFonts.Numeric;
            var sheet = Frame("Settings Sheet",transform,Vector2.zero,new Vector2(Width,Height),new Color(.06f,.085f,.1f,.97f),Line);
            Corners(sheet.transform,new Vector2(Width,Height),Yellow);
            float left = -Width*.5f+40, top = Height*.5f;
            LeftText(sheet.transform,"設 定",left,top-52,300,42,heading);
            Label("SETTINGS",sheet.transform,new Vector2(Width*.5f-40-120,top-52),new Vector2(240,40),22,MR2FLYFonts.Label,TextAnchor.MiddleRight).color = Muted;
            Panel("Accent",sheet.transform,new Vector2(left+14,top-92),new Vector2(28,3),Yellow);
            Panel("Rule",sheet.transform,new Vector2(0,top-92),new Vector2(Width-80,1),Line);

            // 分頁列
            tabs = new MR2FLYTacticalGraphic[3]; tabTexts = new Text[3];
            for (int i=0;i<3;i++)
            {
                int index = i;
                var t = Frame("Tab "+TabNames[i],sheet.transform,new Vector2(left+110+i*230,top-136),new Vector2(220,50),Color.clear,Line);
                t.raycastTarget = true;
                var b = t.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
                b.onClick.AddListener(() => SetTab(index,true));
                tabTexts[i] = Label(TabNames[i],t.transform,Vector2.zero,new Vector2(220,50),24,heading,TextAnchor.MiddleCenter);
                tabs[i] = t;
            }
            tabKeys = Label("",sheet.transform,new Vector2(Width*.5f-40-110,top-136),new Vector2(220,30),17,body,TextAnchor.MiddleRight);
            tabKeys.color = Alpha(Muted,.8f);
            tabEntry = new Entry { adjust = dir => SetTab(tab+dir,true), activate = () => SetTab(tab+1,true) };

            pages = new RectTransform[3];
            for (int i=0;i<3;i++) pages[i] = Root("Page "+TabNames[i],sheet.transform,Vector2.zero,new Vector2(Width,Height));
            BuildGeneral(pages[0],top-196);
            BuildKeyboard(pages[1],top-196);
            BuildGamepad(pages[2],top-196);

            resetButton = MR2FLYMenuKit.Button("恢復預設",sheet.transform,new Vector2(left+150,-Height*.5f+62),new Vector2(300,70),heading,ResetDefaults,false,26,MR2FLYUISound.Cue.Select);
            doneButton = MR2FLYMenuKit.Button("完成",sheet.transform,new Vector2(Width*.5f-40-170,-Height*.5f+62),new Vector2(340,70),heading,Close,true,30,MR2FLYUISound.Cue.Select);
            resetEntry = new Entry { activate = ResetDefaults };
            doneEntry = new Entry { activate = Close };
            resetButton.gameObject.AddComponent<MR2FLYHoverRelay>().Entered = () => FocusEntry(resetEntry);
            doneButton.gameObject.AddComponent<MR2FLYHoverRelay>().Entered = () => FocusEntry(doneEntry);
            hint = Label("",sheet.transform,new Vector2(0,-Height*.5f+128),new Vector2(Width-80,30),18,body,TextAnchor.MiddleCenter);
            hint.color = Alpha(Muted,.8f);
        }

        private void BuildGeneral(Transform page,float y)
        {
            Section(page,"音訊",ref y);
            SliderRow(page,0,ref y,"遊戲聲音","所有聲音的總音量",() => MR2FLYGameSettings.MasterVolume,v => MR2FLYGameSettings.MasterVolume = v,0,1,keyboardStep,v => Mathf.RoundToInt(v*100)+"%");
            SliderRow(page,0,ref y,"介面音效","按鈕與選單音效",() => MR2FLYGameSettings.InterfaceVolume,v => MR2FLYGameSettings.InterfaceVolume = v,0,1,keyboardStep,v => Mathf.RoundToInt(v*100)+"%");
            SliderRow(page,0,ref y,"音樂音量","選單與開場音樂",() => MR2FLYGameSettings.MusicVolume,v => MR2FLYGameSettings.MusicVolume = v,0,1,keyboardStep,v => Mathf.RoundToInt(v*100)+"%");
            y -= 8;
            Section(page,"畫面",ref y);
            SwitchRow(page,0,ref y,"AI 視覺辨識","框選人員與目標；關閉可提升效能",() => MR2FLYGameSettings.AiRecognition,v => MR2FLYGameSettings.AiRecognition = v);
            SwitchRow(page,0,ref y,"第三人稱監看","右側兩個監看畫面；關閉可提升效能",() => MR2FLYGameSettings.ThirdPersonFeeds,v => MR2FLYGameSettings.ThirdPersonFeeds = v);
        }

        private void BuildKeyboard(Transform page,float y)
        {
            Section(page,"視角",ref y);
            SliderRow(page,1,ref y,"滑鼠靈敏度","視角轉動與俯衝瞄準",() => MR2FLYControls.MouseSensitivity,v => MR2FLYControls.MouseSensitivity = v,.1f,3,sensitivityStep,v => v.ToString("0.0")+"x");
            SwitchRow(page,1,ref y,"反轉垂直視角","滑鼠上推改為低頭",() => MR2FLYControls.MouseInvertY,v => MR2FLYControls.MouseInvertY = v);
            y -= 8;
            Section(page,"按鍵",ref y);
            BindingGrid(page,1,y,MR2FLYControls.KeyboardSlots,false);
        }

        private void BuildGamepad(Transform page,float y)
        {
            Section(page,"視角",ref y);
            SliderRow(page,2,ref y,"視角靈敏度","右搖桿轉動與俯衝瞄準",() => MR2FLYControls.PadSensitivity,v => MR2FLYControls.PadSensitivity = v,.1f,3,sensitivityStep,v => v.ToString("0.0")+"x");
            SwitchRow(page,2,ref y,"反轉垂直視角","搖桿上推改為低頭",() => MR2FLYControls.PadInvertY,v => MR2FLYControls.PadInvertY = v);
            y -= 8;
            Section(page,"按鍵",ref y);
            BindingGrid(page,2,y,MR2FLYControls.GamepadSlots,true);
            int gridRows = (MR2FLYControls.GamepadSlots.Length+1)/2;
            padStatus = LeftText(page,"",-Width*.5f+40,y-gridRows*BindHeight+8,400,18,body);
        }

        private void Section(Transform parent,string title,ref float y)
        {
            LeftText(parent,title,-Width*.5f+40,y,200,20,heading).color = Yellow;
            Panel("Section Rule",parent,new Vector2(80,y),new Vector2(Width-280,1),Alpha(Line,.45f));
            y -= 48;
        }

        // 一列的共同外觀：可點的淡色底、左側黃色焦點條、標題與一行說明（左緣與區段標題對齊）
        private Entry Row(Transform parent,int page,Vector2 center,Vector2 size,string title,string note)
        {
            var glow = Panel("Row "+title,parent,center,size,new Color(1,1,1,0));
            glow.raycastTarget = true;
            var entry = new Entry { glow = glow };
            entry.bar = Panel("Focus Bar",glow.transform,new Vector2(-size.x*.5f+2,0),new Vector2(4,size.y-16),Yellow);
            entry.bar.enabled = false;
            glow.gameObject.AddComponent<MR2FLYHoverRelay>().Entered = () => FocusEntry(entry);
            float textLeft = -size.x*.5f+12;   // 列寬左緣 + 12 = 面板左緣 + 40，與區段標題對齊
            if (note == null) LeftText(glow.transform,title,textLeft,0,220,24,heading);
            else
            {
                LeftText(glow.transform,title,textLeft,12,300,28,heading);
                LeftText(glow.transform,note,textLeft,-20,420,17,body).color = Muted;
            }
            entries[page].Add(entry);
            return entry;
        }

        private void SliderRow(Transform parent,int page,ref float y,string title,string note,Func<float> get,Action<float> set,float min,float max,float step,Func<float,string> format)
        {
            var size = new Vector2(Width-56,RowHeight-8);
            var entry = Row(parent,page,new Vector2(0,y),size,title,note);
            var slider = MakeSlider(entry.glow.transform,new Vector2(140,0),new Vector2(360,32),min,max);
            var value = Label("",entry.glow.transform,new Vector2(size.x*.5f-16-60,0),new Vector2(120,40),26,numeric,TextAnchor.MiddleRight);
            value.color = Yellow;
            slider.onValueChanged.AddListener(v =>
            {
                value.text = format(v);
                if (syncing) return;
                set(v);
                // 調整時播放短促提示音，直接聽到新音量（節流避免拖動時連發）
                if (Time.unscaledTime-lastTick>.07f) { lastTick = Time.unscaledTime; MR2FLYUISound.Play(MR2FLYUISound.Cue.Hover); }
            });
            entry.refresh = () => { slider.value = get(); value.text = format(slider.value); };
            entry.adjust = dir => slider.value = Mathf.Clamp(Mathf.Round((slider.value+dir*step)/step)*step,min,max);
            y -= RowHeight;
        }

        private void SwitchRow(Transform parent,int page,ref float y,string title,string note,Func<bool> get,Action<bool> set)
        {
            var size = new Vector2(Width-56,RowHeight-8);
            var entry = Row(parent,page,new Vector2(0,y),size,title,note);
            var frame = Frame("Switch",entry.glow.transform,new Vector2(size.x*.5f-16-110,0),new Vector2(220,46),Alpha(Background,.9f),Line);
            Image on = null, off = null; Text onText = null, offText = null;
            on = Segment(frame.transform,new Vector2(-55,0),"開",() => Apply(true),out onText);
            off = Segment(frame.transform,new Vector2(55,0),"關",() => Apply(false),out offText);
            void Paint()
            {
                bool v = get();
                on.color = v ? Yellow : Color.clear; onText.color = v ? Ink : Muted;
                off.color = v ? Color.clear : Alpha(Red,.85f); offText.color = v ? Muted : White;
            }
            void Apply(bool v)
            {
                if (get() == v) return;
                set(v); MR2FLYUISound.Play(MR2FLYUISound.Cue.Select); Paint();
            }
            entry.refresh = Paint;
            entry.adjust = dir => Apply(dir < 0);
            entry.activate = () => Apply(!get());
            y -= RowHeight;
        }

        private Image Segment(Transform parent,Vector2 position,string text,Action click,out Text caption)
        {
            var image = Panel("Switch "+text,parent,position,new Vector2(104,38),Color.clear);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            var nav = button.navigation; nav.mode = Navigation.Mode.None; button.navigation = nav;
            button.onClick.AddListener(() => click());
            caption = Label(text,image.transform,Vector2.zero,new Vector2(104,38),22,heading,TextAnchor.MiddleCenter);
            return image;
        }

        // 按鍵綁定：兩欄，每列左邊動作名稱、右邊按鍵框；點擊後按下新按鍵
        private void BindingGrid(Transform parent,int page,float y,MR2FLYControls.Slot[] slots,bool gamepad)
        {
            float column = (Width-56-16)*.5f;
            for (int i=0;i<slots.Length;i++)
            {
                var slot = slots[i];
                float x = (i%2==0 ? -1 : 1)*(column*.5f+8);
                var entry = Row(parent,page,new Vector2(x,y-(i/2)*BindHeight),new Vector2(column,BindHeight-8),slot.label,null);
                var key = Frame("Key",entry.glow.transform,new Vector2(column*.5f-16-90,0),new Vector2(180,38),Alpha(Background,.9f),Line);
                var keyText = Label("",key.transform,Vector2.zero,new Vector2(176,38),20,heading,TextAnchor.MiddleCenter);
                var click = entry.glow.gameObject.AddComponent<Button>();
                click.transition = Selectable.Transition.None;
                var nav = click.navigation; nav.mode = Navigation.Mode.None; click.navigation = nav;
                entry.refresh = () => { if (rebindingText != keyText) keyText.text = MR2FLYControls.DisplayName(slot); keyText.color = White; };
                entry.activate = () => StartCoroutine(Rebind(slot,gamepad,keyText));
                click.onClick.AddListener(() => { if (rebinding == null) { FocusEntry(entry); entry.activate(); } });
            }
        }

        private Slider MakeSlider(Transform parent,Vector2 position,Vector2 size,float min,float max)
        {
            var root = new GameObject("Slider",typeof(RectTransform),typeof(Slider)).GetComponent<RectTransform>();
            root.SetParent(parent,false); Place(root,position,size);
            var track = Panel("Track",root,Vector2.zero,new Vector2(size.x,6),Alpha(Line,.7f));
            track.raycastTarget = true;   // 點在軌道上也能拖動
            for (int i=0;i<=4;i++) Panel("Tick",root,new Vector2(-size.x*.5f+size.x*i/4f,-14),new Vector2(1,6),Alpha(Muted,.6f));
            var fillArea = Root("Fill Area",root,Vector2.zero,new Vector2(size.x,6));
            var fill = Panel("Fill",fillArea,Vector2.zero,Vector2.zero,Yellow);
            var handleArea = Root("Handle Area",root,Vector2.zero,new Vector2(size.x,size.y));
            var handle = Frame("Handle",handleArea,Vector2.zero,new Vector2(16,size.y),White,Ink,1.5f);
            handle.raycastTarget = true;
            var slider = root.GetComponent<Slider>();
            slider.fillRect = fill.rectTransform; slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle; slider.transition = Selectable.Transition.None;
            slider.direction = Slider.Direction.LeftToRight; slider.minValue = min; slider.maxValue = max;
            var nav = slider.navigation; nav.mode = Navigation.Mode.None; slider.navigation = nav;   // 鍵盤由本面板自行處理
            fill.rectTransform.sizeDelta = Vector2.zero;
            handle.rectTransform.sizeDelta = new Vector2(16,0);
            return slider;
        }

        private static Text LeftText(Transform parent,string text,float left,float y,float width,int size,Font face)
            => Label(text,parent,new Vector2(left+width*.5f,y),new Vector2(width,size+16),size,face);

        // ───────────────────────────── 開關 ─────────────────────────────

        public void Open(Action onClosed)
        {
            closed = onClosed;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            open = true; fade = 0; group.alpha = 0;
            group.interactable = group.blocksRaycasts = true;
            SetTab(0,false);
        }

        public void Close()
        {
            if (!open) return;
            if (rebinding != null) { rebinding.Cancel(); return; }
            open = false;
            ClosedFrame = Time.frameCount;
            MR2FLYUISound.MuteHover(.4f);   // 關閉後游標落在後方按鈕上，不要多響一聲移入音效（與「恢復預設」只有一聲按下音一致）
            MR2FLYGameSettings.Save();
            MR2FLYControls.Save();
            group.interactable = group.blocksRaycasts = false;
            var callback = closed; closed = null;
            callback?.Invoke();
        }

        private void SetTab(int index,bool sound)
        {
            if (rebinding != null) return;
            index = (index+3)%3;
            if (sound && index != tab) MR2FLYUISound.Play(MR2FLYUISound.Cue.Select);
            tab = index;
            for (int i=0;i<3;i++)
            {
                tabTexts[i].text = TabNames[i];
                pages[i].gameObject.SetActive(i == tab);
                tabs[i].color = i == tab ? Alpha(Yellow,.12f) : Color.clear;
                tabs[i].BorderColor = i == tab ? Yellow : Line;
                tabTexts[i].color = i == tab ? White : Muted;
            }
            // 提示依目前裝置顯示：接著手把就顯示 Xbox 按鍵
            bool pad = MR2FLYControls.GamepadConnected;
            tabKeys.text = pad ? "LB / RB  切換分頁" : "Q / E  切換分頁";
            hint.text = pad ? (tab == 0 ? "十字鍵／左搖桿 選擇與調整　A 確認　B 返回" : "十字鍵／左搖桿 選擇　A 重新綁定　B 返回")
                            : (tab == 0 ? "↑↓ 選擇　←→ 調整　ESC 返回" : "↑↓ 選擇　←→ 調整　ENTER 重新綁定　ESC 返回");
            navigable = new List<Entry> { tabEntry };
            navigable.AddRange(entries[tab]);
            navigable.Add(resetEntry); navigable.Add(doneEntry);
            Refresh();
            focus = 0; Paint();
        }

        private void Refresh()
        {
            syncing = true;
            foreach (var e in entries[tab]) e.refresh?.Invoke();
            syncing = false;
            if (padStatus != null)
            {
                bool pad = MR2FLYControls.GamepadConnected;
                padStatus.text = pad ? "● 已偵測到手把" : "○ 未偵測到手把";
                padStatus.color = pad ? Signal : Muted;
            }
        }

        private void ResetDefaults()
        {
            if (tab == 0) MR2FLYGameSettings.ResetToDefaults();
            else MR2FLYControls.ResetDefaults(tab == 2);
            Refresh();
        }

        // ───────────────────────────── 焦點與輸入 ─────────────────────────────

        private List<Entry> navigable = new List<Entry>();
        private List<Entry> Navigable() => navigable;

        private void FocusEntry(Entry entry)
        {
            if (rebinding != null) return;
            int index = Navigable().IndexOf(entry);
            if (index >= 0) { focus = index; Paint(); }
        }

        private void MoveFocus(int dir)
        {
            var list = Navigable();
            focus = (focus+dir+list.Count)%list.Count;
            MR2FLYUISound.Play(MR2FLYUISound.Cue.Hover);
            Paint();
        }

        private void Paint()
        {
            var list = Navigable();
            for (int i=0;i<list.Count;i++)
            {
                if (list[i].glow == null) continue;
                list[i].glow.color = new Color(1,1,1,i == focus ? .05f : 0);
                list[i].bar.enabled = i == focus;
            }
            ((MR2FLYTacticalGraphic)resetButton.targetGraphic).BorderColor = list[focus] == resetEntry ? Yellow : Line;
            // 分頁列被選到：目前分頁底色加亮、左右加上 ‹ › 提示可切換
            bool onTabs = list[focus] == tabEntry;
            tabs[tab].color = Alpha(Yellow,onTabs ? .3f : .12f);
            tabTexts[tab].text = onTabs ? "‹  "+TabNames[tab]+"  ›" : TabNames[tab];
            doneButton.transform.localScale = Vector3.one*(list[focus] == doneEntry ? 1.03f : 1);
        }

        private IEnumerator Rebind(MR2FLYControls.Slot slot,bool gamepad,Text keyText)
        {
            if (rebinding != null) yield break;
            MR2FLYUISound.Play(MR2FLYUISound.Cue.Select);
            rebindingText = keyText;
            keyText.text = "按下按鍵…"; keyText.color = Yellow;
            inputResumeFrame = int.MaxValue;
            // 等觸發綁定的按鍵放開，避免直接把 Enter／A 綁進去
            while (AnyConfirmHeld()) yield return null;
            rebinding = MR2FLYControls.Rebind(slot,gamepad,changed =>
            {
                rebinding = null; rebindingText = null;
                inputResumeFrame = Time.frameCount+2;
                MR2FLYUISound.Play(changed ? MR2FLYUISound.Cue.Select : MR2FLYUISound.Cue.Deny);
                Refresh();
            });
        }

        private static bool AnyConfirmHeld()
        {
            var k = Keyboard.current; var pad = Gamepad.current; var mouse = Mouse.current;
            return (k != null && (k.enterKey.isPressed || k.numpadEnterKey.isPressed || k.spaceKey.isPressed))
                   || (pad != null && pad.buttonSouth.isPressed) || (mouse != null && mouse.leftButton.isPressed);
        }

        private void Update()
        {
            fade = Mathf.MoveTowards(fade,open ? 1 : 0,Time.unscaledDeltaTime/Mathf.Max(.01f,fadeSeconds));
            group.alpha = fade;
            if (!open)
            {
                if (fade <= 0) gameObject.SetActive(false);
                return;
            }
            if (rebindingText != null) rebindingText.color = Mathf.Repeat(Time.unscaledTime*2,1)<.5f ? Yellow : Alpha(Yellow,.4f);
            if (tab == 2 && padStatus != null && Time.frameCount%30 == 0) Refresh();   // 手把插拔即時更新
            if (rebinding != null || Time.frameCount < inputResumeFrame) return;

            var k = Keyboard.current; var pad = Gamepad.current;
            bool up = MR2FLYMenuInput.Up, left = MR2FLYMenuInput.Left, right = MR2FLYMenuInput.Right;
            bool down = MR2FLYMenuInput.Down || (k != null && k.tabKey.wasPressedThisFrame);
            bool enter = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            bool back = (k != null && k.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            bool prevTab = (k != null && k.qKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame);
            bool nextTab = (k != null && k.eKey.wasPressedThisFrame) || (pad != null && pad.rightShoulder.wasPressedThisFrame);
            if (back) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Select); Close(); return; }
            if (prevTab) { SetTab(tab-1,true); return; }
            if (nextTab) { SetTab(tab+1,true); return; }
            if (up) MoveFocus(-1);
            if (down) MoveFocus(1);
            var current = Navigable()[focus];
            if ((left || right) && current.adjust != null) { current.adjust(left ? -1 : 1); current = Navigable()[focus]; }
            else if (left || right) MoveFocus(left ? -1 : 1);
            if (enter && current.activate != null)
            {
                if (current == resetEntry || current == doneEntry) MR2FLYUISound.Play(MR2FLYUISound.Cue.Select);
                current.activate();
            }
        }

        private void OnDisable()
        {
            if (rebinding != null) rebinding.Cancel();
        }
    }

    /// <summary>把滑鼠移入事件轉給程式（設定列、選單項目的滑鼠聚焦）。</summary>
    public sealed class MR2FLYHoverRelay : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler
    {
        public Action Entered;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData data) => Entered?.Invoke();
    }
}
