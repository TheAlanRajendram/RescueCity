using System;
using System.Collections.Generic;
using RescueCity.Core;
using RescueCity.World;

namespace RescueCity.Traffic
{
    public struct LaneSegment
    {
        public Vec2 start;
        public Vec2 end;
        public float dx;
        public float dz;
        public bool eastWest;
    }

    /// <summary>Pure lane-graph and steering helpers shared by TrafficSystem and EditMode tests.</summary>
    public static class TrafficMath
    {
        public const float LaneTrim = CityGen.ROAD_W / 2f + 6f;

        /// <summary>Right-hand lane segment from node `from` to adjacent node `to`.</summary>
        public static LaneSegment ComputeLane(IReadOnlyList<RoadNode> nodes, int from, int to)
        {
            var a = nodes[from];
            var b = nodes[to];
            float len = MathUtil.Dist(a.x, a.z, b.x, b.z);
            if (len < 0.001f) return new LaneSegment { start = new Vec2(a.x, a.z), end = new Vec2(b.x, b.z), dx = 0f, dz = 1f };
            float dx = (b.x - a.x) / len;
            float dz = (b.z - a.z) / len;
            float rx = dz;
            float rz = -dx;
            return new LaneSegment
            {
                start = new Vec2(a.x + dx * LaneTrim + rx * CityGen.LANE_OFFSET, a.z + dz * LaneTrim + rz * CityGen.LANE_OFFSET),
                end = new Vec2(b.x - dx * LaneTrim + rx * CityGen.LANE_OFFSET, b.z - dz * LaneTrim + rz * CityGen.LANE_OFFSET),
                dx = dx,
                dz = dz,
                eastWest = Math.Abs(dx) > 0.5f,
            };
        }

        /// <summary>Polyline following the current lane and smoothly curving through the intersection into the next lane.</summary>
        public static List<Vec2> BuildPath(IReadOnlyList<RoadNode> nodes, int from, int to, int next)
        {
            var cur = ComputeLane(nodes, from, to);
            var nxt = ComputeLane(nodes, to, next);
            var pts = new List<Vec2>(10) { cur.start, cur.end };
            bool straight = Math.Abs(cur.dx - nxt.dx) < 0.01f && Math.Abs(cur.dz - nxt.dz) < 0.01f;
            Vec2 ctrl = straight
                ? new Vec2((cur.end.x + nxt.start.x) * 0.5f, (cur.end.z + nxt.start.z) * 0.5f)
                : cur.eastWest ? new Vec2(nxt.start.x, cur.end.z) : new Vec2(cur.end.x, nxt.start.z);

            for (int i = 1; i <= 6; i++)
            {
                float t = i / 7f;
                float u = 1f - t;
                pts.Add(new Vec2(
                    u * u * cur.end.x + 2f * u * t * ctrl.x + t * t * nxt.start.x,
                    u * u * cur.end.z + 2f * u * t * ctrl.z + t * t * nxt.start.z));
            }
            pts.Add(nxt.start);
            return pts;
        }

        /// <summary>Pure-pursuit steering value in [-1, 1] toward a target point.</summary>
        public static float ComputeSteer(float bx, float bz, float fx, float fz, float tx, float tz)
        {
            float dx = tx - bx;
            float dz = tz - bz;
            float lz = dx * fx + dz * fz;
            float lx = dx * fz - dz * fx;
            float alpha = (float)Math.Atan2(lx, Math.Max(lz, 0.1f));
            return MathUtil.Clamp(alpha * 2.2f, -1f, 1f);
        }

        /// <summary>Picks a lookahead target along a polyline starting at pathIndex.</summary>
        public static Vec2 Lookahead(IReadOnlyList<Vec2> path, int pathIndex, float bx, float bz, float lookaheadDist)
        {
            int idx = Math.Max(0, Math.Min(path.Count - 1, pathIndex));
            var target = path[Math.Min(idx + 1, path.Count - 1)];
            float remaining = lookaheadDist;
            float cx = bx, cz = bz;
            for (int i = idx + 1; i < path.Count; i++)
            {
                var p = path[i];
                float d = MathUtil.Dist(p.x, p.z, cx, cz);
                if (d >= remaining && d > 0.001f)
                {
                    return new Vec2(cx + (p.x - cx) / d * remaining, cz + (p.z - cz) / d * remaining);
                }
                remaining -= d;
                cx = p.x;
                cz = p.z;
                target = p;
            }
            return target;
        }
    }
}
