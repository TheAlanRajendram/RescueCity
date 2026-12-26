using System;
using System.Collections.Generic;
using System.Linq;
using RescueCity.Core;
using RescueCity.World;

namespace RescueCity.Fire
{
    public class FireCell
    {
        public float x, y, z;
        /// <summary>Outward normal of the wall the flames are on.</summary>
        public float nx, nz;
        public float intensity;
        public int building;
        public bool everLit;
    }

    /// <summary>Cell-based fire: cells grow, spread to neighbours and are reduced by water (port of fireSim.ts).</summary>
    public class FireSim
    {
        public readonly List<FireCell> cells = new List<FireCell>();
        readonly Rng _rng;
        public float growRate = 0.12f;
        public float spreadRate = 0.05f;
        public float spreadRadius = 7f;

        public FireSim(int seed) => _rng = new Rng(seed);

        public void AddBuilding(Building b, int maxFloors = 3)
        {
            int floors = Math.Max(1, Math.Min(maxFloors, (int)Math.Floor(b.h / 3.2f)));
            var walls = new[]
            {
                (nx: 0f, nz: -1f, len: b.w, cx: b.x, cz: b.z - b.d / 2, ax: 1f, az: 0f),
                (nx: 0f, nz: 1f, len: b.w, cx: b.x, cz: b.z + b.d / 2, ax: 1f, az: 0f),
                (nx: -1f, nz: 0f, len: b.d, cx: b.x - b.w / 2, cz: b.z, ax: 0f, az: 1f),
                (nx: 1f, nz: 0f, len: b.d, cx: b.x + b.w / 2, cz: b.z, ax: 0f, az: 1f),
            };
            foreach (var w in walls)
            {
                int n = Math.Max(1, Math.Min(4, (int)Math.Floor(w.len / 6)));
                for (int k = 0; k < n; k++)
                {
                    float t = (k + 0.5f) / n - 0.5f;
                    for (int f = 0; f < floors; f++)
                        cells.Add(new FireCell
                        {
                            x = w.cx + w.ax * t * w.len + w.nx * 0.4f, y = 1.2f + f * 3.2f, z = w.cz + w.az * t * w.len + w.nz * 0.4f,
                            nx = w.nx, nz = w.nz, building = b.id,
                        });
                }
            }
        }

        public void Ignite(int index, float intensity = 0.5f)
        {
            var c = cells[index];
            c.intensity = Math.Max(c.intensity, intensity);
            c.everLit = true;
        }

        public void IgniteNear(int building, float x, float z, int count)
        {
            var list = cells.Select((c, i) => (c, i)).Where(e => e.c.building == building)
                .OrderBy(e => MathUtil.Dist(e.c.x, e.c.z, x, z) + e.c.y * 0.5f).Take(count);
            foreach (var e in list) Ignite(e.i, 0.6f);
        }

        public void Update(float dt)
        {
            var lit = cells.Where(c => c.intensity > 0.05f).ToList();
            foreach (var c in lit) c.intensity = Math.Min(1f, c.intensity + growRate * dt * (0.5f + c.intensity));
            foreach (var c in lit)
            {
                if (c.intensity < 0.5f) continue;
                if (!_rng.Chance(spreadRate * c.intensity * dt * 10)) continue;
                var candidates = cells.Where(o => o.intensity <= 0.05f && Dist3(o, c.x, c.y, c.z) < spreadRadius).ToList();
                if (candidates.Count == 0) continue;
                var o2 = _rng.Pick(candidates);
                o2.intensity = 0.15f;
                o2.everLit = true;
            }
        }

        static float Dist3(FireCell c, float x, float y, float z)
        {
            float dx = c.x - x, dy = c.y - y, dz = c.z - z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>Applies a water stream (cone from origin along a normalized direction). Returns how much fire was hit.</summary>
        public float Spray(float ox, float oy, float oz, float dx, float dy, float dz, float range, float power, float dt)
        {
            float hit = 0;
            foreach (var c in cells)
            {
                if (c.intensity <= 0) continue;
                float vx = c.x - ox, vy = c.y - oy, vz = c.z - oz;
                float d = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz);
                if (d > range || d < 0.01f) continue;
                // Generous vertical tolerance since the stream arcs.
                float along = (vx * dx + vy * dy * 0.4f + vz * dz) / d;
                if (along < 0.86f) continue;
                float amount = power * dt * (1 - d / range * 0.5f) * Math.Min(1f, (along - 0.86f) * 12);
                c.intensity = Math.Max(0, c.intensity - amount);
                if (c.intensity < 0.05f) c.intensity = 0;
                hit += amount;
            }
            return hit;
        }

        public float TotalIntensity(int? building = null) => cells.Where(c => building == null || c.building == building).Sum(c => c.intensity);
        public int LitCount(int? building = null) => cells.Count(c => c.intensity > 0.05f && (building == null || c.building == building));
        public bool IsOut => cells.All(c => c.intensity <= 0.05f);
    }
}
