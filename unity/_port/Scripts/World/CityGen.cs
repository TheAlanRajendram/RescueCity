using System;
using System.Collections.Generic;
using System.Linq;
using RescueCity.Core;

namespace RescueCity.World
{
    public enum District { Downtown, Commercial, Suburbs, Park, Industrial, Harbor }
    public enum BuildingKind { Tower, Office, Shop, House, Warehouse, Police, Fire, Hospital }
    public enum PropKind { Lamp, Hydrant, Bench, Container, Bush }
    public enum DecorKind { Bin, Planter, Fountain, Playground, Crane }

    [Serializable] public struct AABB { public float minX, minZ, maxX, maxZ, height; }
    [Serializable] public struct Circle { public float x, z, r; }

    [Serializable]
    public class Block
    {
        public int index, i, j;
        public float x0, z0, x1, z1, cx, cz;
        public District district;
        public bool hasSpecial;
        public Role special;
        public bool hasPond;
        public Circle pond;
    }

    [Serializable]
    public class Building
    {
        public int id;
        public float x, z, w, d, h;
        public BuildingKind kind;
        public int variant, color;
        public bool gableRoof;
        public int block;
        public bool flammable;
    }

    [Serializable] public struct Tree { public float x, z, s; public int kind; }
    [Serializable] public struct Prop { public float x, z, rot; public PropKind kind; public int color, stack; }
    [Serializable] public struct Decor { public DecorKind kind; public float x, z, rot; }
    [Serializable] public struct Spot { public float x, z, heading; }

    [Serializable]
    public class Station
    {
        public Role role;
        public int block, building;
        public Spot entrance, vehicle;
        public string name;
    }

    [Serializable]
    public class RoadNode
    {
        public int id, i, j;
        public float x, z;
        public List<int> neighbors = new List<int>();
    }

    public class City
    {
        public int seed;
        public List<Block> blocks = new List<Block>();
        public List<Building> buildings = new List<Building>();
        public List<Tree> trees = new List<Tree>();
        public List<Prop> props = new List<Prop>();
        public List<RoadNode> nodes = new List<RoadNode>();
        public List<Station> stations = new List<Station>();
        public List<AABB> colliders = new List<AABB>();
        public List<Circle> circles = new List<Circle>();
        public List<Decor> decor = new List<Decor>();
        public string[] streetNamesX;
        public string[] streetNamesZ;

        public Station StationFor(Role role) => stations.First(s => s.role == role);
    }

    /// <summary>Port of the prototype's cityGen.ts: deterministic city layout data (meters, y-up, x right, z forward).</summary>
    public static class CityGen
    {
        public const int GRID = 12;
        public const float ROAD_W = 14f;
        public const float LANE_OFFSET = 3.4f;
        public const float SIDEWALK = 3f;
        public const float CELL = 124f;
        public const float BLOCK = CELL - ROAD_W;
        public const float HALF = GRID * CELL / 2f;
        public const float CITY_MIN = -HALF - ROAD_W / 2f;
        public const float CITY_MAX = HALF + ROAD_W / 2f;
        public const float WATER_Z = CITY_MIN - 26f;
        public const float WORLD_MIN_X = CITY_MIN - 70f;
        public const float WORLD_MAX_X = CITY_MAX + 70f;
        public const float WORLD_MAX_Z = CITY_MAX + 70f;

        public static float RoadPos(int i) => i * CELL - HALF;
        public static int NodeId(int i, int j) => j * (GRID + 1) + i;

        static readonly string[] StreetsX = { "Harbor", "Maple", "Oak", "Pine", "Cedar", "Willow", "Birch", "Elm", "Cherry", "Aspen", "Laurel", "Juniper", "Sunset" };
        static readonly string[] StreetsZ = { "1st", "2nd", "3rd", "4th", "5th", "6th", "7th", "8th", "9th", "10th", "11th", "12th", "13th" };

        static readonly Dictionary<Role, (int i, int j)> StationBlocks = new Dictionary<Role, (int, int)>
        {
            { Role.Police, (3, 6) }, { Role.Fire, (8, 5) }, { Role.Medic, (6, 8) },
        };

        static readonly Dictionary<Role, string> StationNames = new Dictionary<Role, string>
        {
            { Role.Police, "Police Station" }, { Role.Fire, "Fire Station" }, { Role.Medic, "City Hospital" },
        };

