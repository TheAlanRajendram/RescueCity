using System;
using RescueCity.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace RescueCity.UI
{
    /// <summary>Display data for the three jobs (mirrors the prototype's ROLE_INFO).</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class RoleInfo
    {
        public static readonly Color Police = Hex("#2f6bff");
        public static readonly Color Fire = Hex("#ff4b2b");
        public static readonly Color Medic = Hex("#18c37e");

        public static Color ColorOf(Role r) => r == Role.Police ? Police : r == Role.Fire ? Fire : Medic;
        public static string NameOf(Role r) => r == Role.Police ? "Police" : r == Role.Fire ? "Fire" : "EMT";
        public static string TitleOf(Role r) => r == Role.Police ? "Officer Maya • Police" : r == Role.Fire ? "Firefighter Sam • Fire" : "EMT Leo • Ambulance";
        public static IconKind IconOf(Role r) => r == Role.Police ? IconKind.Police : r == Role.Fire ? IconKind.Fire : IconKind.Medic;
        public static string ClassOf(Role r) => r == Role.Police ? "role-police" : r == Role.Fire ? "role-fire" : "role-medic";
        public static string StationLetter(Role r) => r == Role.Police ? "P" : r == Role.Fire ? "F" : "H";

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }

    /// <summary>Tiny helpers to build UI Toolkit trees in code with USS classes.</summary>
    public static class UiKit
    {
        public static VisualElement Div(VisualElement parent, params string[] classes)
        {
            var e = new VisualElement();
            foreach (var c in classes) e.AddToClassList(c);
            parent?.Add(e);
            return e;
        }

        public static Label Text(VisualElement parent, string text, params string[] classes)
        {
            var l = new Label(text);
            foreach (var c in classes) l.AddToClassList(c);
            parent?.Add(l);
            return l;
        }

        public static Icon Icon(VisualElement parent, IconKind kind, params string[] classes)
        {
            var i = new Icon(kind);
            foreach (var c in classes) i.AddToClassList(c);
            parent?.Add(i);
            return i;
        }

        public static void Show(VisualElement e, bool visible)
        {
            if (e == null) return;
            e.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public static bool IsShown(VisualElement e) => e != null && e.resolvedStyle.display != DisplayStyle.None && e.style.display != DisplayStyle.None;

        public static void SetClass(VisualElement e, string cls, bool on)
        {
            if (on) e.AddToClassList(cls);
            else e.RemoveFromClassList(cls);
        }

        /// <summary>Ignores pointer picking for a whole subtree (HUD elements must never block clicks).</summary>
        public static void IgnorePicking(VisualElement e)
        {
            e.pickingMode = PickingMode.Ignore;
            foreach (var c in e.Children()) IgnorePicking(c);
        }

        /// <summary>Converts the small amount of HTML the prototype used (&lt;br&gt;) to UI Toolkit rich text.</summary>
        public static string RichText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("<br/>", "\n").Replace("<br>", "\n").Replace("<br />", "\n").Replace("<strong>", "<b>").Replace("</strong>", "</b>").Replace("&amp;", "&");
        }

        public static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            t = Mathf.Clamp01(t) - 1f;
            return 1f + c3 * t * t * t + c1 * t * t;
        }
    }

    /// <summary>Pure formatting helpers (unit tested).</summary>
    public static class UiFormat
    {
        /// <summary>Countdown "m:ss" (rounds up so the timer shows 0:00 only when time is up).</summary>
        public static string Countdown(float seconds)
        {
            if (float.IsNaN(seconds) || seconds < 0) seconds = 0;
            int s = Mathf.CeilToInt(seconds - 0.0001f);
            return $"{s / 60}:{s % 60:00}";
        }

        /// <summary>24h clock "HH:MM" from fractional hours, minutes floored to tens like the prototype.</summary>
        public static string Clock(float hours)
        {
            hours = ((hours % 24f) + 24f) % 24f;
            int h = Mathf.FloorToInt(hours);
            int m = Mathf.FloorToInt((hours - h) * 60f);
            m = Mathf.Clamp(m / 10 * 10, 0, 50);
            return $"{h:00}:{m:00}";
        }

        public static bool IsDaytime(float hours) => hours >= 6f && hours < 19f;

        /// <summary>"1 h 05 min" / "12 min" / "less than a minute".</summary>
        public static string PlayTime(float seconds)
        {
            int mins = Mathf.FloorToInt(Mathf.Max(0, seconds) / 60f);
            if (mins < 1) return "less than a minute";
            if (mins < 60) return $"{mins} min";
            return $"{mins / 60} h {mins % 60:00} min";
        }

        public static string XpLine(int amount, string reason) => string.IsNullOrEmpty(reason) ? $"+{amount} XP" : $"+{amount} XP – {reason}";

        public static string SavedAt(DateTime t)
        {
            var now = DateTime.Now;
            if (t.Date == now.Date) return $"Today {t:HH:mm}";
            if (t.Date == now.Date.AddDays(-1)) return $"Yesterday {t:HH:mm}";
            return t.ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
