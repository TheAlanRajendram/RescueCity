using System.Collections.Generic;
using System.Linq;
using RescueCity.Bootstrap;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.Fire;
using RescueCity.World;
using UnityEngine;
using UnityEngine.InputSystem;
using static RescueCity.Missions.Content.MissionHelpers;

namespace RescueCity.Missions.Content
{
    /// <summary>Fire VFX: flickering flames, rising smoke, glowing light, hose line and water spray arc.</summary>
    public sealed class FireEffects : MonoBehaviour
    {
        public FireSim Sim;
        ParticleSystem _fire, _smoke, _water;
        Light _fireLight;
        LineRenderer _hose;
        Material _softMat, _waterMat, _hoseMat;
        Texture2D _dotTex;
        float _fireAcc, _smokeAcc;

        void Awake()
        {
            _dotTex = CreateSoftDot();
            var addTpl = Resources.Load<Material>("RescueCity/Materials/ParticleAdditive");
            var alphaTpl = Resources.Load<Material>("RescueCity/Materials/ParticleAlpha");
            var shader = addTpl || alphaTpl ? null : (Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit"));
            _softMat = MakeParticleMat(addTpl, shader, _dotTex, true);
            _waterMat = MakeParticleMat(alphaTpl, shader, _dotTex, false);

            _fire = MakePs("Flames", _softMat, 800, 0.7f, 2.2f);
            _smoke = MakePs("Smoke", _waterMat, 400, 3.2f, 4.5f);
            _water = MakePs("Water", _waterMat, 600, 0.9f, 0.45f);
            var wMain = _water.main;
            wMain.gravityModifier = 0.85f;
            wMain.simulationSpace = ParticleSystemSimulationSpace.World;
            wMain.startColor = new Color(0.68f, 0.86f, 1f, 0.75f);

            var lightGo = new GameObject("FireLight");
            lightGo.transform.SetParent(transform, false);
            _fireLight = lightGo.AddComponent<Light>();
            _fireLight.type = LightType.Point;
            _fireLight.color = new Color(1f, 0.56f, 0.16f);
            _fireLight.range = 36f;
            _fireLight.intensity = 0f;

            var hoseGo = new GameObject("HoseLine");
            hoseGo.transform.SetParent(transform, false);
            _hose = hoseGo.AddComponent<LineRenderer>();
            _hose.positionCount = 11;
            _hose.startWidth = 0.09f;
            _hose.endWidth = 0.09f;
            var hoseTpl = Resources.Load<Material>("RescueCity/Materials/HoseLine");
            if (hoseTpl)
            {
                _hoseMat = new Material(hoseTpl);
            }
            else
            {
                var litShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
                if (litShader) _hoseMat = new Material(litShader);
            }
            if (_hoseMat)
            {
                if (_hoseMat.HasProperty("_BaseColor")) _hoseMat.SetColor("_BaseColor", new Color(0.92f, 0.85f, 0.62f));
                _hoseMat.color = new Color(0.92f, 0.85f, 0.62f);
                _hose.material = _hoseMat;
            }
            _hose.enabled = false;
        }

        static Texture2D CreateSoftDot()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s * 0.5f, s * 0.5f)) / (s * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static Material MakeParticleMat(Material template, Shader fallbackShader, Texture2D tex, bool additive)
        {
            var m = template ? new Material(template) : fallbackShader ? new Material(fallbackShader) : null;
            if (!m) return null;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return m;
        }

        ParticleSystem MakePs(string name, Material mat, int max, float life, float size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.startLifetime = life;
            main.startSize = size;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var ren = go.GetComponent<ParticleSystemRenderer>();
            ren.material = mat;
            ren.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ren.receiveShadows = false;
            ps.Play();
            return ps;
        }

        public void SetHose(Vector3? from, Vector3 to = default)
        {
            if (!from.HasValue) { _hose.enabled = false; return; }
            _hose.enabled = true;
            float len = Vector3.Distance(from.Value, to);
            float sag = Mathf.Min(2.8f, len * 0.14f);
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f;
                var p = Vector3.Lerp(from.Value, to, t);
                p.y = Mathf.Max(0.22f, p.y - Mathf.Sin(t * Mathf.PI) * sag);
                _hose.SetPosition(i, p);
            }
        }

