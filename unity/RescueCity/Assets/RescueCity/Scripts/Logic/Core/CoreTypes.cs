using System;

namespace RescueCity.Core
{
    public enum Role
    {
        Police,
        Fire,
        Medic,
    }

    /// <summary>Small 2D vector on the ground plane (x, z), independent of UnityEngine for testability.</summary>
    [Serializable]
    public struct Vec2
    {
        public float x;
        public float z;

        public Vec2(float x, float z)
        {
            this.x = x;
            this.z = z;
        }

        public override string ToString() => $"({x:0.##}, {z:0.##})";
    }

    public static class MathUtil
    {
        public const float PI = (float)Math.PI;

        public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>Frame-rate independent exponential smoothing.</summary>
        public static float Damp(float a, float b, float lambda, float dt) => Lerp(a, b, 1f - (float)Math.Exp(-lambda * dt));

        public static float WrapAngle(float a)
        {
            a = (a + PI) % (PI * 2f);
            if (a < 0) a += PI * 2f;
            return a - PI;
        }

        public static float AngleDiff(float from, float to) => WrapAngle(to - from);

        public static float Dist2(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return dx * dx + dz * dz;
        }

        public static float Dist(float ax, float az, float bx, float bz) => (float)Math.Sqrt(Dist2(ax, az, bx, bz));

        /// <summary>Heading (radians around +Y) facing from a to b. Forward = (sin h, cos h), same as Unity's Euler Y.</summary>
        public static float HeadingTo(float ax, float az, float bx, float bz) => (float)Math.Atan2(bx - ax, bz - az);
    }
}
