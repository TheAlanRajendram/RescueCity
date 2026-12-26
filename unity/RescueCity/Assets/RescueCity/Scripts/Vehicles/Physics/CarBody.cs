using System;
using RescueCity.Contracts;

namespace RescueCity.Vehicles
{
    /// <summary>
    /// Arcade top-down car model (bicycle steering + lateral grip), ported from the browser prototype's carBody.ts.
    /// Pure math on the ground plane: heading 0 faces +z, forward = (sin h, cos h), positive steer turns right.
    /// <see cref="Vehicle"/> copies the Rigidbody state in, steps this model and writes the velocities back,
    /// so Unity physics handles collisions while this class owns the driving feel.
    /// </summary>
    public sealed class CarBody
    {
        public CarSpec spec;
        public float x, z, heading;
        public float vx, vz;
        public float yawRate;
        public float steerAngle;
        /// <summary>Smoothed longitudinal / lateral acceleration (m/s²) for body pitch/roll visuals.</summary>
        public float accelLong, accelLat;
        /// <summary>1 = healthy tyres, 0 = completely flat (spike strips): less grip and top speed.</summary>
        public float tireHealth = 1f;

        public CarBody(CarSpec spec, float x = 0f, float z = 0f, float heading = 0f)
        {
            this.spec = spec;
            this.x = x;
            this.z = z;
            this.heading = heading;
        }

        public float ForwardX => (float)Math.Sin(heading);
        public float ForwardZ => (float)Math.Cos(heading);

        /// <summary>Signed forward speed in m/s.</summary>
        public float Speed => vx * ForwardX + vz * ForwardZ;

        /// <summary>Sideways (right-positive) speed in m/s.</summary>
        public float LateralSpeed => vx * ForwardZ - vz * ForwardX;

        /// <summary>Top speed after tyre damage.</summary>
        public float MaxSpeed => spec.maxSpeed * (0.45f + 0.55f * Clamp01(tireHealth));

        public void Stop()
        {
            vx = vz = yawRate = 0f;
            accelLong = accelLat = 0f;
        }

        /// <summary>Advances the model by dt seconds (velocity, heading and position).</summary>
        public void Step(float dt, VehicleControls c)
        {
            if (dt <= 0f) return;
            var s = spec;
            float throttle = Clamp01(c.throttle);
            float brake = Clamp01(c.brake);
            float health = Clamp01(tireHealth);

            float fx = (float)Math.Sin(heading);
            float fz = (float)Math.Cos(heading);
            float rx = fz, rz = -fx;
            float vf = vx * fx + vz * fz;
            float vr = vx * rx + vz * rz;
            float before = vf;

            float maxSpeed = MaxSpeed;
            if (throttle > 0.01f)
            {
                if (vf < -0.5f) vf = Math.Min(0f, vf + s.brake * throttle * dt);
                else vf += s.accel * throttle * Math.Max(0f, 1f - (vf / maxSpeed) * (vf / maxSpeed)) * dt;
            }
            if (brake > 0.01f)
            {
                if (vf > 0.5f) vf = Math.Max(0f, vf - s.brake * brake * dt);
                else if (c.handbrake) vf -= Math.Sign(vf) * Math.Min(Math.Abs(vf), s.brake * brake * dt);
                else vf = Math.Max(-s.reverseMax * (0.6f + 0.4f * health), vf - s.accel * 0.6f * brake * dt);
            }
            if (c.handbrake) vf -= Math.Sign(vf) * Math.Min(Math.Abs(vf), 6f * dt);

            // Rolling resistance and air drag.
            float rolling = throttle < 0.01f && brake < 0.01f ? 1.4f : 0.3f;
            vf -= Math.Sign(vf) * Math.Min(Math.Abs(vf), (rolling + Math.Abs(vf) * 0.04f) * dt);

            // Steering gets gentler at speed so kids don't spin out.
            float speedFactor = 1f / (1f + Math.Abs(vf) * 0.045f);
            float steer = c.steer < -1f ? -1f : c.steer > 1f ? 1f : c.steer;
            float targetSteer = steer * s.maxSteer * speedFactor;
            steerAngle += (targetSteer - steerAngle) * Math.Min(1f, dt * 8f);

            float targetYaw = vf * (float)Math.Tan(steerAngle) / s.wheelBase;
            yawRate += (targetYaw - yawRate) * Math.Min(1f, dt * (c.handbrake ? 5f : 12f));

            // The velocity keeps its world direction while the body yaws; tyre grip then pulls the sideways
            // part back in line. High grip = tight arcade turns, handbrake / flat tyres = slides.
            float wx = fx * vf + fz * vr;
            float wz = fz * vf - fx * vr;
            heading += yawRate * dt;
            fx = (float)Math.Sin(heading);
            fz = (float)Math.Cos(heading);
            float vf2 = wx * fx + wz * fz;
            vr = wx * fz - wz * fx;
            // While cornering normally, grip turns most of the lost sideways speed back into forward speed (arcade feel).
            float grip = (c.handbrake ? 1.3f : s.grip) * (0.35f + 0.65f * health);
            float vrNew = vr * (float)Math.Exp(-grip * dt);
            if (Math.Abs(vf2) > 2f * Math.Abs(vr))
                vf = Math.Sign(vf2) * (float)Math.Sqrt(vf2 * vf2 + (vr * vr - vrNew * vrNew) * (c.handbrake ? 0.3f : 0.9f));
            else vf = vf2;
            vr = vrNew;

            fx = (float)Math.Sin(heading);
            fz = (float)Math.Cos(heading);
            vx = fx * vf + fz * vr;
            vz = fz * vf - fx * vr;
            x += vx * dt;
            z += vz * dt;

            float k = Math.Min(1f, dt * 6f);
            accelLong += ((vf - before) / Math.Max(dt, 1e-4f) - accelLong) * k;
            accelLat += (vf * yawRate - accelLat) * k;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
