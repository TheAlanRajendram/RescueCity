using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace RescueCity.UI
{
    /// <summary>A key or gamepad button label that follows the last used device.</summary>
    public class Glyph : Label
    {
        public string ActionName { get; private set; }

        public Glyph(string actionName = null)
        {
            AddToClassList("glyph");
            pickingMode = PickingMode.Ignore;
            ActionName = actionName;
        }

        public void Refresh(UiInput input, string actionName = null)
        {
            if (actionName != null) ActionName = actionName;
            bool pad = input?.UsingGamepad ?? false;
            string t = input == null ? "?" : input.Glyph(ActionName, pad);
            text = t;
            foreach (var c in new[] { "glyph--key", "glyph--pad", "glyph--pad-a", "glyph--pad-b", "glyph--pad-x", "glyph--pad-y" }) RemoveFromClassList(c);
            AddToClassList(UiInput.GlyphClass(t, pad));
            UiKit.SetClass(this, "glyph--wide", t.Length > 2);
        }
    }

    /// <summary>The heads-up display (IHud). Built in code, styled by RescueCity.uss.</summary>
    public sealed class HudView : IHud
    {
        public const float LowTimerSeconds = 15f;

        readonly UiInput _input;
        public VisualElement Root { get; }

        // Role panel
        readonly VisualElement _badge;
        readonly Icon _badgeIcon;
        readonly Label _roleTitle, _rankLabel, _xpText;
        readonly VisualElement _xpFill;
        readonly Label[] _levels = new Label[3];
        readonly VisualElement[] _levelChips = new VisualElement[3];

        // Objective
        readonly VisualElement _objective, _meter, _meterFill, _timerRow;
        readonly Label _objTitle, _objText, _objExtra, _timerLabel;
        readonly Icon _timerIcon;

        // Clock
        readonly Icon _clockIcon;
        readonly Label _clockLabel;
        float _clockOverrideUntil = -1f;

        // Vehicle
        readonly VisualElement _speedPanel, _chips, _sirenChip, _speedRow, _footRow;
        readonly Label _speedValue, _radar;
        readonly Glyph _sirenGlyph;
        readonly List<Label> _toolChips = new List<Label>();

        // Prompt
        readonly VisualElement _prompt;
        readonly Glyph _promptGlyph;
        readonly Label _promptText;

        // Dispatch
        readonly VisualElement _dispatch, _dispatchFill;
        readonly Label _dispatchHead, _dispatchTitle, _dispatchBody;
        readonly Icon _dispatchRoleIcon;
        readonly Glyph _acceptGlyph, _declineGlyph;

        // Toasts / banner / fps
        readonly VisualElement _toasts;
        readonly List<(VisualElement el, float until)> _toastList = new List<(VisualElement, float)>();
        readonly VisualElement _banner;
        readonly Label _bannerBig, _bannerSub;
        float _bannerStart, _bannerUntil = -1f;
        readonly Label _fps;
        float _fpsAccum;
        int _fpsFrames;
        float _fpsSmoothed;

        public MinimapView Minimap { get; }

        bool _userVisible = true;
        bool _modeVisible = true;
        ObjectiveInfo? _objectiveInfo;
        string _lastSpeed, _lastTools, _lastRadar, _lastPromptKey, _lastDispatchKey, _lastClock;
        bool _lastInVehicle = true;
        bool _lastSiren;
        Role? _lastRole;

        public HudView(VisualElement parent, UiInput input)
        {
            _input = input;
            Root = UiKit.Div(parent, "hud");
            Root.name = "hud";

            // ---- Top-left: role, rank, XP ----
            var tl = UiKit.Div(Root, "panel", "role-panel");
            tl.name = "role-panel";
            _badge = UiKit.Div(tl, "role-badge", "role-police");
            _badgeIcon = UiKit.Icon(_badge, IconKind.Police, "role-badge__icon");
            var info = UiKit.Div(tl, "role-info");
            _roleTitle = UiKit.Text(info, "Police Officer", "role-title");
            var rankRow = UiKit.Div(info, "rank-row");
            UiKit.Icon(rankRow, IconKind.Star, "rank-row__star");
            _rankLabel = UiKit.Text(rankRow, "Cadet", "rank-label");
            _xpText = UiKit.Text(rankRow, "0 XP", "xp-text");
            var bar = UiKit.Div(info, "bar", "xp-bar");
            bar.name = "xp-bar";
            _xpFill = UiKit.Div(bar, "bar__fill", "xp-bar__fill");
            var levels = UiKit.Div(info, "levels");
            for (int i = 0; i < 3; i++)
            {
                var r = (Role)i;
                var chip = UiKit.Div(levels, "level-chip", RoleInfo.ClassOf(r));
                UiKit.Icon(chip, RoleInfo.IconOf(r), "level-chip__icon");
                _levels[i] = UiKit.Text(chip, "Lv 1", "level-chip__label");
                _levelChips[i] = chip;
            }

            // ---- Top-right: clock + objective ----
            var tr = UiKit.Div(Root, "hud-tr");
            var clock = UiKit.Div(tr, "panel", "clock");
            clock.name = "clock";
            _clockIcon = UiKit.Icon(clock, IconKind.Sun, "clock__icon");
            _clockLabel = UiKit.Text(clock, "09:30", "clock__label");

            _objective = UiKit.Div(tr, "panel", "objective");
            _objective.name = "objective";
            _objTitle = UiKit.Text(_objective, "", "objective__title");
            _objText = UiKit.Text(_objective, "", "objective__text");
            _objExtra = UiKit.Text(_objective, "", "objective__extra");
            _meter = UiKit.Div(_objective, "bar", "objective__meter");
            _meterFill = UiKit.Div(_meter, "bar__fill");
            _timerRow = UiKit.Div(_objective, "objective__timer");
            _timerIcon = UiKit.Icon(_timerRow, IconKind.Timer, "objective__timer-icon");
            _timerLabel = UiKit.Text(_timerRow, "0:00", "objective__timer-label");
            _timerLabel.name = "objective-timer";
            UiKit.Show(_objective, false);

            // ---- Dispatch card (right middle) ----
            _dispatch = UiKit.Div(Root, "panel", "dispatch");
            _dispatch.name = "dispatch";
            var dHead = UiKit.Div(_dispatch, "dispatch__head");
            UiKit.Icon(dHead, IconKind.Radio, "dispatch__radio");
            _dispatchHead = UiKit.Text(dHead, "DISPATCH", "dispatch__label");
            _dispatchRoleIcon = UiKit.Icon(dHead, IconKind.Police, "dispatch__role-icon");
            _dispatchTitle = UiKit.Text(_dispatch, "", "dispatch__title");
            _dispatchBody = UiKit.Text(_dispatch, "", "dispatch__body");
            var actions = UiKit.Div(_dispatch, "dispatch__actions");
            var acc = UiKit.Div(actions, "hint");
            _acceptGlyph = new Glyph("Accept");
            acc.Add(_acceptGlyph);
            UiKit.Text(acc, "Accept", "hint__label");
            var dec = UiKit.Div(actions, "hint");
            _declineGlyph = new Glyph("Decline");
            dec.Add(_declineGlyph);
            UiKit.Text(dec, "Decline", "hint__label");
            var dBar = UiKit.Div(_dispatch, "dispatch__bar");
            _dispatchFill = UiKit.Div(dBar, "dispatch__bar-fill");
            UiKit.Show(_dispatch, false);

            // ---- Bottom-left: minimap ----
            Minimap = new MinimapView(Root);

            // ---- Bottom-right: speed / tools ----
            _speedPanel = UiKit.Div(Root, "panel", "speed-panel");
            _speedPanel.name = "speed-panel";
            _speedRow = UiKit.Div(_speedPanel, "speed-row");
            _speedValue = UiKit.Text(_speedRow, "0", "speed__value");
            _speedValue.name = "speed-value";
            UiKit.Text(_speedRow, "km/h", "speed__unit");
            _footRow = UiKit.Div(_speedPanel, "foot-row");
            UiKit.Icon(_footRow, IconKind.Walk, "foot-row__icon");
            UiKit.Text(_footRow, "On foot", "foot-row__label");
            _radar = UiKit.Text(_speedPanel, "", "radar");
            _chips = UiKit.Div(_speedPanel, "chips");
            _sirenChip = UiKit.Div(_chips, "chip", "chip--siren");
            UiKit.Icon(_sirenChip, IconKind.Siren, "chip__icon");
            UiKit.Text(_sirenChip, "Siren", "chip__label");
            _sirenGlyph = new Glyph("Siren");
            _sirenGlyph.AddToClassList("glyph--small");
            _sirenChip.Add(_sirenGlyph);

            // ---- Bottom-centre: interaction prompt ----
            _prompt = UiKit.Div(Root, "panel", "prompt");
            _prompt.name = "prompt";
            _promptGlyph = new Glyph("Interact");
            _prompt.Add(_promptGlyph);
            _promptText = UiKit.Text(_prompt, "", "prompt__text");
            UiKit.Show(_prompt, false);

            // ---- Toasts, banner, fps ----
            _toasts = UiKit.Div(Root, "toasts");
            _toasts.name = "toasts";
            _banner = UiKit.Div(Root, "banner");
            _banner.name = "banner";
            _bannerBig = UiKit.Text(_banner, "", "banner__big");
            _bannerSub = UiKit.Text(_banner, "", "banner__sub");
            UiKit.Show(_banner, false);
            _fps = UiKit.Text(Root, "", "fps");
            _fps.name = "fps";
            UiKit.Show(_fps, false);

            UiKit.IgnorePicking(Root);
            SetVehicle(new VehicleHudInfo { inVehicle = false });
            SetRole(Role.Police, ProgressionRules.Ranks[0].title, 0, 1, 1, 1);
            RefreshGlyphs();
            if (_input != null) _input.DeviceChanged += _ => RefreshGlyphs();
        }

        // ------------------------------------------------------------------ IHud

        public bool UserVisible => _userVisible;
        public bool IsShown => _userVisible && _modeVisible;

        public void SetVisible(bool visible)
        {
            _userVisible = visible;
            ApplyVisibility();
        }

        /// <summary>Hides the HUD on the title screen / loading (driven by the UI root).</summary>
        public void SetModeVisible(bool visible)
        {
            _modeVisible = visible;
            ApplyVisibility();
        }

        void ApplyVisibility() => UiKit.Show(Root, _userVisible && _modeVisible);

        /// <summary>Hides the interaction prompt while a dialog, the pause menu or the big map is open.</summary>
        public void SetPromptSuppressed(bool suppressed) => UiKit.SetClass(Root, "hud--no-prompt", suppressed);

        public void SetObjective(ObjectiveInfo? info)
        {
            _objectiveInfo = info;
            UiKit.Show(_objective, info.HasValue);
            if (!info.HasValue) return;
            var o = info.Value;
            SetText(_objTitle, (o.title ?? "").ToUpperInvariant());
            SetText(_objText, UiKit.RichText(o.text));
            SetText(_objExtra, UiKit.RichText(o.extra));
            UiKit.Show(_objExtra, !string.IsNullOrEmpty(o.extra));
            UiKit.Show(_objText, !string.IsNullOrEmpty(o.text));
            UiKit.Show(_meter, o.meter.HasValue);
            if (o.meter.HasValue)
            {
                _meterFill.style.width = Length.Percent(Mathf.Clamp01(o.meter.Value) * 100f);
                var mc = o.meterColor.a <= 0.01f ? RoleInfo.Hex("#3ddc84") : o.meterColor;
                _meterFill.style.backgroundColor = mc;
            }
            UiKit.Show(_timerRow, o.timer.HasValue);
            if (o.timer.HasValue)
            {
                SetText(_timerLabel, UiFormat.Countdown(o.timer.Value));
                bool low = o.timer.Value < LowTimerSeconds;
                UiKit.SetClass(_timerRow, "objective__timer--low", low);
                if (!low) _timerRow.style.scale = new Scale(Vector3.one);
            }
        }

        public string TimerText => _timerLabel.text;
        public bool TimerIsLow => _timerRow.ClassListContains("objective__timer--low");
        public bool ObjectiveShown => _objective.style.display != DisplayStyle.None;
        public string ObjectiveText => _objText.text;

        public void SetPrompt(string text, string actionName = "Interact")
        {
            actionName = string.IsNullOrEmpty(actionName) ? "Interact" : actionName;
            string key = string.IsNullOrEmpty(text) ? "" : actionName + "|" + text;
            if (key == _lastPromptKey) return;
            _lastPromptKey = key;
            UiKit.Show(_prompt, !string.IsNullOrEmpty(text));
            if (string.IsNullOrEmpty(text)) return;
            _promptGlyph.Refresh(_input, actionName);
            _promptText.text = UiKit.RichText(text);
        }

        public string PromptGlyphText => _promptGlyph.text;

        public void SetVehicle(VehicleHudInfo info)
        {
            if (info.inVehicle != _lastInVehicle)
            {
                _lastInVehicle = info.inVehicle;
                UiKit.Show(_speedRow, info.inVehicle);
                UiKit.Show(_footRow, !info.inVehicle);
                UiKit.Show(_sirenChip, info.inVehicle);
                _lastSpeed = null;
            }
            if (info.inVehicle)
            {
                var s = Mathf.RoundToInt(Mathf.Abs(info.speedKmh)).ToString();
                if (s != _lastSpeed)
                {
                    _lastSpeed = s;
                    _speedValue.text = s;
                }
                Minimap.SpeedKmh = Mathf.Abs(info.speedKmh);
            }
            else Minimap.SpeedKmh = 0;
            if (info.sirenOn != _lastSiren)
            {
                _lastSiren = info.sirenOn;
                UiKit.SetClass(_sirenChip, "chip--on", info.sirenOn);
            }
            var tools = info.tools == null ? "" : string.Join("|", info.tools);
            if (tools != _lastTools)
            {
                _lastTools = tools;
                foreach (var t in _toolChips) t.RemoveFromHierarchy();
                _toolChips.Clear();
                if (info.tools != null)
                {
                    foreach (var t in info.tools)
                    {
                        if (string.IsNullOrEmpty(t)) continue;
                        var chip = UiKit.Text(_chips, UiKit.RichText(t), "chip", "chip--tool");
                        chip.pickingMode = PickingMode.Ignore;
                        _toolChips.Add(chip);
                    }
                }
            }
            var radar = info.radar ?? "";
            if (radar != _lastRadar)
            {
                _lastRadar = radar;
                _radar.text = radar;
                UiKit.Show(_radar, radar.Length > 0);
            }
        }

        public void SetDispatch(DispatchCard? card)
        {
            if (!card.HasValue)
            {
                if (_lastDispatchKey != null) UiKit.Show(_dispatch, false);
                _lastDispatchKey = null;
                return;
            }
            var c = card.Value;
            string key = c.title + "|" + c.body + "|" + c.role;
            if (key != _lastDispatchKey)
            {
                bool fresh = _lastDispatchKey == null;
                _lastDispatchKey = key;
                UiKit.Show(_dispatch, true);
                foreach (Role r in new[] { Role.Police, Role.Fire, Role.Medic }) _dispatch.RemoveFromClassList(RoleInfo.ClassOf(r));
                _dispatch.AddToClassList(RoleInfo.ClassOf(c.role));
                _dispatchHead.text = $"DISPATCH  •  {RoleInfo.NameOf(c.role).ToUpperInvariant()}";
                _dispatchRoleIcon.Kind = RoleInfo.IconOf(c.role);
                _dispatchTitle.text = UiKit.RichText(c.title);
                _dispatchBody.text = UiKit.RichText(c.body);
                _acceptGlyph.Refresh(_input);
                _declineGlyph.Refresh(_input);
                if (fresh) SlideIn(_dispatch);
            }
            float frac = c.total > 0 ? Mathf.Clamp01(c.timeLeft / c.total) : 0;
            _dispatchFill.style.width = Length.Percent(frac * 100f);
            UiKit.SetClass(_dispatch, "dispatch--urgent", frac < 0.25f);
        }

        public bool DispatchShown => _dispatch.style.display != DisplayStyle.None;

        public void SetRole(Role role, string rankTitle, float rankProgress, int policeLevel, int fireLevel, int medicLevel)
        {
            if (_lastRole != role)
            {
                if (_lastRole.HasValue) _badge.RemoveFromClassList(RoleInfo.ClassOf(_lastRole.Value));
                _lastRole = role;
                _badge.AddToClassList(RoleInfo.ClassOf(role));
                _badgeIcon.Kind = RoleInfo.IconOf(role);
                _roleTitle.text = RoleInfo.TitleOf(role);
                for (int i = 0; i < 3; i++) UiKit.SetClass(_levelChips[i], "level-chip--active", i == (int)role);
            }
            SetText(_rankLabel, rankTitle ?? "");
            _xpFill.style.width = Length.Percent(Mathf.Clamp01(rankProgress) * 100f);
            SetText(_levels[0], $"[1] Police Lv {policeLevel}");
            SetText(_levels[1], $"[2] Fire Lv {fireLevel}");
            SetText(_levels[2], $"[3] EMT Lv {medicLevel}");
        }

        public void SetXpText(int totalXp) => SetText(_xpText, $"{totalXp} XP");

        public void SetClock(float hours, bool raining)
        {
            _clockOverrideUntil = Time.unscaledTime + 2f;
            ApplyClock(hours, raining);
        }

        void ApplyClock(float hours, bool raining)
        {
            string s = UiFormat.Clock(hours);
            var kind = raining ? IconKind.Rain : UiFormat.IsDaytime(hours) ? IconKind.Sun : IconKind.Moon;
            string key = s + kind;
            if (key == _lastClock) return;
            _lastClock = key;
            _clockLabel.text = s;
            _clockIcon.Kind = kind;
            foreach (var c in new[] { "clock--sun", "clock--moon", "clock--rain" }) _clockIcon.RemoveFromClassList(c);
            _clockIcon.AddToClassList(kind == IconKind.Rain ? "clock--rain" : kind == IconKind.Sun ? "clock--sun" : "clock--moon");
        }

        public string ClockText => _clockLabel.text;

        public void Toast(string text, ToastKind kind = ToastKind.Info, float seconds = 3.5f)
        {
            if (string.IsNullOrEmpty(text)) return;
            var t = UiKit.Div(null, "panel", "toast", kind == ToastKind.Good ? "toast--good" : kind == ToastKind.Warn ? "toast--warn" : "toast--info");
            UiKit.Icon(t, kind == ToastKind.Good ? IconKind.Check : kind == ToastKind.Warn ? IconKind.Warn : IconKind.Info, "toast__icon");
            UiKit.Text(t, UiKit.RichText(text), "toast__text");
            UiKit.IgnorePicking(t);
            _toasts.Add(t);
            _toastList.Add((t, Time.unscaledTime + Mathf.Max(0.5f, seconds)));
            while (_toastList.Count > 4)
            {
                _toastList[0].el.RemoveFromHierarchy();
                _toastList.RemoveAt(0);
            }
            t.schedule.Execute(() => t.AddToClassList("toast--in")).StartingIn(16);
        }

        public int ToastCount => _toastList.Count;

        public void Banner(string big, string sub, bool fail = false, float seconds = 3.2f) => ShowBanner(big, sub, fail ? "banner--fail" : null, seconds);

        public void ShowBanner(string big, string sub, string variant, float seconds)
        {
            _bannerBig.text = big ?? "";
            _bannerSub.text = UiKit.RichText(sub);
            UiKit.Show(_bannerSub, !string.IsNullOrEmpty(sub));
            foreach (var c in new[] { "banner--fail", "banner--rank" }) _banner.RemoveFromClassList(c);
            if (variant != null) _banner.AddToClassList(variant);
            UiKit.Show(_banner, true);
            _bannerStart = Time.unscaledTime;
            _bannerUntil = _bannerStart + Mathf.Max(0.8f, seconds);
            _banner.style.opacity = 0;
        }

        public bool BannerShown => _banner.style.display != DisplayStyle.None;
        public string BannerText => _bannerBig.text;

        public void SetShowFps(bool show) => UiKit.Show(_fps, show);

        // ------------------------------------------------------------------ per frame

        public void Tick(float unscaledDt)
        {
            float now = Time.unscaledTime;

            // Auto clock from the game state unless someone set it explicitly.
            if (now > _clockOverrideUntil && GameServices.TryGet<IGameState>(out var gs)) ApplyClock(gs.TimeOfDay, gs.Rain > 0.3f);

            // Timer pulse.
            if (_objectiveInfo is { timer: { } t } && t < LowTimerSeconds)
            {
                float pulse = 1f + 0.07f * Mathf.Max(0, Mathf.Sin(now * Mathf.PI * 2f / 0.6f));
                _timerRow.style.scale = new Scale(new Vector3(pulse, pulse, 1));
            }

            // Toasts.
            for (int i = _toastList.Count - 1; i >= 0; i--)
            {
                var (el, until) = _toastList[i];
                if (now >= until)
                {
                    el.RemoveFromHierarchy();
                    _toastList.RemoveAt(i);
                }
                else if (now >= until - 0.3f) el.AddToClassList("toast--out");
            }

            // Banner pop-in / fade-out.
            if (_bannerUntil > 0)
            {
                float age = now - _bannerStart;
                if (now >= _bannerUntil)
                {
                    _bannerUntil = -1;
                    UiKit.Show(_banner, false);
                }
                else
                {
                    float sc = Mathf.LerpUnclamped(0.55f, 1f, UiKit.EaseOutBack(age / 0.45f));
                    _banner.style.scale = new Scale(new Vector3(sc, sc, 1));
                    float fadeOut = Mathf.Clamp01((_bannerUntil - now) / 0.4f);
                    _banner.style.opacity = Mathf.Min(Mathf.Clamp01(age / 0.15f), fadeOut);
                }
            }

            // FPS.
            if (_fps.style.display != DisplayStyle.None)
            {
                _fpsAccum += unscaledDt;
                _fpsFrames++;
                if (_fpsAccum >= 0.5f)
                {
                    float fps = _fpsFrames / _fpsAccum;
                    _fpsSmoothed = _fpsSmoothed <= 0 ? fps : Mathf.Lerp(_fpsSmoothed, fps, 0.5f);
                    _fps.text = $"{Mathf.RoundToInt(_fpsSmoothed)} FPS  •  {1000f / Mathf.Max(1, _fpsSmoothed):0.0} ms";
                    _fpsAccum = 0;
                    _fpsFrames = 0;
                }
            }

            Minimap.Tick(unscaledDt);
        }

        /// <summary>Reads role/rank/levels from IGameState (+ IPlayer role) and shows them.</summary>
        public void RefreshFromState()
        {
            if (!GameServices.TryGet<IGameState>(out var gs) || gs.Progress == null) return;
            var p = gs.Progress;
            Role role = GameServices.TryGet<IPlayer>(out var pl) && pl != null ? pl.Role : p.lastRole;
            int xp = p.TotalXp;
            int r = ProgressionRules.RankIndex(xp);
            float prog = 1f;
            if (r + 1 < ProgressionRules.Ranks.Length)
            {
                int a = ProgressionRules.Ranks[r].xp, b = ProgressionRules.Ranks[r + 1].xp;
                prog = (xp - a) / (float)(b - a);
            }
            SetRole(role, ProgressionRules.Ranks[r].title, prog, ProgressionRules.RoleLevel(p.xpPolice), ProgressionRules.RoleLevel(p.xpFire), ProgressionRules.RoleLevel(p.xpMedic));
            SetXpText(xp);
        }

        public void PulseXp()
        {
            _xpFill.AddToClassList("xp-bar__fill--flash");
            _xpFill.schedule.Execute(() => _xpFill.RemoveFromClassList("xp-bar__fill--flash")).StartingIn(450);
        }

        void RefreshGlyphs()
        {
            _sirenGlyph.Refresh(_input);
            _acceptGlyph.Refresh(_input);
            _declineGlyph.Refresh(_input);
            if (!string.IsNullOrEmpty(_lastPromptKey)) _promptGlyph.Refresh(_input);
        }

        static void SetText(Label l, string s)
        {
            if (l.text != s) l.text = s;
        }

        static void SlideIn(VisualElement e)
        {
            e.RemoveFromClassList("slide-in--done");
            e.AddToClassList("slide-in");
            e.schedule.Execute(() => e.AddToClassList("slide-in--done")).StartingIn(16);
        }
    }
}
