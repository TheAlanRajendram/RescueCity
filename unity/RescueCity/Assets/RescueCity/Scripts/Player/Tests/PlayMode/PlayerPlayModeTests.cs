using System.Collections;
using NUnit.Framework;
using RescueCity.Bootstrap;
using RescueCity.Contracts;
using RescueCity.Contracts.Stubs;
using RescueCity.Core;
using RescueCity.Player.Dev;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace RescueCity.Player.Tests
{
    public class PlayerPlayModeTests
    {
        GameObject _boot;
        PlayerController _player;
        ScriptedPlayerInput _input;
        PlayerDevInstaller _dev;

        UnityEngine.SceneManagement.Scene _testScene;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var prev = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            _testScene = UnityEngine.SceneManagement.SceneManager.CreateScene("PlayerTest_" + System.Guid.NewGuid().ToString("N"));
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(_testScene);
            if (prev.isLoaded && prev != _testScene)
                yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(prev);

            GameServices.Clear();
            _boot = new GameObject("TestBootstrap");
            _boot.SetActive(false);
            var b = _boot.AddComponent<GameBootstrap>();
            b.devScene = true;
            b.onlyInstallers = new[] { "Player" };
            _boot.SetActive(true);
            yield return null;
            yield return null;
            Assert.AreEqual(GameMode.Play, GameServices.Get<IGameState>().Mode);
            _player = (PlayerController)GameServices.Get<IPlayer>();
            _input = new ScriptedPlayerInput();
            _player.Input = _input;
            _dev = PlayerDevInstaller.Last;
            Assert.IsNotNull(_dev);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(_boot);
            yield return null;
            PlayerControls.Load().RemoveAllBindingOverrides();
            GameServices.Clear();
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        [Test]
        public void Spawns_InFrontOfPoliceStation_FacingAway()
        {
            var entrance = GameServices.Get<IWorldQuery>().StationEntrance(Role.Police);
            Assert.Less(Flat(_player.Position, entrance.position), 1.5f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(_player.transform.eulerAngles.y, entrance.rotation.eulerAngles.y)), 2f);
            Assert.AreEqual(Role.Police, _player.Role);
            Assert.IsFalse(_player.InVehicle);
            Assert.IsNotNull(_player.Visual.Model, "a character model (catalog or procedural) is built");
            Assert.IsNotNull(Camera.main.GetComponent<CinemachineBrain>(), "main camera gets a CinemachineBrain");
        }

        [UnityTest]
        public IEnumerator MoveInput_WalksCameraRelativeAndTurns()
        {
            var start = _player.transform.position;
            float camYaw = _player.CameraRig.Yaw;
            _input.Move = new Vector2(1f, 0f);
            yield return new WaitForSeconds(1f);
            _input.Move = Vector2.zero;
            var moved = _player.transform.position - start;
            var right = Quaternion.Euler(0f, camYaw, 0f) * Vector3.right;
            Assert.Greater(Vector3.Dot(moved, right), 2.2f, $"moved {moved}");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(_player.transform.eulerAngles.y, camYaw + 90f)), 10f, "turns toward motion");
            Assert.IsTrue(_player.Grounded);

            var p = _player.transform.position;
            _input.SetHeld(PlayerButton.Sprint, true);
            _input.Move = new Vector2(-1f, 0f);
            yield return new WaitForSeconds(1f);
            Assert.Greater(Flat(_player.transform.position, p), 4.5f, "sprinting is faster than walking");
        }

        [UnityTest]
        public IEnumerator Jump_RisesAndLands()
        {
            float ground = _player.transform.position.y;
            _input.Press(PlayerButton.Handbrake);
            float peak = ground;
            for (float t = 0; t < 0.6f; t += Time.deltaTime)
            {
                peak = Mathf.Max(peak, _player.transform.position.y);
                yield return null;
            }
            Assert.Greater(peak, ground + 0.6f);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(ground, _player.transform.position.y, 0.06f);
            Assert.IsTrue(_player.Grounded);
        }

        [UnityTest]
        public IEnumerator Leash_ClampsDistance()
        {
            var anchor = _player.transform.position;
            _player.SetLeash(anchor, 2f);
            _input.Move = new Vector2(1f, 0f);
            yield return new WaitForSeconds(1.5f);
            Assert.LessOrEqual(Flat(_player.transform.position, anchor), 2.01f);
            _player.SetLeash(null, 0f);
            yield return new WaitForSeconds(0.5f);
            Assert.Greater(Flat(_player.transform.position, anchor), 2.5f, "leash released");
        }

        [UnityTest]
        public IEnumerator Interact_EntersServiceVehicle_DrivesAndExitsBeside()
        {
            var car = _dev.PoliceCar;
            _player.SetRole(Role.Medic);
            Role? changed = null;
            IVehicle entered = null, exited = null;
            System.Action<Role> onRole = r => changed = r;
            System.Action<IVehicle> onEnter = v => entered = v;
            System.Action<IVehicle> onExit = v => exited = v;
            GameEvents.RoleChanged += onRole;
            GameEvents.PlayerEnteredVehicle += onEnter;
            GameEvents.PlayerExitedVehicle += onExit;
            try
            {
                var side = car.ExitPose(false);
                _player.Teleport(side.position, 0f);
                yield return Frames(2);
                StringAssert.StartsWith("Get in", _player.CurrentPrompt);
                StringAssert.StartsWith("Get in", ((DevPromptHud)GameServices.Get<IHud>()).Prompt);

                _input.Press(PlayerButton.Interact);
                yield return Frames(2);
                Assert.IsTrue(_player.InVehicle);
                Assert.AreSame(car, _player.Vehicle);
                Assert.AreEqual(DriverKind.Player, car.Driver);
                Assert.IsTrue(car.Persistent);
                Assert.AreEqual(Role.Police, _player.Role, "service vehicle sets the role");
                Assert.AreEqual(Role.Police, changed);
                Assert.AreSame(car, entered);
                Assert.IsFalse(_player.Visual.Visible);
                Assert.Less(Flat(_player.Position, car.transform.position), 0.01f);
                Assert.AreEqual(car.transform.eulerAngles.y * Mathf.Deg2Rad, _player.Heading, 1e-3f);
                Assert.AreEqual(20, _player.CameraRig.CarCamera.Priority.Value, "chase camera active");

                _input.Accelerate = 1f;
                _input.Steer = 0.5f;
                _input.Press(PlayerButton.Siren);
                yield return null;
                Assert.AreEqual(1f, car.Controls.throttle);
                Assert.AreEqual(0.5f, car.Controls.steer);
                Assert.IsTrue(car.SirenOn);
                _input.Steer = 0f;
                var start = car.transform.position;
                yield return new WaitForSeconds(1f);
                Assert.Greater(Flat(car.transform.position, start), 1.5f, "car drives from player controls");

                // Too fast to get out.
                _input.Press(PlayerButton.Interact);
                yield return null;
                Assert.IsTrue(_player.InVehicle, "cannot exit while moving");

                _input.Accelerate = 0f;
                _input.Steer = 0f;
                _input.SetHeld(PlayerButton.Handbrake, true);
                for (float t = 0; t < 5f && Mathf.Abs(car.SpeedKmh) > 1f; t += Time.deltaTime) yield return null;
                Assert.IsTrue(car.Controls.handbrake);
                _input.SetHeld(PlayerButton.Handbrake, false);
                yield return null;
                Assert.AreEqual(PlayerController.ExitPrompt, _player.CurrentPrompt);
                _input.Press(PlayerButton.Interact);
                yield return Frames(2);

                Assert.IsFalse(_player.InVehicle);
                Assert.AreSame(car, exited);
                Assert.AreEqual(DriverKind.None, car.Driver);
                Assert.IsTrue(car.Controls.handbrake);
                Assert.AreEqual(1f, car.Controls.brake);
                Assert.IsTrue(_player.Visual.Visible);
                var offset = _player.transform.position - car.transform.position;
                Assert.Less(Vector3.Dot(offset, car.transform.right), -car.Width * 0.5f, "driver (left) side");
                Assert.Less(Flat(_player.transform.position, car.transform.position), 3.5f);
                Assert.AreEqual(10, _player.CameraRig.CarCamera.Priority.Value, "foot camera active again");
            }
            finally
            {
                GameEvents.RoleChanged -= onRole;
                GameEvents.PlayerEnteredVehicle -= onEnter;
                GameEvents.PlayerExitedVehicle -= onExit;
            }
        }

        [UnityTest]
        public IEnumerator Exit_UsesPassengerSideWhenDriverSideBlocked()
        {
            var car = _dev.Sedan;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = Layers.Building;
            wall.transform.SetPositionAndRotation(car.ExitPose(false).position + Vector3.up, car.transform.rotation);
            wall.transform.localScale = new Vector3(1f, 2f, 6f);
            try
            {
                _player.SetRole(Role.Fire);
                Assert.IsTrue(_player.EnterVehicle(car));
                Assert.AreEqual(Role.Fire, _player.Role, "regular cars keep the uniform");
                _input.Press(PlayerButton.Siren);
                yield return null;
                Assert.IsFalse(car.SirenOn, "no siren on regular cars");
                yield return null;
                Physics.SyncTransforms();
                Assert.IsTrue(_player.ExitVehicle());
                var offset = _player.transform.position - car.transform.position;
                Assert.Greater(Vector3.Dot(offset, car.transform.right), car.Width * 0.5f, "passenger (right) side");

                var blocker = Object.Instantiate(wall, car.ExitPose(true).position + Vector3.up, car.transform.rotation);
                Assert.IsTrue(_player.EnterVehicle(car));
                yield return null;
                Physics.SyncTransforms();
                Assert.IsFalse(_player.ExitVehicle(), "no room on either side");
                Assert.IsTrue(_player.InVehicle);
                Object.Destroy(blocker);
            }
            finally
            {
                Object.Destroy(wall);
            }
        }

        [UnityTest]
        public IEnumerator FireTruck_SwitchesToFirefighterUniform()
        {
            Role? changed = null;
            System.Action<Role> onRole = r => changed = r;
            GameEvents.RoleChanged += onRole;
            Assert.IsTrue(_player.EnterVehicle(_dev.FireTruck));
            GameEvents.RoleChanged -= onRole;
            yield return null;
            Assert.AreEqual(Role.Fire, _player.Role);
            Assert.AreEqual(Role.Fire, changed);
            Assert.AreEqual(Role.Fire, _player.Visual.Role);
            Assert.IsFalse(_player.EnterVehicle(_dev.Ambulance), "already driving");
        }

        [UnityTest]
        public IEnumerator InteractionPrompt_ShowsBestAndUses()
        {
            int used = 0;
            var pos = _player.transform.position + _player.transform.forward;
            var item = new SimpleInteractable("Say hello", () => pos, () => used++, priority: 5);
            GameServices.Get<IInteractionRegistry>().Register(item);
            var hud = (DevPromptHud)GameServices.Get<IHud>();
            yield return null;
            Assert.AreEqual("Say hello", _player.CurrentPrompt);
            Assert.AreEqual("Say hello", hud.Prompt);

            _input.Press(PlayerButton.Interact);
            yield return null;
            Assert.AreEqual(1, used);

            _player.InputLocked = true;
            _input.Press(PlayerButton.Interact);
            _input.Move = Vector2.up;
            var p = _player.transform.position;
            yield return new WaitForSeconds(0.3f);
            Assert.IsNull(hud.Prompt, "no prompt while input is locked");
            Assert.AreEqual(1, used);
            Assert.Less(Flat(_player.transform.position, p), 0.01f, "locked input does not move");

            _player.InputLocked = false;
            GameServices.Get<IInteractionRegistry>().Unregister(item);
            _input.Move = Vector2.zero;
            yield return null;
            Assert.IsNull(hud.Prompt);
        }

        [UnityTest]
        public IEnumerator Teleport_MovesPlayerOrVehicle()
        {
            var target = _player.transform.position + new Vector3(5f, 0f, 5f);
            _player.Teleport(target, Mathf.PI * 0.5f);
            yield return null;
            Assert.Less(Flat(_player.Position, target), 0.05f);
            Assert.AreEqual(90f, _player.transform.eulerAngles.y, 0.5f);

            _player.EnterVehicle(_dev.Ambulance);
            var t2 = target + new Vector3(0f, 0f, 30f);
            _player.Teleport(t2, 0f);
            yield return null;
            Assert.Less(Flat(_dev.Ambulance.transform.position, t2), 0.05f);
            Assert.Less(Flat(_player.Position, t2), 0.05f);
        }

        [UnityTest]
        public IEnumerator Walks_UpStairsAndRamp()
        {
            var o = _dev.Spawn.position;
            var f = _dev.Spawn.rotation * Vector3.forward;
            var r = _dev.Spawn.rotation * Vector3.right;
            float yaw = _dev.Spawn.rotation.eulerAngles.y;

            _player.Teleport(o - r * 21f - f * 2.5f, yaw * Mathf.Deg2Rad);
            _player.CameraRig.SetView(yaw, 12f);
            _input.Move = Vector2.up;
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(1.44f, _player.transform.position.y, 0.1f, "climbed the stairs onto the platform");

            _player.Teleport(o - r * 16f - f * 2.5f, yaw * Mathf.Deg2Rad);
            _player.CameraRig.SetView(yaw, 12f);
            yield return new WaitForSeconds(2f);
            Assert.Greater(_player.transform.position.y, 1f, "walked up the ramp");
        }

        [UnityTest]
        public IEnumerator BindingOverrides_AppliedFromSettingsService()
        {
            var asset = PlayerControls.Load();
            var interact = asset.FindAction("Gameplay/Interact", true);
            int idx = interact.bindings.IndexOf(x => x.path == "<Keyboard>/e");
            interact.ApplyBindingOverride(idx, "<Keyboard>/k");
            string json = asset.SaveBindingOverridesAsJson();
            asset.RemoveAllBindingOverrides();

            GameServices.Get<ISettingsService>().Apply(new GameSettings { bindingOverrides = json });
            yield return null;
            Assert.AreEqual("<Keyboard>/k", interact.bindings[idx].effectivePath);

            // A settings service registered later (the UI stream's) is picked up too.
            var later = new InMemorySettingsService();
            later.Current.bindingOverrides = "";
            GameServices.Register<ISettingsService>(later);
            yield return null;
            Assert.AreEqual("<Keyboard>/e", interact.bindings[idx].effectivePath);
            later.Apply(new GameSettings { bindingOverrides = json });
            Assert.AreEqual("<Keyboard>/k", interact.bindings[idx].effectivePath);
        }

        [UnityTest]
        public IEnumerator Camera_RecentresBehindVehicleAfterLookInput()
        {
            var car = _dev.Ambulance;
            _player.EnterVehicle(car);
            float before = _player.CameraRig.CarYaw;
            _input.Look = new Vector2(90f, 0f);
            yield return new WaitForEndOfFrame();
            _input.Look = Vector2.zero;
            Assert.AreEqual(90f, Mathf.DeltaAngle(before, _player.CameraRig.CarYaw), 1f, "look input orbits the chase camera");
            Assert.Greater(_player.CameraRig.LookTimer, 0f);
            _input.Accelerate = 1f;
            yield return new WaitForSeconds(3.5f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(_player.CameraRig.CarYaw, car.transform.eulerAngles.y)), 15f, "recentred behind the car");
        }
    }
}
