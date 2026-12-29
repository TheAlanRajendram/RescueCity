using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.Progression;
using UnityEngine;
using QualityLevel = RescueCity.Contracts.QualityLevel;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace RescueCity.UI
{
    /// <summary>
    /// Full-screen menus: title, save slots, pause, unlocks &amp; ranks, settings (with key rebinding), help, credits.
    /// Mouse, keyboard (arrows / Enter / Esc) and gamepad (D-pad / A / B) all work.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class MenuController
    {
        public enum Screen { None, Title, Slots, Pause, Unlocks, Settings, Help, Credits }

        public VisualElement Root { get; }
        public Screen Current => _stack.Count > 0 ? _stack[_stack.Count - 1] : Screen.None;
        public bool IsOpen => Root.style.display != DisplayStyle.None;
        public bool InGame { get; private set; }
        public bool Busy { get; private set; }
        public bool RebindInProgress => _rebind != null;

        readonly UiInput _input;
        readonly Func<ISettingsService> _settings;
        readonly VisualElement _backdrop, _content, _modalLayer;
        readonly List<Screen> _stack = new List<Screen>();
        VisualElement _modal;
        InputActionRebindingExtensions.RebindingOperation _rebind;
        int _ignoreCancelUntilFrame;
        int _buildVersion;

        static readonly (string action, string label)[] RebindActions =
        {
            ("Move", "Walk / Move"), ("Sprint", "Run"), ("Interact", "Interact / Enter or exit vehicle"), ("Use", "Use tool (hose, radar)"),
            ("Accelerate", "Accelerate"), ("Brake", "Brake / Reverse"), ("Steer", "Steer"), ("Handbrake", "Handbrake / Jump"),
            ("Siren", "Siren on / off"), ("Horn", "Horn"), ("Spikes", "Drop spike strip"), ("CameraBehind", "Look behind"),
            ("Accept", "Accept dispatch call"), ("Decline", "Decline dispatch call"), ("Map", "City map"), ("Retry", "Retry mission"),
            ("Pause", "Pause"),
        };

        public MenuController(VisualElement parent, UiInput input, Func<ISettingsService> settings)
        {
            _input = input;
            _settings = settings;
            Root = UiKit.Div(parent, "menu");
            Root.name = "menu";
            _backdrop = UiKit.Div(Root, "menu__backdrop");
            BuildBackdropDecor(_backdrop);
            _content = UiKit.Div(Root, "menu__content");
            _modalLayer = UiKit.Div(Root, "menu__modal-layer");
            _modalLayer.pickingMode = PickingMode.Ignore;
            UiKit.Show(Root, false);
        }

        static IGameState State => GameServices.TryGet<IGameState>(out var s) ? s : null;
        static ISaveService Saves => GameServices.TryGet<ISaveService>(out var s) ? s : null;

        // ------------------------------------------------------------------ navigation

        public void ShowTitle()
        {
            InGame = false;
            _stack.Clear();
            Push(Screen.Title);
        }

        public void ShowPause()
        {
            InGame = true;
            _stack.Clear();
            Push(Screen.Pause);
        }

        public void Close()
        {
            CancelRebind();
            CloseModal();
            _stack.Clear();
            _content.Clear();
            UiKit.Show(Root, false);
        }

        public void Push(Screen s)
        {
            _stack.Add(s);
            Build();
        }

        /// <summary>Esc / B. Returns false when there is nothing to go back to.</summary>
        public bool Back()
        {
            if (!IsOpen || Busy) return false;
            if (_modal != null)
            {
                CloseModal();
                return true;
            }
            if (_stack.Count > 1)
            {
                if (Current == Screen.Settings) (_settings() as PlayerPrefsSettingsService)?.Flush();
                _stack.RemoveAt(_stack.Count - 1);
                GameEvents.RaiseSound(UiSound.Close);
                Build();
                return true;
            }
            if (Current == Screen.Pause)
            {
                Resume();
                return true;
            }
            return false;
        }

        public void Resume()
        {
            var st = State;
            if (st != null && st.Mode == GameMode.Pause) st.Mode = GameMode.Play;
            else Close();
            GameEvents.RaiseSound(UiSound.Close);
        }

        public void Tick(float dt)
        {
            if (IsOpen && Current == Screen.Title)
            {
                int i = 0;
                _content.Query<VisualElement>(className: "role-strip__item").ForEach(e =>
                {
                    float y = -6f * Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * 2.6f - i * 0.7f));
                    e.style.translate = new Translate(0, y);
                    i++;
                });
            }
            if (!IsOpen || _rebind != null) return;
            if (Time.frameCount > _ignoreCancelUntilFrame && (_input?.WasPressed(UiInput.Cancel) ?? false)) Back();
        }

        void Build()
        {
            _buildVersion++;
            _ignoreCancelUntilFrame = Mathf.Max(_ignoreCancelUntilFrame, Time.frameCount);
            CancelRebind();
            CloseModal();
            _content.Clear();
            UiKit.Show(Root, true);
            UiKit.SetClass(Root, "menu--ingame", InGame);
            UiKit.SetClass(Root, "menu--title", Current == Screen.Title);
            switch (Current)
            {
                case Screen.Title:
                    BuildTitle();
                    break;
                case Screen.Slots:
                    BuildSlots();
                    break;
                case Screen.Pause:
                    BuildPause();
                    break;
                case Screen.Unlocks:
                    BuildUnlocks();
                    break;
                case Screen.Settings:
                    BuildSettings();
                    break;
                case Screen.Help:
                    BuildHelp();
                    break;
                case Screen.Credits:
                    BuildCredits();
                    break;
            }
            FocusFirst(_content);
        }

        void FocusFirst(VisualElement scope)
        {
            scope.schedule.Execute(() =>
            {
                var first = scope.Query<VisualElement>().Where(e => e.focusable && e.enabledInHierarchy && e.canGrabFocus && (e is Button || e is Slider || e is Toggle)).First();
                first?.Focus();
            }).StartingIn(0);
        }

        // ------------------------------------------------------------------ building blocks

        public Button MakeButton(VisualElement parent, string label, Action onClick, IconKind icon = IconKind.None, string desc = null, bool secondary = false, bool small = false, string name = null)
        {
            var b = new Button();
            b.AddToClassList("btn");
            if (secondary) b.AddToClassList("btn--secondary");
            if (small) b.AddToClassList("btn--small");
            if (name != null) b.name = name;
            if (icon != IconKind.None) UiKit.Icon(b, icon, "btn__icon");
            var col = UiKit.Div(b, "btn__col");
            UiKit.Text(col, label, "btn__label");
            if (!string.IsNullOrEmpty(desc)) UiKit.Text(col, desc, "btn__desc");
            foreach (var c in b.Query<VisualElement>().ToList())
                if (c != b)
                    c.pickingMode = PickingMode.Ignore;
            b.clicked += () =>
            {
                if (Busy) return;
                GameEvents.RaiseSound(UiSound.Click);
                onClick?.Invoke();
            };
            parent.Add(b);
            return b;
        }

        VisualElement Card(string title, string extraClass = null, IconKind icon = IconKind.None)
        {
            var card = UiKit.Div(_content, "panel", "card");
            if (extraClass != null) card.AddToClassList(extraClass);
            if (!string.IsNullOrEmpty(title))
            {
                var head = UiKit.Div(card, "card__head");
                if (icon != IconKind.None) UiKit.Icon(head, icon, "card__head-icon");
                UiKit.Text(head, title, "card__title");
            }
            card.AddToClassList("card--enter");
            card.schedule.Execute(() => card.RemoveFromClassList("card--enter")).StartingIn(16);
            return card;
        }

        Button BackButton(VisualElement parent, string label = "Back") => MakeButton(parent, label, () => Back(), IconKind.Back, secondary: true, small: true, name: "back");

        static void BuildBackdropDecor(VisualElement backdrop)
        {
            // A soft skyline silhouette along the bottom of the title screen.
            var skyline = new VisualElement();
            skyline.AddToClassList("menu__skyline");
            skyline.pickingMode = PickingMode.Ignore;
            var rng = new System.Random(7);
            var heights = Enumerable.Range(0, 48).Select(_ => 0.25f + (float)rng.NextDouble() * 0.75f).ToArray();
            skyline.generateVisualContent += mgc =>
            {
                var r = skyline.contentRect;
                if (r.width < 1) return;
                var p = mgc.painter2D;
                float w = r.width / heights.Length;
                p.fillColor = new Color(0.04f, 0.07f, 0.16f, 0.85f);
                p.BeginPath();
                p.MoveTo(new Vector2(0, r.height));
                for (int i = 0; i < heights.Length; i++)
                {
                    float h = r.height * heights[i];
                    p.LineTo(new Vector2(i * w, r.height - h));
                    p.LineTo(new Vector2((i + 0.85f) * w, r.height - h));
                    p.LineTo(new Vector2((i + 0.85f) * w, r.height - h * 0.6f));
                    p.LineTo(new Vector2((i + 1f) * w, r.height - h * 0.6f));
                }
                p.LineTo(new Vector2(r.width, r.height));
                p.ClosePath();
                p.Fill();
            };
            backdrop.Add(skyline);
        }

        // ------------------------------------------------------------------ title

        void BuildTitle()
        {
            var layout = UiKit.Div(_content, "title-layout");
            var left = UiKit.Div(layout, "title-hero");
            var logo = UiKit.Div(left, "logo");
            UiKit.Text(logo, "RESCUE CITY", "logo__main");
            UiKit.Text(logo, "BE THE HERO", "logo__sub");
            var strip = UiKit.Div(left, "role-strip");
            foreach (Role r in new[] { Role.Police, Role.Fire, Role.Medic })
            {
                var chip = UiKit.Div(strip, "role-strip__item");
                var badge = UiKit.Div(chip, "role-badge", "role-badge--big", RoleInfo.ClassOf(r));
                UiKit.Icon(badge, RoleInfo.IconOf(r), "role-badge__icon");
                UiKit.Text(chip, RoleInfo.TitleOf(r), "role-strip__label");
            }
            UiKit.Text(left, "Drive the police car, the fire truck and the ambulance.\nHelp people, put out fires and keep the city safe!", "title-hero__tagline");

            var card = UiKit.Div(layout, "panel", "card", "title-card");
            card.AddToClassList("card--enter");
            card.schedule.Execute(() => card.RemoveFromClassList("card--enter")).StartingIn(16);
            var buttons = UiKit.Div(card, "title-card__buttons");
            var continueSlot = MakeButton(buttons, "Continue", null, IconKind.Play, "Loading…", name: "continue");
            UiKit.Show(continueSlot, false);
            var newGame = MakeButton(buttons, "New Game / Load", () => Push(Screen.Slots), IconKind.Star, "Pick one of 3 save slots", secondary: false, name: "new-game");
            MakeButton(buttons, "Settings", () => Push(Screen.Settings), IconKind.Gear, secondary: true, name: "settings");
            MakeButton(buttons, "How to Play", () => Push(Screen.Help), IconKind.Help, secondary: true, name: "help");
            MakeButton(buttons, "Credits", () => Push(Screen.Credits), IconKind.Heart, secondary: true, name: "credits");
            if (!Application.isEditor && Application.platform != RuntimePlatform.WebGLPlayer)
                MakeButton(buttons, "Quit Game", Application.Quit, IconKind.Exit, secondary: true, name: "quit");

            var footer = UiKit.Div(_content, "title-footer");
            UiKit.Icon(footer, IconKind.Shield, "title-footer__icon");
            UiKit.Text(footer, "No ads  •  No chat  •  No purchases  •  Your progress is saved only on this computer", "title-footer__text");

            int version = _buildVersion;
            _ = FillContinue(continueSlot, newGame, version);
        }

        async Task FillContinue(Button button, Button newGame, int version)
        {
            var saves = Saves;
            if (saves == null) return;
            IReadOnlyList<SaveSlotInfo> list;
            try
            {
                list = await saves.List();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return;
            }
            if (version != _buildVersion) return;
            var latest = list?.Where(s => s != null && s.data != null).OrderByDescending(s => s.savedAt).FirstOrDefault();
            if (latest == null) return;
            var p = latest.data;
            button.Q<Label>(className: "btn__desc").text = $"Slot {latest.slot + 1}  •  {ProgressionRules.Ranks[ProgressionRules.RankIndex(p.TotalXp)].title}  •  {p.TotalXp} XP";
            button.clicked += () => _ = StartGame(latest.slot, false);
            UiKit.Show(button, true);
            newGame.AddToClassList("btn--secondary");
            button.Focus();
        }

        public async Task StartGame(int slot, bool fresh)
        {
            var st = State;
            if (st == null || Busy) return;
            Busy = true;
            try
            {
                await st.StartGame(slot, fresh);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                Busy = false;
            }
        }

        // ------------------------------------------------------------------ save slots

        void BuildSlots()
        {
            var card = Card("Save Slots", "card--wide", IconKind.Save);
            UiKit.Text(card, "Pick a slot to continue your adventure, or start a brand-new one.", "card__text");
            var row = UiKit.Div(card, "slots");
            row.name = "slots";
            var footer = UiKit.Div(card, "card__footer");
            BackButton(footer);
            int version = _buildVersion;
            _ = FillSlots(row, version);
        }

        async Task FillSlots(VisualElement row, int version)
        {
            IReadOnlyList<SaveSlotInfo> list = null;
            var saves = Saves;
            if (saves != null)
            {
                try
                {
                    list = await saves.List();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
            if (version != _buildVersion) return;
            row.Clear();
            for (int i = 0; i < SaveConstants.SlotCount; i++)
            {
                var info = list != null && i < list.Count ? list[i] : null;
                int slot = i;
                var box = UiKit.Div(row, "slot");
                box.name = $"slot-{i}";
                var head = UiKit.Div(box, "slot__head");
                UiKit.Text(head, $"Slot {i + 1}", "slot__title");
                if (info?.data != null)
                {
                    var p = info.data;
                    int r = ProgressionRules.RankIndex(p.TotalXp);
                    var rank = UiKit.Div(box, "slot__rank");
                    UiKit.Icon(rank, IconKind.Star, "slot__rank-icon");
                    UiKit.Text(rank, ProgressionRules.Ranks[r].title, "slot__rank-label");
                    var lv = UiKit.Div(box, "levels", "levels--slot");
                    for (int k = 0; k < 3; k++)
                    {
                        var chip = UiKit.Div(lv, "level-chip", RoleInfo.ClassOf((Role)k));
                        UiKit.Icon(chip, RoleInfo.IconOf((Role)k), "level-chip__icon");
                        UiKit.Text(chip, $"Lv {ProgressionRules.RoleLevel(p.GetXp((Role)k))}", "level-chip__label");
                    }
                    Stat(box, "Experience", $"{p.TotalXp} XP");
                    Stat(box, "Story", p.story <= 0 ? "Not started yet" : $"{Mathf.Min(p.story, 4)} of 4 chapters");
                    Stat(box, "Played", UiFormat.PlayTime(p.playTime));
                    Stat(box, "Saved", UiFormat.SavedAt(info.savedAt));
                    UiKit.Div(box, "slot__spacer");
                    MakeButton(box, "Play", () => _ = StartGame(slot, false), IconKind.Play, small: true, name: $"play-{i}");
                    MakeButton(box, "Delete", () => ConfirmDelete(slot), IconKind.Trash, secondary: true, small: true, name: $"delete-{i}");
                }
                else
                {
                    box.AddToClassList("slot--empty");
                    var empty = UiKit.Div(box, "slot__empty");
                    UiKit.Icon(empty, IconKind.Plus, "slot__empty-icon");
                    UiKit.Text(empty, "Empty slot", "slot__empty-title");
                    UiKit.Text(empty, "Start a new adventure as a Cadet.", "slot__empty-text");
                    UiKit.Div(box, "slot__spacer");
                    MakeButton(box, "New Game", () => _ = StartGame(slot, true), IconKind.Star, small: true, name: $"new-{i}");
                }
            }
            FocusFirst(row);
        }

        static void Stat(VisualElement parent, string label, string value)
        {
            var r = UiKit.Div(parent, "stat");
            UiKit.Text(r, label, "stat__label");
            UiKit.Text(r, value, "stat__value");
        }

        void ConfirmDelete(int slot)
        {
            ShowModal($"Delete Slot {slot + 1}?", "All progress in this slot will be gone. This can't be undone.", "Yes, delete it", "No, keep it", async () =>
            {
                var saves = Saves;
                if (saves != null) await saves.Delete(slot);
                Build();
            }, danger: true);
        }

        public void ShowModal(string title, string text, string yes, string no, Func<Task> onYes, bool danger = false)
        {
            CloseModal();
            _modal = UiKit.Div(_modalLayer, "modal");
            _modalLayer.pickingMode = PickingMode.Position;
            var card = UiKit.Div(_modal, "panel", "card", "card--modal");
            var head = UiKit.Div(card, "card__head");
            UiKit.Icon(head, danger ? IconKind.Warn : IconKind.Help, "card__head-icon");
            UiKit.Text(head, title, "card__title");
            UiKit.Text(card, text, "card__text");
            var row = UiKit.Div(card, "card__footer");
            var noBtn = MakeButton(row, no, CloseModal, IconKind.Back, secondary: true, small: true, name: "modal-no");
            var yesBtn = MakeButton(row, yes, async () =>
            {
                CloseModal();
                if (onYes != null) await onYes();
            }, danger ? IconKind.Trash : IconKind.Check, small: true, name: "modal-yes");
            if (danger) yesBtn.AddToClassList("btn--danger");
            noBtn.schedule.Execute(() => noBtn.Focus()).StartingIn(0);
        }

        void CloseModal()
        {
            if (_modal == null) return;
            _modal.RemoveFromHierarchy();
            _modal = null;
            _modalLayer.pickingMode = PickingMode.Ignore;
            FocusFirst(_content);
        }

        // ------------------------------------------------------------------ pause

        void BuildPause()
        {
            var card = Card("Paused", "card--pause", IconKind.Pause);
            var p = State?.Progress;
            if (p != null)
            {
                var info = UiKit.Div(card, "pause-info");
                int r = ProgressionRules.RankIndex(p.TotalXp);
                var rank = UiKit.Div(info, "slot__rank");
                UiKit.Icon(rank, IconKind.Star, "slot__rank-icon");
                UiKit.Text(rank, $"{ProgressionRules.Ranks[r].title}  •  {p.TotalXp} XP", "slot__rank-label");
                var lv = UiKit.Div(info, "levels", "levels--slot");
                for (int k = 0; k < 3; k++)
                {
                    var chip = UiKit.Div(lv, "level-chip", RoleInfo.ClassOf((Role)k));
                    UiKit.Icon(chip, RoleInfo.IconOf((Role)k), "level-chip__icon");
                    UiKit.Text(chip, $"Lv {ProgressionRules.RoleLevel(p.GetXp((Role)k))}", "level-chip__label");
                }
            }
            var list = UiKit.Div(card, "button-list");
            MakeButton(list, "Resume", Resume, IconKind.Play, name: "resume");
            var status = UiKit.Text(null, "", "save-status");
            var save = MakeButton(list, "Save Game", null, IconKind.Save, secondary: true, name: "save");
            save.clicked += async () =>
            {
                var st = State;
                if (st == null || Busy) return;
                Busy = true;
                status.text = "Saving…";
                try
                {
                    await st.SaveNow();
                    status.text = "Game saved!";
                    status.AddToClassList("save-status--ok");
                    GameEvents.RaiseSound(UiSound.Success);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    status.text = "Could not save, please try again.";
                }
                finally
                {
                    Busy = false;
                }
            };
            MakeButton(list, "Unlocks & Ranks", () => Push(Screen.Unlocks), IconKind.Trophy, secondary: true, name: "unlocks");
            MakeButton(list, "Settings", () => Push(Screen.Settings), IconKind.Gear, secondary: true, name: "settings");
            MakeButton(list, "How to Play", () => Push(Screen.Help), IconKind.Help, secondary: true, name: "help");
            MakeButton(list, "Save & Quit to Title", () => _ = SaveAndQuit(), IconKind.Exit, secondary: true, name: "quit-title");
            card.Add(status);
        }

        async Task SaveAndQuit()
        {
            var st = State;
            if (st == null || Busy) return;
            Busy = true;
            try
            {
                await st.SaveNow();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                Busy = false;
            }
            st.Mode = GameMode.Title;
        }

        // ------------------------------------------------------------------ unlocks

        void BuildUnlocks()
        {
            var card = Card("Unlocks & Ranks", "card--wide", IconKind.Trophy);
            var p = State?.Progress ?? new ProgressData();
            int xp = p.TotalXp;
            int r = ProgressionRules.RankIndex(xp);
            UiKit.Text(card, "Earn XP in any job to climb the Hero Ranks. Level up each job to unlock new gear!", "card__text");
            var ladder = UiKit.Div(card, "ranks");
            for (int i = 0; i < ProgressionRules.Ranks.Length; i++)
            {
                var rk = ProgressionRules.Ranks[i];
                var pill = UiKit.Div(ladder, "rank-pill");
                UiKit.SetClass(pill, "rank-pill--done", i < r);
                UiKit.SetClass(pill, "rank-pill--current", i == r);
                UiKit.Icon(pill, i <= r ? IconKind.Star : IconKind.StarOutline, "rank-pill__icon");
                UiKit.Text(pill, rk.title, "rank-pill__title");
                UiKit.Text(pill, $"{rk.xp} XP", "rank-pill__xp");
            }
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("unlock-scroll");
            card.Add(scroll);
            foreach (var u in ProgressionRules.Unlocks)
            {
                bool has = p.HasUnlock(u.id);
                var row = UiKit.Div(scroll.contentContainer, "unlock");
                UiKit.SetClass(row, "unlock--locked", !has);
                var badge = UiKit.Div(row, "unlock__badge");
                UiKit.Icon(badge, has ? IconKind.Check : IconKind.Lock, "unlock__badge-icon");
                var col = UiKit.Div(row, "unlock__col");
                UiKit.Text(col, u.name, "unlock__name");
                UiKit.Text(col, u.description, "unlock__desc");
                var req = UiKit.Div(row, "unlock__req");
                if (u.role.HasValue)
                {
                    var chip = UiKit.Div(req, "level-chip", RoleInfo.ClassOf(u.role.Value));
                    UiKit.Icon(chip, RoleInfo.IconOf(u.role.Value), "level-chip__icon");
                    UiKit.Text(chip, $"{RoleInfo.NameOf(u.role.Value)} Lv {u.level}", "level-chip__label");
                }
                else
                {
                    var chip = UiKit.Div(req, "level-chip", "level-chip--rank");
                    UiKit.Icon(chip, IconKind.Star, "level-chip__icon");
                    UiKit.Text(chip, ProgressionRules.Ranks[Mathf.Clamp(u.rank ?? 0, 0, ProgressionRules.Ranks.Length - 1)].title, "level-chip__label");
                }
            }
            var footer = UiKit.Div(card, "card__footer");
            BackButton(footer);
        }

        // ------------------------------------------------------------------ settings

        void BuildSettings()
        {
            var svc = _settings();
            var s = PlayerPrefsSettingsService.Clone(svc?.Current ?? new GameSettings());
            void Commit() => svc?.Apply(PlayerPrefsSettingsService.Clone(s));

            var card = Card("Settings", "card--wide", IconKind.Gear);
            var cols = UiKit.Div(card, "settings");
            var left = UiKit.Div(cols, "settings__col");
            var right = UiKit.Div(cols, "settings__col", "settings__col--keys");

            UiKit.Text(left, "GRAPHICS", "section-title");
            var qRow = UiKit.Div(left, "setting-row");
            UiKit.Text(qRow, "Quality", "setting-row__label");
            var seg = UiKit.Div(qRow, "segmented");
            seg.name = "quality";
            var segButtons = new List<Button>();
            foreach (QualityLevel q in Enum.GetValues(typeof(QualityLevel)))
            {
                var level = q;
                var b = new Button { text = q.ToString(), name = $"quality-{q}" };
                b.AddToClassList("segmented__item");
                b.clicked += () =>
                {
                    s.quality = level;
                    foreach (var x in segButtons) UiKit.SetClass(x, "segmented__item--on", x == b);
                    Commit();
                    GameEvents.RaiseSound(UiSound.Click);
                };
                UiKit.SetClass(b, "segmented__item--on", q == s.quality);
                seg.Add(b);
                segButtons.Add(b);
            }
            ToggleRow(left, "Fullscreen (F11 / Alt+Enter)", s.fullscreen, v =>
            {
                s.fullscreen = v;
                Commit();
            }).name = "fullscreen";
            var fps = ToggleRow(left, "Show FPS counter", s.showFps, v =>
            {
                s.showFps = v;
                Commit();
            });
            fps.name = "show-fps";

            UiKit.Text(left, "SOUND", "section-title");
            SliderRow(left, "Master volume", s.masterVolume, 0, 1, v =>
            {
                s.masterVolume = v;
                Commit();
            }, v => $"{Mathf.RoundToInt(v * 100)}%").name = "master-volume";
            SliderRow(left, "Music", s.musicVolume, 0, 1, v =>
            {
                s.musicVolume = v;
                Commit();
            }, v => $"{Mathf.RoundToInt(v * 100)}%");
            SliderRow(left, "Sound effects", s.sfxVolume, 0, 1, v =>
            {
                s.sfxVolume = v;
                Commit();
            }, v => $"{Mathf.RoundToInt(v * 100)}%");

            UiKit.Text(left, "CAMERA", "section-title");
            SliderRow(left, "Look sensitivity", s.lookSensitivity, 0.3f, 2.5f, v =>
            {
                s.lookSensitivity = v;
                Commit();
            }, v => $"{v:0.0}x");
            ToggleRow(left, "Invert camera up / down", s.invertY, v =>
            {
                s.invertY = v;
                Commit();
            });

            var keysHead = UiKit.Div(right, "section-head");
            UiKit.Text(keysHead, "KEYBOARD CONTROLS", "section-title");
            UiKit.Text(keysHead, "Click a key to change it", "section-hint");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("bindings");
            scroll.name = "bindings";
            right.Add(scroll);
            var rebindButtons = new List<(Button b, InputAction a, int index)>();
            foreach (var (actionName, label) in RebindActions)
            {
                var a = _input?.Action(actionName);
                if (a == null) continue;
                for (int i = 0; i < a.bindings.Count; i++)
                {
                    var bd = a.bindings[i];
                    if (bd.isComposite) continue;
                    if (!UiInput.IsKeyboardMousePath(bd.effectivePath ?? bd.path ?? "")) continue;
                    if ((bd.effectivePath ?? "").Contains("/delta") || (bd.effectivePath ?? "").Contains("/position")) continue;
                    string rowLabel = bd.isPartOfComposite ? $"{label} – {Nice(bd.name)}" : label;
                    // Only list the first keyboard binding of plain actions; composites list every part once.
                    if (!bd.isPartOfComposite && rebindButtons.Any(x => x.a == a && !x.a.bindings[x.index].isPartOfComposite)) continue;
                    if (bd.isPartOfComposite && rebindButtons.Any(x => x.a == a && x.a.bindings[x.index].isPartOfComposite && x.a.bindings[x.index].name == bd.name)) continue;
                    var row = UiKit.Div(scroll.contentContainer, "binding");
                    UiKit.Text(row, rowLabel, "binding__label");
                    int index = i;
                    var btn = new Button { name = $"bind-{actionName}-{i}" };
                    btn.AddToClassList("binding__key");
                    btn.text = KeyText(a, index);
                    btn.clicked += () => StartRebind(btn, a, index, s, Commit);
                    row.Add(btn);
                    rebindButtons.Add((btn, a, index));
                }
            }

            var footer = UiKit.Div(card, "card__footer");
            MakeButton(footer, "Done", () => Back(), IconKind.Check, small: true, name: "done");
            MakeButton(footer, "Reset keys", () =>
            {
                CancelRebind();
                _input?.Asset.RemoveAllBindingOverrides();
                s.bindingOverrides = "";
                Commit();
                foreach (var (b, a, i) in rebindButtons) b.text = KeyText(a, i);
            }, IconKind.Back, secondary: true, small: true, name: "reset-keys");
        }

        static string Nice(string part) => string.IsNullOrEmpty(part) ? "" : char.ToUpperInvariant(part[0]) + part.Substring(1);

        static string KeyText(InputAction a, int i)
        {
            var path = a.bindings[i].effectivePath ?? "";
            if (path.EndsWith("/leftButton")) return "Left Mouse";
            if (path.EndsWith("/rightButton")) return "Right Mouse";
            if (path.EndsWith("/middleButton")) return "Middle Mouse";
            var s = UiInput.KeyName(a, i);
            return string.IsNullOrEmpty(s) ? "—" : s;
        }

        void StartRebind(Button btn, InputAction action, int index, GameSettings s, Action commit)
        {
            CancelRebind();
            bool wasEnabled = action.enabled;
            action.Disable();
            btn.text = "Press a key…";
            btn.AddToClassList("binding__key--listening");
            _rebind = action.PerformInteractiveRebinding(index)
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithControlsHavingToMatchPath("<Mouse>")
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.05f)
                .OnComplete(op => Finish(true))
                .OnCancel(op => Finish(false));
            _rebind.Start();

            void Finish(bool done)
            {
                _rebind?.Dispose();
                _rebind = null;
                _ignoreCancelUntilFrame = Time.frameCount + 2;
                if (wasEnabled) action.Enable();
                btn.RemoveFromClassList("binding__key--listening");
                btn.text = KeyText(action, index);
                if (done && _input != null)
                {
                    s.bindingOverrides = _input.Asset.SaveBindingOverridesAsJson();
                    commit();
                    GameEvents.RaiseSound(UiSound.Success);
                }
                btn.Focus();
            }
        }

        void CancelRebind()
        {
            if (_rebind == null) return;
            var op = _rebind;
            _rebind = null;
            op.Cancel();
            op.Dispose();
        }

        VisualElement SliderRow(VisualElement parent, string label, float value, float min, float max, Action<float> onChange, Func<float, string> format)
        {
            var row = UiKit.Div(parent, "setting-row");
            UiKit.Text(row, label, "setting-row__label");
            var slider = new Slider(min, max) { value = value };
            slider.AddToClassList("slider");
            row.Add(slider);
            var val = UiKit.Text(row, format(value), "setting-row__value");
            slider.RegisterValueChangedCallback(e =>
            {
                val.text = format(e.newValue);
                onChange(e.newValue);
            });
            return row;
        }

        VisualElement ToggleRow(VisualElement parent, string label, bool value, Action<bool> onChange)
        {
            var row = UiKit.Div(parent, "setting-row");
            UiKit.Text(row, label, "setting-row__label");
            var t = new Toggle { value = value };
            t.AddToClassList("switch");
            row.Add(t);
            t.RegisterValueChangedCallback(e => onChange(e.newValue));
            return row;
        }

        // ------------------------------------------------------------------ help

        void BuildHelp()
        {
            var card = Card("How to Play", "card--wide", IconKind.Help);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("help-scroll");
            card.Add(scroll);
            var c = scroll.contentContainer;
            UiKit.Text(c, "Play as <b>3 heroes</b> in Rescue City: press <b>1</b> for Officer Maya (Police), <b>2</b> for Firefighter Sam (Fire), or <b>3</b> for EMT Leo (EMT). Each hero stays where you leave them, and switching brings their vehicle right next to you!", "card__text");

            var grid = UiKit.Div(c, "help-grid");
            ControlsBox(grid, "On foot", IconKind.Walk, ("Move", "Walk"), ("Sprint", "Run"), ("Handbrake", "Jump"), ("Interact", "Talk, enter vehicle, use"), ("Use", "Spray hose / use tool"));
            ControlsBox(grid, "Driving", IconKind.Car, ("Accelerate", "Accelerate"), ("Brake", "Brake & reverse"), ("Steer", "Steer"), ("Handbrake", "Handbrake"), ("Siren", "Siren"), ("Horn", "Horn"), ("CameraBehind", "Look behind"));
            ControlsBox(grid, "Missions", IconKind.Radio, ("Accept", "Accept a call"), ("Decline", "Decline a call"), ("Map", "City map & GPS"), ("Spikes", "Spike strip (police)"), ("Retry", "Retry a mission"), ("Pause", "Pause"));

            var jobs = UiKit.Div(c, "help-grid");
            Job(jobs, Role.Police, "Police", "Stop speeders by bumping them gently or dropping spike strips in their path. Pull cars over with your siren and have a friendly chat with the driver.");
            Job(jobs, Role.Fire, "Fire", "Drive to the fire, connect your hose to a hydrant and spray the flames. Use the ladder to rescue people – and cats!");
            Job(jobs, Role.Medic, "Ambulance", "Pick up patients and drive them to the hospital. Drive smoothly – bumps make patients uncomfortable!");

            var safety = UiKit.Div(c, "safety");
            UiKit.Icon(safety, IconKind.Heart, "safety__icon");
            UiKit.Text(safety, "Nobody ever gets hurt in Rescue City: people always jump out of the way, and crashes just make sparks.", "safety__text");

            var footer = UiKit.Div(card, "card__footer");
            BackButton(footer);
        }

        void ControlsBox(VisualElement parent, string title, IconKind icon, params (string action, string label)[] rows)
        {
            var box = UiKit.Div(parent, "help-box");
            var head = UiKit.Div(box, "help-box__head");
            UiKit.Icon(head, icon, "help-box__icon");
            UiKit.Text(head, title, "help-box__title");
            var cols = UiKit.Div(box, "help-box__cols");
            UiKit.Icon(cols, IconKind.Keyboard, "help-box__dev");
            UiKit.Icon(cols, IconKind.Gamepad, "help-box__dev");
            foreach (var (action, label) in rows)
            {
                var r = UiKit.Div(box, "help-row");
                UiKit.Text(r, label, "help-row__label");
                var k = new Glyph(action);
                k.text = _input?.Glyph(action, false) ?? "?";
                k.AddToClassList("glyph--key");
                k.AddToClassList("glyph--small");
                r.Add(k);
                var g = new Glyph(action);
                g.text = _input?.Glyph(action, true) ?? "?";
                g.AddToClassList(UiInput.GlyphClass(g.text, true));
                g.AddToClassList("glyph--small");
                r.Add(g);
            }
        }

        static void Job(VisualElement parent, Role role, string title, string text)
        {
            var box = UiKit.Div(parent, "help-box", "help-box--job", RoleInfo.ClassOf(role));
            var head = UiKit.Div(box, "help-box__head");
            var badge = UiKit.Div(head, "role-badge", "role-badge--small", RoleInfo.ClassOf(role));
            UiKit.Icon(badge, RoleInfo.IconOf(role), "role-badge__icon");
            UiKit.Text(head, title, "help-box__title");
            UiKit.Text(box, text, "help-box__text");
        }

        // ------------------------------------------------------------------ credits

        void BuildCredits()
        {
            var card = Card("Credits", "card--medium", IconKind.Heart);
            UiKit.Text(card, "<b>Rescue City</b> – an original, kid-friendly open-world game about helping people.", "card__text");
            UiKit.Text(card, "Made with the Unity engine. Some 3D models, sounds and fonts are free assets made by generous creators – they are all listed with their licenses in THIRD_PARTY.md, which comes with the game. Everything else was made just for this game.", "card__text");
            var promise = UiKit.Div(card, "promise");
            foreach (var (icon, text) in new[] { (IconKind.Check, "No ads"), (IconKind.Check, "No chat"), (IconKind.Check, "No purchases"), (IconKind.Check, "No data collection") })
            {
                var chip = UiKit.Div(promise, "promise__item");
                UiKit.Icon(chip, icon, "promise__icon");
                UiKit.Text(chip, text, "promise__label");
            }
            UiKit.Text(card, "Your progress is saved only on this computer. Nobody ever gets hurt in Rescue City.", "card__text");
            var footer = UiKit.Div(card, "card__footer");
            BackButton(footer);
        }
    }
}