        static District DistrictFor(int i, int j)
        {
            float d = Math.Max(Math.Abs(i - (GRID - 1) / 2f), Math.Abs(j - (GRID - 1) / 2f));
            if (j == 0 && i >= 5) return District.Harbor;
            if ((j <= 1 && i < 5) || (j == 1 && i >= 5)) return District.Industrial;
            if (d <= 1.5f) return District.Downtown;
            if (d <= 2.5f) return District.Commercial;
            return District.Suburbs;
        }

        public static City Generate(int seed = 1337)
        {
            var rng = new Rng(seed);
            var city = new City { seed = seed };
            var parks = new HashSet<(int, int)> { (2, 9), (9, 9), (1, 4), (10, 3), (5, 3), (7, 10), (0, 7), (11, 7), (5, 5) };

            for (int j = 0; j < GRID; j++)
            {
                for (int i = 0; i < GRID; i++)
                {
                    float x0 = RoadPos(i) + ROAD_W / 2f, z0 = RoadPos(j) + ROAD_W / 2f;
                    var b = new Block
                    {
                        index = city.blocks.Count, i = i, j = j, x0 = x0, z0 = z0, x1 = x0 + BLOCK, z1 = z0 + BLOCK,
                        cx = x0 + BLOCK / 2f, cz = z0 + BLOCK / 2f, district = DistrictFor(i, j),
                    };
                    foreach (var kv in StationBlocks)
                        if (kv.Value.i == i && kv.Value.j == j) { b.hasSpecial = true; b.special = kv.Key; }
                    if (!b.hasSpecial && parks.Contains((i, j))) b.district = District.Park;
                    city.blocks.Add(b);
                }
            }

            int AddBuilding(Building bd)
            {
                bd.id = city.buildings.Count;
                city.buildings.Add(bd);
                city.colliders.Add(new AABB { minX = bd.x - bd.w / 2, maxX = bd.x + bd.w / 2, minZ = bd.z - bd.d / 2, maxZ = bd.z + bd.d / 2, height = bd.h });
                return bd.id;
            }

            void AddTree(float x, float z, float s)
            {
                city.trees.Add(new Tree { x = x, z = z, s = s, kind = rng.Int(0, 2) });
                city.circles.Add(new Circle { x = x, z = z, r = 0.45f * s });
            }
            void AddTreeR(float x, float z) => AddTree(x, z, rng.Range(0.8f, 1.3f));

            foreach (var b in city.blocks)
            {
                float ix0 = b.x0 + SIDEWALK, iz0 = b.z0 + SIDEWALK, inner = BLOCK - SIDEWALK * 2;

                if (b.hasSpecial)
                {
                    var role = b.special;
                    float h = role == Role.Medic ? 26 : role == Role.Fire ? 12 : 14;
                    float w = 74, d = 42;
                    float bx = b.cx, bz = b.z1 - SIDEWALK - d / 2 - 4;
                    int bid = AddBuilding(new Building
                    {
                        x = bx, z = bz, w = w, d = d, h = h, block = b.index, flammable = false,
                        kind = role == Role.Medic ? BuildingKind.Hospital : role == Role.Fire ? BuildingKind.Fire : BuildingKind.Police,
                    });
                    float frontZ = bz - d / 2;
                    city.stations.Add(new Station
                    {
                        role = role, block = b.index, building = bid, name = StationNames[role],
                        entrance = new Spot { x = bx, z = frontZ - 2.5f, heading = MathUtil.PI },
                        vehicle = new Spot { x = bx + 18, z = b.z0 + SIDEWALK + 14, heading = MathUtil.PI },
                    });
                    AddTreeR(b.x0 + 8, b.z0 + 8);
                    AddTreeR(b.x1 - 8, b.z0 + 8);
                    continue;
                }

                switch (b.district)
                {
                    case District.Downtown:
                    case District.Commercial:
                    {
                        bool tall = b.district == District.Downtown;
                        int n = tall ? 2 : 3;
                        float lot = inner / n;
                        for (int ly = 0; ly < n; ly++)
                        for (int lx = 0; lx < n; lx++)
                        {
                            float cx = ix0 + lot * (lx + 0.5f), cz = iz0 + lot * (ly + 0.5f);
                            if (!tall && lx == 1 && ly == 1)
                            {
                                AddTreeR(cx - 6, cz - 6);
                                AddTreeR(cx + 6, cz + 6);
                                city.props.Add(new Prop { x = cx, z = cz, kind = PropKind.Bench });
                                continue;
                            }
                            if (tall && rng.Chance(0.12))
                            {
                                AddTreeR(cx - 8, cz);
                                AddTreeR(cx + 8, cz);
                                AddTreeR(cx, cz + 8);
                                continue;
                            }
                            float w = tall ? rng.Range(34, lot - 6) : rng.Range(lot - 12, lot - 3);
                            float d = tall ? rng.Range(34, lot - 6) : rng.Range(lot - 12, lot - 3);
                            float centerFactor = tall ? 1.4f - Math.Max(Math.Abs(b.i - 5.5f), Math.Abs(b.j - 5.5f)) * 0.25f : 1f;
                            float h = tall ? rng.Range(36, 110) * centerFactor : rng.Range(9, 24);
                            AddBuilding(new Building
                            {
                                x = cx, z = cz, w = w, d = d, h = h,
                                kind = tall ? (rng.Chance(0.7) ? BuildingKind.Tower : BuildingKind.Office) : BuildingKind.Shop,
                                variant = rng.Int(0, 3), color = rng.Int(0, 5), block = b.index, flammable = !tall || h < 50,
                            });
                        }
                        break;
                    }
                    case District.Suburbs:
                    {
                        int n = 3;
                        float lot = inner / n;
                        for (int ly = 0; ly < n; ly++)
                        for (int lx = 0; lx < n; lx++)
                        {
                            float cx = ix0 + lot * (lx + 0.5f), cz = iz0 + lot * (ly + 0.5f);
                            if (lx == 1 && ly == 1)
                            {
                                for (int t = 0; t < 4; t++) AddTreeR(cx + rng.Range(-10, 10), cz + rng.Range(-10, 10));
                                continue;
                            }
                            float ox = lx == 0 ? -4 : lx == 2 ? 4 : 0;
                            float oz = ly == 0 ? -4 : ly == 2 ? 4 : 0;
                            float w = rng.Range(11, 15), d = rng.Range(10, 13);
                            AddBuilding(new Building
                            {
                                x = cx + ox, z = cz + oz, w = w, d = d, h = rng.Range(5.5f, 7.5f), kind = BuildingKind.House,
                                variant = rng.Int(0, 3), color = rng.Int(0, 7), gableRoof = true, block = b.index, flammable = true,
                            });
                            if (rng.Chance(0.8)) AddTreeR(cx - ox * 2.4f + rng.Range(-3, 3), cz - oz * 2.4f + rng.Range(-3, 3));
                            if (rng.Chance(0.6)) city.props.Add(new Prop { x = cx - ox * 1.8f, z = cz + oz * 0.5f, kind = PropKind.Bush });
                        }
                        break;
                    }
                    case District.Industrial:
                        for (int k = 0; k < 2; k++)
                        {
                            float cz = iz0 + inner * (k == 0 ? 0.27f : 0.73f);
                            float w = rng.Range(64, 84), d = rng.Range(32, 40);
                            AddBuilding(new Building
                            {
                                x = b.cx + rng.Range(-6, 6), z = cz, w = w, d = d, h = rng.Range(9, 15), kind = BuildingKind.Warehouse,
                                variant = rng.Int(0, 2), color = rng.Int(0, 3), block = b.index, flammable = true,
                            });
                        }
                        break;
                    case District.Harbor:
                    {
                        AddBuilding(new Building
                        {
                            x = b.cx, z = b.z1 - SIDEWALK - 20, w = rng.Range(70, 90), d = 32, h = rng.Range(10, 14), kind = BuildingKind.Warehouse,
                            variant = rng.Int(0, 2), color = rng.Int(0, 3), block = b.index, flammable = true,
                        });
                        for (int row = 0; row < 3; row++)
                        for (int c = 0; c < 6; c++)
                        {
                            if (rng.Chance(0.25)) continue;
                            float x = ix0 + 10 + c * 15, z = iz0 + 8 + row * 9;
                            int stack = rng.Int(1, 3);
                            city.props.Add(new Prop { x = x, z = z, kind = PropKind.Container, color = rng.Int(0, 5), stack = stack });
                            city.colliders.Add(new AABB { minX = x - 6.1f, maxX = x + 6.1f, minZ = z - 1.25f, maxZ = z + 1.25f, height = stack * 2.6f });
                        }
                        break;
                    }
                    case District.Park:
                    {
                        if (rng.Chance(0.6))
                        {
                            b.hasPond = true;
                            b.pond = new Circle { x = b.cx + rng.Range(-12, 12), z = b.cz + rng.Range(-12, 12), r = rng.Range(12, 18) };
                        }
                        int placed = 0;
                        for (int t = 0; t < 120 && placed < 34; t++)
                        {
                            float x = rng.Range(ix0 + 3, ix0 + inner - 3), z = rng.Range(iz0 + 3, iz0 + inner - 3);
                            if (Math.Abs(x - b.cx) < 4 || Math.Abs(z - b.cz) < 4) continue;
                            if (b.hasPond && MathUtil.Dist(x, z, b.pond.x, b.pond.z) < b.pond.r + 3) continue;
                            if (city.trees.Any(tr => Math.Abs(tr.x - x) < 6 && Math.Abs(tr.z - z) < 6)) continue;
                            AddTree(x, z, rng.Range(1f, 1.6f));
                            placed++;
                        }
                        foreach (var (dx, dz, rot) in new[] { (-8f, 6f, 0f), (8f, -6f, MathUtil.PI), (6f, 8f, MathUtil.PI / 2), (-6f, -8f, -MathUtil.PI / 2) })
                            city.props.Add(new Prop { x = b.cx + dx, z = b.cz + dz, rot = rot, kind = PropKind.Bench });
                        break;
                    }
                }
            }

            // Street furniture along sidewalks.
            foreach (var b in city.blocks)
            {
                var edges = new[]
                {
                    (ax: b.x0, az: b.z0, bx: b.x1, bz: b.z0, nx: 0f, nz: -1f),
                    (ax: b.x0, az: b.z1, bx: b.x1, bz: b.z1, nx: 0f, nz: 1f),
                    (ax: b.x0, az: b.z0, bx: b.x0, bz: b.z1, nx: -1f, nz: 0f),
                    (ax: b.x1, az: b.z0, bx: b.x1, bz: b.z1, nx: 1f, nz: 0f),
                };
                foreach (var e in edges)
                {
                    float len = MathUtil.Dist(e.ax, e.az, e.bx, e.bz);
                    float dx = (e.bx - e.ax) / len, dz = (e.bz - e.az) / len;
                    for (float s = 15; s < len - 10; s += 32)
                    {
                        float x = e.ax + dx * s - e.nx * 0.8f, z = e.az + dz * s - e.nz * 0.8f;
                        city.props.Add(new Prop { x = x, z = z, rot = (float)Math.Atan2(e.nx, e.nz), kind = PropKind.Lamp });
                        city.circles.Add(new Circle { x = x, z = z, r = 0.18f });
                    }
                }
                int corner = rng.Int(0, 3);
                float hx = corner % 2 == 0 ? b.x0 + 6 : b.x1 - 6;
                float hz = corner < 2 ? b.z0 + 1.2f : b.z1 - 1.2f;
                city.props.Add(new Prop { x = hx, z = hz, kind = PropKind.Hydrant });
                city.circles.Add(new Circle { x = hx, z = hz, r = 0.25f });
            }

            // Trees around the outskirts.
            for (int t = 0; t < 260; t++)
            {
                int side = rng.Int(0, 2);
                float along = rng.Range(WORLD_MIN_X + 5, WORLD_MAX_X - 5);
                float depth = rng.Range(12, 62);
                if (side == 0) AddTree(along, CITY_MAX + depth, rng.Range(1.1f, 1.8f));
                else if (side == 1) AddTree(CITY_MIN - depth, rng.Range(WATER_Z + 5, WORLD_MAX_Z - 5), rng.Range(1.1f, 1.8f));
                else AddTree(CITY_MAX + depth, rng.Range(WATER_Z + 5, WORLD_MAX_Z - 5), rng.Range(1.1f, 1.8f));
            }

            // World boundary walls (invisible).
            const float wallH = 50;
            city.colliders.Add(new AABB { minX = WORLD_MIN_X - 10, maxX = WORLD_MIN_X, minZ = WATER_Z - 50, maxZ = WORLD_MAX_Z + 10, height = wallH });
            city.colliders.Add(new AABB { minX = WORLD_MAX_X, maxX = WORLD_MAX_X + 10, minZ = WATER_Z - 50, maxZ = WORLD_MAX_Z + 10, height = wallH });
            city.colliders.Add(new AABB { minX = WORLD_MIN_X, maxX = WORLD_MAX_X, minZ = WORLD_MAX_Z, maxZ = WORLD_MAX_Z + 10, height = wallH });
            city.colliders.Add(new AABB { minX = WORLD_MIN_X, maxX = WORLD_MAX_X, minZ = WATER_Z - 10, maxZ = WATER_Z + 0.5f, height = 1.2f });

            for (int j = 0; j <= GRID; j++)
            for (int i = 0; i <= GRID; i++)
            {
                var n = new RoadNode { id = NodeId(i, j), i = i, j = j, x = RoadPos(i), z = RoadPos(j) };
                if (i > 0) n.neighbors.Add(NodeId(i - 1, j));
                if (i < GRID) n.neighbors.Add(NodeId(i + 1, j));
                if (j > 0) n.neighbors.Add(NodeId(i, j - 1));
                if (j < GRID) n.neighbors.Add(NodeId(i, j + 1));
                city.nodes.Add(n);
            }

            city.streetNamesX = StreetsX.Select(s => s + " Street").ToArray();
            city.streetNamesZ = StreetsZ.Select(s => s + " Avenue").ToArray();
            city.decor = GenerateDecor(seed, city);
            return city;
        }

