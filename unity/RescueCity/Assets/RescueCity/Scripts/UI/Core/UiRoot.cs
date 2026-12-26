using System;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;

namespace RescueCity.UI
{
    /// <summary>
    /// Owns the UI document and all views; routes GameEvents to the HUD and drives modes (title / pause / map / dialog).
    /// Time.timeScale is 0 while the mode is Pause, Dialog or Map, so UI code uses unscaled time only.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class UiRoot : MonoBehaviour
    {
        public const string PanelSettingsPath = "RescueCity/UI/RescueCityPanel";
        public const string StyleSheetPath = "RescueCity/UI/RescueCity";

        public static UiRoot Instance { get; private set; }

        public UIDocument Document { get; private set; }
        public VisualElement Root { get; private set; }
        public UiInput Input { get; private set; }
        public HudView Hud { get; private set; }
        public DialogView Dialog { get; private set; }
        public MenuController Menus { get; private set; }
        public BigMapView BigMap { get; private set; }
        public GpsRoute Route { get; private set; }
        public PlayerPrefsSettingsService Settings { get; private set; }

        GameMode _mode = GameMode.Loading;
        int _modeChangedFrame = -1;
        CursorLockMode _savedLock = CursorLockMode.None;
        bool _savedVisible = true;
        bool _cursorSaved;
        bool _subscribed;

        public static UiRoot Create(Transform parent, PlayerPrefsSettingsService settings, UiInput input)
        {
            var go = new GameObject("RescueCityUI");
            if (parent) go.transform.SetParent(parent, false);
            go.SetActive(false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = LoadPanelSettings();
            doc.sortingOrder = 100;
            var root = go.AddComponent<UiRoot>();
            root.Document = doc;
            root.Input = input;
            root.Settings = settings;
            go.SetActive(true);
            root.Build();
            return root;
        }

        public static PanelSettings LoadPanelSettings()
        {
            var ps = Resources.Load<PanelSettings>(PanelSettingsPath);
            if (ps) return ps;
            ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.name = "RescueCityPanel (runtime)";
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            return ps;
        }

        void Build()
        {
            Instance = this;
            var docRoot = Document.rootVisualElement;
            var sheet = Resources.Load<StyleSheet>(StyleSheetPath);
            if (sheet) docRoot.styleSheets.Add(sheet);
            else Debug.LogWarning("[UI] RescueCity.uss not found in Resources; UI will be unstyled.");
            Root = UiKit.Div(docRoot, "rc-root");
            Root.name = "rc-root";
            Root.pickingMode = PickingMode.Ignore;
            docRoot.pickingMode = PickingMode.Ignore;

            Route = new GpsRoute();
            Hud = new HudView(Root, Input);
            Hud.Minimap.Route = Route;
            ReplaceOverlayRoute();
            BigMap = new BigMapView(Root, Input, Route);
            Dialog = new DialogView(Root, Input);
            Menus = new MenuController(Root, Input, () => GameServices.TryGet<ISettingsService>(out var s) ? s : Settings);

            if (Settings != null)
            {
                Settings.Changed += OnSettingsChanged;
                OnSettingsChanged(Settings.Current);
            }
            EnsureEventSystem();
            Subscribe();

            _mode = GameServices.TryGet<IGameState>(out var gs) ? gs.Mode : GameMode.Loading;
            ApplyMode(_mode, true);
        }

        void ReplaceOverlayRoute()
        {
            // The minimap overlay was created with its own route instance; share the root's.
            foreach (var o in Hud.Minimap.Root.Query<MapOverlay>().ToList()) o.Route = Route;
        }

        void EnsureEventSystem()
        {
            if (EventSystem.current || FindAnyObjectByType<EventSystem>()) return;
            // Built inactive so the module never falls back to (and enables) its static default actions.
            var go = new GameObject("EventSystem");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            go.AddComponent<EventSystem>();
            var module = go.AddComponent<InputSystemUIInputModule>();
            var ui = Input?.Ui;
            if (ui != null)
            {
                InputActionReference Ref(string n)
                {
                    var a = ui.FindAction(n);
                    return a != null ? InputActionReference.Create(a) : null;
                }
                module.actionsAsset = Input.Asset;
                module.point = Ref("Point");
                module.leftClick = Ref("Click");
                module.scrollWheel = Ref("ScrollWheel");
                module.move = Ref("Navigate");
                module.submit = Ref("Submit");
                module.cancel = Ref("Cancel");
                var right = ui.FindAction("RightClick");
                if (right != null) module.rightClick = InputActionReference.Create(right);
            }
            go.SetActive(true);
        }

        void Subscribe()
        {
            if (_subscribed) return;
            _subscribed = true;
            GameEvents.ModeChanged += OnModeChanged;
            GameEvents.Toast += OnToast;
            GameEvents.XpAwarded += OnXp;
            GameEvents.RankUp += OnRankUp;
            GameEvents.Unlocked += OnUnlocked;
            GameEvents.RoleChanged += OnRoleChanged;
        }

        void Unsubscribe()
        {
            if (!_subscribed) return;
            _subscribed = false;
            GameEvents.ModeChanged -= OnModeChanged;
            GameEvents.Toast -= OnToast;
            GameEvents.XpAwarded -= OnXp;
            GameEvents.RankUp -= OnRankUp;
            GameEvents.Unlocked -= OnUnlocked;
            GameEvents.RoleChanged -= OnRoleChanged;
        }

        void OnDestroy()
        {
            Unsubscribe();
            Input?.Dispose();
            if (Settings != null) Settings.Changed -= OnSettingsChanged;
            if (Instance == this) Instance = null;
            if (Time.timeScale == 0f) Time.timeScale = 1f;
        }

        // ------------------------------------------------------------------ events

        void OnSettingsChanged(GameSettings s) => Hud?.SetShowFps(s != null && s.showFps);
        void OnToast(string text, ToastKind kind) => Hud.Toast(text, kind);

        void OnXp(Role role, int amount, string reason)
        {
            Hud.Toast(UiFormat.XpLine(amount, reason), ToastKind.Good, 3f);
            Hud.RefreshFromState();
            Hud.PulseXp();
        }

        void OnRankUp(int rank, string title)
        {
            Hud.ShowBanner("RANK UP!", $"You are now a {title}", "banner--rank", 3.6f);
            Hud.RefreshFromState();
            GameEvents.RaiseSound(UiSound.RankUp);
        }

        void OnUnlocked(string id, string name) => Hud.Toast($"Unlocked: <b>{name}</b>", ToastKind.Good, 4.5f);
        void OnRoleChanged(Role role) => Hud.RefreshFromState();

        void OnModeChanged(GameMode mode)
        {
            var prev = _mode;
            _mode = mode;
            _modeChangedFrame = Time.frameCount;
            ApplyMode(mode, false, prev);
        }

        void ApplyMode(GameMode mode, bool initial, GameMode prev = GameMode.Loading)
        {
            bool frozen = mode == GameMode.Pause || mode == GameMode.Dialog || mode == GameMode.Map;
            Time.timeScale = frozen ? 0f : 1f;
            Hud.SetModeVisible(mode != GameMode.Title && mode != GameMode.Loading && mode != GameMode.Map);
            Hud.SetPromptSuppressed(mode != GameMode.Play);
            if (mode != GameMode.Map) BigMap.Close();
            switch (mode)
            {
                case GameMode.Title:
                    Menus.ShowTitle();
                    break;
                case GameMode.Pause:
                    if (Menus.Current != MenuController.Screen.Pause || !Menus.IsOpen) Menus.ShowPause();
                    GameEvents.RaiseSound(UiSound.Open);
                    break;
                case GameMode.Map:
                    Menus.Close();
                    BigMap.Open();
                    GameEvents.RaiseSound(UiSound.Open);
                    break;
                case GameMode.Play:
                    Menus.Close();
                    Hud.RefreshFromState();
                    break;
                case GameMode.Dialog:
                    break;
                default:
                    Menus.Close();
                    break;
            }
            UpdateCursor(mode);
        }

        /// <summary>Frees the mouse cursor in menus and restores the gameplay lock state when returning to Play.</summary>
        void UpdateCursor(GameMode mode)
        {
            bool needsCursor = mode == GameMode.Title || mode == GameMode.Pause || mode == GameMode.Map || mode == GameMode.Dialog;
            if (needsCursor)
            {
                if (!_cursorSaved)
                {
                    _savedLock = UnityEngine.Cursor.lockState;
                    _savedVisible = UnityEngine.Cursor.visible;
                    _cursorSaved = true;
                }
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
            else if (_cursorSaved)
            {
                UnityEngine.Cursor.lockState = _savedLock;
                UnityEngine.Cursor.visible = _savedVisible;
                _cursorSaved = false;
            }
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Input?.Update();
            Input?.EnableUiMap();
            Input?.EnsureEnabled("Pause", "Map");
            HandleModeInput();
            Hud.Tick(dt);
            BigMap.Tick(dt);
            BigMap.TickWaypointArrival();
            Dialog.Tick(dt);
            Menus.Tick(dt);
            Input?.EndFrame();
        }

        void HandleModeInput()
        {
            if (Keyboard.current != null && Keyboard.current.f11Key.wasPressedThisFrame && Settings != null)
            {
                var next = PlayerPrefsSettingsService.Clone(Settings.Current);
                next.fullscreen = !Screen.fullScreen;
                Settings.Apply(next);
            }
            if (Time.frameCount == _modeChangedFrame || Input == null) return;
            if (!GameServices.TryGet<IGameState>(out var gs)) return;
            bool pause = Input.WasPressed(UiInput.Pause);
            bool map = Input.WasPressed(UiInput.Map);
            bool cancel = Input.WasPressed(UiInput.Cancel);
            switch (gs.Mode)
            {
                case GameMode.Play:
                    if (pause) gs.Mode = GameMode.Pause;
                    else if (map) gs.Mode = GameMode.Map;
                    break;
                case GameMode.Map:
                    if (pause || map || cancel) gs.Mode = GameMode.Play;
                    break;
                case GameMode.Pause:
                    if (pause && !cancel && !Menus.RebindInProgress) Menus.Back();
                    break;
            }
        }
    }
}
