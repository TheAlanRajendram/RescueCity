using System;
using RescueCity.World;

namespace RescueCity.Pedestrians
{
    public struct PerimeterSample
    {
        public float x, z;
        public float hx, hz;
    }

    /// <summary>Pure sidewalk loop and child-safety dodge helpers (port of pedestrians.ts).</summary>
    public static class PedestrianMath
    {
        public static PerimeterSample PerimeterPos(Block b, float inset, float t)
        {
            float x0 = b.x0 + inset;
            float z0 = b.z0 + inset;
            float w = b.x1 - b.x0 - inset * 2f;
            float h = b.z1 - b.z0 - inset * 2f;
            float per = 2f * (w + h);
            if (per <= 0.01f) return new PerimeterSample { x = b.cx, z = b.cz, hx = 1f, hz = 0f };
            float s = ((t % per) + per) % per;
            if (s < w) return new PerimeterSample { x = x0 + s, z = z0, hx = 1f, hz = 0f };
            s -= w;
            if (s < h) return new PerimeterSample { x = x0 + w, z = z0 + s, hx = 0f, hz = 1f };
            s -= h;
            if (s < w) return new PerimeterSample { x = x0 + w - s, z = z0 + h, hx = -1f, hz = 0f };
            s -= w;
            return new PerimeterSample { x = x0, z = z0 + h - s, hx = 0f, hz = -1f };
        }

        /// <summary>
        /// Hard safety guarantee: pushes (px, pz) outside the oriented vehicle rectangle (+ margin).
        /// Returns true if a push occurred.
        /// </summary>
        public static bool PushOutOfVehicle(ref float px, ref float pz, float vx, float vz, float fx, float fz, float halfLen, float halfWidth, float margin = 0.55f)
        {
            float dx = px - vx;
            float dz = pz - vz;
            float rx = fz;
            float rz = -fx;
            float localZ = dx * fx + dz * fz;
            float localX = dx * rx + dz * rz;
            float limitZ = halfLen + margin;
            float limitX = halfWidth + margin;
            if (Math.Abs(localZ) >= limitZ || Math.Abs(localX) >= limitX) return false;

            float pushX = limitX - Math.Abs(localX);
            float pushZ = limitZ - Math.Abs(localZ);
            if (pushX <= pushZ)
            {
                float sign = localX >= 0f ? 1f : -1f;
                float delta = sign * (pushX + 0.1f);
                px += rx * delta;
                pz += rz * delta;
            }
            else
            {
                float sign = localZ >= 0f ? 1f : -1f;
                float delta = sign * (pushZ + 0.1f);
                px += fx * delta;
                pz += fz * delta;
            }
            return true;
        }
    }
}
