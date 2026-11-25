using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MR2FLY
{
    /// <summary>
    /// 飛行操作的輸入對應（鍵盤滑鼠＋手把，Xbox 按鍵名稱），可在設定中重新綁定，綁定與靈敏度存在 PlayerPrefs。
    /// 每個動作有兩個綁定：鍵盤（移動為 WASD 四向組合）與手把。滑鼠視角固定使用滑鼠移動，不可綁定。
    /// </summary>
    public static class MR2FLYControls
    {
        public const string KeyboardGroup = "Keyboard", GamepadGroup = "Gamepad";
        private const string BindingKey = "Rotor.Controls.Bindings";
        private const string MouseKey = "Rotor.Controls.MouseSensitivity", PadKey = "Rotor.Controls.PadSensitivity";
        private const string MouseInvertKey = "Rotor.Controls.MouseInvertY", PadInvertKey = "Rotor.Controls.PadInvertY";

        /// <summary>設定畫面中的一列可綁定項目。</summary>
        public struct Slot
        {
            public string label;
            public InputAction action;
            public int bindingIndex;
            public bool stick;   // 手把搖桿（只接受搖桿）
        }

        private static InputActionMap map;
        private static InputAction move, ascend, descend, strike, takeoff, land, look;
        private static Slot[] keyboardSlots, gamepadSlots;
        private static float mouseSensitivity = -1, padSensitivity = -1;
        private static int mouseInvert = -1, padInvert = -1;

        public static InputAction Move { get { Init(); return move; } }
        public static InputAction Ascend { get { Init(); return ascend; } }
        public static InputAction Descend { get { Init(); return descend; } }
        public static InputAction Strike { get { Init(); return strike; } }
        public static InputAction Takeoff { get { Init(); return takeoff; } }
        public static InputAction Land { get { Init(); return land; } }
        /// <summary>手把視角（右搖桿）。</summary>
        public static InputAction Look { get { Init(); return look; } }
        public static Slot[] KeyboardSlots { get { Init(); return keyboardSlots; } }
        public static Slot[] GamepadSlots { get { Init(); return gamepadSlots; } }
        public static bool GamepadConnected => Gamepad.current != null;

        /// <summary>滑鼠視角靈敏度倍率（1 = 原本手感）。</summary>
        public static float MouseSensitivity
        {
            get { if (mouseSensitivity < 0) mouseSensitivity = PlayerPrefs.GetFloat(MouseKey,1); return mouseSensitivity; }
            set { mouseSensitivity = Mathf.Clamp(value,.1f,3); PlayerPrefs.SetFloat(MouseKey,mouseSensitivity); }
        }
        /// <summary>手把右搖桿視角靈敏度倍率（1 = 每秒約 140 度）。</summary>
        public static float PadSensitivity
        {
            get { if (padSensitivity < 0) padSensitivity = PlayerPrefs.GetFloat(PadKey,1); return padSensitivity; }
            set { padSensitivity = Mathf.Clamp(value,.1f,3); PlayerPrefs.SetFloat(PadKey,padSensitivity); }
        }
        public static bool MouseInvertY
        {
            get { if (mouseInvert < 0) mouseInvert = PlayerPrefs.GetInt(MouseInvertKey,0); return mouseInvert == 1; }
            set { mouseInvert = value ? 1 : 0; PlayerPrefs.SetInt(MouseInvertKey,mouseInvert); }
        }
        public static bool PadInvertY
        {
            get { if (padInvert < 0) padInvert = PlayerPrefs.GetInt(PadInvertKey,0); return padInvert == 1; }
            set { padInvert = value ? 1 : 0; PlayerPrefs.SetInt(PadInvertKey,padInvert); }
        }

        private static void Init()
        {
            if (map != null) return;
            map = new InputActionMap("Flight");
            move = map.AddAction("Move",InputActionType.Value);
            move.AddCompositeBinding("2DVector")
                .With("Up","<Keyboard>/w",KeyboardGroup).With("Down","<Keyboard>/s",KeyboardGroup)
                .With("Left","<Keyboard>/a",KeyboardGroup).With("Right","<Keyboard>/d",KeyboardGroup);
            move.AddBinding("<Gamepad>/leftStick",groups: GamepadGroup);
            ascend = Button("Ascend","<Keyboard>/space","<Gamepad>/rightShoulder");
            descend = Button("Descend","<Keyboard>/leftCtrl","<Gamepad>/leftShoulder");
            strike = Button("Strike","<Keyboard>/leftShift","<Gamepad>/rightTrigger");
            takeoff = Button("Takeoff","<Keyboard>/t","<Gamepad>/buttonSouth");
            land = Button("Land","<Keyboard>/g","<Gamepad>/buttonEast");
            look = map.AddAction("Look",InputActionType.Value);
            look.AddBinding("<Gamepad>/rightStick",groups: GamepadGroup);

            string saved = PlayerPrefs.GetString(BindingKey,"");
            if (!string.IsNullOrEmpty(saved))
            {
                try { map.LoadBindingOverridesFromJson(saved); }
                catch (Exception e) { Debug.LogWarning("[Rotor] 按鍵綁定存檔無法讀取，已使用預設：" + e.Message); }
            }

            // 移動組合的四個方向在綁定索引 1–4，手把移動在 5
            keyboardSlots = new[]
            {
                new Slot { label = "前進", action = move, bindingIndex = 1 },
                new Slot { label = "後退", action = move, bindingIndex = 2 },
                new Slot { label = "左移", action = move, bindingIndex = 3 },
                new Slot { label = "右移", action = move, bindingIndex = 4 },
                new Slot { label = "上升", action = ascend, bindingIndex = 0 },
                new Slot { label = "下降", action = descend, bindingIndex = 0 },
                new Slot { label = "俯衝", action = strike, bindingIndex = 0 },
                new Slot { label = "起飛", action = takeoff, bindingIndex = 0 },
                new Slot { label = "降落", action = land, bindingIndex = 0 },
            };
            gamepadSlots = new[]
            {
                new Slot { label = "移動", action = move, bindingIndex = 5, stick = true },
                new Slot { label = "視角", action = look, bindingIndex = 0, stick = true },
                new Slot { label = "上升", action = ascend, bindingIndex = 1 },
                new Slot { label = "下降", action = descend, bindingIndex = 1 },
                new Slot { label = "俯衝", action = strike, bindingIndex = 1 },
                new Slot { label = "起飛", action = takeoff, bindingIndex = 1 },
                new Slot { label = "降落", action = land, bindingIndex = 1 },
            };
            map.Enable();
        }

        private static InputAction Button(string name,string keyboard,string gamepad)
        {
            var action = map.AddAction(name,InputActionType.Button);
            action.AddBinding(keyboard,groups: KeyboardGroup);
            action.AddBinding(gamepad,groups: GamepadGroup);
            return action;
        }

        /// <summary>綁定目前的顯示名稱（手把用 Xbox 按鍵名稱）。</summary>
        public static string DisplayName(Slot slot)
        {
            string path = slot.action.bindings[slot.bindingIndex].effectivePath;
            if (string.IsNullOrEmpty(path)) return "—";
            string control = path.Substring(path.LastIndexOf('/')+1);
            if (path.Contains("Gamepad") || path.Contains("XInput") || path.Contains("DualShock") || path.Contains("Controller"))
            {
                switch (control)
                {
                    case "buttonSouth": return "A";
                    case "buttonEast": return "B";
                    case "buttonWest": return "X";
                    case "buttonNorth": return "Y";
                    case "leftShoulder": return "LB";
                    case "rightShoulder": return "RB";
                    case "leftTrigger": return "LT";
                    case "rightTrigger": return "RT";
                    case "leftStick": return "左搖桿";
                    case "rightStick": return "右搖桿";
                    case "leftStickPress": return "LS 按下";
                    case "rightStickPress": return "RS 按下";
                    case "start": return "Menu";
                    case "select": return "View";
                    case "dpad": return "十字鍵";
                }
                if (path.Contains("dpad/")) return "十字鍵 " + (control == "up" ? "上" : control == "down" ? "下" : control == "left" ? "左" : "右");
            }
            return InputControlPath.ToHumanReadableString(path,InputControlPath.HumanReadableStringOptions.OmitDevice);
        }

        /// <summary>
        /// 互動式重新綁定：等待玩家按下新按鍵（鍵盤頁只接受鍵盤與滑鼠右／中鍵、手把頁只接受手把），Esc 取消。
        /// 若新按鍵已被同一裝置的其他動作使用，兩者互換。
        /// </summary>
        public static InputActionRebindingExtensions.RebindingOperation Rebind(Slot slot,bool gamepad,Action<bool> finished)
        {
            Init();
            map.Disable();
            string oldPath = slot.action.bindings[slot.bindingIndex].effectivePath;
            var operation = slot.action.PerformInteractiveRebinding(slot.bindingIndex)
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(.08f);
            if (gamepad)
            {
                operation.WithControlsHavingToMatchPath("<Gamepad>");
                operation.WithExpectedControlType(slot.stick ? "Stick" : "Button");
                operation.WithControlsExcluding("<Gamepad>/start");
            }
            else
            {
                operation.WithControlsHavingToMatchPath("<Keyboard>")
                    .WithControlsHavingToMatchPath("<Mouse>/rightButton")
                    .WithControlsHavingToMatchPath("<Mouse>/middleButton")
                    .WithControlsExcluding("<Keyboard>/anyKey");
            }
            operation.OnComplete(op =>
            {
                string newPath = slot.action.bindings[slot.bindingIndex].effectivePath;
                SwapDuplicate(slot,gamepad,oldPath,newPath);
                op.Dispose(); map.Enable(); Save(); finished?.Invoke(true);
            });
            operation.OnCancel(op => { op.Dispose(); map.Enable(); finished?.Invoke(false); });
            return operation.Start();
        }

        private static void SwapDuplicate(Slot changed,bool gamepad,string oldPath,string newPath)
        {
            foreach (var other in gamepad ? gamepadSlots : keyboardSlots)
            {
                if (other.action == changed.action && other.bindingIndex == changed.bindingIndex) continue;
                if (Same(other.action.bindings[other.bindingIndex].effectivePath,newPath))
                    other.action.ApplyBindingOverride(other.bindingIndex,oldPath);
            }
        }

        private static bool Same(string a,string b)
        {
            string Tail(string p) => p == null ? "" : p.Substring(p.LastIndexOf('/')+1).ToLowerInvariant();
            bool padA = a.Contains("Gamepad") || a.Contains("XInput"), padB = b.Contains("Gamepad") || b.Contains("XInput");
            return padA == padB && Tail(a) == Tail(b) && a.Contains("Mouse") == b.Contains("Mouse");
        }

        /// <summary>還原一個裝置頁的預設綁定、靈敏度與反轉。</summary>
        public static void ResetDefaults(bool gamepad)
        {
            Init();
            foreach (var slot in gamepad ? gamepadSlots : keyboardSlots) slot.action.RemoveBindingOverride(slot.bindingIndex);
            if (gamepad) { PadSensitivity = 1; PadInvertY = false; }
            else { MouseSensitivity = 1; MouseInvertY = false; }
            Save();
        }

        public static void Save()
        {
            Init();
            PlayerPrefs.SetString(BindingKey,map.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }
    }
}
