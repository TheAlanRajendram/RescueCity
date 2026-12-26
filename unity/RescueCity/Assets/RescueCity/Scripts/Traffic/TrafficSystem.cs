using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;
using QualityLevel = RescueCity.Contracts.QualityLevel;

namespace RescueCity.Traffic
{
    /// <summary>
    /// Civilian traffic, parked cars, fleeing suspects and pulled-over speeders.
    /// Talks purely through IWorldQuery, IVehicleFactory, IPlayer, and optional IPedestrianQuery.
    /// </summary>
    public sealed class TrafficSystem : MonoBehaviour, ITrafficService
    {
        sealed class Agent
        {
            public IVehicle vehicle;
            public TrafficMode mode;
            public int from, to, next;
            public List<Vec2> path;
            public int pathIndex;
            public float cruise;
            public float yieldTimer;
            public float stuck;
            public float pullTimer;
            public Vec2 pullTarget;
            public bool isParkedProp;
        }

        static readonly VehicleModel[] CivilianPool =
        {
            VehicleModel.Sedan, VehicleModel.Sedan, VehicleModel.Hatch, VehicleModel.Hatch,
            VehicleModel.Van, VehicleModel.Pickup, VehicleModel.Bus,
        };

        static readonly Color[] PaintPalette =
        {
            new Color(0.85f, 0.87f, 0.89f), new Color(0.16f, 0.18f, 0.21f),
            new Color(0.72f, 0.12f, 0.14f), new Color(0.14f, 0.34f, 0.65f),
            new Color(0.92f, 0.74f, 0.18f), new Color(0.18f, 0.56f, 0.32f),
            new Color(0.48f, 0.53f, 0.58f), new Color(0.90f, 0.44f, 0.12f),
            new Color(0.43f, 0.26f, 0.62f), new Color(0.55f, 0.78f, 0.88f),
        };

        readonly List<Agent> _agents = new List<Agent>();
        readonly List<IVehicle> _vehicles = new List<IVehicle>();
        readonly Dictionary<IVehicle, Agent> _byVehicle = new Dictionary<IVehicle, Agent>();
        readonly Rng _rng = new Rng(4242);

        public int maxMovingCars = 26;
        public int maxParkedCars = 8;
        public float spawnRadius = 240f;
        public float despawnRadius = 320f;
        float _spawnTimer;

        public IReadOnlyList<IVehicle> Vehicles => _vehicles;
        public bool Enabled { get; set; } = true;

        void Update()
        {
            if (!Enabled) return;
            if (!GameServices.TryGet<IWorldQuery>(out var world)) return;
            if (!GameServices.TryGet<IVehicleFactory>(out var factory)) return;
            if (GameServices.TryGet<IGameState>(out var gs) && gs.Mode != GameMode.Play) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 focus = FocusPoint(out IVehicle playerVeh, out Vector3 camFwd);
            ApplyDensityFromSettings();

            // Clean up destroyed or far-away non-persistent vehicles.
            for (int i = _agents.Count - 1; i >= 0; i--)
            {
                var a = _agents[i];
                if (a.vehicle == null || !a.vehicle.Transform)
                {
                    RemoveAt(i, factory, false);
                    continue;
                }
                if (a.vehicle.Persistent || a.vehicle.Driver == DriverKind.Player) continue;
                var p = a.vehicle.Transform.position;
                if (MathUtil.Dist2(p.x, p.z, focus.x, focus.z) > despawnRadius * despawnRadius)
                    RemoveAt(i, factory, true);
            }

            // Spawn gradually so frames stay smooth.
            _spawnTimer -= dt;
            if (_spawnTimer <= 0f)
            {
                _spawnTimer = 0.25f;
                int moving = 0, parked = 0;
                for (int i = 0; i < _agents.Count; i++)
                {
                    if (_agents[i].isParkedProp) parked++;
                    else if (!_agents[i].vehicle.Persistent) moving++;
                }
                if (moving < maxMovingCars)
                {
                    var edge = RandomEdgeNear(world.City, focus.x, focus.z, 65f, spawnRadius, camFwd);
                    if (edge.HasValue)
                        SpawnAgent(world.City, factory, edge.Value.from, edge.Value.to, _rng.Range(0.15f, 0.85f), TrafficMode.Normal, PickModel(), _rng.Pick(PaintPalette), false, false);
                }
                else if (parked < maxParkedCars)
                {
                    var edge = RandomEdgeNear(world.City, focus.x, focus.z, 55f, spawnRadius * 0.85f, camFwd);
                    if (edge.HasValue)
                        SpawnParkedOnEdge(world.City, factory, edge.Value.from, edge.Value.to);
                }
            }

            GameServices.TryGet<IPedestrianQuery>(out var peds);

            for (int i = 0; i < _agents.Count; i++)
            {
                var a = _agents[i];
                if (a.vehicle == null || !a.vehicle.Transform) continue;
                if (a.vehicle.Driver != DriverKind.AI) continue;
                Drive(a, world, playerVeh, focus, peds, dt);
            }
        }

