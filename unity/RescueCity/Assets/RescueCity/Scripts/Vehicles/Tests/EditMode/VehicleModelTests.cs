using System;
using System.Collections.Generic;
using NUnit.Framework;
using RescueCity.Contracts;
using RescueCity.Vehicles.Visuals;
using UnityEngine;

namespace RescueCity.Vehicles.Tests
{
    /// <summary>Pure driving model tests (mirror the browser prototype's physics.test.ts).</summary>
    public class CarBodyTests
    {
        static void Drive(CarBody car, float seconds, VehicleControls c)
        {
            for (float t = 0; t < seconds; t += 1f / 60f) car.Step(1f / 60f, c);
        }

        static VehicleControls Throttle(float steer = 0f) => new VehicleControls { throttle = 1f, steer = steer };

        [Test]
        public void Accelerates_AlongHeading_AndRespectsTopSpeed()
        {
            var car = new CarBody(VehicleSpecs.Sedan);
            Drive(car, 20f, Throttle());
            Assert.Greater(car.z, 100f);
            Assert.Less(Mathf.Abs(car.x), 0.01f);
            Assert.LessOrEqual(car.Speed, VehicleSpecs.Sedan.maxSpeed + 0.01f);
            Assert.Greater(car.Speed, VehicleSpecs.Sedan.maxSpeed * 0.8f);
        }

        [Test]
        public void PositiveSteer_TurnsRight()
        {
            var car = new CarBody(VehicleSpecs.Sedan);
            Drive(car, 3f, Throttle(1f));
            Assert.Greater(car.heading, 0.3f);
            Assert.Greater(car.x, 0f);
        }

        [Test]
        public void Steering_IsGentlerAtSpeed()
        {
            var slow = new CarBody(VehicleSpecs.Police);
            var fast = new CarBody(VehicleSpecs.Police) { vz = 35f };
            Drive(slow, 0.5f, new VehicleControls { steer = 1f });
            Drive(fast, 0.5f, new VehicleControls { throttle = 1f, steer = 1f });
            Assert.Less(fast.steerAngle, slow.steerAngle * 0.5f);
        }

        [Test]
        public void Brake_StopsThenReverses()
        {
            var car = new CarBody(VehicleSpecs.Sedan);
            Drive(car, 3f, Throttle());
            Drive(car, 4f, new VehicleControls { brake = 1f });
            Assert.Less(car.Speed, 0f);
        }

        [Test]
        public void ParkedControls_HoldStill_WithoutCreepingBackwards()
        {
            foreach (VehicleModel m in Enum.GetValues(typeof(VehicleModel)))
            {
                var car = new CarBody(VehicleSpecs.For(m));
                Drive(car, 5f, VehicleControls.Parked);
                Assert.AreEqual(0f, car.Speed, 0.01f, m.ToString());
                Assert.AreEqual(0f, car.z, 0.01f, m.ToString());
            }
        }

        [Test]
        public void Handbrake_LetsTheCarSlide()
        {
            var grip = new CarBody(VehicleSpecs.Sedan) { vz = 20f };
            var slide = new CarBody(VehicleSpecs.Sedan) { vz = 20f };
            Drive(grip, 0.6f, new VehicleControls { steer = 1f });
            Drive(slide, 0.6f, new VehicleControls { steer = 1f, handbrake = true });
            Assert.Greater(Mathf.Abs(slide.LateralSpeed), Mathf.Abs(grip.LateralSpeed) + 0.5f);
        }

        [Test]
        public void FlatTyres_ReduceTopSpeed()
        {
            var healthy = new CarBody(VehicleSpecs.Sedan);
            var flat = new CarBody(VehicleSpecs.Sedan) { tireHealth = 0f };
            Drive(healthy, 20f, Throttle());
            Drive(flat, 20f, Throttle());
            Assert.Less(flat.Speed, healthy.Speed * 0.6f);
        }

        [Test]
        public void Coasting_SlowsDown()
        {
            var car = new CarBody(VehicleSpecs.Sedan) { vz = 15f };
            Drive(car, 3f, VehicleControls.None);
            Assert.Less(car.Speed, 15f - 3f);
            Assert.Greater(car.Speed, 0f);
        }

        [Test]
        public void Bus_IsSlowerThanAllCars()
        {
            var bus = new CarBody(VehicleSpecs.Bus);
            var hatch = new CarBody(VehicleSpecs.Hatch);
            Drive(bus, 10f, Throttle());
            Drive(hatch, 10f, Throttle());
            Assert.Less(bus.Speed, hatch.Speed);
        }
    }

    public class SirenPatternTests
    {
        [Test]
        public void EveryServiceModel_FlashesBothColours_WithItsOwnPattern()
        {
            var patterns = new HashSet<string>();
            foreach (var m in new[] { VehicleModel.Police, VehicleModel.FireTruck, VehicleModel.Ambulance })
            {
                bool anyRed = false, anyBlue = false, anyDark = false;
                var sig = new System.Text.StringBuilder();
                for (int i = 0; i < 240; i++)
                {
                    SirenPattern.Evaluate(m, i * 0.01f, out bool r, out bool b);
                    anyRed |= r;
                    anyBlue |= b;
                    anyDark |= !r && !b;
                    sig.Append(r ? 'R' : '-').Append(b ? 'B' : '-');
                }
                Assert.IsTrue(anyRed && anyBlue && anyDark, m.ToString());
                patterns.Add(sig.ToString());
            }
            Assert.AreEqual(3, patterns.Count, "each service vehicle should have a distinct pattern");
        }
    }

    public class MeshKitTests
    {
        [Test]
        public void Triangulate_ConcaveProfile_CoversItsArea()
        {
            // A car-like side profile with a wheel-arch notch.
            var poly = new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 0.5f), new Vector2(2, 0.5f), new Vector2(2, 0), new Vector2(4, 0), new Vector2(4, 2), new Vector2(0, 2) };
            var tris = MeshKit.Triangulate(poly);
            Assert.AreEqual((poly.Count - 2) * 3, tris.Count);
            float area = 0;
            for (int i = 0; i < tris.Count; i += 3)
            {
                var a = poly[tris[i]];
                var b = poly[tris[i + 1]];
                var c = poly[tris[i + 2]];
                area += Mathf.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) / 2f;
            }
            Assert.AreEqual(8f - 0.5f, area, 1e-3f);
        }
    }
}