        /// <summary>Decorative props with a separate RNG so the main layout is unaffected; colliders are only appended.</summary>
        static List<Decor> GenerateDecor(int seed, City city)
        {
            var rng = new Rng(seed * 31 + 7);
            var decor = new List<Decor>();
            foreach (var b in city.blocks)
            {
                if (b.hasSpecial || (b.district != District.Downtown && b.district != District.Commercial)) continue;
                var edges = new[]
                {
                    (ax: b.x0, az: b.z0, bx: b.x1, bz: b.z0, nx: 0f, nz: -1f),
                    (ax: b.x0, az: b.z1, bx: b.x1, bz: b.z1, nx: 0f, nz: 1f),
                    (ax: b.x0, az: b.z0, bx: b.x0, bz: b.z1, nx: -1f, nz: 0f),
                    (ax: b.x1, az: b.z0, bx: b.x1, bz: b.z1, nx: 1f, nz: 0f),
                };
                foreach (var e in edges)
                {
                    float len = MathUtil.Dist(e.ax, e.az, e.bx, e.bz);
                    float dx = (e.bx - e.ax) / len, dz = (e.bz - e.az) / len;
                    float rot = (float)Math.Atan2(e.nx, e.nz);
                    (float x, float z) At(float s, float inset) => (e.ax + dx * s - e.nx * inset, e.az + dz * s - e.nz * inset);
                    if (rng.Chance(0.75))
                    {
                        var p = At(31, 0.75f);
                        decor.Add(new Decor { kind = DecorKind.Bin, x = p.x, z = p.z, rot = rot });
                        city.circles.Add(new Circle { x = p.x, z = p.z, r = 0.32f });
                    }
                    if (b.district == District.Commercial || rng.Chance(0.5))
                    {
                        var p = At(95, 0.9f);
                        decor.Add(new Decor { kind = DecorKind.Planter, x = p.x, z = p.z, rot = rot });
                        city.circles.Add(new Circle { x = p.x, z = p.z, r = 0.6f });
                    }
                }
            }

            float center = (GRID - 1) / 2f;
            var parkBlocks = city.blocks.Where(b => b.district == District.Park)
                .OrderBy(b => Math.Sqrt((b.i - center) * (b.i - center) + (b.j - center) * (b.j - center))).ToList();
            var fountain = parkBlocks.FirstOrDefault(b => !b.hasPond || MathUtil.Dist(b.pond.x, b.pond.z, b.cx, b.cz) > b.pond.r + 6);
            if (fountain != null)
            {
                decor.Add(new Decor { kind = DecorKind.Fountain, x = fountain.cx, z = fountain.cz });
                city.circles.Add(new Circle { x = fountain.cx, z = fountain.cz, r = 3.3f });
            }

            bool placedPlayground = false;
            foreach (var b in parkBlocks)
            {
                if (placedPlayground) break;
                if (b == fountain) continue;
                foreach (var (qx, qz) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) })
                {
                    if (placedPlayground) break;
                    foreach (var off in new[] { 20f, 28f, 14f })
                    {
                        float x = b.cx + qx * off, z = b.cz + qz * off;
                        bool Clear(float px, float pz, float r) => Math.Abs(px - x) > 6 + r + 1 || Math.Abs(pz - z) > 4.5f + r + 1;
                        if (!city.trees.All(t => Clear(t.x, t.z, 0.6f * t.s * 2))) continue;
                        if (b.hasPond && !Clear(b.pond.x, b.pond.z, b.pond.r)) continue;
                        float rot = qx > 0 ? 0 : MathUtil.PI;
                        decor.Add(new Decor { kind = DecorKind.Playground, x = x, z = z, rot = rot });
                        float s = (float)Math.Cos(rot);
                        foreach (var px in new[] { -5.2f, -0.8f })
                        foreach (var pz in new[] { -1.4f, 1.4f })
                            city.circles.Add(new Circle { x = x + px * s, z = z + pz * s, r = 0.2f });
                        city.colliders.Add(new AABB { minX = x + Math.Min(1.6f * s, 4.4f * s), maxX = x + Math.Max(1.6f * s, 4.4f * s), minZ = z - 0.8f, maxZ = z + 0.8f, height = 2.6f });
                        placedPlayground = true;
                        break;
                    }
                }
            }

