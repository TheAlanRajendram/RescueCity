using System;
using System.Collections.Generic;
using RescueCity.Core;

namespace RescueCity.World
{
    /// <summary>A* routing over the intersection grid (port of roadGraph.ts).</summary>
    public static class RoadGraph
    {
        public static RoadNode NearestNode(List<RoadNode> nodes, float x, float z)
        {
            int i = Math.Max(0, Math.Min(CityGen.GRID, (int)Math.Round((x + CityGen.HALF) / CityGen.CELL, MidpointRounding.AwayFromZero)));
            int j = Math.Max(0, Math.Min(CityGen.GRID, (int)Math.Round((z + CityGen.HALF) / CityGen.CELL, MidpointRounding.AwayFromZero)));
            return nodes[CityGen.NodeId(i, j)];
        }

        /// <summary>Node ids from start to goal inclusive; empty if unreachable.</summary>
        public static List<int> FindPath(List<RoadNode> nodes, int start, int goal)
        {
            if (start == goal) return new List<int> { start };
            float H(int id) => Math.Abs(nodes[id].x - nodes[goal].x) + Math.Abs(nodes[id].z - nodes[goal].z);
            var g = new Dictionary<int, float> { [start] = 0 };
            var f = new Dictionary<int, float> { [start] = H(start) };
            var came = new Dictionary<int, int>();
            var open = new HashSet<int> { start };
            while (open.Count > 0)
            {
                int current = -1;
                float best = float.PositiveInfinity;
                foreach (var id in open)
                {
                    if (f[id] < best)
                    {
                        best = f[id];
                        current = id;
                    }
                }
                if (current == goal)
                {
                    var path = new List<int> { current };
                    while (came.TryGetValue(current, out var prev))
                    {
                        current = prev;
                        path.Insert(0, current);
                    }
                    return path;
                }
                open.Remove(current);
                foreach (var n in nodes[current].neighbors)
                {
                    float cost = g[current] + Math.Abs(nodes[n].x - nodes[current].x) + Math.Abs(nodes[n].z - nodes[current].z);
                    if (!g.TryGetValue(n, out var old) || cost < old)
                    {
                        came[n] = current;
                        g[n] = cost;
                        f[n] = cost + H(n);
                        open.Add(n);
                    }
                }
            }
            return new List<int>();
        }

        public static Vec2 SnapToRoad(float x, float z)
        {
            float rx = (float)Math.Round((x + CityGen.HALF) / CityGen.CELL, MidpointRounding.AwayFromZero) * CityGen.CELL - CityGen.HALF;
            float rz = (float)Math.Round((z + CityGen.HALF) / CityGen.CELL, MidpointRounding.AwayFromZero) * CityGen.CELL - CityGen.HALF;
            return Math.Abs(x - rx) < Math.Abs(z - rz) ? new Vec2(rx, z) : new Vec2(x, rz);
        }

        /// <summary>Polyline that follows roads, for the GPS line.</summary>
        public static List<Vec2> RouteBetween(List<RoadNode> nodes, Vec2 from, Vec2 to)
        {
            var a = SnapToRoad(from.x, from.z);
            var b = SnapToRoad(to.x, to.z);
            var ids = FindPath(nodes, NearestNode(nodes, a.x, a.z).id, NearestNode(nodes, b.x, b.z).id);
            var pts = new List<Vec2> { from, a };
            foreach (var id in ids) pts.Add(new Vec2(nodes[id].x, nodes[id].z));
            pts.Add(b);
            pts.Add(to);
            return pts;
        }
    }
}
