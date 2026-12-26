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
            VehicleVisualSettings.Override = null;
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

        static readonly VehicleVisualSource[] Sources = { VehicleVisualSource.Auto, VehicleVisualSource.Procedural };

        [UnityTest]
        public IEnumerator Factory_SpawnsEveryModel_WithRigPhysicsAndVisuals()
        {
            var f = NewFactory();
            int i = 0;
            foreach (var source in Sources)
            {
                VehicleVisualSettings.Override = source;
                foreach (VehicleModel m in System.Enum.GetValues(typeof(VehicleModel)))
                {
                    int variants = source == VehicleVisualSource.Auto ? Mathf.Max(1, PrefabCatalog.Instance.Find(VehicleSpecs.CatalogKey(m))?.prefabs.Count ?? 0) : 1;
                    for (int variant = 0; variant < variants; variant++)
                    {
                        var v = VehicleFactory.Create(m, new Vector3(i++ * 20f, 0f, 300f), 0f, Color.red, f.transform, variant);
                        string what = $"{m}[{source} {variant}]";
                        Assert.AreEqual(m, v.Model);
                        Assert.AreEqual(Layers.Vehicle, v.gameObject.layer);
                        Assert.IsFalse(v.Rigidbody.isKinematic);
                        Assert.GreaterOrEqual(v.Rig.wheels.Count, 4, what);
                        Assert.Greater(v.Rig.wheelRadius, 0.2f, what);
                        Assert.IsTrue(v.Rig.body, what);
                        Assert.IsNotEmpty(v.Rig.headlights, what);
                        Assert.IsNotEmpty(v.Rig.brakeLights, what);
                        Assert.AreEqual(VehicleSpecs.IsService(m), v.Rig.sirenRed.Count > 0 && v.Rig.sirenBlue.Count > 0, what);
                        Assert.AreEqual(m == VehicleModel.FireTruck, v is IFireTruck);
                        Assert.IsTrue(v.GetComponentsInChildren<Renderer>().Length > 2, what);
                        // The collider follows the model, whatever its proportions.
                        var box = v.GetComponent<BoxCollider>();
                        var model = ArtRig.LocalBounds(v.transform, v.transform, r => !r.GetComponentInParent<VehicleRigGenerated>());
                        Assert.AreEqual(model.size.z, box.size.z, model.size.z * 0.15f, what);
                        Assert.AreEqual(v.Length, box.size.z, 0.01f, what);
                    }
                }
            }
            VehicleVisualSettings.Override = null;
            yield return WaitSeconds(0.5f);
            foreach (var v in f.GetComponentsInChildren<Vehicle>())
            {
                Assert.Less(v.Velocity.magnitude, 0.2f, $"{v.Model} should stay parked");
                Assert.AreEqual(0f, v.transform.position.y, 0.05f, $"{v.Model} should sit on the ground");
            }
        }

        [UnityTest]
        public IEnumerator BrokenCatalogArt_FallsBackGracefully()
        {
            // A prefab with no rig names at all, an off-centre wheel mesh and a collider.
            var prefab = new GameObject("WeirdCar");
            var bodyMesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bodyMesh.name = "chassis";
            bodyMesh.transform.SetParent(prefab.transform, false);
            bodyMesh.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            bodyMesh.transform.localScale = new Vector3(1.8f, 1f, 4.2f);
            for (int k = 0; k < 4; k++)
            {
                var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wheel.name = "tire" + k;
                wheel.transform.SetParent(prefab.transform, false);
                wheel.transform.localPosition = new Vector3(k % 2 == 0 ? -0.9f : 0.9f, 0.35f, k < 2 ? 1.4f : -1.4f);
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                wheel.transform.localScale = new Vector3(0.7f, 0.1f, 0.7f);
            }
            prefab.transform.position = new Vector3(0f, -500f, 0f);
            var catalog = PrefabCatalog.Instance;
            var entry = catalog.Find(CatalogKeys.VehicleHatch);
            var saved = entry != null ? new List<GameObject>(entry.prefabs) : null;
            if (entry == null) catalog.entries.Add(entry = new PrefabCatalog.Entry { key = CatalogKeys.VehicleHatch });
            entry.prefabs.Clear();
            entry.prefabs.Add(prefab);
            try
            {
                VehicleVisualSettings.Override = VehicleVisualSource.Auto;
                var f = NewFactory();
                var v = (Vehicle)f.Spawn(VehicleModel.Hatch, Vector3.zero, 0f);
                Assert.AreEqual(4, v.Rig.wheels.Count, "wheels found by mesh name");
                Assert.AreEqual(2, v.Rig.wheels.Count(w => w.front));
                Assert.IsNotEmpty(v.Rig.headlights);
                Assert.IsFalse(v.GetComponentsInChildren<Collider>().Any(c => c.enabled && c.gameObject != v.gameObject), "art colliders are disabled");
                v.Driver = DriverKind.AI;
                v.Controls = new VehicleControls { throttle = 1f };
                yield return WaitSeconds(0.5f);
                Assert.Greater(v.ForwardSpeed, 1f);
            }
            finally
            {
                VehicleVisualSettings.Override = null;
                entry.prefabs.Clear();
                if (saved != null) entry.prefabs.AddRange(saved);
                Object.Destroy(prefab);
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
            var sedan = (Vehicle)f.Spawn(VehicleModel.Sedan, new Vector3(10f, 0f, 0f), 0f);
            sedan.SirenOn = true;
            Assert.IsFalse(sedan.SirenOn, "civilian cars have no siren");
            int x = 0;
            foreach (var source in Sources)
            foreach (var model in new[] { VehicleModel.Police, VehicleModel.FireTruck, VehicleModel.Ambulance })
            {
                VehicleVisualSettings.Override = source;
                var v = VehicleFactory.Create(model, new Vector3(x++ * 15f, 0f, 40f), 0f, Color.white, f.transform);
                string what = $"{model} {source}";
                var redLight = v.GetComponentsInChildren<Light>(true).First(l => l.name.Contains("Red"));
                v.SirenOn = true;
                bool red = false, blue = false, lightSeen = false, lensShown = false;
                float maxEmission = 0f;
                var mpb = new MaterialPropertyBlock();
                float end = Time.time + 1.3f;
                while (Time.time < end)
                {
                    yield return null;
                    red |= v.SirenRedLit;
                    blue |= v.SirenBlueLit;
                    lightSeen |= redLight.enabled;
                    var lens = v.Rig.sirenRed[0];
                    lens.GetPropertyBlock(mpb);
                    if (v.SirenRedLit)
                    {
                        lensShown |= lens.enabled;
                        maxEmission = Mathf.Max(maxEmission, mpb.GetColor("_EmissionColor").maxColorComponent);
                    }
                }
                Assert.IsTrue(red && blue, what + ": both colours flash");
                Assert.IsTrue(lightSeen, what + ": a real light flashes too");
                Assert.IsTrue(lensShown, what + ": lens visible when lit");
                Assert.Greater(maxEmission, 2f, what + ": lenses glow when lit");

                v.SirenOn = false;
                yield return null;
                Assert.IsFalse(v.SirenRedLit || v.SirenBlueLit, what);
                Assert.IsFalse(redLight.enabled, what);
            }
            VehicleVisualSettings.Override = null;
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
            int x = 0;
            foreach (var source in Sources)
            {
                VehicleVisualSettings.Override = source;
                int variants = source == VehicleVisualSource.Auto ? Mathf.Max(1, PrefabCatalog.Instance.Find(CatalogKeys.VehicleFireTruck)?.prefabs.Count ?? 0) : 1;
                for (int variant = 0; variant < variants; variant++)
                {
                    var veh = VehicleFactory.Create(VehicleModel.FireTruck, new Vector3(x++ * 30f, 0f, 0f), 0f, Color.white, f.transform, variant);
                    var truck = (IFireTruck)veh;
                    string what = $"{source} {variant}";
                    yield return null;
                    var pivot = veh.Rig.ladderPivot.position;
                    truck.LadderPitch = 0.6f;
                    var retracted = truck.LadderTip;
                    Assert.IsFalse(truck.LadderExtend > 0f);
                    truck.LadderExtend = 1f;
                    var extended = truck.LadderTip;
                    Assert.IsTrue(truck.LadderDeployed);
                    Assert.Greater(Vector3.Distance(extended, pivot) - Vector3.Distance(retracted, pivot), 12f, what);
                    Assert.Greater(Vector3.Distance(extended, pivot), 20f, what + ": reach ~22 m");
                    Assert.Greater(extended.y, retracted.y + 5f, what + ": pitch raises the ladder");

                    truck.LadderYaw = Mathf.PI / 2f;
                    Assert.Greater((truck.LadderTip.x - pivot.x) * veh.Rig.ladderDirection, 10f, what + ": positive yaw turns the ladder clockwise");

                    truck.LadderPitch = 5f;
                    Assert.AreEqual(FireTruck.MaxPitch, truck.LadderPitch, 1e-4f);
                    truck.LadderExtend = -1f;
                    Assert.AreEqual(0f, truck.LadderExtend);
                    Assert.IsNotNull(truck.HoseMount);
                    Assert.AreNotEqual(truck.Transform, truck.HoseMount, what);
                }
            }
            VehicleVisualSettings.Override = null;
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