        void ApplyDensityFromSettings()
        {
            if (!GameServices.TryGet<ISettingsService>(out var settings)) return;
            switch (settings.Current.quality)
            {
                case QualityLevel.Low: maxMovingCars = 14; maxParkedCars = 4; break;
                case QualityLevel.Medium: maxMovingCars = 22; maxParkedCars = 6; break;
                case QualityLevel.High: maxMovingCars = 28; maxParkedCars = 10; break;
                case QualityLevel.Ultra: maxMovingCars = 36; maxParkedCars = 14; break;
            }
        }

        Vector3 FocusPoint(out IVehicle playerVeh, out Vector3 camFwd)
        {
            playerVeh = null;
            var cam = Camera.main;
            camFwd = cam ? cam.transform.forward : Vector3.forward;
            camFwd.y = 0f;
            if (camFwd.sqrMagnitude > 0.001f) camFwd.Normalize();
            if (GameServices.TryGet<IPlayer>(out var p))
            {
                playerVeh = p.InVehicle ? p.Vehicle : null;
                return p.Position;
            }
            return cam ? cam.transform.position : Vector3.zero;
        }

        VehicleModel PickModel()
        {
            var m = _rng.Pick(CivilianPool);
            // Keep buses uncommon.
            if (m == VehicleModel.Bus && _rng.Chance(0.65)) return VehicleModel.Sedan;
            return m;
        }

