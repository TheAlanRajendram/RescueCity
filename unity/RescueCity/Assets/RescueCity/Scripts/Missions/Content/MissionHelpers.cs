using System;
using System.Threading.Tasks;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.Missions.Content
{
    /// <summary>Shared step builders, NPC spawner, and spot pickers for police/fire/medic/story missions.</summary>
    public static class MissionHelpers
    {
        public static string VehicleName(Role r) => r == Role.Police ? "police car" : r == Role.Fire ? "fire truck" : "ambulance";
        public static Color RoleColor(Role r) => r == Role.Police ? new Color(0.18f, 0.42f, 1f) : r == Role.Fire ? new Color(1f, 0.29f, 0.17f) : new Color(0.09f, 0.76f, 0.49f);

        public static string Where(Vector3 pos) =>
            GameServices.TryGet<IWorldQuery>(out var w) ? CityGen.DescribeLocation(w.City, pos.x, pos.z) : "downtown";

        public static GameObject SpawnNpc(MissionScope scope, Vector3 pos, float heading, bool child = false, Color? shirt = null, int variant = 0)
        {
            string key = child ? CatalogKeys.CharacterChild : CatalogKeys.CharacterAdult;
            var go = PrefabCatalog.Instance.Instantiate(key, pos, WorldMath.HeadingToRotation(heading), null, variant);
            if (!go)
            {
                go = new GameObject(child ? "MissionNpc_Child" : "MissionNpc");
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.transform.SetParent(go.transform, false);
                body.transform.localPosition = new Vector3(0f, child ? 0.6f : 0.9f, 0f);
                body.transform.localScale = child ? new Vector3(0.38f, 0.5f, 0.38f) : new Vector3(0.48f, 0.72f, 0.48f);
                var r = body.GetComponent<Renderer>();
                if (r) r.material.color = shirt ?? new Color(0.9f, 0.42f, 0.24f);
                go.transform.SetPositionAndRotation(pos, WorldMath.HeadingToRotation(heading));
            }
            else if (child && go.transform.localScale.y > 0.85f)
            {
                go.transform.localScale *= 0.72f;
            }
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(col);
            var anim = go.GetComponentInChildren<Animator>();
            if (anim) anim.applyRootMotion = false;
            scope.Add(() => { if (go) UnityEngine.Object.Destroy(go); });
            return go;
        }

        public static void SetNpcWave(GameObject go)
        {
            var anim = go ? go.GetComponentInChildren<Animator>() : null;
            if (!anim) return;
            foreach (var p in anim.parameters)
                if (p.name == "Wave") { anim.SetTrigger("Wave"); break; }
        }

        public static void SetNpcSpeed(GameObject go, float speed)
        {
            var anim = go ? go.GetComponentInChildren<Animator>() : null;
            if (!anim) return;
            foreach (var p in anim.parameters)
                if (p.name == "Speed") { anim.SetFloat("Speed", speed); break; }
        }

        public static (Vector3 pos, Vector3 normal, Block block) PickSidewalkSpot(Rng rng, float minD, float maxD, Func<Block, bool> filter = null)
        {
            var world = GameServices.Get<IWorldQuery>();
            var playerPos = GameServices.TryGet<IPlayer>(out var pl) ? pl.Position : Vector3.zero;
            for (int i = 0; i < 100; i++)
            {
                var b = rng.Pick(world.City.blocks);
                if (filter != null && !filter(b)) continue;
                int side = rng.Int(0, 3);
                float t = rng.Range(0.25f, 0.75f);
                Vector3 p, n;
                switch (side)
                {
                    case 0: p = new Vector3(Mathf.Lerp(b.x0, b.x1, t), 0.16f, b.z0 + 1.4f); n = new Vector3(0, 0, -1); break;
                    case 1: p = new Vector3(Mathf.Lerp(b.x0, b.x1, t), 0.16f, b.z1 - 1.4f); n = new Vector3(0, 0, 1); break;
                    case 2: p = new Vector3(b.x0 + 1.4f, 0.16f, Mathf.Lerp(b.z0, b.z1, t)); n = new Vector3(-1, 0, 0); break;
                    default: p = new Vector3(b.x1 - 1.4f, 0.16f, Mathf.Lerp(b.z0, b.z1, t)); n = new Vector3(1, 0, 0); break;
                }
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(playerPos.x, playerPos.z));
                if (d < minD || d > maxD) continue;
                return (p, n, b);
            }
            var fallback = world.City.blocks[0];
            return (new Vector3(fallback.x0 + 20f, 0.16f, fallback.z0 + 1.4f), new Vector3(0, 0, -1), fallback);
        }

        public static (Vector3 front, Vector3 normal) BuildingFront(City city, Building b)
        {
            var blk = city.blocks[b.block];
            float dx = b.x - blk.cx, dz = b.z - blk.cz;
            if (Mathf.Abs(dx) > Mathf.Abs(dz))
            {
                float sx = dx >= 0 ? 1f : -1f;
                return (new Vector3(b.x + sx * (b.w * 0.5f), 0f, b.z), new Vector3(sx, 0f, 0f));
            }
            float sz = dz >= 0 ? 1f : -1f;
            return (new Vector3(b.x, 0f, b.z + sz * (b.d * 0.5f)), new Vector3(0f, 0f, sz));
        }

        public static MissionStep<MissionRuntime> Instant(string id, Action<MissionRuntime> fn) => new MissionStep<MissionRuntime>(id, "")
        {
            enter = (c, _) => fn?.Invoke(c),
            update = (_, __, ___) => StepResult.Done,
        };

        public static MissionStep<MissionRuntime> GetInVehicle(Role role)
        {
            IMarker mk = null;
            return new MissionStep<MissionRuntime>($"get-{role}")
            {
                objective = _ =>
                {
                    var pl = GameServices.TryGet<IPlayer>(out var p) ? p : null;
                    if (pl != null && pl.InVehicle && (!pl.Vehicle.IsService || pl.Vehicle.ServiceRole != role))
                        return $"Get out and switch to your {VehicleName(role)}!";
                    return $"Get in your {VehicleName(role)}";
                },
                enter = (c, _) =>
                {
                    if (GameServices.TryGet<ICharacterRoster>(out var roster) && roster.ActiveRole != role)
                        roster.SwitchTo(role, true);
                    if (!GameServices.TryGet<IPlayer>(out var pl) || !GameServices.TryGet<IVehicleFactory>(out var vf)) return;
                    if (pl.InVehicle && pl.Vehicle.IsService && pl.Vehicle.ServiceRole == role) return;
                    var v = vf.GetServiceVehicle(role);
                    if (v == null || (!pl.InVehicle && Vector3.Distance(v.Transform.position, pl.Position) > 110f))
                    {
                        var road = RoadGraph.SnapToRoad(pl.Position.x, pl.Position.z);
                        bool vertical = Mathf.Abs(road.z - pl.Position.z) < 0.1f;
                        var spot = vertical
                            ? new Vector3(road.x + 4.4f, 0.15f, road.z + 14f)
                            : new Vector3(road.x + 14f, 0.15f, road.z - 4.4f);
                        float h = vertical ? 0f : Mathf.PI * 0.5f;
                        v = vf.RespawnServiceVehicle(role);
                        v?.Teleport(spot, h);
                        GameEvents.RaiseToast($"A {VehicleName(role)} was brought nearby!", ToastKind.Info);
                    }
                    if (v != null)
                        mk = c.Scope.AddMarker(new MarkerSpec { position = v.Transform.position, follow = v.Transform, color = RoleColor(role), icon = role == Role.Police ? "P" : role == Role.Fire ? "F" : "H", radius = 3f });
                },
                update = (_, __, ___) =>
                {
                    var pl = GameServices.TryGet<IPlayer>(out var p) ? p : null;
                    return pl != null && pl.InVehicle && pl.Vehicle.IsService && pl.Vehicle.ServiceRole == role
                        ? StepResult.Done
                        : StepResult.Continue;
                },
                exit = (_, __) =>
                {
                    if (mk != null && GameServices.TryGet<IMarkerService>(out var ms)) ms.Remove(mk);
                    mk = null;
                },
            };
        }

        public static MissionStep<MissionRuntime> DriveTo(string id, Func<string> text, Vector3 target, float radius, Color color, string icon, Role? requireRole = null, float? timer = null, bool stop = false)
        {
            IMarker mk = null;
            return new MissionStep<MissionRuntime>(id)
            {
                objective = _ =>
                {
                    if (requireRole.HasValue && GameServices.TryGet<IPlayer>(out var pl) && (!pl.InVehicle || !pl.Vehicle.IsService || pl.Vehicle.ServiceRole != requireRole.Value))
                        return $"Get back in your {VehicleName(requireRole.Value)}!";
                    return text();
                },
                enter = (c, r) =>
                {
                    mk = c.Scope.AddMarker(new MarkerSpec { position = target, color = color, icon = icon, radius = Mathf.Min(6f, radius * 0.5f) });
                    if (timer.HasValue) r.StartTimer(timer.Value);
                },
                update = (_, __, ___) =>
                {
                    if (!GameServices.TryGet<IPlayer>(out var pl)) return StepResult.Continue;
                    if (requireRole.HasValue && (!pl.InVehicle || !pl.Vehicle.IsService || pl.Vehicle.ServiceRole != requireRole.Value))
                        return StepResult.Continue;
                    if (Vector2.Distance(new Vector2(pl.Position.x, pl.Position.z), new Vector2(target.x, target.z)) > radius)
                        return StepResult.Continue;
                    if (stop && pl.InVehicle && pl.Vehicle.SpeedKmh > 7f)
                        return StepResult.Continue;
                    return StepResult.Done;
                },
                exit = (_, r) =>
                {
                    if (mk != null && GameServices.TryGet<IMarkerService>(out var ms)) ms.Remove(mk);
                    mk = null;
                    if (timer.HasValue) r.StopTimer();
                },
            };
        }

        public static MissionStep<MissionRuntime> TalkTo(string id, string text, string label, Func<Vector3> who, Func<Task> talk, Color? color = null)
        {
            IMarker mk = null;
            SimpleInteractable inter = null;
            bool talking = false;
            bool done = false;
            return new MissionStep<MissionRuntime>(id)
            {
                objective = _ =>
                {
                    var pl = GameServices.TryGet<IPlayer>(out var p) ? p : null;
                    return pl != null && pl.InVehicle ? $"{text} (press E to get out first)" : text;
                },
                enter = (c, _) =>
                {
                    talking = false;
                    done = false;
                    var p = who();
                    mk = c.Scope.AddMarker(new MarkerSpec { position = p, color = color ?? new Color(1f, 0.77f, 0.19f), icon = "?", radius = 1.5f });
                    inter = new SimpleInteractable(label, who, () =>
                    {
                        talking = true;
                        FireAndForget(RunTalk(talk, () => done = true));
                    }, 3.2f, false, 2, () => !talking && !done);
                    c.Scope.AddInteractable(inter);
                },
                update = (_, __, ___) => done ? StepResult.Done : StepResult.Continue,
                exit = (_, __) =>
                {
                    if (mk != null && GameServices.TryGet<IMarkerService>(out var ms)) ms.Remove(mk);
                    if (inter != null && GameServices.TryGet<IInteractionRegistry>(out var reg)) reg.Unregister(inter);
                },
            };
        }

        public static void FireAndForget(Task task) { }

        static async Task RunTalk(Func<Task> talk, Action onDone)
        {
            try { await talk(); }
            finally { onDone(); }
        }
    }
}