        public void EmitWater(Vector3 origin, Vector3 dir, float speed)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = origin,
                velocity = dir * speed + Random.insideUnitSphere * 0.9f,
                startSize = Random.Range(0.35f, 0.65f),
                startColor = new Color(0.70f, 0.88f, 1f, 0.8f),
                startLifetime = Random.Range(0.8f, 1.25f),
            };
            _water.Emit(ep, 3);
        }

        void Update()
        {
            if (Sim == null) { _fireLight.intensity = 0f; return; }
            float dt = Time.deltaTime;
            float total = Sim.TotalIntensity();
            if (total <= 0.05f) { _fireLight.intensity = 0f; return; }

            // Compute weighted fire center for the flickering point light.
            Vector3 avg = Vector3.zero;
            for (int i = 0; i < Sim.cells.Count; i++)
            {
                var c = Sim.cells[i];
                if (c.intensity > 0.05f) avg += new Vector3(c.x, c.y, c.z) * c.intensity;
            }
            _fireLight.transform.position = avg / total + Vector3.up * 2f;
            _fireLight.intensity = Mathf.Min(4.5f, total * 0.35f) * (0.85f + Mathf.Sin(Time.time * 22f) * 0.15f);

            _fireAcc += dt * Mathf.Min(180f, total * 18f);
            while (_fireAcc >= 1f)
            {
                _fireAcc -= 1f;
                var c = PickCell(total);
                if (c == null) break;
                _fire.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(c.x + Random.Range(-1f, 1f) + c.nx * 0.3f, c.y + Random.Range(-0.5f, 0.5f), c.z + Random.Range(-1f, 1f) + c.nz * 0.3f),
                    velocity = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(2.4f, 4.2f), Random.Range(-0.5f, 0.5f)),
                    startSize = Random.Range(1.4f, 2.8f) * (0.6f + c.intensity * 0.6f),
                    startColor = Color.Lerp(new Color(1f, 0.25f, 0.05f, 0.85f), new Color(1f, 0.9f, 0.35f, 0.9f), Random.value),
                    startLifetime = Random.Range(0.45f, 0.9f),
                }, 1);
            }

            _smokeAcc += dt * Mathf.Min(35f, total * 3.5f);
            while (_smokeAcc >= 1f)
            {
                _smokeAcc -= 1f;
                var c = PickCell(total);
                if (c == null) break;
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(c.x + Random.Range(-1f, 1f), c.y + 1.4f, c.z + Random.Range(-1f, 1f)),
                    velocity = new Vector3(Random.Range(0.2f, 1.0f), Random.Range(2.2f, 3.8f), Random.Range(-0.4f, 0.6f)),
                    startSize = Random.Range(2.6f, 4.8f),
                    startColor = new Color(0.28f, 0.28f, 0.30f, 0.42f),
                    startLifetime = Random.Range(2.6f, 4.4f),
                }, 1);
            }
        }

        FireCell PickCell(float total)
        {
            float r = Random.value * total;
            for (int i = 0; i < Sim.cells.Count; i++)
            {
                var c = Sim.cells[i];
                r -= c.intensity;
                if (r <= 0f) return c;
            }
            return null;
        }

        void OnDestroy()
        {
            if (_softMat) Destroy(_softMat);
            if (_waterMat) Destroy(_waterMat);
            if (_hoseMat) Destroy(_hoseMat);
            if (_dotTex) Destroy(_dotTex);
        }
    }

    /// <summary>Fire missions: Building Fire (hydrant + hose spray) and Ladder Rescues (cat in tree, people on balcony).</summary>
    public static class FireMissions
    {
        public static Building PickFireBuilding(Rng rng, float minD = 200f, float maxD = 620f)
        {
            var world = GameServices.Get<IWorldQuery>();
            var pl = GameServices.TryGet<IPlayer>(out var p) ? p.Position : Vector3.zero;
            var list = world.City.buildings.FindAll(b => b.flammable && b.h <= 26f &&
                Vector2.Distance(new Vector2(b.x, b.z), new Vector2(pl.x, pl.z)) is float d && d > minD && d < maxD);
            if (list.Count > 0) return rng.Pick(list);
            var any = world.City.buildings.FindAll(b => b.flammable);
            return any.Count > 0 ? rng.Pick(any) : world.City.buildings[0];
        }

        public static List<MissionStep<MissionRuntime>> BuildingFireSteps(Building building, float[] elapsedOut, bool[] neighbourHit)
        {
            var world = GameServices.Get<IWorldQuery>();
            var (front, normal) = BuildingFront(world.City, building);
            var sim = new FireSim(building.id * 13 + 7) { growRate = 0.05f, spreadRate = 0.03f, spreadRadius = 6.5f };
            sim.AddBuilding(building, 2);
            var neighbours = world.City.buildings
                .Where(o => o.id != building.id && o.flammable && MathUtil.Dist(o.x, o.z, building.x, building.z) < Mathf.Max(building.w, building.d) + 18f)
                .Take(2).ToList();
            foreach (var n in neighbours) sim.AddBuilding(n, 2);
            sim.IgniteNear(building.id, front.x, front.z, 4);
            float activeGrow = sim.growRate, activeSpread = sim.spreadRate;
            sim.growRate = 0f;
            sim.spreadRate = 0f;

            Vector3 hydrant = front + normal * 8f;
            float best = float.PositiveInfinity;
            foreach (var pr in world.City.props)
            {
                if (pr.kind != PropKind.Hydrant) continue;
                float d = MathUtil.Dist(pr.x, pr.z, front.x, front.z);
                if (d < best) { best = d; hydrant = new Vector3(pr.x, 0.7f, pr.z); }
            }
            bool useTruck = best > 55f;
            bool connected = false;
            Vector3 hoseAnchor = hydrant;
            FireEffects fx = null;
            InputAction useAction = null;

            return new List<MissionStep<MissionRuntime>>
            {
                Instant("fire-setup", c =>
                {
                    var fxGo = new GameObject("FireEffects");
                    fx = fxGo.AddComponent<FireEffects>();
                    fx.Sim = sim;
                    var asset = Resources.Load<InputActionAsset>("RescueCity/Controls");
                    useAction = asset?.FindActionMap("Gameplay", false)?.FindAction("Use", false);
                    c.Scope.Add(() =>
                    {
                        if (fx) UnityEngine.Object.Destroy(fx.gameObject);
                        if (GameServices.TryGet<IPlayer>(out var pl)) pl.SetLeash(null, 0f);
                        VehicleHudFeeder.Tools = null;
                    });
                }),
                GetInVehicle(Role.Fire),
                DriveTo("drive-fire", () => $"Drive to the fire at {Where(front)}! Use your siren!", front + normal * 10f, 34f, RoleColor(Role.Fire), "F", Role.Fire),
                new MissionStep<MissionRuntime>("connect", useTruck ? "Get out and grab the hose from your fire truck" : "Get out and connect your hose to the red fire hydrant")
                {
                    enter = (c, _) =>
                    {
                        sim.growRate = activeGrow;
                        sim.spreadRate = activeSpread;
                        Vector3 At()
                        {
                            if (!useTruck) return hydrant;
                            var truck = GameServices.Get<IVehicleFactory>().GetServiceVehicle(Role.Fire) as IFireTruck;
                            return truck != null && truck.HoseMount ? truck.HoseMount.position : hydrant;
                        }
                        c.Scope.AddMarker(new MarkerSpec { position = At(), color = new Color(0.28f, 0.64f, 1f), icon = "W", radius = 1.6f });
                        c.Scope.AddInteractable(new SimpleInteractable(useTruck ? "Grab the hose" : "Connect hose to hydrant", At, () =>
                        {
                            connected = true;
                            hoseAnchor = At();
                            if (GameServices.TryGet<IPlayer>(out var pl)) pl.SetLeash(hoseAnchor, 42f);
                            GameEvents.RaiseSound(UiSound.Click);
                        }, 3f, false, 3, () => !connected));
                    },
                    update = (_, dt, __) => { elapsedOut[0] += dt; return connected ? StepResult.Done : StepResult.Continue; },
                },
                new MissionStep<MissionRuntime>("extinguish", "Hold F (or Left Click) and aim at the flames to spray water!")
                {
                    update = (c, dt, _) =>
                    {
                        elapsedOut[0] += dt;
                        sim.Update(dt);
                        var pl = GameServices.Get<IPlayer>();
                        var gs = GameServices.Get<IGameState>();
                        bool bigTank = gs.Progress.HasUnlock("fire_tank");
                        Vector3 hand = pl.Position + Vector3.up * 1.25f + pl.Transform.forward * 0.5f;
                        fx.SetHose(hoseAnchor, hand);

                        bool spray = !pl.InVehicle && useAction != null && useAction.IsPressed();
                        VehicleHudFeeder.Tools = new[] { "Hose [F] hold to spray" };
                        if (spray && Camera.main)
                        {
                            Vector3 aim = (Camera.main.transform.forward + Vector3.up * 0.16f).normalized;
                            fx.EmitWater(hand, aim, bigTank ? 21f : 17f);
                            sim.Spray(hand.x, hand.y, hand.z, aim.x, aim.y, aim.z, bigTank ? 28f : 22f, bigTank ? 1.6f : 1.25f, dt);
                        }

                        int lit = sim.LitCount();
                        int nLit = neighbours.Sum(b => sim.LitCount(b.id));
                        if (nLit > 0) neighbourHit[0] = true;
                        c.SetHud($"Fire left: {lit} flames" + (nLit > 0 ? " - Spreading!" : ""),
                            Mathf.Clamp01(sim.TotalIntensity() / Mathf.Max(1f, sim.cells.Count * 0.35f)),
                            new Color(1f, 0.38f, 0.12f));
                        if (nLit > 8) return StepResult.Fail("The fire spread too far");
                        if (sim.IsOut)
                        {
                            c.ClearHud();
                            fx.SetHose(null);
                            pl.SetLeash(null, 0f);
                            return StepResult.Done;
                        }
                        return StepResult.Continue;
                    },
                },
            };
        }

        public static MissionDef<MissionRuntime> CreateBuildingFire(int seed, Building building = null)
        {
            var rng = new Rng(seed);
            var b = building ?? PickFireBuilding(rng);
            var elapsed = new float[1];
            var nHit = new bool[1];
            return new MissionDef<MissionRuntime>
            {
                id = "fire-building",
                title = "Building Fire!",
                role = Role.Fire,
                xp = 180,
                steps = BuildingFireSteps(b, elapsed, nHit),
                bonuses = _ => new List<Bonus>
                {
                    new Bonus(elapsed[0] < 100f ? 50 : 0, "Speedy firefighter"),
                    new Bonus(nHit[0] ? 0 : 40, "Saved the neighbours"),
                },
            };
        }

        public static MissionDef<MissionRuntime> CreateLadderRescue(int seed, bool isCat, bool story = false)
        {
            var rng = new Rng(seed);
            var world = GameServices.Get<IWorldQuery>();
            var plPos = GameServices.TryGet<IPlayer>(out var p0) ? p0.Position : Vector3.zero;
            Vector3 target = Vector3.zero, groundBase = Vector3.zero;
            string catName = rng.Pick(new[] { "Whiskers", "Mittens", "Tiger", "Luna" });

            if (isCat)
            {
                var parkTrees = world.City.trees.FindAll(t =>
                    MathUtil.Dist(t.x, t.z, plPos.x, plPos.z) > 120f &&
                    world.City.blocks.Any(bl => (bl.district == District.Park || bl.district == District.Suburbs) && t.x > bl.x0 && t.x < bl.x1 && t.z > bl.z0 && t.z < bl.z1));
                var tr = parkTrees.Count > 0 ? rng.Pick(parkTrees) : world.City.trees[0];
                groundBase = new Vector3(tr.x, 0.16f, tr.z);
                target = new Vector3(tr.x + 0.6f, (tr.kind == 1 ? 6.2f : 5.2f) * tr.s, tr.z);
            }
            else
            {
                var list = world.City.buildings.FindAll(b => (b.kind == BuildingKind.Shop || b.kind == BuildingKind.Office) && b.h > 10f && b.h < 22f && MathUtil.Dist(b.x, b.z, plPos.x, plPos.z) > 160f);
                var b = list.Count > 0 ? rng.Pick(list) : world.City.buildings.First(x => x.kind == BuildingKind.Shop);
                var (front, normal) = BuildingFront(world.City, b);
                float floorY = Mathf.Min(b.h - 3f, 9.6f);
                groundBase = front + normal * 1.2f;
                target = new Vector3(groundBase.x, floorY + 1f, groundBase.z);
            }

            GameObject victim = null, helper = null, balcony = null;
            bool ladderMode = false;
            InputAction useKey = null, interactKey = null, moveKey = null, sprintKey = null, retractKey = null;

            bool TruckNear()
            {
                var pl = GameServices.Get<IPlayer>();
                return pl.InVehicle && pl.Vehicle is IFireTruck && Vector2.Distance(new Vector2(pl.Position.x, pl.Position.z), new Vector2(groundBase.x, groundBase.z)) < 16f;
            }

            return new MissionDef<MissionRuntime>
            {
                id = story ? "story-2" : isCat ? "fire-rescue-cat" : "fire-rescue-people",
                title = story ? "Here, Kitty Kitty!" : isCat ? "Cat Up a Tree!" : "Balcony Rescue!",
                role = Role.Fire,
                xp = story ? 220 : 160,
                story = story,
                steps = new List<MissionStep<MissionRuntime>>
                {
                    Instant("setup", c =>
                    {
                        var asset = Resources.Load<InputActionAsset>("RescueCity/Controls");
                        var map = asset?.FindActionMap("Gameplay", false);
                        useKey = map?.FindAction("Use", false);
                        interactKey = map?.FindAction("Interact", false);
                        moveKey = map?.FindAction("Move", false);
                        sprintKey = map?.FindAction("Sprint", false);
                        retractKey = map?.FindAction("Handbrake", false);

                        if (isCat)
                        {
                            victim = PrefabCatalog.Instance.Instantiate(CatalogKeys.AnimalCat, target, Quaternion.identity, null, 0);
                            if (!victim)
                            {
                                victim = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                                victim.transform.position = target;
                                victim.transform.localScale = new Vector3(0.55f, 0.45f, 0.7f);
                                var r = victim.GetComponent<Renderer>();
                                if (r) r.material.color = new Color(0.95f, 0.6f, 0.22f);
                            }
                            foreach (var col in victim.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(col);
                            c.Scope.Add(() => { if (victim) UnityEngine.Object.Destroy(victim); });
                            helper = SpawnNpc(c.Scope, groundBase + new Vector3(3f, 0f, 3f), 0f, true);
                            SetNpcWave(helper);
                        }
                        else
                        {
                            balcony = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            balcony.transform.position = target + Vector3.down * 1.1f;
                            balcony.transform.localScale = new Vector3(3f, 0.25f, 1.6f);
                            c.Scope.Add(() => { if (balcony) UnityEngine.Object.Destroy(balcony); });
                            victim = SpawnNpc(c.Scope, target + Vector3.down * 1f, 0f);
                            SetNpcWave(victim);
                        }
                        c.Scope.Add(() =>
                        {
                            if (GameServices.TryGet<IPlayer>(out var pl)) pl.InputLocked = false;
                            VehicleHudFeeder.Tools = null;
                        });
                    }),
                    GetInVehicle(Role.Fire),
                    DriveTo("drive-rescue", () => isCat ? $"A cat is stuck in a tree at {Where(groundBase)}!" : $"People are stuck on a balcony at {Where(groundBase)}!",
                        groundBase, 30f, RoleColor(Role.Fire), isCat ? "C" : "S", Role.Fire),
                    new MissionStep<MissionRuntime>("park", isCat ? "Park your fire truck right next to the tree and stop." : "Park your fire truck right next to the building and stop.")
                    {
                        enter = (c, _) => c.Scope.AddMarker(new MarkerSpec { position = groundBase, color = RoleColor(Role.Fire), icon = "L", radius = 4f }),
                        update = (c, __, ___) =>
                        {
                            var pl = GameServices.Get<IPlayer>();
                            if (TruckNear() && pl.Vehicle.SpeedKmh < 4f) { c.ClearHud(); return StepResult.Done; }
                            if (pl.InVehicle && pl.Vehicle is IFireTruck)
                                c.SetHud($"Distance: {Mathf.RoundToInt(Vector2.Distance(new Vector2(pl.Position.x, pl.Position.z), new Vector2(groundBase.x, groundBase.z)))} m (get within 16 m)");
                            return StepResult.Continue;
                        },
                    },
                    new MissionStep<MissionRuntime>("ladder")
                    {
                        objective = _ => ladderMode
                            ? $"A/D turn • W/S raise • Shift extend • Space retract — reach the {(isCat ? catName : "person")}!"
                            : "Press F to control the ladder!",
                        update = (c, dt, _) =>
                        {
                            var pl = GameServices.Get<IPlayer>();
                            var ft = pl.Vehicle as IFireTruck;
                            if (ft == null) return StepResult.Continue;
                            if (useKey != null && useKey.WasPressedThisFrame())
                            {
                                ladderMode = !ladderMode;
                                pl.InputLocked = ladderMode;
                            }
                            if (ladderMode)
                            {
                                var mv = moveKey != null ? moveKey.ReadValue<Vector2>() : Vector2.zero;
                                ft.LadderYaw += mv.x * dt * 0.9f;
                                ft.LadderPitch = Mathf.Clamp(ft.LadderPitch + mv.y * dt * 0.5f, 0f, 1.25f);
                                if (sprintKey != null && sprintKey.IsPressed()) ft.LadderExtend = Mathf.Clamp01(ft.LadderExtend + dt * 0.35f);
                                if (retractKey != null && retractKey.IsPressed()) ft.LadderExtend = Mathf.Clamp01(ft.LadderExtend - dt * 0.5f);
                            }
                            float d = Vector3.Distance(ft.LadderTip, target);
                            VehicleHudFeeder.Tools = new[] { ladderMode ? "Ladder active [F] done" : "Ladder [F]" };
                            c.SetHud(d < 2.6f ? "Close enough! Press E to rescue!" : $"Ladder tip distance: {d:0.0} m");
                            if (d < 2.6f && interactKey != null && interactKey.WasPressedThisFrame())
                            {
                                if (victim) victim.SetActive(false);
                                GameEvents.RaiseToast(isCat ? $"You got {catName}!" : "Everyone is safe on the ladder!", ToastKind.Good);
                                GameEvents.RaiseSound(UiSound.Success);
                                return StepResult.Done;
                            }
                            return StepResult.Continue;
                        },
                    },
                    new MissionStep<MissionRuntime>("lower", "Lower the ladder (Space retract, S lower) to bring them down!")
                    {
                        update = (c, dt, _) =>
                        {
                            var pl = GameServices.Get<IPlayer>();
                            var ft = pl.Vehicle as IFireTruck;
                            if (ft == null) return StepResult.Done;
                            if (ladderMode)
                            {
                                var mv = moveKey != null ? moveKey.ReadValue<Vector2>() : Vector2.zero;
                                ft.LadderPitch = Mathf.Clamp(ft.LadderPitch + mv.y * dt * 0.6f, 0f, 1.25f);
                                if (retractKey != null && retractKey.IsPressed()) ft.LadderExtend = Mathf.Clamp01(ft.LadderExtend - dt * 0.65f);
                            }
                            if (ft.LadderExtend < 0.15f && ft.LadderPitch < 0.28f)
                            {
                                ladderMode = false;
                                pl.InputLocked = false;
                                c.ClearHud();
                                return StepResult.Done;
                            }
                            return StepResult.Continue;
                        },
                    },
                    Instant("handover", _ =>
                    {
                        if (isCat && victim && helper)
                        {
                            victim.SetActive(true);
                            victim.transform.position = helper.transform.position + Vector3.right * 0.6f;
                            FireAndForget(GameServices.Get<IDialog>().Show("Kid", $"{catName}! You're safe! Thank you, firefighter!", new[] { "Meow!" }));
                        }
                        else if (victim)
                        {
                            var pl = GameServices.Get<IPlayer>();
                            victim.SetActive(true);
                            victim.transform.position = pl.Position + pl.Transform.right * 2.5f;
                            FireAndForget(GameServices.Get<IDialog>().Show("Rescued Person", "Thank you so much! That ladder ride was amazing!", new[] { "You're safe now!" }));
                        }
                    }),
                },
            };
        }
    }
}
