using NUnit.Framework;
using RescueCity.Contracts;
using RescueCity.World;
using UnityEngine;
using QualityLevel = RescueCity.Contracts.QualityLevel;

namespace RescueCity.UI.Tests
{
    public class UiHelperTests
    {
        [TestCase(0f, "0:00")]
        [TestCase(9.2f, "0:10")]
        [TestCase(59.5f, "1:00")]
        [TestCase(61f, "1:01")]
        [TestCase(-3f, "0:00")]
        [TestCase(600f, "10:00")]
        public void Countdown_FormatsMinutesSeconds(float seconds, string expected) => Assert.AreEqual(expected, UiFormat.Countdown(seconds));

        [TestCase(9.5f, "09:30")]
        [TestCase(13.99f, "13:50")]
        [TestCase(0f, "00:00")]
        [TestCase(24.25f, "00:10")]
        [TestCase(-1f, "23:00")]
        public void Clock_FormatsHoursAndTens(float hours, string expected) => Assert.AreEqual(expected, UiFormat.Clock(hours));

        [Test]
        public void Daytime_And_PlayTime()
        {
            Assert.IsTrue(UiFormat.IsDaytime(12f));
            Assert.IsFalse(UiFormat.IsDaytime(22f));
            Assert.AreEqual("less than a minute", UiFormat.PlayTime(30));
            Assert.AreEqual("12 min", UiFormat.PlayTime(12 * 60 + 5));
            Assert.AreEqual("1 h 05 min", UiFormat.PlayTime(65 * 60));
            Assert.AreEqual("+50 XP – Helped a cat", UiFormat.XpLine(50, "Helped a cat"));
        }

        [Test]
        public void Projection_RoundTripsWorldAndMap()
        {
            var p = new MapProjection(1.25f);
            foreach (var w in new[] { new Vector2(0, 0), new Vector2(-500, 300), new Vector2(MapProjection.MinX, MapProjection.MaxZ), new Vector2(700, -800) })
            {
                var m = p.WorldToMap(w.x, w.y);
                var back = p.MapToWorld(m);
                Assert.AreEqual(w.x, back.x, 1e-3f);
                Assert.AreEqual(w.y, back.y, 1e-3f);
                var uv = p.WorldToUv(w.x, w.y);
                var back2 = p.UvToWorld(uv);
                Assert.AreEqual(w.x, back2.x, 1e-3f);
                Assert.AreEqual(w.y, back2.y, 1e-3f);
            }
            Assert.AreEqual(Vector2.zero, p.WorldToMap(MapProjection.MinX, MapProjection.MaxZ), "top-left of the map is the north-west corner");
            Assert.Greater(p.WorldToMap(0, -100).y, p.WorldToMap(0, 100).y, "south is further down the map");
            Assert.AreEqual(Mathf.CeilToInt((MapProjection.MaxX - MapProjection.MinX) * 1.25f), p.Width);
            Assert.Less(MapProjection.MinZ, CityGen.WATER_Z, "map includes the harbor water");
        }

        [Test]
        public void MinimapOffset_RotatesWithCameraYaw()
        {
            var player = new Vector2(10, 10);
            var north = new Vector2(10, 20);
            var east = new Vector2(20, 10);
            var o = MapProjection.MinimapOffset(player, north, 2f, 0f);
            Assert.AreEqual(0f, o.x, 1e-4f);
            Assert.AreEqual(-20f, o.y, 1e-4f, "north-up: north is up (negative y)");
            o = MapProjection.MinimapOffset(player, east, 2f, 90f);
            Assert.AreEqual(0f, o.x, 1e-4f);
            Assert.AreEqual(-20f, o.y, 1e-4f, "looking east: east is up");
            o = MapProjection.MinimapOffset(player, north, 1f, 90f);
            Assert.AreEqual(-10f, o.x, 1e-4f, "looking east: north is on the left");
        }

        [Test]
        public void ClampToCircle_KeepsIconsOnTheRim()
        {
            var v = new Vector2(30, 40);
            Assert.IsTrue(MapProjection.ClampToCircle(ref v, 10f));
            Assert.AreEqual(10f, v.magnitude, 1e-4f);
            var w = new Vector2(3, 4);
            Assert.IsFalse(MapProjection.ClampToCircle(ref w, 10f));
            Assert.AreEqual(new Vector2(3, 4), w);
        }

        [Test]
        public void QualityIndex_ByNameOrSpread()
        {
            var names = new[] { "Mobile", "PC" };
            Assert.AreEqual(0, PlayerPrefsSettingsService.QualityIndex(QualityLevel.Low, names));
            Assert.AreEqual(0, PlayerPrefsSettingsService.QualityIndex(QualityLevel.Medium, names));
            Assert.AreEqual(1, PlayerPrefsSettingsService.QualityIndex(QualityLevel.High, names));
            Assert.AreEqual(1, PlayerPrefsSettingsService.QualityIndex(QualityLevel.Ultra, names));
            var named = new[] { "Ultra", "High", "Medium", "Low" };
            Assert.AreEqual(3, PlayerPrefsSettingsService.QualityIndex(QualityLevel.Low, named));
            Assert.AreEqual(0, PlayerPrefsSettingsService.QualityIndex(QualityLevel.Ultra, named));
            Assert.AreEqual(-1, PlayerPrefsSettingsService.QualityIndex(QualityLevel.Low, new string[0]));
        }

        [Test]
        public void TitleScreen_OnlyInFullGameOrUiDevScene()
        {
            Assert.IsTrue(UiInstaller.WantsTitle(new GameContext()));
            Assert.IsTrue(UiInstaller.WantsTitle(new GameContext { DevScene = true, OnlyInstallers = new[] { "Ui" } }));
            Assert.IsFalse(UiInstaller.WantsTitle(new GameContext { DevScene = true, OnlyInstallers = new[] { "Mission", "Ui" } }));
        }

        [Test]
        public void GamepadLabels_AreFriendly()
        {
            Assert.AreEqual("A", UiInput.GamepadLabel("<Gamepad>/buttonSouth"));
            Assert.AreEqual("Y", UiInput.GamepadLabel("<Gamepad>/buttonNorth"));
            Assert.AreEqual("Menu", UiInput.GamepadLabel("<Gamepad>/start"));
            Assert.AreEqual("L-stick", UiInput.GamepadLabel("<Gamepad>/leftStick/x"));
            Assert.AreEqual("glyph--pad-a", UiInput.GlyphClass("A", true));
            Assert.AreEqual("glyph--key", UiInput.GlyphClass("A", false));
        }

        [Test]
        public void SafeIconText_ReplacesEmoji()
        {
            Assert.AreEqual("!", MapContext.SafeIconText(null));
            Assert.AreEqual("P", MapContext.SafeIconText("P"));
            Assert.AreEqual("!", MapContext.SafeIconText("\U0001F692"));
        }
    }
}
