using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RescueCity.Player.Tests
{
    public class PlayerMathTests
    {
        [Test]
        public void CameraRelative_FollowsCameraYaw()
        {
            AssertVec(new Vector3(0, 0, 1), PlayerMath.CameraRelative(Vector2.up, 0f));
            AssertVec(new Vector3(1, 0, 0), PlayerMath.CameraRelative(Vector2.up, 90f));
            AssertVec(new Vector3(1, 0, 0), PlayerMath.CameraRelative(Vector2.right, 0f));
            AssertVec(new Vector3(0, 0, -1), PlayerMath.CameraRelative(Vector2.right, 90f));
            Assert.AreEqual(1f, PlayerMath.CameraRelative(new Vector2(1, 1), 30f).magnitude, 1e-4f, "diagonal input is clamped");
        }

        [Test]
        public void ClampToLeash_KeepsInsideCircleAndHeight()
        {
            var anchor = new Vector3(10, 0, 10);
            var inside = new Vector3(11, 2, 10);
            Assert.AreEqual(inside, PlayerMath.ClampToLeash(inside, anchor, 3f));
            var clamped = PlayerMath.ClampToLeash(new Vector3(20, 1.5f, 10), anchor, 3f);
            AssertVec(new Vector3(13, 1.5f, 10), clamped);
        }

        [Test]
        public void Accelerate_ReachesTargetAndBrakesFaster()
        {
            var v = Vector3.zero;
            var target = new Vector3(0, 0, 4);
            v = PlayerMath.Accelerate(v, target, 10f, 40f, 0.1f);
            Assert.AreEqual(1f, v.z, 1e-4f);
            for (int i = 0; i < 10; i++) v = PlayerMath.Accelerate(v, target, 10f, 40f, 0.1f);
            AssertVec(target, v);
            v = PlayerMath.Accelerate(v, Vector3.zero, 10f, 40f, 0.05f);
            Assert.AreEqual(2f, v.z, 1e-4f);
        }

        [Test]
        public void DampAngle_TakesShortestArc()
        {
            float a = PlayerMath.DampAngle(350f, 10f, 1000f, 1f);
            Assert.AreEqual(0f, Mathf.DeltaAngle(a, 10f), 1e-3f);
            float half = PlayerMath.DampAngle(350f, 10f, Mathf.Log(2f), 1f);
            Assert.AreEqual(360f, half, 1e-3f);
        }

        [Test]
        public void Chase_GrowsWithVehicleSizeAndSpeed()
        {
            Assert.Greater(PlayerMath.ChaseDistance(9f, 0f), PlayerMath.ChaseDistance(4.5f, 0f));
            Assert.Greater(PlayerMath.ChaseDistance(4.5f, 20f), PlayerMath.ChaseDistance(4.5f, 0f));
            Assert.AreEqual(PlayerMath.ChaseDistance(4.5f, 40f), PlayerMath.ChaseDistance(4.5f, 90f), 1e-4f, "distance growth is capped");
            Assert.AreEqual(58f, PlayerMath.ChaseFov(58f, 0f), 1e-4f);
            Assert.AreEqual(71f, PlayerMath.ChaseFov(58f, 100f), 1e-4f);
        }

        [Test]
        public void LookDelta_AppliesSensitivityAndInvert()
        {
            var mouse = PlayerMath.LookDelta(new Vector2(10, 10), false, 2f, false, 0.016f);
            Assert.AreEqual(2f, mouse.x, 1e-4f);
            Assert.AreEqual(-2f, mouse.y, 1e-4f, "mouse up looks up (negative pitch)");
            var inverted = PlayerMath.LookDelta(new Vector2(10, 10), false, 2f, true, 0.016f);
            Assert.AreEqual(2f, inverted.y, 1e-4f);
            var stick = PlayerMath.LookDelta(new Vector2(1, 0), true, 1f, false, 0.5f);
            Assert.AreEqual(PlayerMath.StickDegPerSec * 0.5f, stick.x, 1e-3f, "stick look is a rate");
        }

        static void AssertVec(Vector3 expected, Vector3 actual)
        {
            Assert.Less(Vector3.Distance(expected, actual), 1e-4f, $"expected {expected} got {actual}");
        }
    }

    public class ControlsAssetTests
    {
        static readonly string[] GameplayActions =
        {
            "Move", "Look", "Accelerate", "Brake", "Steer", "Handbrake", "Sprint", "Interact", "Use", "Siren", "Horn",
            "Spikes", "Accept", "Decline", "Map", "CameraBehind", "Retry", "Pause",
        };

        static readonly string[] UiActions = { "Navigate", "Submit", "Cancel", "Point", "Click", "ScrollWheel", "Pause" };

        [Test]
        public void ControlsAsset_HasEveryActionWithKeyboardAndGamepadBindings()
        {
            var asset = PlayerControls.Load();
            Assert.IsNotNull(asset, "Resources/RescueCity/Controls.inputactions");
            var gameplay = asset.FindActionMap(PlayerControls.GameplayMap, true);
            foreach (var name in GameplayActions)
            {
                var a = gameplay.FindAction(name);
                Assert.IsNotNull(a, name);
                Assert.IsTrue(a.bindings.Any(b => b.groups != null && b.groups.Contains("Keyboard&Mouse")), $"{name} keyboard");
                Assert.IsTrue(a.bindings.Any(b => b.groups != null && b.groups.Contains("Gamepad")), $"{name} gamepad");
            }
            var ui = asset.FindActionMap(PlayerControls.UIMap, true);
            foreach (var name in UiActions) Assert.IsNotNull(ui.FindAction(name), name);
        }

        [Test]
        public void ApplyOverrides_LoadsAndClearsJson()
        {
            var asset = PlayerControls.Load();
            var interact = asset.FindAction("Gameplay/Interact", true);
            try
            {
                int idx = interact.bindings.IndexOf(b => b.path == "<Keyboard>/e");
                interact.ApplyBindingOverride(idx, "<Keyboard>/k");
                string json = asset.SaveBindingOverridesAsJson();
                asset.RemoveAllBindingOverrides();
                Assert.AreEqual("<Keyboard>/e", interact.bindings[idx].effectivePath);

                Assert.IsTrue(PlayerControls.ApplyOverrides(asset, json));
                Assert.AreEqual("<Keyboard>/k", interact.bindings[idx].effectivePath);
                Assert.IsTrue(PlayerControls.ApplyOverrides(asset, ""));
                Assert.AreEqual("<Keyboard>/e", interact.bindings[idx].effectivePath);
            }
            finally
            {
                asset.RemoveAllBindingOverrides();
            }
        }
    }
}
