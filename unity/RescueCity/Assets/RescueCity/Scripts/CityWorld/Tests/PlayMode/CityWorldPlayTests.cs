using System.Collections;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace RescueCity.CityWorld.Tests
{
    /// <summary>Builds the city once through the real installer and checks world queries, colliders and signals.</summary>
    public class CityWorldPlayTests
    {
        static GameObject _root;
        static double _buildSeconds;
        static CityBuildResult _build;

        IWorldQuery World => GameServices.Get<IWorldQuery>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (_root && GameServices.TryGet<IWorldQuery>(out var w) && w is CityWorldQuery) yield break;
            if (_root) Object.Destroy(_root);
            _root = new GameObject("CityWorldTestRoot");
            var sw = Stopwatch.StartNew();
            new CityWorldInstaller().Install(new GameContext { Root = _root.transform, CitySeed = 2026 });
            _buildSeconds = sw.Elapsed.TotalSeconds;
            _build = CityWorldInstaller.LastBuild;
            yield return new WaitForFixedUpdate();
            yield return null;
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            if (_root) Object.Destroy(_root);
            _root = null;
            GameServices.Clear();
        }

        [Test]
        public void Install_RegistersRealWorldQuery_WithinBudget()
        {
            Assert.IsInstanceOf<CityWorldQuery>(World);
            Assert.AreEqual(2026, World.City.seed);
            Assert.Less(_buildSeconds, 5.0, $"city build took {_buildSeconds:0.00}s");
            Assert.Greater(_build.staticRenderers, 0);
            Assert.Greater(_build.instances, 1000);
            UnityEngine.Debug.Log($"[CityWorld test] {_build}");
        }

        [Test]
        public void Stations_EntranceAndVehicleSpot_MatchData()
        {
            foreach (Role role in new[] { Role.Police, Role.Fire, Role.Medic })
            {
                var st = World.City.StationFor(role);
                var e = World.StationEntrance(role);
                var v = World.StationVehicleSpot(role);
                Assert.AreEqual(st.entrance.x, e.position.x, 1e-3f);
                Assert.AreEqual(st.entrance.z, e.position.z, 1e-3f);
                Assert.AreEqual(CityLayout.CurbHeight, e.position.y, 0.01f, "entrance stands on the apron");
                Assert.AreEqual(st.vehicle.x, v.position.x, 1e-3f);
                Assert.AreEqual(180f, v.rotation.eulerAngles.y, 0.5f, "vehicles face the road (south)");
                Assert.IsFalse(World.IsOnRoad(v.position.x, v.position.z));
            }
        }

        [Test]
        public void IsOnRoad_AndGroundHeight_MatchColliders()
        {
            var node = World.City.nodes[CityGen.NodeId(5, 7)];
            Assert.IsTrue(World.IsOnRoad(node.x, node.z));
            var b = World.City.blocks[CityGen.GRID * 6 + 2];
            Assert.IsFalse(World.IsOnRoad(b.cx, b.cz));

            var probes = new[] { (node.x + 2f, node.z + 30f), (b.x0 + 1.5f, b.cz), (b.cx + 3f, b.z1 - 1f), (CityGen.CITY_MAX + 20f, 0f) };
            foreach (var (x, z) in probes)
            {
                Assert.IsTrue(Physics.Raycast(new Vector3(x, 200f, z), Vector3.down, out var hit, 400f, 1 << Layers.Ground), $"ground collider at {x},{z}");
                Assert.AreEqual(World.GroundHeight(x, z), hit.point.y, 0.02f, $"collider height matches GroundHeight at {x},{z}");
            }
        }

        [Test]
        public void Buildings_HaveCollidersOnBuildingLayer()
        {
            int checkedCount = 0;
            foreach (var bd in World.City.buildings.Where((_, i) => i % 25 == 0))
            {
                var hits = Physics.OverlapSphere(new Vector3(bd.x, CityLayout.CurbHeight + bd.h * 0.5f, bd.z), 0.5f, 1 << Layers.Building);
                Assert.IsTrue(hits.Length > 0, $"building {bd.id} ({bd.kind}) has a collider");
                Assert.IsTrue(hits.All(h => h.gameObject.layer == Layers.Building));
                checkedCount++;
            }
            Assert.Greater(checkedCount, 10);
            // Something solid exists right above the roof edge? No: roofs end at the building height.
            var first = World.City.buildings[0];
            Assert.IsFalse(Physics.CheckSphere(new Vector3(first.x, CityLayout.CurbHeight + first.h + 3f, first.z), 0.5f, 1 << Layers.Building));
        }

        [Test]
        public void Props_TreesAndLampsHavePropColliders_WorldIsBounded()
        {
            var tree = World.City.trees.First(t => CityGen.BlockAt(World.City, t.x, t.z) != null);
            Assert.IsTrue(Physics.CheckSphere(new Vector3(tree.x, 1.5f, tree.z), 0.1f, 1 << Layers.Prop), "tree trunk collider");
            var lamp = World.City.props.First(p => p.kind == PropKind.Lamp);
            Assert.IsTrue(Physics.CheckSphere(new Vector3(lamp.x, 3f, lamp.z), 0.05f, 1 << Layers.Prop), "lamp post collider");
            Assert.IsTrue(Physics.Raycast(new Vector3(0, 5f, 0), Vector3.right, 5000f, 1 << Layers.Building) , "something blocks the way east (buildings or the world wall)");
            Assert.IsTrue(Physics.Raycast(new Vector3(CityGen.WORLD_MAX_X - 5f, 5f, 0), Vector3.right, 20f, 1 << Layers.Building), "east world wall");
            Assert.IsTrue(Physics.Raycast(new Vector3(0, 0.5f, CityGen.WATER_Z + 3f), Vector3.back, 10f, Layers.Solid), "quay edge guard");
        }

        [UnityTest]
        public IEnumerator Signals_ChangeColourOverTime()
        {
            var runtime = _root.GetComponentInChildren<CityWorldRuntime>();
            var vis = _root.GetComponentInChildren<CityVisuals>();
            Assert.IsNotNull(runtime);
            Assert.IsNotNull(vis);
            Assert.Greater(vis.batches.Count(b => b.signalGroup >= 0), 0, "signal lamp batches exist");

            runtime.query.Signals.t = 1f;
            yield return null;
            Assert.AreEqual(SignalColor.Green, World.Signal(SignalAxis.NorthSouth));
            Assert.AreEqual(SignalColor.Red, World.Signal(SignalAxis.EastWest));
            Assert.AreEqual(SignalColor.Green, vis.northSouth);

            runtime.query.Signals.t = SignalCycle.Green - 0.05f;
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(SignalColor.Yellow, World.Signal(SignalAxis.NorthSouth));
            Assert.AreEqual(SignalColor.Yellow, vis.northSouth);

            runtime.query.Signals.t = SignalCycle.Half + 1f;
            yield return null;
            Assert.AreEqual(SignalColor.Red, vis.northSouth);
            Assert.AreEqual(SignalColor.Green, vis.eastWest);
        }

        [UnityTest]
        public IEnumerator PedestrianNavMesh_SidewalksAndCrosswalksButNotRoads()
        {
            float t0 = Time.realtimeSinceStartup;
            while (!CityNavMesh.Ready && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            Assert.IsTrue(CityNavMesh.Ready, "navmesh built within 20 s");
            var nav = _root.GetComponentInChildren<CityNavMesh>();
            Assert.Less(nav.BuildSeconds, 10f);

            var a = World.City.blocks[CityGen.GRID * 6 + 2];
            var b = World.City.blocks[CityGen.GRID * 6 + 3];
            var onWalk = new Vector3(a.x1 - 1.5f, CityLayout.CurbHeight, a.cz + 20f);
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(onWalk, out var hit, 0.5f, UnityEngine.AI.NavMesh.AllAreas), "sidewalk is walkable");
            var midRoad = new Vector3(CityGen.RoadPos(3) + 3f, 0f, a.cz + 20f);
            Assert.IsFalse(UnityEngine.AI.NavMesh.SamplePosition(midRoad, out _, 0.5f, UnityEngine.AI.NavMesh.AllAreas), "road between crosswalks is not walkable");
            var other = new Vector3(b.x0 + 1.5f, CityLayout.CurbHeight, b.cz + 20f);
            var path = new UnityEngine.AI.NavMeshPath();
            Assert.IsTrue(UnityEngine.AI.NavMesh.CalculatePath(hit.position, other, UnityEngine.AI.NavMesh.AllAreas, path));
            Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, "can cross the road at a crosswalk");
        }

        [UnityTest]
        public IEnumerator SetNight_LightsWindowsAndLamps()
        {
            var runtime = _root.GetComponentInChildren<CityWorldRuntime>();
            var vis = _root.GetComponentInChildren<CityVisuals>();
            var lamp = vis.nightMaterials.First(n => n.material.name == "lamp-glow").material;
            var id = Shader.PropertyToID("_EmissionColor");
            runtime.SetNight(0f);
            float day = lamp.GetColor(id).maxColorComponent;
            runtime.SetNight(1f);
            yield return null;
            Assert.Greater(lamp.GetColor(id).maxColorComponent, day * 5f);
            Assert.IsFalse(runtime.nightFromClock);
            runtime.SetNight(0f);
            runtime.nightFromClock = true;
        }
    }
}
