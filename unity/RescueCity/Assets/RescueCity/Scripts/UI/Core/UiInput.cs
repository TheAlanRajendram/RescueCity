using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace RescueCity.UI
{
    /// <summary>
    /// Access to the shared Controls asset (Resources/RescueCity/Controls, owned by the Player stream) with a code-built
    /// fallback using the same map/action names. Tracks the last used device so prompts show keyboard or gamepad glyphs.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class UiInput : IDisposable
    {
        public const string ResourcePath = "RescueCity/Controls";

        /// <summary>Latched button presses the UI reacts to (map/action names).</summary>
        public const string Pause = "Gameplay/Pause", Map = "Gameplay/Map", Interact = "Gameplay/Interact", Submit = "UI/Submit", Cancel = "UI/Cancel";

        public InputActionAsset Asset { get; }
        public InputActionMap Gameplay { get; }
        public InputActionMap Ui { get; }
        public bool UsingFallback { get; }

        /// <summary>True when the last meaningful input came from a gamepad.</summary>
        public bool UsingGamepad { get; private set; }

        public event Action<bool> DeviceChanged;

        readonly HashSet<string> _latched = new HashSet<string>();
        readonly List<(InputAction action, Action<InputAction.CallbackContext> callback)> _subscriptions = new List<(InputAction, Action<InputAction.CallbackContext>)>();
        readonly InputActionMap _choices;

        public UiInput(InputActionAsset asset = null)
        {
            if (asset == null)
            {
                asset = Resources.Load<InputActionAsset>(ResourcePath);
                if (asset == null)
                {
                    asset = BuildFallback();
                    UsingFallback = true;
                }
            }
            Asset = asset;
            Gameplay = asset.FindActionMap("Gameplay");
            Ui = asset.FindActionMap("UI");

            // Dialog answers 1-4 (top row and numpad); kept out of the shared asset so they can't be rebound away.
            _choices = new InputActionMap("UiChoices");
            for (int i = 1; i <= 4; i++)
            {
                var a = _choices.AddAction($"Choice{i}", InputActionType.Button);
                a.AddBinding($"<Keyboard>/{i}");
                a.AddBinding($"<Keyboard>/numpad{i}");
                Latch(a, $"Choice{i}");
            }
            _choices.Enable();
            foreach (var key in new[] { Pause, Map, Interact, Submit, Cancel })
            {
                var a = asset.FindAction(key);
                if (a != null) Latch(a, key);
            }
        }

        void Latch(InputAction action, string key)
        {
            Action<InputAction.CallbackContext> cb = ctx =>
            {
                // Pass-through actions also report releases; only count presses.
                if (ctx.action.type == InputActionType.PassThrough && !ctx.ReadValueAsButton()) return;
                _latched.Add(key);
            };
            action.performed += cb;
            _subscriptions.Add((action, cb));
        }

        /// <summary>
        /// True if the action was pressed since the last <see cref="EndFrame"/>. Latching (instead of WasPressedThisFrame)
        /// keeps presses that arrive between input updates and frames, e.g. from tests or editor updates.
        /// </summary>
        public bool WasPressed(string key) => _latched.Contains(key);

        public bool WasChoicePressed(int oneBased) => _latched.Contains($"Choice{oneBased}");

        public void EndFrame() => _latched.Clear();

        public void Dispose()
        {
            foreach (var (a, cb) in _subscriptions) a.performed -= cb;
            _subscriptions.Clear();
            _choices.Disable();
            _choices.Dispose();
            // Leave the shared Controls asset as we found it (no stale enabled actions across play sessions / tests).
            foreach (var a in _enabledByUs) a.Disable();
            _enabledByUs.Clear();
            if (_uiMapEnabledByUs && Ui != null) Ui.Disable();
            if (UsingFallback && Asset)
            {
                Asset.Disable();
                UnityEngine.Object.Destroy(Asset);
            }
        }

        public InputAction Action(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return Gameplay?.FindAction(name) ?? Ui?.FindAction(name) ?? Asset.FindAction(name);
        }

        public InputAction UiAction(string name) => Ui?.FindAction(name);

        public static bool Pressed(InputAction a) => a != null && a.enabled && a.WasPressedThisFrame();

        readonly HashSet<InputAction> _enabledByUs = new HashSet<InputAction>();
        bool _uiMapEnabledByUs;

        public void EnsureEnabled(params string[] names)
        {
            foreach (var n in names)
            {
                var a = Action(n);
                if (a != null && !a.enabled)
                {
                    a.Enable();
                    _enabledByUs.Add(a);
                }
            }
        }

        public void EnableUiMap()
        {
            if (Ui != null && !Ui.enabled)
            {
                Ui.Enable();
                _uiMapEnabledByUs = true;
            }
        }

        /// <summary>Polls devices; call once per frame.</summary>
        public void Update()
        {
            bool? pad = null;
            var g = Gamepad.current;
            if (g != null && g.wasUpdatedThisFrame)
            {
                foreach (var c in g.allControls)
                {
                    if (c is ButtonControl b && !c.synthetic && b.wasPressedThisFrame)
                    {
                        pad = true;
                        break;
                    }
                }
                if (pad == null && (g.leftStick.ReadValue().sqrMagnitude > 0.25f || g.rightStick.ReadValue().sqrMagnitude > 0.25f)) pad = true;
            }
            var k = Keyboard.current;
            if (k != null && k.anyKey.wasPressedThisFrame) pad = false;
            var m = Mouse.current;
            if (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame || m.delta.ReadValue().sqrMagnitude > 25f)) pad = false;
            if (pad.HasValue) SetUsingGamepad(pad.Value);
        }

        public void SetUsingGamepad(bool value)
        {
            if (UsingGamepad == value) return;
            UsingGamepad = value;
            DeviceChanged?.Invoke(value);
        }

        /// <summary>Short label for the action on the current device (e.g. "E" or "X").</summary>
        public string Glyph(string actionName) => Glyph(actionName, UsingGamepad);

        public string Glyph(string actionName, bool gamepad)
        {
            var a = Action(actionName);
            if (a == null) return "?";
            for (int i = 0; i < a.bindings.Count; i++)
            {
                var b = a.bindings[i];
                if (b.isPartOfComposite) continue;
                if (b.isComposite)
                {
                    if (!CompositeMatches(a, i, gamepad)) continue;
                    if (gamepad) return GamepadLabel(a.bindings[i + 1].effectivePath ?? "");
                    var parts = new List<string>();
                    for (int j = i + 1; j < a.bindings.Count && a.bindings[j].isPartOfComposite; j++) parts.Add(KeyLabel(a, j));
                    return parts.Count == 0 ? "?" : string.Join("/", parts);
                }
                var path = b.effectivePath ?? "";
                if (gamepad ? IsGamepadPath(path) : IsKeyboardMousePath(path))
                    return gamepad ? GamepadLabel(path) : KeyLabel(a, i);
            }
            return gamepad ? "?" : "?";
        }

        static bool CompositeMatches(InputAction a, int compositeIndex, bool gamepad)
        {
            for (int j = compositeIndex + 1; j < a.bindings.Count && a.bindings[j].isPartOfComposite; j++)
            {
                var p = a.bindings[j].effectivePath ?? "";
                if (gamepad ? IsGamepadPath(p) : IsKeyboardMousePath(p)) return true;
            }
            return false;
        }

        public static bool IsKeyboardMousePath(string p) => p.StartsWith("<Keyboard>", StringComparison.OrdinalIgnoreCase) || p.StartsWith("<Mouse>", StringComparison.OrdinalIgnoreCase) || p.StartsWith("<Pointer>", StringComparison.OrdinalIgnoreCase);
        public static bool IsGamepadPath(string p) => p.StartsWith("<Gamepad>", StringComparison.OrdinalIgnoreCase) || p.StartsWith("<XInputController>", StringComparison.OrdinalIgnoreCase) || p.StartsWith("<DualShockGamepad>", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Human-readable key name. Letters/digits follow the OS keyboard layout (so AZERTY players see "Z"), other keys use
        /// English names ("Space", "Left Shift") instead of the OS-localized ones.
        /// </summary>
        public static string KeyName(InputAction a, int i)
        {
            var path = a.bindings[i].effectivePath ?? "";
            int slash = path.IndexOf('/');
            var control = slash >= 0 ? path.Substring(slash + 1) : path;
            bool printable = control.Length == 1 || control.StartsWith("digit", StringComparison.OrdinalIgnoreCase);
            string s = printable
                ? a.GetBindingDisplayString(i, InputBinding.DisplayStringOptions.DontIncludeInteractions)
                : InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            if (string.IsNullOrEmpty(s)) s = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            return s;
        }

        static string KeyLabel(InputAction a, int i)
        {
            var path = a.bindings[i].effectivePath ?? "";
            if (path.EndsWith("/leftButton", StringComparison.OrdinalIgnoreCase)) return "LMB";
            if (path.EndsWith("/rightButton", StringComparison.OrdinalIgnoreCase)) return "RMB";
            if (path.EndsWith("/middleButton", StringComparison.OrdinalIgnoreCase)) return "MMB";
            var s = KeyName(a, i);
            if (string.IsNullOrEmpty(s)) return "?";
            return s switch
            {
                "Escape" => "Esc",
                "Left Shift" => "Shift",
                "Right Shift" => "R Shift",
                "Left Ctrl" => "Ctrl",
                "Left Control" => "Ctrl",
                "Up Arrow" => "↑",
                "Down Arrow" => "↓",
                "Left Arrow" => "←",
                "Right Arrow" => "→",
                _ => s,
            };
        }

        static readonly Dictionary<string, string> PadNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "buttonSouth", "A" }, { "buttonEast", "B" }, { "buttonWest", "X" }, { "buttonNorth", "Y" },
            { "start", "Menu" }, { "select", "View" }, { "leftShoulder", "LB" }, { "rightShoulder", "RB" },
            { "leftTrigger", "LT" }, { "rightTrigger", "RT" }, { "leftStickPress", "LS" }, { "rightStickPress", "RS" },
            { "dpad/up", "D-pad ↑" }, { "dpad/down", "D-pad ↓" }, { "dpad/left", "D-pad ←" }, { "dpad/right", "D-pad →" },
            { "dpad", "D-pad" }, { "leftStick", "L-stick" }, { "rightStick", "R-stick" },
        };

        public static string GamepadLabel(string path)
        {
            int slash = path.IndexOf('/');
            var control = slash >= 0 ? path.Substring(slash + 1) : path;
            if (PadNames.TryGetValue(control, out var name)) return name;
            if (control.StartsWith("leftStick", StringComparison.OrdinalIgnoreCase)) return "L-stick";
            if (control.StartsWith("rightStick", StringComparison.OrdinalIgnoreCase)) return "R-stick";
            return control;
        }

        /// <summary>CSS class for gamepad face-button colouring of a glyph.</summary>
        public static string GlyphClass(string label, bool gamepad)
        {
            if (!gamepad) return "glyph--key";
            return label switch
            {
                "A" => "glyph--pad-a",
                "B" => "glyph--pad-b",
                "X" => "glyph--pad-x",
                "Y" => "glyph--pad-y",
                _ => "glyph--pad",
            };
        }

        /// <summary>Same map and action names as the Player stream's Controls asset, for tests and isolated runs.</summary>
        public static InputActionAsset BuildFallback()
        {
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = "Controls (UI fallback)";
            var g = asset.AddActionMap("Gameplay");
            void Btn(InputActionMap map, string name, params string[] paths)
            {
                var a = map.AddAction(name, InputActionType.Button);
                foreach (var p in paths) a.AddBinding(p);
            }
            var move = g.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddBinding("<Gamepad>/leftStick");
            var look = g.AddAction("Look", InputActionType.Value, expectedControlLayout: "Vector2");
            look.AddBinding("<Mouse>/delta");
            look.AddBinding("<Gamepad>/rightStick");
            Btn(g, "Accelerate", "<Keyboard>/w", "<Gamepad>/rightTrigger");
            Btn(g, "Brake", "<Keyboard>/s", "<Gamepad>/leftTrigger");
            var steer = g.AddAction("Steer", InputActionType.Value, expectedControlLayout: "Axis");
            steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            steer.AddBinding("<Gamepad>/leftStick/x");
            Btn(g, "Handbrake", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            Btn(g, "Sprint", "<Keyboard>/leftShift", "<Gamepad>/leftStickPress");
            Btn(g, "Interact", "<Keyboard>/e", "<Gamepad>/buttonWest");
            Btn(g, "Use", "<Keyboard>/f", "<Mouse>/leftButton", "<Gamepad>/rightShoulder");
            Btn(g, "Siren", "<Keyboard>/q", "<Gamepad>/leftShoulder");
            Btn(g, "Horn", "<Keyboard>/h", "<Gamepad>/rightStickPress");
            Btn(g, "Spikes", "<Keyboard>/g", "<Gamepad>/dpad/down");
            Btn(g, "Accept", "<Keyboard>/y", "<Gamepad>/buttonNorth");
            Btn(g, "Decline", "<Keyboard>/n", "<Gamepad>/buttonEast");
            Btn(g, "Map", "<Keyboard>/m", "<Gamepad>/select");
            Btn(g, "CameraBehind", "<Keyboard>/c", "<Gamepad>/dpad/up");
            Btn(g, "Retry", "<Keyboard>/r", "<Gamepad>/dpad/left");
            Btn(g, "Pause", "<Keyboard>/escape", "<Gamepad>/start");

            var ui = asset.AddActionMap("UI");
            var nav = ui.AddAction("Navigate", InputActionType.PassThrough, expectedControlLayout: "Vector2");
            nav.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            nav.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            nav.AddBinding("<Gamepad>/dpad");
            nav.AddBinding("<Gamepad>/leftStick");
            Btn(ui, "Submit", "<Keyboard>/enter", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            Btn(ui, "Cancel", "<Keyboard>/escape", "<Gamepad>/buttonEast");
            var point = ui.AddAction("Point", InputActionType.PassThrough, expectedControlLayout: "Vector2");
            point.AddBinding("<Mouse>/position");
            point.AddBinding("<Pen>/position");
            var click = ui.AddAction("Click", InputActionType.PassThrough, expectedControlLayout: "Button");
            click.AddBinding("<Mouse>/leftButton");
            var scroll = ui.AddAction("ScrollWheel", InputActionType.PassThrough, expectedControlLayout: "Vector2");
            scroll.AddBinding("<Mouse>/scroll");
            return asset;
        }
    }
}
