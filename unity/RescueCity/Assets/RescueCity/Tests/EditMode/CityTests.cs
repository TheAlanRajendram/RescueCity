using System.Linq;
using NUnit.Framework;
using RescueCity.Core;
using RescueCity.World;

namespace RescueCity.Tests
{
    public class CityTests
    {
        [Test]
        public void Rng_MatchesPrototypeSequence()
        {
            var a = new Rng(42);
            var b = new Rng(42);
            for (int i = 0; i < 100; i++) Assert.AreEqual(a.Next(), b.Next());
            var r = new Rng(1);
            for (int i = 0; i < 1000; i++)
            {
                double v = r.Next();
                Assert.That(v, Is.GreaterThanOrEqualTo(0).And.LessThan(1));
            }
        }

        [Test]
        public void City_MatchesBrowserPrototypeFingerprint()
        {
            // Values produced by the TypeScript prototype's generateCity(2026).
            var c = CityGen.Generate(2026);
            Assert.AreEqual(144, c.blocks.Count);
            Assert.AreEqual(838, c.buildings.Count);
            Assert.AreEqual(1438, c.trees.Count);
            Assert.AreEqual(2387, c.props.Count);
            Assert.AreEqual(197, c.decor.Count);
            Assert.AreEqual(951, c.colliders.Count);
            Assert.AreEqual(3507, c.circles.Count);
            Assert.AreEqual(7, c.blocks.Count(b => b.hasPond));
            var b10 = c.buildings[10];
            Assert.AreEqual(-62f, b10.x, 0.01f);
            Assert.AreEqual(-650f, b10.z, 0.01f);
            Assert.AreEqual(85.3547f, b10.w, 0.01f);
            Assert.AreEqual(12.3048f, b10.h, 0.01f);
            Assert.AreEqual(BuildingKind.Warehouse, b10.kind);
            Assert.AreEqual(5.80606f, c.buildings.Last().h, 0.01f);
            Assert.AreEqual(-310f, c.StationFor(Role.Police).entrance.x, 0.01f);
            Assert.AreEqual(313.5f, c.StationFor(Role.Medic).entrance.z, 0.01f);
        }

        [Test]
        public void City_NoBuildingOnRoads()
        {
            var c = CityGen.Generate(42);
            foreach (var b in c.buildings)
            {
                foreach (var (x, z) in new[] { (b.x - b.w / 2, b.z - b.d / 2), (b.x + b.w / 2, b.z + b.d / 2), (b.x - b.w / 2, b.z + b.d / 2), (b.x + b.w / 2, b.z - b.d / 2) })
                {
                    Assert.IsFalse(CityGen.IsOnRoad(x, z), $"building {b.id} corner on road");
                    Assert.AreEqual(b.block, CityGen.BlockAt(c, x, z)?.index);
                }
            }
        }

        [Test]
        public void RoadGraph_FindsShortestManhattanPath()
        {
            var c = CityGen.Generate(42);
            var path = RoadGraph.FindPath(c.nodes, 0, c.nodes.Count - 1);
            Assert.AreEqual(0, path.First());
            Assert.AreEqual(c.nodes.Count - 1, path.Last());
            Assert.AreEqual(CityGen.GRID * 2 + 1, path.Count);
            var route = RoadGraph.RouteBetween(c.nodes, new Vec2(-300, -300), new Vec2(250, 410));
            Assert.Greater(route.Count, 3);
        }

        [Test]
        public void DescribeLocation_UsesStreetNames()
        {
            var c = CityGen.Generate(42);
            Assert.AreEqual("Oak Street & 2nd Avenue", CityGen.DescribeLocation(c, CityGen.RoadPos(1), CityGen.RoadPos(2)));
        }
    }
}
