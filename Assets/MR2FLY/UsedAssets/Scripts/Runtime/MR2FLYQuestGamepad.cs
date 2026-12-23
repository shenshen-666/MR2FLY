using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR;
using XRCommonUsages = UnityEngine.XR.CommonUsages;
using XRInputDevice = UnityEngine.XR.InputDevice;

namespace MR2FLY
{
    /// <summary>
    /// 把 Quest Touch 控制器轉成一支虛擬 Xbox 手把，讓選單、部署地圖、暫停、設定與飛行操作
    /// 全部沿用既有的手把邏輯（Gamepad.current 與 MR2FLYControls 的手把綁定），設定中的手把重新綁定也同樣適用。
    /// 對應：左搖桿＝左搖桿、右搖桿＝右搖桿（VR 飛行時為快速轉向）、A／B／X／Y＝A／B／X／Y、
    /// 右扳機＝RT（俯衝）、左扳機＝LT、右握把＝RB（上升）、左握把＝LB（下降）、左手選單鍵＝Menu（暫停）。
    /// 沒有頭戴裝置或控制器時不建立任何裝置。
    /// </summary>
    public static class MR2FLYQuestGamepad
    {
        private static Gamepad pad;
        private static bool installed;

        public static void Install()
        {
            if (installed) return;
            installed = true;
            InputSystem.onBeforeUpdate += Feed;
        }

        private static void Feed()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic || !XRSettings.isDeviceActive) return;
            XRInputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            XRInputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (!left.isValid && !right.isValid) return;
            if (pad == null || !pad.added) pad = InputSystem.AddDevice<Gamepad>("MR2FLY Quest Touch");

            var state = new GamepadState
            {
                leftStick = Axis(left, XRCommonUsages.primary2DAxis),
                rightStick = Axis(right, XRCommonUsages.primary2DAxis),
                leftTrigger = Value(left, XRCommonUsages.trigger),
                rightTrigger = Value(right, XRCommonUsages.trigger),
            };
            state = state
                .WithButton(GamepadButton.South, Button(right, XRCommonUsages.primaryButton))
                .WithButton(GamepadButton.East, Button(right, XRCommonUsages.secondaryButton))
                .WithButton(GamepadButton.West, Button(left, XRCommonUsages.primaryButton))
                .WithButton(GamepadButton.North, Button(left, XRCommonUsages.secondaryButton))
                .WithButton(GamepadButton.RightShoulder, Button(right, XRCommonUsages.gripButton))
                .WithButton(GamepadButton.LeftShoulder, Button(left, XRCommonUsages.gripButton))
                .WithButton(GamepadButton.LeftStick, Button(left, XRCommonUsages.primary2DAxisClick))
                .WithButton(GamepadButton.RightStick, Button(right, XRCommonUsages.primary2DAxisClick))
                .WithButton(GamepadButton.Start, Button(left, XRCommonUsages.menuButton));
            InputSystem.QueueStateEvent(pad, state);

            // 有實際操作時讓它成為 Gamepad.current（同時接著 Xbox 手把時，以最後操作的那支為準）
            if (state.buttons != 0 || state.leftStick.sqrMagnitude > .04f || state.rightStick.sqrMagnitude > .04f
                || state.leftTrigger > .2f || state.rightTrigger > .2f)
                pad.MakeCurrent();
        }

        private static Vector2 Axis(XRInputDevice device, InputFeatureUsage<Vector2> usage)
            => device.isValid && device.TryGetFeatureValue(usage, out Vector2 value) ? value : Vector2.zero;

        private static float Value(XRInputDevice device, InputFeatureUsage<float> usage)
            => device.isValid && device.TryGetFeatureValue(usage, out float value) ? value : 0f;

        private static bool Button(XRInputDevice device, InputFeatureUsage<bool> usage)
            => device.isValid && device.TryGetFeatureValue(usage, out bool value) && value;
    }
}
