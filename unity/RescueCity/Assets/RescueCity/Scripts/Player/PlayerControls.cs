using System;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RescueCity.Player
{
    /// <summary>
    /// The shared input actions asset (Resources/RescueCity/Controls.inputactions) and its action names.
    /// Every stream loads the same instance with <c>Resources.Load&lt;InputActionAsset&gt;("RescueCity/Controls")</c>;
    /// the player stream enables the Gameplay map and applies the user's binding overrides to it.
    /// </summary>
    public static class PlayerControls
    {
        public const string ResourcePath = "RescueCity/Controls";

        public const string GameplayMap = "Gameplay";
        public const string UIMap = "UI";

        // Gameplay map
        public const string Move = "Move";
        public const string Look = "Look";
        public const string Accelerate = "Accelerate";
        public const string Brake = "Brake";
        public const string Steer = "Steer";
        /// <summary>Handbrake in a vehicle, jump on foot.</summary>
        public const string Handbrake = "Handbrake";
        public const string Sprint = "Sprint";
        public const string Interact = "Interact";
        public const string Use = "Use";
        public const string Siren = "Siren";
        public const string Horn = "Horn";
        public const string Spikes = "Spikes";
        public const string Accept = "Accept";
        public const string Decline = "Decline";
        public const string Map = "Map";
        public const string CameraBehind = "CameraBehind";
        public const string Retry = "Retry";
        public const string Pause = "Pause";

        // UI map
        public const string Navigate = "Navigate";
        public const string Submit = "Submit";
        public const string Cancel = "Cancel";
        public const string Point = "Point";
        public const string Click = "Click";
        public const string ScrollWheel = "ScrollWheel";

        public static InputActionAsset Load() => Resources.Load<InputActionAsset>(ResourcePath);

        /// <summary>Replaces all binding overrides with the given JSON (from SaveBindingOverridesAsJson). Returns false if the JSON was invalid.</summary>
        public static bool ApplyOverrides(InputActionAsset asset, string json)
        {
            if (!asset) return false;
            asset.RemoveAllBindingOverrides();
            if (string.IsNullOrWhiteSpace(json)) return true;
            try
            {
                asset.LoadBindingOverridesFromJson(json, true);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Player] Ignoring invalid binding overrides: {e.Message}");
                asset.RemoveAllBindingOverrides();
                return false;
            }
        }
    }

    /// <summary>
    /// Owns the shared controls asset at runtime: enables the Gameplay map, keeps binding overrides in sync with
    /// ISettingsService (also when another stream registers its own settings service later) and locks the mouse
    /// pointer while the game is in Play mode.
    /// </summary>
    public sealed class PlayerInputService : MonoBehaviour
    {
        public InputActionAsset Asset { get; private set; }
        public InputActionPlayerInput Input { get; private set; }

        ISettingsService _settings;
        bool _lockCursor;

        void Awake()
        {
            Asset = PlayerControls.Load();
            if (!Asset)
            {
                Debug.LogError($"[Player] Missing input actions at Resources/{PlayerControls.ResourcePath}");
                return;
            }
            Input = new InputActionPlayerInput(Asset);
            Asset.FindActionMap(PlayerControls.GameplayMap, true).Enable();
        }

        void OnEnable()
        {
            GameServices.ServiceChanged += OnServiceChanged;
            GameEvents.ModeChanged += OnModeChanged;
            HookSettings();
        }

        void Start()
        {
            HookSettings();
            OnModeChanged(GameServices.TryGet<IGameState>(out var s) ? s.Mode : GameMode.Play);
        }

        void OnDisable()
        {
            GameServices.ServiceChanged -= OnServiceChanged;
            GameEvents.ModeChanged -= OnModeChanged;
            if (_settings != null) _settings.Changed -= OnSettingsChanged;
            _settings = null;
            SetCursorLocked(false);
        }

        void OnServiceChanged(Type t)
        {
            if (t == typeof(ISettingsService)) HookSettings();
        }

        void HookSettings()
        {
            GameServices.TryGet<ISettingsService>(out var s);
            if (ReferenceEquals(s, _settings)) return;
            if (_settings != null) _settings.Changed -= OnSettingsChanged;
            _settings = s;
            if (_settings == null) return;
            _settings.Changed += OnSettingsChanged;
            OnSettingsChanged(_settings.Current);
        }

        void OnSettingsChanged(GameSettings settings)
        {
            if (Asset && settings != null) PlayerControls.ApplyOverrides(Asset, settings.bindingOverrides);
        }

        void OnModeChanged(GameMode mode)
        {
            _lockCursor = mode == GameMode.Play;
            SetCursorLocked(_lockCursor && Application.isFocused);
        }

        void OnApplicationFocus(bool focus) => SetCursorLocked(_lockCursor && focus);

        static void SetCursorLocked(bool locked)
        {
            if (Application.isBatchMode) return;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
