using RescueCity.World;
using UnityEngine;

namespace RescueCity.UI
{
    /// <summary>
    /// World (x, z in meters) &lt;-&gt; city map pixel (x right, y down) projection shared by the minimap and big map.
    /// The map covers the whole playable world including the harbor water south of the city.
    /// </summary>
    public readonly struct MapProjection
    {
        public const float MinX = CityGen.WORLD_MIN_X;
        public const float MaxX = CityGen.WORLD_MAX_X;
        public const float MinZ = CityGen.WATER_Z - 120f;
        public const float MaxZ = CityGen.WORLD_MAX_Z;

        public readonly float PixelsPerMeter;
        public int Width => Mathf.CeilToInt((MaxX - MinX) * PixelsPerMeter);
        public int Height => Mathf.CeilToInt((MaxZ - MinZ) * PixelsPerMeter);

        public MapProjection(float pixelsPerMeter) => PixelsPerMeter = pixelsPerMeter;

        /// <summary>Map pixel with y pointing down (UI convention).</summary>
        public Vector2 WorldToMap(float x, float z) => new Vector2((x - MinX) * PixelsPerMeter, (MaxZ - z) * PixelsPerMeter);

        public Vector2 WorldToMap(Vector3 w) => WorldToMap(w.x, w.z);

        public Vector2 MapToWorld(Vector2 m) => new Vector2(m.x / PixelsPerMeter + MinX, MaxZ - m.y / PixelsPerMeter);

        /// <summary>Normalized 0..1 map coordinates (y down).</summary>
        public Vector2 WorldToUv(float x, float z) => new Vector2((x - MinX) / (MaxX - MinX), (MaxZ - z) / (MaxZ - MinZ));

        public Vector2 UvToWorld(Vector2 uv) => new Vector2(MinX + uv.x * (MaxX - MinX), MaxZ - uv.y * (MaxZ - MinZ));

        /// <summary>
        /// Offset (UI pixels, y down) of a world point from the player on a minimap that rotates with the camera.
        /// scale = UI pixels per meter, yawDeg = camera yaw (0 = looking north / +z).
        /// </summary>
        public static Vector2 MinimapOffset(Vector2 player, Vector2 point, float scale, float yawDeg)
        {
            float dx = (point.x - player.x) * scale;
            float dy = -(point.y - player.y) * scale;
            float a = -yawDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(dx * c - dy * s, dx * s + dy * c);
        }

        /// <summary>Clamps an offset to a circle; returns true if it was clamped (icon sits on the rim).</summary>
        public static bool ClampToCircle(ref Vector2 offset, float radius)
        {
            float d = offset.magnitude;
            if (d <= radius) return false;
            offset = offset / d * radius;
            return true;
        }
    }
}
