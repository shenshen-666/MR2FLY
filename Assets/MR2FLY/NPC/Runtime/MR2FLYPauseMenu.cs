using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static MR2FLY.NPC.MR2FLYMenuKit;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 飛行中按 Esc 開啟的暫停選單：時間與遊戲聲音暫停（介面音效照常），
    /// 選項：繼續任務、設定、重新部署、返回主選單（後兩者會放棄目前任務，先確認）。
    /// </summary>
    public sealed class MR2FLYPauseMenu : MonoBehaviour
    {
        [Tooltip("暫停面板淡入淡出秒數（不受暫停影響）。")]
        [Range(0,1)] [SerializeField] private float fadeSeconds = .15f;

        private static readonly string[] Titles = { "繼續任務", "設定", "重新部署", "返回主選單" };
        private MR2FLYBattlefieldMission mission;
        private GameObject canvas;
        private CanvasGroup group;
        private Button[] buttons;
        private MR2FLYSettingsPanel settings;
        private MR2FLYConfirmDialog confirm;
        private int focus;
        private bool paused, relockCursor;
        private float fade;

        public bool IsPaused => paused;

        public void Initialize(MR2FLYBattlefieldMission owner)
        {
            mission = owner;
            var c = MR2FLYMenuKit.Canvas("Pause Menu Canvas",null,70);   // 高於開場過場（60）
            canvas = c.gameObject;
            group = canvas.AddComponent<CanvasGroup>();
            var root = (Transform)c.transform;
            var dim = Panel("Dim",root,Vector2.zero,Vector2.zero,new Color(0,0,0,.66f)); Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            var size = new Vector2(620,600);
            var sheet = Frame("Pause Sheet",root,Vector2.zero,size,new Color(.06f,.085f,.1f,.97f),Line);
            Corners(sheet.transform,size,Yellow);
            Label("任 務 暫 停",sheet.transform,new Vector2(-40,size.y*.5f-58),new Vector2(460,60),42,MR2FLYFonts.Heading);
            Label("PAUSED",sheet.transform,new Vector2(size.x*.5f-110,size.y*.5f-58),new Vector2(160,40),22,MR2FLYFonts.Label,TextAnchor.MiddleRight).color = Muted;
            Panel("Accent",sheet.transform,new Vector2(-size.x*.5f+54,size.y*.5f-100),new Vector2(28,3),Yellow);
            Panel("Rule",sheet.transform,new Vector2(0,size.y*.5f-100),new Vector2(size.x-80,1),Line);
            buttons = new Button[Titles.Length];
            for (int i=0;i<Titles.Length;i++)
            {
                int index = i;
                buttons[i] = MR2FLYMenuKit.Button(Titles[i],sheet.transform,new Vector2(0,130-i*96),new Vector2(size.x-80,78),MR2FLYFonts.Heading,
                    () => Choose(index),i == 0,30,i == 0 ? MR2FLYUISound.Cue.Confirm : MR2FLYUISound.Cue.Select);
                buttons[i].gameObject.AddComponent<MR2FLYHoverRelay>().Entered = () => SetFocus(index);
            }
            var hint = Label("↑↓ 選擇　ENTER 確認　ESC 繼續",sheet.transform,new Vector2(0,-size.y*.5f+40),new Vector2(size.x-80,30),18,MR2FLYFonts.Body,TextAnchor.MiddleCenter);
            hint.color = Alpha(Muted,.8f);
            settings = MR2FLYSettingsPanel.Create(root);
            confirm = MR2FLYConfirmDialog.Create(root);
            canvas.SetActive(false);
        }

        private void Pause()
        {
            paused = true;
            Time.timeScale = 0;
            AudioListener.pause = true;   // 車輛、槍聲、無人機聲暫停；介面音效設定為不受影響
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            canvas.SetActive(true);
            fade = 0; group.alpha = 0; group.interactable = group.blocksRaycasts = true;
            SetFocus(0);
            MR2FLYUISound.Play(MR2FLYUISound.Cue.Select);
        }

        private void Resume()
        {
            paused = false;
            Time.timeScale = 1;
            AudioListener.pause = false;
            group.interactable = group.blocksRaycasts = false;
            // 無人機控制器同一幀也會處理 Esc（放開游標），延到 LateUpdate 再鎖回
            relockCursor = mission.Drone != null && mission.Drone.IsFlying;
        }

        private void Choose(int index)
        {
            SetFocus(index);
            switch (index)
            {
                case 0: Resume(); break;
                case 1: settings.Open(null); break;
                case 2: confirm.Ask("重新部署","放棄本次任務？進度不會保留。","重新部署",() => mission.Restart()); break;
                case 3: confirm.Ask("返回主選單","放棄本次任務？進度不會保留。","返回",() => mission.ReturnToMainMenu()); break;
            }
        }

        private void SetFocus(int index)
        {
            focus = (index+buttons.Length)%buttons.Length;
            for (int i=0;i<buttons.Length;i++)
            {
                var frame = (MR2FLYTacticalGraphic)buttons[i].targetGraphic;
                if (i == 0) { buttons[i].transform.localScale = Vector3.one*(focus == 0 ? 1.03f : 1); continue; }
                frame.BorderColor = i == focus ? White : Line;
            }
        }

        private void Update()
        {
            var k = Keyboard.current; var pad = Gamepad.current;
            bool esc = (k != null && k.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
            if (!paused)
            {
                if (canvas.activeSelf)
                {
                    fade = Mathf.MoveTowards(fade,0,Time.unscaledDeltaTime/Mathf.Max(.01f,fadeSeconds));
                    group.alpha = fade;
                    if (fade <= 0) canvas.SetActive(false);
                }
                // 只在實際飛行中（不含開場過場、回放與結算）可暫停
                bool replaying = mission.Replay != null && mission.Replay.IsPlaying;
                if (esc && mission.IsActive && !mission.HasResult && !replaying) Pause();
                return;
            }
            fade = Mathf.MoveTowards(fade,1,Time.unscaledDeltaTime/Mathf.Max(.01f,fadeSeconds));
            group.alpha = fade;
            if (settings.IsOpen || confirm.IsOpen || settings.ClosedFrame == Time.frameCount || confirm.ClosedFrame == Time.frameCount) return;
            bool up = (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || (pad != null && pad.dpad.up.wasPressedThisFrame);
            bool down = (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame)) || (pad != null && pad.dpad.down.wasPressedThisFrame);
            bool enter = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            bool back = esc || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (back) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Select); Resume(); return; }
            if (up) { SetFocus(focus-1); MR2FLYUISound.Play(MR2FLYUISound.Cue.Hover); }
            if (down) { SetFocus(focus+1); MR2FLYUISound.Play(MR2FLYUISound.Cue.Hover); }
            if (enter) { MR2FLYUISound.Play(focus == 0 ? MR2FLYUISound.Cue.Confirm : MR2FLYUISound.Cue.Select); Choose(focus); }
        }

        private void LateUpdate()
        {
            if (!relockCursor) return;
            relockCursor = false;
            if (paused || Application.platform == RuntimePlatform.Android) return;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }

        // 失去焦點（切到其他視窗）時自動暫停
        private void OnApplicationFocus(bool focused)
        {
            if (!focused && !paused && mission != null && mission.IsActive && !mission.HasResult && !Application.isEditor) Pause();
        }

        private void OnDestroy()
        {
            if (canvas != null) Destroy(canvas);
            if (paused) { Time.timeScale = 1; AudioListener.pause = false; }
        }
    }
}
