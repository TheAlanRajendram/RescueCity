using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RescueCity.Contracts;
using RescueCity.Contracts.Stubs;
using RescueCity.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Vehicles.Tests
{
    public class VehiclePlayModeTests
    {
        GameObject _root;
        GameContext _ctx;
        static int _sceneCounter;

        sealed class FakePlayer : IPlayer
        {
            public IVehicle Entered;
            public Transform Transform => null;
            public Vector3 Position => Vector3.zero;
            public float Heading => 0f;
            public Role Role => Role.Police;
            public IVehicle Vehicle => Entered;
            public bool InVehicle => Entered != null;
            public bool InputLocked { get; set; }
            public void SetRole(Role role) { }
            public bool EnterVehicle(IVehicle vehicle) { Entered = vehicle; return true; }
            public bool ExitVehicle() { Entered = null; return true; }
            public void Teleport(Vector3 position, float heading) { }
            public void SetLeash(Vector3? anchor, float length) { }
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Fresh scene so objects from other tests (e.g. the Main scene) don't interfere.
            var scene = SceneManager.CreateScene("VehiclesTest" + (++_sceneCounter));
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != scene) others.Add(s);
            }
            SceneManager.SetActiveScene(scene);
            foreach (var s in others)
                if (s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);

            GameServices.Clear();
            _root = new GameObject("TestRoot");
            _ctx = new GameContext { Root = _root.transform, DevScene = true };
            new StubInstaller().Install(_ctx);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.layer = Layers.Ground;
            ground.transform.SetParent(_root.transform, false);
            ground.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(2000f, 1f, 2000f);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(_root);
            yield return null;
            GameServices.Clear();
        }

        VehicleFactory NewFactory()
        {
            var go = new GameObject("Vehicles");
            go.transform.SetParent(_root.transform, false);
            var f = go.AddComponent<VehicleFactory>();
            GameServices.Register<IVehicleFactory>(f);
            return f;
        }

        GameObject Wall(Vector3 center, Vector3 size)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Wall";
            wall.layer = Layers.Building;
            wall.transform.SetParent(_root.transform, false);
            wall.transform.localPosition = center;
            wall.transform.localScale = size;
            return wall;
        }

        static IEnumerator WaitSeconds(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }

        [UnityTest]
        public IEnumerator Factory_SpawnsEveryModel_WithRigPhysicsAndVisuals()
        {
            var f = NewFactory();
            int i = 0;
            foreach (VehicleModel m in System.Enum.GetValues(typeof(VehicleModel)))
            {
                var v = (Vehicle)f.Spawn(m, new Vector3(i++ * 20f, 0f, 300f), 0f);
                Assert.AreEqual(m, v.Model);
                Assert.AreEqual(Layers.Vehicle, v.gameObject.layer);
                Assert.IsFalse(v.Rigidbody.isKinematic);
                Assert.GreaterOrEqual(v.Rig.wheels.Count, 4, m.ToString());
                Assert.IsTrue(v.Rig.body, m.ToString());
                Assert.IsNotEmpty(v.Rig.headlights, m.ToString());
                Assert.IsNotEmpty(v.Rig.brakeLights, m.ToString());
                Assert.AreEqual(VehicleSpecs.IsService(m), v.Rig.sirenRed.Count > 0 && v.Rig.sirenBlue.Count > 0, m.ToString());
                Assert.AreEqual(m == VehicleModel.FireTruck, v is IFireTruck);
                Assert.IsTrue(v.GetComponentsInChildren<Renderer>().Length > 5);
            }
            Assert.AreEqual(8, f.Active.Count);
            yield return WaitSeconds(0.5f);
            foreach (var v in f.Active)
            {
                Assert.Less(v.Velocity.magnitude, 0.2f, $"{v.Model} should stay parked");
                Assert.AreEqual(0f, v.transform.position.y, 0.05f, $"{v.Model} should sit on the ground");
            }
        }

        [UnityTest]
        public IEnumerator DrivingIntoAWall_StopsTheCar_AndRaisesImpacted()
        {
            var f = NewFactory();
            Wall(new Vector3(0f, 2f, 60f), new Vector3(30f, 4f, 2f));
            var v = (Vehicle)f.Spawn(VehicleModel.Police, Vector3.zero, 0f);
            float maxImpact = 0f;
            int globalImpacts = 0;
            bool byPlayer = false;
            v.Impacted += (veh, strength, point) => maxImpact = Mathf.Max(maxImpact, strength);
            System.Action<Vector3, float, bool> onImpact = (p, s, player) => { globalImpacts++; byPlayer |= player; };
            GameEvents.Impact += onImpact;
            v.Driver = DriverKind.Player;
            v.Controls = new VehicleControls { throttle = 1f };
            float maxSpeed = 0f;
            float end = Time.time + 8f;
            while (Time.time < end && maxImpact <= 0f)
            {
                maxSpeed = Mathf.Max(maxSpeed, v.ForwardSpeed);
                yield return new WaitForFixedUpdate();
            }
            yield return WaitSeconds(1.5f);
            GameEvents.Impact -= onImpact;

            Assert.Greater(maxSpeed, 15f, "the police car should get up to speed");
            Assert.Greater(maxImpact, 5f, "Impacted should report a hard hit");
            Assert.GreaterOrEqual(globalImpacts, 1);
            Assert.IsTrue(byPlayer);
            Assert.Less(v.transform.position.z + v.Length / 2f, 59.1f, "the car must not pass through the wall");
            Assert.Less(Mathf.Abs(v.ForwardSpeed), 1.5f, "pushing against the wall keeps it (almost) stopped");
            Assert.Less(Vector3.Angle(v.transform.up, Vector3.up), 1f, "cars never tip over");
        }

        [UnityTest]
        public IEnumerator Siren_TogglesFlashingLights_OnlyOnServiceVehicles()
        {
            var f = NewFactory();
            var police = (Vehicle)f.Spawn(VehicleModel.Police, new Vector3(0f, 0f, 0f), 0f);
            var sedan = (Vehicle)f.Spawn(VehicleModel.Sedan, new Vector3(10f, 0f, 0f), 0f);
            var redLight = police.GetComponentsInChildren<Light>(true).First(l => l.name.Contains("Red"));
            police.SirenOn = true;
            sedan.SirenOn = true;
            Assert.IsTrue(police.SirenOn);
            Assert.IsFalse(sedan.SirenOn, "civilian cars have no siren");

            bool red = false, blue = false, lightSeen = false;
            float maxEmission = 0f;
            var mpb = new MaterialPropertyBlock();
            float end = Time.time + 1.2f;
            while (Time.time < end)
            {
                yield return null;
                red |= police.SirenRedLit;
                blue |= police.SirenBlueLit;
                lightSeen |= redLight.enabled;
                police.Rig.sirenRed[0].GetPropertyBlock(mpb);
                maxEmission = Mathf.Max(maxEmission, mpb.GetColor("_EmissionColor").maxColorComponent);
            }
            Assert.IsTrue(red && blue, "both colours flash");
            Assert.IsTrue(lightSeen, "a real light flashes too");
            Assert.Greater(maxEmission, 2f, "lenses glow when lit");

            police.SirenOn = false;
            yield return null;
            Assert.IsFalse(police.SirenRedLit || police.SirenBlueLit);
            Assert.IsFalse(redLight.enabled);
        }

        [UnityTest]
        public IEnumerator BrakeAndReverseLights_FollowTheControls()
        {
            var f = NewFactory();
            var v = (Vehicle)f.Spawn(VehicleModel.Sedan, Vector3.zero, 0f);
            v.Driver = DriverKind.AI;
            v.Controls = new VehicleControls { throttle = 1f };
            yield return WaitSeconds(1f);
            Assert.IsFalse(v.BrakeLightsOn);
            v.Controls = new VehicleControls { brake = 1f };
            yield return null;
            Assert.IsTrue(v.BrakeLightsOn);
            yield return WaitSeconds(2.5f);
            Assert.Less(v.ForwardSpeed, -0.5f, "holding brake reverses");
            Assert.IsTrue(v.ReverseLightsOn);
        }

        [UnityTest]
        public IEnumerator FireTruckLadder_TipMovesWithExtension_AndRespectsLimits()
        {
            var f = NewFactory();
            var truck = (IFireTruck)f.Spawn(VehicleModel.FireTruck, Vector3.zero, 0f);
            yield return null;
            var pivot = ((Vehicle)truck).Rig.ladderPivot.position;
            truck.LadderPitch = 0.6f;
            var retracted = truck.LadderTip;
            truck.LadderExtend = 1f;
            var extended = truck.LadderTip;
            Assert.Greater(Vector3.Distance(extended, pivot) - Vector3.Distance(retracted, pivot), 14f);
            Assert.Greater(Vector3.Distance(extended, pivot), 21f, "reach ~22 m");
            Assert.Greater(extended.y, retracted.y);

            truck.LadderYaw = Mathf.PI / 2f;
            Assert.Greater(truck.LadderTip.x - pivot.x, 10f, "positive yaw swings the ladder to the right");

            truck.LadderPitch = 5f;
            Assert.AreEqual(FireTruck.MaxPitch, truck.LadderPitch, 1e-4f);
            truck.LadderExtend = -1f;
            Assert.AreEqual(0f, truck.LadderExtend);
            Assert.IsNotNull(truck.HoseMount);
            Assert.AreNotEqual(truck.Transform, truck.HoseMount);
        }

        [UnityTest]
        public IEnumerator Installer_ParksServiceVehiclesAtStations_WithInteractables()
        {
            new VehiclesInstaller().Install(_ctx);
            yield return WaitSeconds(0.3f);
            var factory = (VehicleFactory)GameServices.Get<IVehicleFactory>();
            var world = GameServices.Get<IWorldQuery>();
            var registry = GameServices.Get<IInteractionRegistry>();
            var player = new FakePlayer();

            foreach (Role role in System.Enum.GetValues(typeof(Role)))
            {
                var v = factory.ServiceVehicle(role);
                Assert.IsNotNull(v, role.ToString());
                Assert.AreEqual(VehicleSpecs.ServiceModel(role), v.Model);
                Assert.IsTrue(v.Persistent);
                Assert.AreEqual(DriverKind.None, v.Driver);
                var spot = world.StationVehicleSpot(role);
                Assert.Less(Vector3.Distance(v.transform.position, spot.position), 0.3f, role.ToString());

                var item = registry.FindBest(v.transform.position + v.transform.right * (v.Width / 2f + 1f), false);
                Assert.IsNotNull(item, $"{role} interactable in range");
                StringAssert.StartsWith("Get in the", item.Label);
                Assert.IsNull(registry.FindBest(v.transform.position, true), "on foot only");

                string toast = null;
                System.Action<string, ToastKind> onToast = (t, k) => toast = t;
                GameEvents.Toast += onToast;
                item.Use();
                GameEvents.Toast -= onToast;
                Assert.IsNotNull(toast, "no player yet -> friendly toast");

                GameServices.Register<IPlayer>(player);
                item.Use();
                Assert.AreSame(v, player.Entered);
                GameServices.Unregister<IPlayer>(player);
            }

            // A replacement registry (e.g. from the Player stream) receives the interactables too.
            var next = new SimpleInteractionRegistry();
            GameServices.Register<IInteractionRegistry>(next);
            var police = factory.ServiceVehicle(Role.Police);
            Assert.IsNotNull(next.FindBest(police.transform.position + police.transform.right * 2f, false));
        }

        [UnityTest]
        public IEnumerator RespawnServiceVehicle_ReturnsItToTheStation()
        {
            new VehiclesInstaller().Install(_ctx);
            var factory = (VehicleFactory)GameServices.Get<IVehicleFactory>();
            var v = factory.ServiceVehicle(Role.Fire);
            v.Teleport(v.transform.position + new Vector3(30f, 0f, 30f), 1f);
            v.SirenOn = true;
            yield return null;
            var again = factory.RespawnServiceVehicle(Role.Fire);
            Assert.AreSame(v, again);
            Assert.Less(Vector3.Distance(v.transform.position, GameServices.Get<IWorldQuery>().StationVehicleSpot(Role.Fire).position), 0.3f);
            Assert.IsFalse(v.SirenOn);

            factory.Despawn(v);
            yield return null;
            Assert.IsTrue(v == null, "service vehicles are destroyed on despawn");
            var fresh = factory.RespawnServiceVehicle(Role.Fire);
            Assert.IsNotNull(fresh);
            Assert.AreSame(fresh, factory.ServiceVehicle(Role.Fire));
        }

        [UnityTest]
        public IEnumerator Despawn_PoolsCivilians_AndCleansUp()
        {
            var f = NewFactory();
            var paint = Color.red;
            var a = (Vehicle)f.Spawn(VehicleModel.Hatch, new Vector3(0f, 0f, 0f), 0f, paint);
            a.Tag = "speeder";
            a.Persistent = true;
            a.TireHealth = 0.2f;
            a.Driver = DriverKind.AI;
            int impacts = 0;
            a.Impacted += (_, __, ___) => impacts++;
            f.Despawn(a);
            yield return null;
            Assert.IsFalse(f.Active.Contains(a));
            Assert.IsTrue(a.Pooled);
            Assert.IsFalse(a.gameObject.activeInHierarchy, "pooled vehicles are hidden");

            var b = (Vehicle)f.Spawn(VehicleModel.Hatch, new Vector3(5f, 0f, 5f), 1f, paint);
            Assert.AreSame(a, b, "same model + paint reuses the pooled car");
            Assert.IsTrue(b.gameObject.activeInHierarchy);
            Assert.IsNull(b.Tag);
            Assert.IsFalse(b.Persistent);
            Assert.AreEqual(1f, b.TireHealth);
            Assert.AreEqual(DriverKind.None, b.Driver);
            Assert.Less(Vector3.Distance(b.transform.position, new Vector3(5f, 0f, 5f)), 0.01f);

            var police = (Vehicle)f.Spawn(VehicleModel.Police, new Vector3(20f, 0f, 0f), 0f);
            f.Despawn(police);
            yield return null;
            Assert.IsTrue(police == null, "service vehicles are destroyed");
            Assert.AreEqual(1, f.Active.Count);
            Assert.AreEqual(0, impacts);
        }

        [UnityTest]
        public IEnumerator ExitPose_PicksAFreeSide()
        {
            var f = NewFactory();
            var v = (Vehicle)f.Spawn(VehicleModel.Sedan, Vector3.zero, 0f);
            yield return null;
            var left = v.ExitPose(false);
            Assert.Less(left.position.x, -v.Width / 2f, "driver gets out on the left");
            Wall(new Vector3(-2.2f, 1f, 0f), new Vector3(1f, 2f, 10f));
            Physics.SyncTransforms();
            var blocked = v.ExitPose(false);
            Assert.Greater(blocked.position.x, v.Width / 2f, "falls back to the passenger side");
        }
    }
}
