using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static MR2FLY.NPC.MR2FLYMenuKit;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 確認對話框（退出遊戲、放棄任務等不可復原的動作）。預設焦點在「取消」；
    /// ←→ 切換、Enter 確定、Esc 取消。
    /// </summary>
    public sealed class MR2FLYConfirmDialog : MonoBehaviour
    {
        [Tooltip("對話框淡入淡出秒數。")]
        [Range(0,1)] [SerializeField] private float fadeSeconds = .15f;

        private CanvasGroup group;
        private Text title, message, confirmCaption;
        private Button cancel, confirm;
        private Action onConfirm;
        private bool open, confirmFocused;
        private float fade;

        public bool IsOpen => open;
        /// <summary>關閉當幀的 frameCount（同一幀的 Esc 不再交給外層選單）。</summary>
        public int ClosedFrame { get; private set; } = -1;

        public static MR2FLYConfirmDialog Create(Transform parent)
        {
            var root = new GameObject("Confirm Dialog",typeof(RectTransform),typeof(CanvasGroup),typeof(Image));
            root.transform.SetParent(parent,false);
            Stretch((RectTransform)root.transform);
            var dim = root.GetComponent<Image>(); dim.color = new Color(0,0,0,.7f); dim.raycastTarget = true;
            var dialog = root.AddComponent<MR2FLYConfirmDialog>();
            dialog.Build();
            root.SetActive(false);
            return dialog;
        }

        private void Build()
        {
            group = GetComponent<CanvasGroup>();
            var size = new Vector2(720,320);
            var sheet = Frame("Dialog Sheet",transform,Vector2.zero,size,new Color(.06f,.085f,.1f,.98f),Line);
            Corners(sheet.transform,size,Red);
            Panel("Warning Bar",sheet.transform,new Vector2(-size.x*.5f+3,40),new Vector2(4,110),Red);
            title = Label("",sheet.transform,new Vector2(30,96),new Vector2(size.x-120,56),36,MR2FLYFonts.Heading);
            message = Label("",sheet.transform,new Vector2(30,30),new Vector2(size.x-120,60),22,MR2FLYFonts.Body);
            message.color = Muted;
            cancel = MR2FLYMenuKit.Button("取消",sheet.transform,new Vector2(-165,-94),new Vector2(300,72),MR2FLYFonts.Heading,Cancel,false,26,MR2FLYUISound.Cue.Select);
            confirm = MR2FLYMenuKit.Button("確定",sheet.transform,new Vector2(165,-94),new Vector2(300,72),MR2FLYFonts.Heading,Accept,true,26);
            ((MR2FLYTacticalGraphic)confirm.targetGraphic).color = Red;
            ((MR2FLYTacticalGraphic)confirm.targetGraphic).BorderColor = Red;
            confirmCaption = confirm.transform.Find("Caption").GetComponent<Text>();
            confirmCaption.color = White;
            confirm.transform.Find("Arrow").GetComponent<Text>().color = White;
            cancel.gameObject.AddComponent<MR2FLYHoverRelay>().Entered = () => Focus(false);
            confirm.gameObject.AddComponent<MR2FLYHoverRelay>().Entered = () => Focus(true);
        }

        public void Ask(string heading,string body,string confirmText,Action accepted)
        {
            title.text = heading; message.text = body; confirmCaption.text = confirmText;
            onConfirm = accepted;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            open = true; fade = 0; group.alpha = 0;
            group.interactable = group.blocksRaycasts = true;
            Focus(false);
        }

        private void Focus(bool onConfirm)
        {
            confirmFocused = onConfirm;
            ((MR2FLYTacticalGraphic)cancel.targetGraphic).BorderColor = onConfirm ? Line : White;
            confirm.transform.localScale = Vector3.one*(onConfirm ? 1.03f : 1);
        }

        private void Cancel() => Close(false);
        private void Accept() => Close(true);

        private void Close(bool accepted)
        {
            if (!open) return;
            open = false;
            ClosedFrame = Time.frameCount;
            group.interactable = group.blocksRaycasts = false;
            var action = onConfirm; onConfirm = null;
            if (accepted) action?.Invoke();
        }

        private void Update()
        {
            fade = Mathf.MoveTowards(fade,open ? 1 : 0,Time.unscaledDeltaTime/Mathf.Max(.01f,fadeSeconds));
            group.alpha = fade;
            if (!open) { if (fade <= 0) gameObject.SetActive(false); return; }
            var k = Keyboard.current; var pad = Gamepad.current;
            bool side = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame
                                       || k.aKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame))
                        || (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame));
            bool enter = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame))
                         || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            bool back = (k != null && k.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (back) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Select); Cancel(); return; }
            if (side) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Hover); Focus(!confirmFocused); }
            if (enter) { MR2FLYUISound.Play(confirmFocused ? MR2FLYUISound.Cue.Confirm : MR2FLYUISound.Cue.Select); if (confirmFocused) Accept(); else Cancel(); }
        }
    }
}