        (int from, int to)? RandomEdgeNear(City city, float x, float z, float minD, float maxD, Vector3 avoidFwd)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                var n = _rng.Pick(city.nodes);
                int to = _rng.Pick(n.neighbors);
                var m = city.nodes[to];
                float mx = (n.x + m.x) * 0.5f, mz = (n.z + m.z) * 0.5f;
                float d = MathUtil.Dist(mx, mz, x, z);
                if (d < minD || d > maxD) continue;
                if (d < 150f && avoidFwd.sqrMagnitude > 0.01f)
                {
                    float dot = ((mx - x) * avoidFwd.x + (mz - z) * avoidFwd.z) / d;
                    if (dot > 0.25f) continue;
                }
                if (TooCloseToAny(mx, mz, 22f)) continue;
                return (n.id, to);
            }
            return null;
        }

        bool TooCloseToAny(float x, float z, float minDist)
        {
            float r2 = minDist * minDist;
            for (int i = 0; i < _vehicles.Count; i++)
            {
                var v = _vehicles[i];
                if (v == null || !v.Transform) continue;
                var p = v.Transform.position;
                if (MathUtil.Dist2(p.x, p.z, x, z) < r2) return true;
            }
            return false;
        }

        int ChooseNext(City city, int from, int to, TrafficMode mode, Vector3 playerPos)
        {
            var options = city.nodes[to].neighbors;
            var candidates = new List<int>(options.Count);
            for (int i = 0; i < options.Count; i++)
                if (options[i] != from) candidates.Add(options[i]);
            if (candidates.Count == 0) return from;

            if (mode == TrafficMode.Flee)
            {
                int best = candidates[0];
                float bestScore = float.NegativeInfinity;
                foreach (var o in candidates)
                {
                    var n = city.nodes[o];
                    float score = MathUtil.Dist(n.x, n.z, playerPos.x, playerPos.z) + _rng.Range(0f, 140f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = o;
                    }
                }
                return best;
            }

            var a = city.nodes[from];
            var b = city.nodes[to];
            foreach (var o in candidates)
            {
                var c = city.nodes[o];
                if (Mathf.Sign(c.x - b.x) == Mathf.Sign(b.x - a.x) && Mathf.Sign(c.z - b.z) == Mathf.Sign(b.z - a.z) && _rng.Chance(0.5))
                    return o;
            }
            return _rng.Pick(candidates);
        }

        Agent SpawnAgent(City city, IVehicleFactory factory, int from, int to, float t, TrafficMode mode, VehicleModel model, Color paint, bool persistent, bool parkedProp)
        {
            var lane = TrafficMath.ComputeLane(city.nodes, from, to);
            float x = lane.start.x + (lane.end.x - lane.start.x) * t;
            float z = lane.start.z + (lane.end.z - lane.start.z) * t;
            float heading = Mathf.Atan2(lane.dx, lane.dz);
            var v = factory.Spawn(model, new Vector3(x, 0.05f, z), heading, paint);
            v.Driver = DriverKind.AI;
            v.Persistent = persistent;
            int next = ChooseNext(city, from, to, mode, Vector3.zero);
            var agent = new Agent
            {
                vehicle = v,
                mode = mode,
                from = from,
                to = to,
                next = next,
                path = TrafficMath.BuildPath(city.nodes, from, to, next),
                cruise = mode == TrafficMode.Flee ? 26f : model == VehicleModel.Bus ? 9.5f : _rng.Range(10.5f, 13.8f),
                isParkedProp = parkedProp,
            };
            _agents.Add(agent);
            _vehicles.Add(v);
            _byVehicle[v] = agent;
            return agent;
        }

        void SpawnParkedOnEdge(City city, IVehicleFactory factory, int from, int to)
        {
            var lane = TrafficMath.ComputeLane(city.nodes, from, to);
            float t = _rng.Range(0.28f, 0.72f);
            float rx = lane.dz, rz = -lane.dx;
            // Park tight against the right curb (slightly out of the active lane).
            float x = lane.start.x + (lane.end.x - lane.start.x) * t + rx * 2.3f;
            float z = lane.start.z + (lane.end.z - lane.start.z) * t + rz * 2.3f;
            if (TooCloseToAny(x, z, 14f)) return;
            var model = _rng.Pick(new[] { VehicleModel.Sedan, VehicleModel.Hatch, VehicleModel.Pickup, VehicleModel.Van });
            var v = factory.Spawn(model, new Vector3(x, 0.05f, z), Mathf.Atan2(lane.dx, lane.dz), _rng.Pick(PaintPalette));
            v.Driver = DriverKind.None;
            v.Controls = VehicleControls.Parked;
            var agent = new Agent { vehicle = v, mode = TrafficMode.Parked, from = from, to = to, isParkedProp = true };
            _agents.Add(agent);
            _vehicles.Add(v);
            _byVehicle[v] = agent;
        }

        void RemoveAt(int i, IVehicleFactory factory, bool despawn)
        {
            var a = _agents[i];
            _agents.RemoveAt(i);
            if (a.vehicle != null)
            {
                _vehicles.Remove(a.vehicle);
                _byVehicle.Remove(a.vehicle);
                if (despawn) factory.Despawn(a.vehicle);
            }
        }

        void Drive(Agent a, IWorldQuery world, IVehicle playerVeh, Vector3 playerPos, IPedestrianQuery peds, float dt)
        {
            var v = a.vehicle;
            if (a.mode == TrafficMode.Parked || a.mode == TrafficMode.Surrendered)
            {
                v.Controls = VehicleControls.Parked;
                return;
            }

            var tr = v.Transform;
            Vector3 pos = tr.position;
            Vector3 fwd = tr.forward;
            float fx = fwd.x, fz = fwd.z;
            float speed = v.ForwardSpeed;

            // Advance path index.
            while (a.pathIndex < a.path.Count - 1)
            {
                var p = a.path[a.pathIndex + 1];
                var prev = a.path[a.pathIndex];
                float sx = p.x - prev.x, sz = p.z - prev.z;
                float t = ((pos.x - prev.x) * sx + (pos.z - prev.z) * sz) / Mathf.Max(sx * sx + sz * sz, 0.001f);
                if (t >= 1f || MathUtil.Dist2(pos.x, pos.z, p.x, p.z) < 4f) a.pathIndex++;
                else break;
            }
            if (a.pathIndex >= a.path.Count - 1)
            {
                a.from = a.to;
                a.to = a.next;
                a.next = ChooseNext(world.City, a.from, a.to, a.mode, playerPos);
                a.path = TrafficMath.BuildPath(world.City.nodes, a.from, a.to, a.next);
                a.pathIndex = 0;
            }

            var target = TrafficMath.Lookahead(a.path, a.pathIndex, pos.x, pos.z, 5f + Mathf.Abs(speed) * 0.45f);
            float desired = v.Tag == "speeder" && a.mode == TrafficMode.Normal ? 21f : a.cruise;

            // Pull over when an emergency vehicle with siren approaches from behind.
            if (a.mode == TrafficMode.Normal && playerVeh != null && playerVeh.SirenOn && v.Tag != "speeder")
            {
                float dx = playerVeh.Transform.position.x - pos.x;
                float dz = playerVeh.Transform.position.z - pos.z;
                if (dx * dx + dz * dz < 45f * 45f && dx * fx + dz * fz < 4f) a.yieldTimer = 2.5f;
            }
            if (a.yieldTimer > 0f && a.mode == TrafficMode.Normal)
            {
                a.yieldTimer -= dt;
                target = new Vec2(target.x + fz * 2.6f, target.z - fx * 2.6f);
                desired = Mathf.Min(desired, 2.5f);
            }

            if (a.mode == TrafficMode.PullOver)
            {
                a.pullTimer += dt;
                target = a.pullTarget;
                float d = MathUtil.Dist(target.x, target.z, pos.x, pos.z);
                bool passed = (target.x - pos.x) * fx + (target.z - pos.z) * fz < 0.5f;
                desired = Mathf.Min(6f, d * 0.5f);
                if (d < 4f || passed || a.pullTimer > 7f)
                {
                    v.Controls = VehicleControls.Parked;
                    return;
                }
            }

            // Obey traffic lights in Normal mode.
            if (a.mode == TrafficMode.Normal && a.pathIndex == 0)
            {
                var lane = TrafficMath.ComputeLane(world.City.nodes, a.from, a.to);
                float distToEnd = (lane.end.x - pos.x) * lane.dx + (lane.end.z - pos.z) * lane.dz;
                var sig = world.Signal(lane.eastWest ? SignalAxis.EastWest : SignalAxis.NorthSouth);
                if (sig != SignalColor.Green && distToEnd > 1.5f && !(sig == SignalColor.Yellow && distToEnd < 10f))
                    desired = Mathf.Min(desired, Mathf.Sqrt(Mathf.Max(0f, distToEnd - 1.5f) * 8f));
            }

            if (a.mode == TrafficMode.Flee)
            {
                desired = a.cruise * (0.45f + 0.55f * v.TireHealth);
                if (a.pathIndex >= 1 && a.pathIndex < a.path.Count - 2) desired = Mathf.Min(desired, 12f);
            }

            // Car following (including the player's vehicle and parked cars).
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < _vehicles.Count; i++)
            {
                var o = _vehicles[i];
                if (o == v || !o.Transform) continue;
                CheckAhead(pos, fx, fz, v.Length, o.Transform.position, o.Length, ref nearest);
            }
            if (playerVeh != null && playerVeh != v && playerVeh.Transform)
                CheckAhead(pos, fx, fz, v.Length, playerVeh.Transform.position, playerVeh.Length, ref nearest);
            if (nearest < float.PositiveInfinity)
            {
                if (a.mode != TrafficMode.Flee) desired = Mathf.Min(desired, Mathf.Max(0f, (nearest - 2.8f) * 0.9f));
                else if (nearest < 6f) desired = Mathf.Min(desired, 8f);
            }

            // Stop for pedestrians crossing directly in front.
            if (peds != null && a.mode != TrafficMode.Flee && peds.AnyAhead(pos, fwd, 14f, v.Width * 0.65f))
                desired = 0f;

            float steer = TrafficMath.ComputeSteer(pos.x, pos.z, fx, fz, target.x, target.z);
            float err = desired - speed;
            var controls = new VehicleControls
            {
                throttle = Mathf.Clamp01(err * 0.4f),
                brake = Mathf.Clamp01(-err * 0.35f) + (desired < 0.3f && speed < 1f ? 0.6f : 0f),
                steer = steer,
                handbrake = desired < 0.2f && Mathf.Abs(speed) < 0.6f,
            };

            // Unstick if blocked for >3 seconds while trying to drive.
            if (Mathf.Abs(speed) < 0.4f && desired > 3f) a.stuck += dt;
            else a.stuck = Mathf.Max(0f, a.stuck - dt);
            if (a.stuck > 3f)
            {
                controls = new VehicleControls { brake = 1f, steer = -steer };
                if (a.stuck > 4.5f) a.stuck = 0f;
            }
            v.Controls = controls;
        }

        static void CheckAhead(Vector3 pos, float fx, float fz, float myLen, Vector3 otherPos, float otherLen, ref float nearest)
        {
            float dx = otherPos.x - pos.x;
            float dz = otherPos.z - pos.z;
            float ahead = dx * fx + dz * fz;
            if (ahead <= 0f || ahead > 30f) return;
            float lateral = Mathf.Abs(dx * fz - dz * fx);
            if (lateral > 2.4f) return;
            float gap = ahead - (myLen + otherLen) * 0.5f;
            if (gap < nearest) nearest = gap;
        }

        // ---------------- ITrafficService API for missions ----------------

        public IVehicle SpawnSpecial(Vector3 near, float minDist, float maxDist, TrafficMode mode, VehicleModel model = VehicleModel.Sedan, Color? paint = null)
        {
            if (!GameServices.TryGet<IWorldQuery>(out var world) || !GameServices.TryGet<IVehicleFactory>(out var factory))
                return null;
            var edge = RandomEdgeNear(world.City, near.x, near.z, minDist, maxDist, Vector3.zero)
                       ?? RandomEdgeNear(world.City, near.x, near.z, 30f, 600f, Vector3.zero);
            if (!edge.HasValue) return null;
            var a = SpawnAgent(world.City, factory, edge.Value.from, edge.Value.to, 0.5f, mode, model, paint ?? new Color(0.84f, 0.18f, 0.13f), true, false);
            return a.vehicle;
        }

        public void SetMode(IVehicle vehicle, TrafficMode mode)
        {
            if (vehicle == null || !_byVehicle.TryGetValue(vehicle, out var a)) return;
            a.mode = mode;
            if (mode == TrafficMode.Flee) a.cruise = 26f;
        }

        public TrafficMode GetMode(IVehicle vehicle) =>
            vehicle != null && _byVehicle.TryGetValue(vehicle, out var a) ? a.mode : TrafficMode.Normal;

        public void PullOver(IVehicle vehicle)
        {
            if (vehicle == null || !_byVehicle.TryGetValue(vehicle, out var a)) return;
            var pos = vehicle.Transform.position;
            var fwd = vehicle.Transform.forward;
            a.mode = TrafficMode.PullOver;
            a.pullTimer = 0f;
            a.pullTarget = new Vec2(pos.x + fwd.x * 16f + fwd.z * 2.8f, pos.z + fwd.z * 16f - fwd.x * 2.8f);
        }

        public void Release(IVehicle vehicle)
        {
            if (vehicle == null || !_byVehicle.TryGetValue(vehicle, out var a)) return;
            vehicle.Persistent = false;
            vehicle.Tag = "";
            if (a.mode != TrafficMode.Parked) a.mode = TrafficMode.Normal;
        }

        public Vector3 PredictAhead(IVehicle vehicle, float distanceMeters)
        {
            if (vehicle == null || !vehicle.Transform) return Vector3.zero;
            var pos = vehicle.Transform.position;
            if (!_byVehicle.TryGetValue(vehicle, out var a) || a.path == null || a.path.Count == 0)
                return pos + vehicle.Transform.forward * distanceMeters;
            var p = TrafficMath.Lookahead(a.path, a.pathIndex, pos.x, pos.z, distanceMeters);
            return new Vector3(p.x, pos.y, p.z);
        }

        void OnDestroy()
        {
            if (GameServices.TryGet<ITrafficService>(out var cur) && ReferenceEquals(cur, this))
                GameServices.Unregister<ITrafficService>(this);
        }
    }

    public sealed class TrafficInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public TrafficInstaller() { }

        public int Order => 300;

        public void Install(GameContext context)
        {
            var go = new GameObject("TrafficSystem");
            go.transform.SetParent(context.Root, false);
            var sys = go.AddComponent<TrafficSystem>();
            GameServices.Register<ITrafficService>(sys);
        }
    }
}
