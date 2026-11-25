using UnityEngine;
using UnityEngine.InputSystem;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 選單共用的方向輸入：鍵盤方向鍵／WASD、手把十字鍵、手把左搖桿。
    /// 按下時觸發一次；按住超過 RepeatDelay 秒後每 RepeatInterval 秒再觸發一次。
    /// 每幀只計算一次，同一幀內所有選單讀到相同結果。
    /// </summary>
    public static class MR2FLYMenuInput
    {
        /// <summary>按住後開始連續移動前的等待秒數。</summary>
        public static float RepeatDelay = .45f;
        /// <summary>連續移動的間隔秒數。</summary>
        public static float RepeatInterval = .14f;
        // 左搖桿推過 0.6 算按下、回到 0.35 以下才算放開（避免在臨界值附近抖動而連跳）
        private const float StickPress = .6f, StickRelease = .35f;

        private static int frame = -1;
        private static readonly bool[] held = new bool[4], fired = new bool[4];
        private static readonly float[] nextRepeat = new float[4];

        public static bool Up => Get(0);
        public static bool Down => Get(1);
        public static bool Left => Get(2);
        public static bool Right => Get(3);

        private static bool Get(int direction) { Refresh(); return fired[direction]; }

        private static void Refresh()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            var k = Keyboard.current; var pad = Gamepad.current;
            Vector2 stick = pad != null ? pad.leftStick.ReadValue() : Vector2.zero;
            if (Mathf.Abs(stick.x) > Mathf.Abs(stick.y)) stick.y = 0; else stick.x = 0;   // 斜推只取主要方向
            float now = Time.unscaledTime;
            for (int d=0;d<4;d++)
            {
                bool key = k != null && (d == 0 ? k.upArrowKey.isPressed || k.wKey.isPressed
                                       : d == 1 ? k.downArrowKey.isPressed || k.sKey.isPressed
                                       : d == 2 ? k.leftArrowKey.isPressed || k.aKey.isPressed
                                       : k.rightArrowKey.isPressed || k.dKey.isPressed);
                bool dpad = pad != null && (d == 0 ? pad.dpad.up.isPressed : d == 1 ? pad.dpad.down.isPressed
                                          : d == 2 ? pad.dpad.left.isPressed : pad.dpad.right.isPressed);
                float axis = d == 0 ? stick.y : d == 1 ? -stick.y : d == 2 ? -stick.x : stick.x;
                bool down = key || dpad || axis > (held[d] ? StickRelease : StickPress);
                fired[d] = false;
                if (down && !held[d]) { fired[d] = true; nextRepeat[d] = now+RepeatDelay; }
                else if (down && now >= nextRepeat[d]) { fired[d] = true; nextRepeat[d] = now+RepeatInterval; }
                held[d] = down;
            }
        }
    }
}
