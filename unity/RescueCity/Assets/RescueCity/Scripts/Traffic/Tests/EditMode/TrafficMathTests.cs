using NUnit.Framework;
using RescueCity.Core;
using RescueCity.World;

namespace RescueCity.Traffic.Tests
{
    public class TrafficMathTests
    {
        [Test]
        public void ComputeLane_OffsetsToRightHandSide()
        {
            var city = CityGen.Generate(42);
            var seg = TrafficMath.ComputeLane(city.nodes, CityGen.NodeId(3, 3), CityGen.NodeId(3, 4));
            // Heading +Z: right-hand lane is +X of the road centerline.
            Assert.Greater(seg.start.x, city.nodes[CityGen.NodeId(3, 3)].x);
            Assert.AreEqual(seg.start.x, seg.end.x, 0.01f);
            Assert.IsFalse(seg.eastWest);
            Assert.Greater(seg.end.z, seg.start.z);
        }

        [Test]
        public void BuildPath_CurvesSmoothlyThroughTurn()
        {
            var city = CityGen.Generate(42);
            var path = TrafficMath.BuildPath(city.nodes, CityGen.NodeId(3, 3), CityGen.NodeId(3, 4), CityGen.NodeId(4, 4));
            Assert.AreEqual(9, path.Count);
            // Starts going north, ends going east on the next lane.
            var endLane = TrafficMath.ComputeLane(city.nodes, CityGen.NodeId(3, 4), CityGen.NodeId(4, 4));
            Assert.AreEqual(endLane.start.x, path[path.Count - 1].x, 0.01f);
            Assert.AreEqual(endLane.start.z, path[path.Count - 1].z, 0.01f);
        }

        [Test]
        public void ComputeSteer_TurnsTowardTarget()
        {
            // Facing +Z, target to the right (+X) -> positive steer; left (-X) -> negative steer.
            Assert.Greater(TrafficMath.ComputeSteer(0, 0, 0, 1, 5, 10), 0.1f);
            Assert.Less(TrafficMath.ComputeSteer(0, 0, 0, 1, -5, 10), -0.1f);
            Assert.AreEqual(0f, TrafficMath.ComputeSteer(0, 0, 0, 1, 0, 10), 0.001f);
        }

        [Test]
        public void Lookahead_AdvancesAlongPolyline()
        {
            var path = new[] { new Vec2(0, 0), new Vec2(0, 10), new Vec2(10, 10) };
            var p = TrafficMath.Lookahead(path, 0, 0, 0, 14f);
            Assert.AreEqual(4f, p.x, 0.05f);
            Assert.AreEqual(10f, p.z, 0.05f);
        }
    }
}