            var harbor = city.blocks.Where(b => b.district == District.Harbor).ToList();
            if (harbor.Count > 0)
            {
                float minX = harbor.Min(b => b.x0) + 30, maxX = harbor.Max(b => b.x1) - 30;
                const int n = 3;
                for (int k = 0; k < n; k++)
                {
                    float x = minX + (maxX - minX) * (k + 0.5f) / n + rng.Range(-20, 20);
                    decor.Add(new Decor { kind = DecorKind.Crane, x = x, z = WATER_Z + 12 });
                    foreach (var lx in new[] { -7f, 7f })
                    foreach (var lz in new[] { -9.5f, 9.5f })
                    {
                        float cx = x + lx, cz = WATER_Z + 12 + lz;
                        city.colliders.Add(new AABB { minX = cx - 0.7f, maxX = cx + 0.7f, minZ = cz - 0.7f, maxZ = cz + 0.7f, height = 40 });
                    }
                }
            }
            return decor;
        }

        /// <summary>Human-friendly location like "Maple Street &amp; 4th Avenue".</summary>
        public static string DescribeLocation(City city, float x, float z)
        {
            int i = Math.Max(0, Math.Min(GRID, (int)Math.Round((x + HALF) / CELL, MidpointRounding.AwayFromZero)));
            int j = Math.Max(0, Math.Min(GRID, (int)Math.Round((z + HALF) / CELL, MidpointRounding.AwayFromZero)));
            return $"{city.streetNamesX[j]} & {city.streetNamesZ[i]}";
        }

        public static Block BlockAt(City city, float x, float z)
        {
            int i = (int)Math.Floor((x + HALF) / CELL), j = (int)Math.Floor((z + HALF) / CELL);
            if (i < 0 || j < 0 || i >= GRID || j >= GRID) return null;
            var b = city.blocks[j * GRID + i];
            return x < b.x0 || x > b.x1 || z < b.z0 || z > b.z1 ? null : b;
        }

        public static bool IsOnRoad(float x, float z)
        {
            if (x < CITY_MIN || x > CITY_MAX || z < CITY_MIN || z > CITY_MAX) return false;
            float fx = (((x + HALF + ROAD_W / 2) % CELL) + CELL) % CELL;
            float fz = (((z + HALF + ROAD_W / 2) % CELL) + CELL) % CELL;
            return fx < ROAD_W || fz < ROAD_W;
        }
    }
}
