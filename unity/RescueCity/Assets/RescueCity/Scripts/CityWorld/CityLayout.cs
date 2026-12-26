using System;
using RescueCity.World;

namespace RescueCity.CityWorld
{
    /// <summary>
    /// Pure geometry rules shared by the mesh builder and <see cref="CityWorldQuery"/> so visuals, colliders and
    /// analytic queries agree. Meters; roads at y = 0, raised blocks (sidewalks + interiors) at <see cref="CurbHeight"/>.
    /// </summary>
    public static class CityLayout
    {
        public const float CurbHeight = 0.15f;
        /// <summary>Radius of the rounded block corners (equals the sidewalk width so arcs are centred on the inner corners).</summary>
        public const float CornerRadius = CityGen.SIDEWALK;
        public const float CurbWidth = 0.28f;
        public const float SeaLevel = -1.1f;
        public const float SeaBed = -4f;
        public const float PondLevel = CurbHeight + 0.05f;
        /// <summary>Half-width of a station driveway (sloped curb cut) in front of the parked service vehicle.</summary>
        public const float DrivewayHalfWidth = 5.5f;
        public const float MarkingY = 0.022f;

        /// <summary>The ground surface height (roads, sidewalks, lawns, quay, sea) at a point.</summary>
        public static float GroundHeight(City city, float x, float z)
        {
            if (z < CityGen.WATER_Z) return SeaLevel;
            var b = city != null ? CityGen.BlockAt(city, x, z) : null;
            if (b == null) return 0f;
            if (InCornerCut(b, x, z)) return 0f;
            if (b.hasPond)
            {
                float dx = x - b.pond.x, dz = z - b.pond.z;
                if (dx * dx + dz * dz < b.pond.r * b.pond.r) return PondLevel;
            }
            if (b.hasSpecial && TryDriveway(city, b, x, z, out float ramp)) return ramp;
            return CurbHeight;
        }

        /// <summary>True on the asphalt (road grid plus the rounded-off block corners).</summary>
        public static bool IsOnRoad(City city, float x, float z)
        {
            if (CityGen.IsOnRoad(x, z)) return true;
            var b = city != null ? CityGen.BlockAt(city, x, z) : null;
            return b != null && InCornerCut(b, x, z);
        }

        /// <summary>Is the point inside the block rectangle but outside its rounded corner?</summary>
        public static bool InCornerCut(Block b, float x, float z)
        {
            float r = CornerRadius;
            float cx = x < b.x0 + r ? b.x0 + r : x > b.x1 - r ? b.x1 - r : float.NaN;
            float cz = z < b.z0 + r ? b.z0 + r : z > b.z1 - r ? b.z1 - r : float.NaN;
            if (float.IsNaN(cx) || float.IsNaN(cz)) return false;
            float dx = x - cx, dz = z - cz;
            return dx * dx + dz * dz > r * r;
        }

        /// <summary>Station blocks get a sloped curb cut on the south sidewalk in front of the vehicle spot.</summary>
        public static bool TryDriveway(City city, Block b, float x, float z, out float height)
        {
            height = CurbHeight;
            if (!b.hasSpecial) return false;
            var st = city.StationFor(b.special);
            if (Math.Abs(x - st.vehicle.x) > DrivewayHalfWidth || z > b.z0 + CityGen.SIDEWALK || z < b.z0) return false;
            height = CurbHeight * (z - b.z0) / CityGen.SIDEWALK;
            return true;
        }

        public static float DrivewayCenterX(City city, Block b) => city.StationFor(b.special).vehicle.x;

        /// <summary>Chunk coordinates for grouping static meshes (blocks per chunk side).</summary>
        public static (int cx, int cz) ChunkOf(Block b, int blocksPerChunk) => (b.i / blocksPerChunk, b.j / blocksPerChunk);

        public static int ChunkCount(int blocksPerChunk) => (CityGen.GRID + blocksPerChunk - 1) / blocksPerChunk;

        /// <summary>Chunk for an arbitrary world position (clamped to the city grid).</summary>
        public static (int cx, int cz) ChunkAt(float x, float z, int blocksPerChunk)
        {
            int n = ChunkCount(blocksPerChunk);
            int i = (int)Math.Floor((x + CityGen.HALF) / CityGen.CELL / blocksPerChunk);
            int j = (int)Math.Floor((z + CityGen.HALF) / CityGen.CELL / blocksPerChunk);
            return (Math.Max(0, Math.Min(n - 1, i)), Math.Max(0, Math.Min(n - 1, j)));
        }

        /// <summary>Night factor (0 day .. 1 night) from the game clock in hours.</summary>
        public static float NightFromHour(float hours)
        {
            float h = ((hours % 24f) + 24f) % 24f;
            if (h >= 7.5f && h <= 17.5f) return 0f;
            if (h > 17.5f && h < 20f) return Smooth((h - 17.5f) / 2.5f);
            if (h > 5f && h < 7.5f) return 1f - Smooth((h - 5f) / 2.5f);
            return 1f;
        }

        static float Smooth(float t)
        {
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            return t * t * (3f - 2f * t);
        }

        /// <summary>Which axis a signal approach belongs to: traffic moving along z is North-South.</summary>
        public static bool IsNorthSouthApproach(float fx, float fz) => Math.Abs(fz) > Math.Abs(fx);
    }
}
