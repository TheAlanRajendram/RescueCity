using System.Collections;
using System.Linq;
using NUnit.Framework;
using RescueCity.Bootstrap;
using RescueCity.Contracts;
using RescueCity.Contracts.Stubs;
using RescueCity.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RescueCity.UI.Tests
{
    /// <summary>Runs the UI installer on top of the stubs (no scene needed) and drives it with simulated input.</summary>
    public class UiPlayModeTests : InputTestFixture
    {
        const string TestKey = "RescueCity.Settings.Tests";
        GameObject _root;
        GameContext _ctx;
        GameStateService _state;
        Keyboard _kb;

        UiRoot Ui => UiRoot.Instance;

        public override void Setup()
        {
            // Earlier tests may leave a loaded Main scene with its own UI on the same panel. Remove it before the input
            // fixture swaps the input system, so its actions are disabled in the real one (no stale state monitors).
            foreach (var r in Object.FindObjectsByType<UiRoot>()) Object.DestroyImmediate(r.gameObject);
            foreach (var es in Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>()) Object.DestroyImmediate(es.gameObject);
            base.Setup();
            _kb = InputSystem.AddDevice<Keyboard>();
            GameServices.Clear();
            PlayerPrefs.DeleteKey(TestKey);
            UiInstaller.SettingsKey = TestKey;
            Time.timeScale = 1f;
            _root = new GameObject("UiTestRoot");
            _ctx = new GameContext { Root = _root.transform };
            new StubInstaller().Install(_ctx);
            new UiInstaller().Install(_ctx);
            _state = new GameStateService();
            GameServices.Register<IGameState>(_state);
        }

        public override void TearDown()
        {
            Object.DestroyImmediate(_root);
            GameServices.Clear();
            PlayerPrefs.DeleteKey(TestKey);
            UiInstaller.SettingsKey = PlayerPrefsSettingsService.DefaultKey;
            Time.timeScale = 1f;
            base.TearDown();
        }

        static IEnumerator Frames(int n = 2)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        static void Submit(Button b)
        {
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = b;
                b.SendEvent(e);
            }
        }

        static void Click(VisualElement b)
        {
            using (var e = ClickEvent.GetPooled())
            {
                e.target = b;
                b.SendEvent(e);
            }
        }

        Button FindButton(string name) => Ui.Root.Q<Button>(name);

        [UnityTest]
        public IEnumerator Installer_RegistersServices_AndTitleScreen()
        {
            yield return null;
            Assert.IsTrue(_ctx.TitleScreenAvailable);
            Assert.IsInstanceOf<HudView>(GameServices.Get<IHud>());
            Assert.IsInstanceOf<DialogView>(GameServices.Get<IDialog>());
            Assert.IsInstanceOf<PlayerPrefsSettingsService>(GameServices.Get<ISettingsService>());
            Assert.IsNotNull(Ui);
            Assert.IsNotNull(Ui.Document.panelSettings, "panel settings loaded");
            Assert.IsNotNull(Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>(), "event system for mouse/gamepad navigation");
        }

        [UnityTest]
        public IEnumerator Title_NewGameInSlot0_StartsGameAndEntersPlay()
        {
            _state.Mode = GameMode.Title;
            yield return Frames();
            Assert.AreEqual(MenuController.Screen.Title, Ui.Menus.Current);
            Assert.IsTrue(Ui.Menus.IsOpen);
            Assert.AreEqual(DisplayStyle.None, Ui.Hud.Root.style.display.value, "HUD hidden on the title screen");

            Submit(FindButton("new-game"));
            yield return Frames();
            Assert.AreEqual(MenuController.Screen.Slots, Ui.Menus.Current);
            var newSlot0 = FindButton("new-0");
            Assert.IsNotNull(newSlot0, "empty slot 0 offers New Game");
            Submit(newSlot0);
            for (int i = 0; i < 20 && _state.Mode != GameMode.Play; i++) yield return null;

            Assert.AreEqual(GameMode.Play, _state.Mode);
            Assert.AreEqual(0, _state.Slot);
            Assert.IsFalse(Ui.Menus.IsOpen, "menus close when play starts");
            Assert.AreEqual(1f, Time.timeScale);
            var saved = GameServices.Get<ISaveService>().Load(0).Result;
            Assert.IsNotNull(saved, "fresh game was saved into slot 0");
        }

        [UnityTest]
        public IEnumerator Dialog_ReturnsChosenIndex_AndRestoresMode()
        {
            _state.Mode = GameMode.Play;
            yield return null;
            var dialog = (DialogView)GameServices.Get<IDialog>();
            var task = dialog.Show("Driver", "Hello officer!", new[] { "Hi", "Slow down please", "Bye" });
            yield return null;
            Assert.IsTrue(dialog.IsOpen);
            Assert.AreEqual(GameMode.Dialog, _state.Mode);
            Assert.AreEqual(0f, Time.timeScale, "game is frozen while talking");

            Press(_kb.digit2Key);
            yield return null;
            Release(_kb.digit2Key);
            yield return null;
            Assert.IsFalse(task.IsCompleted, "input in the first 250 ms is ignored");

            yield return new WaitForSecondsRealtime(DialogView.InputDelay + 0.05f);
            Press(_kb.digit2Key);
            yield return null;
            Release(_kb.digit2Key);
            yield return null;
            Assert.IsTrue(task.IsCompleted);
            Assert.AreEqual(1, task.Result);
            Assert.AreEqual(GameMode.Play, _state.Mode);
            Assert.AreEqual(1f, Time.timeScale);

            // Arrow keys + Enter.
            var t2 = dialog.Show("Kid", "Can you help my cat?", new[] { "Yes", "Of course", "Sure!" });
            yield return new WaitForSecondsRealtime(DialogView.InputDelay + 0.05f);
            Press(_kb.downArrowKey);
            yield return null;
            Release(_kb.downArrowKey);
            yield return null;
            Assert.AreEqual(1, dialog.FocusIndex);
            Press(_kb.enterKey);
            yield return null;
            Release(_kb.enterKey);
            yield return null;
            Assert.AreEqual(1, t2.Result);

            // Mouse click.
            var t3 = dialog.Show("Kid", "Thank you!", new[] { "OK", "You're welcome" });
            yield return new WaitForSecondsRealtime(DialogView.InputDelay + 0.05f);
            Click(dialog.Buttons[1]);
            yield return null;
            Assert.AreEqual(1, t3.Result);
            Assert.AreEqual(GameMode.Play, _state.Mode);
        }

        [UnityTest]
        public IEnumerator Pause_TogglesTimeScale()
        {
            _state.Mode = GameMode.Play;
            yield return Frames();
            Press(_kb.escapeKey);
            yield return null;
            Release(_kb.escapeKey);
            yield return Frames();
            Assert.AreEqual(GameMode.Pause, _state.Mode);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.AreEqual(MenuController.Screen.Pause, Ui.Menus.Current);

            Press(_kb.escapeKey);
            yield return null;
            Release(_kb.escapeKey);
            yield return Frames();
            Assert.AreEqual(GameMode.Play, _state.Mode);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse(Ui.Menus.IsOpen);

            _state.Mode = GameMode.Pause;
            yield return null;
            Submit(FindButton("resume"));
            yield return null;
            Assert.AreEqual(GameMode.Play, _state.Mode);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator Settings_PersistToPlayerPrefs_AndRaiseChanged()
        {
            yield return null;
            var svc = (PlayerPrefsSettingsService)GameServices.Get<ISettingsService>();
            GameSettings changed = null;
            svc.Changed += s => changed = s;
            var s1 = PlayerPrefsSettingsService.Clone(svc.Current);
            s1.masterVolume = 0.3f;
            s1.invertY = true;
            s1.showFps = true;
            svc.Apply(s1);
            Assert.IsNotNull(changed);
            Assert.AreEqual(0.3f, changed.masterVolume, 1e-4f);
            Assert.AreEqual(0.3f, AudioListener.volume, 1e-4f);
            StringAssert.Contains("\"invertY\":true", PlayerPrefs.GetString(TestKey));
            var reloaded = new PlayerPrefsSettingsService(TestKey);
            Assert.AreEqual(0.3f, reloaded.Current.masterVolume, 1e-4f);
            Assert.IsTrue(reloaded.Current.invertY);
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, Ui.Root.Q<Label>("fps").style.display.value, "FPS counter follows the setting");

            // The settings screen writes through the same service.
            _state.Mode = GameMode.Pause;
            yield return null;
            Ui.Menus.Push(MenuController.Screen.Settings);
            yield return null;
            var toggle = Ui.Root.Q<VisualElement>("show-fps").Q<Toggle>();
            toggle.value = false;
            Assert.IsFalse(svc.Current.showFps);
            Assert.IsFalse(changed.showFps);
            Assert.IsNotNull(Ui.Root.Q<Button>("quality-Ultra"));
            Assert.IsNotNull(Ui.Root.Q("bindings").Q<Button>(className: "binding__key"), "keyboard bindings are listed for rebinding");
            AudioListener.volume = 1f;
        }

        [UnityTest]
        public IEnumerator Menus_KeyboardNavigation_MovesFocusAndSubmits()
        {
            _state.Mode = GameMode.Title;
            yield return Frames(3);
            var fc = Ui.Root.panel.focusController;
            Assert.AreEqual("new-game", (fc.focusedElement as VisualElement)?.name, "first button is focused for keyboard / gamepad players");
            Press(_kb.downArrowKey);
            yield return null;
            Release(_kb.downArrowKey);
            yield return Frames(3);
            Assert.AreEqual("settings", (fc.focusedElement as VisualElement)?.name, "down arrow moves to the next button");
            Press(_kb.enterKey);
            yield return null;
            Release(_kb.enterKey);
            yield return Frames(3);
            Assert.AreEqual(MenuController.Screen.Settings, Ui.Menus.Current);
            Press(_kb.escapeKey);
            yield return null;
            Release(_kb.escapeKey);
            yield return Frames(3);
            Assert.AreEqual(MenuController.Screen.Title, Ui.Menus.Current, "Esc goes back");
        }

        [UnityTest]
        public IEnumerator Settings_KeyRebinding_SavesOverridesAndResets()
        {
            _state.Mode = GameMode.Pause;
            yield return null;
            Ui.Menus.Push(MenuController.Screen.Settings);
            yield return Frames();
            var interact = Ui.Input.Action("Interact");
            int index = -1;
            for (int i = 0; i < interact.bindings.Count && index < 0; i++)
                if (UiInput.IsKeyboardMousePath(interact.bindings[i].effectivePath)) index = i;
            var button = Ui.Root.Q<Button>($"bind-Interact-{index}");
            Assert.IsNotNull(button, "Interact is listed for rebinding");
            Submit(button);
            yield return null;
            Assert.IsTrue(Ui.Menus.RebindInProgress);
            Press(_kb.kKey);
            yield return null;
            Release(_kb.kKey);
            for (int i = 0; i < 30 && Ui.Menus.RebindInProgress; i++) yield return null;
            Assert.IsFalse(Ui.Menus.RebindInProgress);
            Assert.AreEqual("<Keyboard>/k", interact.bindings[index].effectivePath);
            var svc = GameServices.Get<ISettingsService>();
            StringAssert.Contains("<Keyboard>/k", svc.Current.bindingOverrides);
            Assert.AreEqual("K", Ui.Input.Glyph("Interact", false));
            Submit(Ui.Root.Q<Button>("reset-keys"));
            yield return null;
            Assert.AreNotEqual("<Keyboard>/k", interact.bindings[index].effectivePath);
            Assert.AreEqual("", svc.Current.bindingOverrides);
        }

        [UnityTest]
        public IEnumerator Minimap_TextureHasProjectionSize()
        {
            _state.Mode = GameMode.Play;
            yield return Frames();
            var mm = Ui.Hud.Minimap;
            mm.EnsureTexture();
            Assert.IsNotNull(mm.CityTexture);
            Assert.AreEqual(mm.Projection.Width, mm.CityTexture.width);
            Assert.AreEqual(mm.Projection.Height, mm.CityTexture.height);
            yield return Frames();
            Assert.GreaterOrEqual(mm.VisibleIconCount, 3, "three stations are always on the minimap");
        }

        [UnityTest]
        public IEnumerator BigMap_SetsAndClearsGpsWaypoint()
        {
            _state.Mode = GameMode.Play;
            var cam = new GameObject("Cam", typeof(Camera)) { tag = "MainCamera" };
            cam.transform.SetParent(_root.transform);
            cam.transform.position = new Vector3(-200, 30, -100);
            yield return null;
            _state.Mode = GameMode.Map;
            yield return Frames();
            Assert.IsTrue(Ui.BigMap.IsOpen);
            Assert.AreEqual(0f, Time.timeScale);
            Ui.BigMap.SetWaypoint(new Vector2(150, 220));
            var ms = GameServices.Get<IMarkerService>();
            Assert.AreSame(Ui.BigMap.Waypoint, ms.GpsTarget);
            Assert.IsTrue(ms.GpsTarget.Spec.gps);
            Assert.Greater(Ui.Route.Points.Count, 2, "GPS route follows the roads");
            Ui.BigMap.ClearWaypoint();
            Assert.IsFalse(ms.All.Any());
            Press(_kb.escapeKey);
            yield return null;
            Release(_kb.escapeKey);
            yield return Frames();
            Assert.AreEqual(GameMode.Play, _state.Mode);
            Assert.IsFalse(Ui.BigMap.IsOpen);
        }

        [UnityTest]
        public IEnumerator Hud_ObjectiveTimerUpdates()
        {
            _state.Mode = GameMode.Play;
            yield return null;
            var hud = Ui.Hud;
            hud.SetObjective(new ObjectiveInfo { title = "Stop the speeder", text = "Catch the <b>red car</b>", timer = 42f, meter = 0.5f, meterColor = Color.green });
            Assert.IsTrue(hud.ObjectiveShown);
            Assert.AreEqual("0:42", hud.TimerText);
            Assert.IsFalse(hud.TimerIsLow);
            hud.SetObjective(new ObjectiveInfo { title = "Stop the speeder", text = "Almost!", timer = 9.2f });
            Assert.AreEqual("0:10", hud.TimerText);
            Assert.IsTrue(hud.TimerIsLow, "timer pulses under 15 s");
            Assert.AreEqual("Almost!", hud.ObjectiveText);
            hud.SetObjective(null);
            Assert.IsFalse(hud.ObjectiveShown);
        }

        [UnityTest]
        public IEnumerator Hud_ToastsExpire_AndEventsShowXpAndRankUp()
        {
            _state.Mode = GameMode.Play;
            yield return null;
            var hud = Ui.Hud;
            hud.Toast("Short one", ToastKind.Info, 0.5f);
            Assert.AreEqual(1, hud.ToastCount);
            for (int i = 0; i < 6; i++) hud.Toast($"t{i}");
            Assert.AreEqual(4, hud.ToastCount, "at most four toasts stack up");
            yield return new WaitForSecondsRealtime(4f);
            Assert.AreEqual(0, hud.ToastCount);

            _state.AwardXp(Role.Fire, 350, "Fire out");
            yield return null;
            Assert.AreEqual(2, hud.ToastCount, "XP toast + unlock toast");
            StringAssert.Contains("+350 XP – Fire out", Ui.Root.Q("toasts").Q<Label>(className: "toast__text").text);
            Assert.IsTrue(hud.BannerShown);
            Assert.AreEqual("RANK UP!", hud.BannerText);
        }

        [UnityTest]
        public IEnumerator Prompt_GlyphFollowsLastDevice()
        {
            _state.Mode = GameMode.Play;
            yield return null;
            var hud = Ui.Hud;
            string key = Ui.Input.Glyph("Interact", false), pad = Ui.Input.Glyph("Interact", true);
            Assert.AreNotEqual(key, pad);
            hud.SetPrompt("Enter the fire truck", "Interact");
            Assert.AreEqual(key, hud.PromptGlyphText);
            Ui.Input.SetUsingGamepad(true);
            Assert.AreEqual(pad, hud.PromptGlyphText);
            Ui.Input.SetUsingGamepad(false);
            Assert.AreEqual(key, hud.PromptGlyphText);
        }
    }
}
