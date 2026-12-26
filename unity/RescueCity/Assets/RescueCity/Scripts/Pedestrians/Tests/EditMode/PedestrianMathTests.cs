using NUnit.Framework;
using RescueCity.World;

namespace RescueCity.Pedestrians.Tests
{
    public class PedestrianMathTests
    {
        [Test]
        public void PerimeterPos_StaysInsideBlockAndWraps()
        {
            var city = CityGen.Generate(42);
            var b = city.blocks[0];
            var p0 = PedestrianMath.PerimeterPos(b, 1.5f, 0f);
            float per = 2f * ((b.x1 - b.x0 - 3f) + (b.z1 - b.z0 - 3f));
            var pWrap = PedestrianMath.PerimeterPos(b, 1.5f, per);
            Assert.AreEqual(p0.x, pWrap.x, 0.01f);
            Assert.AreEqual(p0.z, pWrap.z, 0.01f);
            for (float s = 0; s < per; s += 20f)
            {
                var p = PedestrianMath.PerimeterPos(b, 1.5f, s);
                Assert.That(p.x, Is.InRange(b.x0, b.x1));
                Assert.That(p.z, Is.InRange(b.z0, b.z1));
            }
        }

        [Test]
        public void PushOutOfVehicle_GuaranteesNoOverlap()
        {
            float px = 0.2f, pz = 0.5f;
            bool pushed = PedestrianMath.PushOutOfVehicle(ref px, ref pz, 0f, 0f, 0f, 1f, 2.4f, 1.0f, 0.6f);
            Assert.IsTrue(pushed);
            // Must now be outside the vehicle's halfWidth + margin on X (sideways push is shorter).
            Assert.GreaterOrEqual(System.Math.Abs(px), 1.6f);

            float fx = 10f, fz = 10f;
            Assert.IsFalse(PedestrianMath.PushOutOfVehicle(ref fx, ref fz, 0f, 0f, 0f, 1f, 2.4f, 1.0f, 0.6f));
        }
    }
}
