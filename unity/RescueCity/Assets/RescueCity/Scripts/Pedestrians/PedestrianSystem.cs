using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;
using QualityLevel = RescueCity.Contracts.QualityLevel;

namespace RescueCity.Pedestrians
{
    /// <summary>
    /// Sidewalk pedestrians (walkers, joggers, bench sitters) + gentle park birds.
    /// Hard child-safety guarantee: vehicles can never overlap pedestrians; people always step aside/dodge.
    /// </summary>
    public sealed class PedestrianSystem : MonoBehaviour, IPedestrianQuery
    {
        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int GroundedHash = Animator.StringToHash("Grounded");
        static readonly int WaveHash = Animator.StringToHash("Wave");

        static readonly Color[] ShirtPalette =
        {
            new Color(0.88f, 0.28f, 0.24f), new Color(0.20f, 0.54f, 0.86f), new Color(0.18f, 0.72f, 0.42f),
            new Color(0.95f, 0.76f, 0.18f), new Color(0.62f, 0.36f, 0.74f), new Color(0.92f, 0.50f, 0.16f),
            new Color(0.14f, 0.72f, 0.65f), new Color(0.96f, 0.48f, 0.70f),
        };

        sealed class Ped
        {
            public Transform root;
            public Animator anim;
            public bool hasSpeed, hasGrounded, hasWave;
            public Block block;
            public float t, dir, speed, inset;
            public float offX, offZ;
            public float dodgeTimer, idleTimer, waveCooldown;
            public bool isBenchSitter;
            public Vector3 benchPos;
            public float benchHeading;
            public bool jogger;
        }

        sealed class Bird
        {
            public Transform tr;
            public Vector3 center;
            public float radius, height, angle, speed;
        }

        readonly List<Ped> _peds = new List<Ped>();
        readonly List<Bird> _birds = new List<Bird>();
        readonly Rng _rng = new Rng(777);
        bool _birdsSpawned;
        float _spawnTimer;
        int _variantCounter;
        float _lastNearMissToast;

        public int maxPeds = 38;
        public float spawnRadius = 190f;
        public float despawnRadius = 235f;

        public int Count => _peds.Count;

        void Update()
        {
            if (!GameServices.TryGet<IWorldQuery>(out var world)) return;
            if (GameServices.TryGet<IGameState>(out var gs) && gs.Mode != GameMode.Play) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            ApplyDensity();
            if (!_birdsSpawned)
            {
                _birdsSpawned = true;
                SpawnParkBirds(world.City);
            }

            Vector3 focus = FocusPos(out IVehicle playerVeh);
            var traffic = GameServices.TryGet<ITrafficService>(out var tSvc) ? tSvc.Vehicles : null;

            for (int i = _peds.Count - 1; i >= 0; i--)
            {
                var p = _peds[i];
                if (!p.root)
                {
                    _peds.RemoveAt(i);
                    continue;
                }
                if (MathUtil.Dist2(p.root.position.x, p.root.position.z, focus.x, focus.z) > despawnRadius * despawnRadius)
                {
                    Destroy(p.root.gameObject);
                    _peds.RemoveAt(i);
                }
            }

            _spawnTimer -= dt;
            if (_spawnTimer <= 0f && _peds.Count < maxPeds)
            {
                _spawnTimer = 0.2f;
                SpawnNear(world.City, focus.x, focus.z);
            }

            for (int i = 0; i < _peds.Count; i++)
            {
                var p = _peds[i];
                if (!p.root) continue;
                UpdatePed(p, world, playerVeh, traffic, dt);
            }

            for (int i = 0; i < _birds.Count; i++)
            {
                var b = _birds[i];
                if (!b.tr) continue;
                b.angle += b.speed * dt;
                float bx = b.center.x + Mathf.Cos(b.angle) * b.radius;
                float bz = b.center.z + Mathf.Sin(b.angle) * b.radius;
                float by = b.height + Mathf.Sin(b.angle * 2.5f) * 1.4f;
                b.tr.position = new Vector3(bx, by, bz);
                b.tr.rotation = Quaternion.Euler(0f, -b.angle * Mathf.Rad2Deg, Mathf.Sin(b.angle * 3f) * 12f);
            }
        }

        void ApplyDensity()
        {
            if (!GameServices.TryGet<ISettingsService>(out var s)) return;
            maxPeds = s.Current.quality switch
            {
                QualityLevel.Low => 20,
                QualityLevel.Medium => 32,
                QualityLevel.High => 44,
                _ => 56,
            };
        }

        Vector3 FocusPos(out IVehicle playerVeh)
        {
            playerVeh = null;
            if (GameServices.TryGet<IPlayer>(out var pl))
            {
                playerVeh = pl.InVehicle ? pl.Vehicle : null;
                return pl.Position;
            }
            return Camera.main ? Camera.main.transform.position : Vector3.zero;
        }

        void SpawnNear(City city, float px, float pz)
        {
            var candidates = new List<Block>();
            for (int i = 0; i < city.blocks.Count; i++)
            {
                var b = city.blocks[i];
                float d = MathUtil.Dist(b.cx, b.cz, px, pz);
                if (d > 28f && d < spawnRadius)
                {
                    int weight = b.district == District.Downtown || b.district == District.Commercial || b.district == District.Park ? 2 : 1;
                    for (int w = 0; w < weight; w++) candidates.Add(b);
                }
            }
            if (candidates.Count == 0) return;

            var block = _rng.Pick(candidates);
            bool child = _rng.Chance(0.16);
            var go = BuildVisual(child, _variantCounter++);
            go.transform.SetParent(transform, false);

            var ped = new Ped
            {
                root = go.transform,
                block = block,
                t = _rng.Range(0f, 440f),
                dir = _rng.Chance(0.5) ? 1f : -1f,
                jogger = !child && _rng.Chance(0.18),
                inset = _rng.Range(1.0f, 2.2f),
            };
            ped.speed = ped.jogger ? _rng.Range(2.8f, 3.6f) : _rng.Range(1.1f, 1.65f);

            var anim = go.GetComponentInChildren<Animator>();
            if (anim)
            {
                anim.applyRootMotion = false;
                ped.anim = anim;
                foreach (var param in anim.parameters)
                {
                    if (param.nameHash == SpeedHash) ped.hasSpeed = true;
                    else if (param.nameHash == GroundedHash) ped.hasGrounded = true;
                    else if (param.nameHash == WaveHash) ped.hasWave = true;
                }
            }

            if (block.district == District.Park && _rng.Chance(0.2))
            {
                foreach (var pr in city.props)
                {
                    if (pr.kind != PropKind.Bench) continue;
                    if (pr.x > block.x0 && pr.x < block.x1 && pr.z > block.z0 && pr.z < block.z1 && _rng.Chance(0.4))
                    {
                        ped.isBenchSitter = true;
                        ped.benchPos = new Vector3(pr.x, 0.16f, pr.z);
                        ped.benchHeading = pr.rot;
                        break;
                    }
                }
            }

            var s = ped.isBenchSitter ? new PerimeterSample { x = ped.benchPos.x, z = ped.benchPos.z, hx = 0f, hz = 1f } : PedestrianMath.PerimeterPos(block, ped.inset, ped.t);
            ped.root.position = new Vector3(s.x, 0.16f, s.z);
            _peds.Add(ped);
        }

        GameObject BuildVisual(bool child, int variant)
        {
            string key = child ? CatalogKeys.CharacterChild : CatalogKeys.CharacterAdult;
            var go = PrefabCatalog.Instance.Instantiate(key, Vector3.zero, Quaternion.identity, null, variant);
            if (!go)
            {
                go = new GameObject(child ? "Ped_Child" : "Ped_Adult");
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.transform.SetParent(go.transform, false);
                body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                body.transform.localScale = new Vector3(0.45f, 0.7f, 0.45f);
                var r = body.GetComponent<Renderer>();
                if (r) r.material.color = _rng.Pick(ShirtPalette);
            }
            else if (child && go.transform.localScale.y > 0.85f)
            {
                go.transform.localScale *= 0.72f;
            }
            foreach (var col in go.GetComponentsInChildren<Collider>(true))
                Destroy(col);
            return go;
        }

        void UpdatePed(Ped p, IWorldQuery world, IVehicle playerVeh, IReadOnlyList<IVehicle> traffic, float dt)
        {
            float baseX, baseZ, heading;
            float moveSpeed = 0f;

            if (p.isBenchSitter && p.dodgeTimer <= 0f)
            {
                baseX = p.benchPos.x;
                baseZ = p.benchPos.z;
                heading = p.benchHeading;
            }
            else
            {
                if (p.dodgeTimer > 0f) p.dodgeTimer -= dt;
                else if (p.idleTimer > 0f) p.idleTimer -= dt;
                else
                {
                    p.t += p.dir * p.speed * dt;
                    if (_rng.Chance(dt * 0.02)) p.idleTimer = _rng.Range(2f, 5f);
                    if (_rng.Chance(dt * 0.01)) p.dir *= -1f;
                    moveSpeed = p.speed;
                }
                var sample = PedestrianMath.PerimeterPos(p.block, p.inset, p.t);
                baseX = sample.x;
                baseZ = sample.z;
                heading = Mathf.Atan2(sample.hx * p.dir, sample.hz * p.dir);
            }

            float ease = Mathf.Exp(-dt * 0.9f);
            p.offX *= ease;
            p.offZ *= ease;
            float x = baseX + p.offX;
            float z = baseZ + p.offZ;

            if (playerVeh != null && playerVeh.Transform)
            {
                HandleVehicleSafety(p, playerVeh, true, ref x, ref z, ref heading);
                if (p.waveCooldown > 0f) p.waveCooldown -= dt;
                if (playerVeh.IsService && playerVeh.SirenOn && p.waveCooldown <= 0f && MathUtil.Dist2(x, z, playerVeh.Transform.position.x, playerVeh.Transform.position.z) < 20f * 20f)
                {
                    p.waveCooldown = 8f;
                    if (p.anim && p.hasWave) p.anim.SetTrigger(WaveHash);
                }
            }
            if (traffic != null)
            {
                for (int i = 0; i < traffic.Count; i++)
                {
                    var v = traffic[i];
                    if (v == null || v == playerVeh || !v.Transform) continue;
                    var vp = v.Transform.position;
                    if (MathUtil.Dist2(x, z, vp.x, vp.z) > 18f * 18f) continue;
                    HandleVehicleSafety(p, v, false, ref x, ref z, ref heading);
                }
            }

            float y = world.GroundHeight(x, z);
            p.root.position = new Vector3(x, y, z);
            p.root.rotation = Quaternion.Slerp(p.root.rotation, Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f), Mathf.Min(1f, dt * 8f));

            if (p.anim)
            {
                if (p.hasSpeed) p.anim.SetFloat(SpeedHash, moveSpeed);
                if (p.hasGrounded) p.anim.SetBool(GroundedHash, true);
            }
        }

        void HandleVehicleSafety(Ped p, IVehicle v, bool isPlayer, ref float x, ref float z, ref float heading)
        {
            var tr = v.Transform;
            var vp = tr.position;
            var vel = v.Velocity;
            float sp = Mathf.Sqrt(vel.x * vel.x + vel.z * vel.z);
            float reach = v.Length * 0.5f + 1.2f;

            if (sp > 2.5f && MathUtil.Dist2(x, z, vp.x, vp.z) < (reach + sp * 0.9f) * (reach + sp * 0.9f))
            {
                float dx = x - vp.x, dz = z - vp.z;
                float t = Mathf.Clamp01((dx * vel.x + dz * vel.z) / (sp * sp));
                float cx = vp.x + vel.x * t - x;
                float cz = vp.z + vel.z * t - z;
                float halfW = v.Width * 0.5f + 1.2f;
                if (cx * cx + cz * cz < halfW * halfW && p.dodgeTimer <= 0f)
                {
                    float side = dx * vel.z - dz * vel.x >= 0f ? 1f : -1f;
                    float nx = vel.z / sp * side;
                    float nz = -vel.x / sp * side;
                    p.offX += nx * 2.8f;
                    p.offZ += nz * 2.8f;
                    x += nx * 2.8f;
                    z += nz * 2.8f;
                    heading = Mathf.Atan2(nx, nz);
                    p.dodgeTimer = 0.9f;
                    if (isPlayer && Time.unscaledTime - _lastNearMissToast > 6f)
                    {
                        _lastNearMissToast = Time.unscaledTime;
                        GameEvents.RaiseToast("Careful! Watch out for people.", ToastKind.Warn);
                    }
                }
            }

            var fwd = tr.forward;
            float px = x, pz = z;
            if (PedestrianMath.PushOutOfVehicle(ref px, ref pz, vp.x, vp.z, fwd.x, fwd.z, v.Length * 0.5f, v.Width * 0.5f, 0.65f))
            {
                p.offX += px - x;
                p.offZ += pz - z;
                x = px;
                z = pz;
            }
        }

        void SpawnParkBirds(City city)
        {
            foreach (var b in city.blocks)
            {
                if (b.district != District.Park) continue;
                int count = _rng.Int(2, 4);
                for (int i = 0; i < count; i++)
                {
                    var go = PrefabCatalog.Instance.Instantiate(CatalogKeys.AnimalBird, new Vector3(b.cx, 18f, b.cz), Quaternion.identity, transform, i);
                    if (!go)
                    {
                        go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        go.transform.SetParent(transform, false);
                        go.transform.localScale = new Vector3(0.6f, 0.12f, 0.25f);
                        Destroy(go.GetComponent<Collider>());
                    }
                    else
                    {
                        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
                    }
                    _birds.Add(new Bird
                    {
                        tr = go.transform,
                        center = new Vector3(b.cx + _rng.Range(-15f, 15f), 0f, b.cz + _rng.Range(-15f, 15f)),
                        radius = _rng.Range(14f, 34f),
                        height = _rng.Range(14f, 26f),
                        angle = _rng.Range(0f, Mathf.PI * 2f),
                        speed = _rng.Range(0.28f, 0.55f) * (_rng.Chance(0.5) ? 1f : -1f),
                    });
                }
            }
        }

        public bool AnyAhead(Vector3 origin, Vector3 forward, float maxDist, float halfWidth)
        {
            float fx = forward.x, fz = forward.z;
            for (int i = 0; i < _peds.Count; i++)
            {
                var p = _peds[i];
                if (!p.root) continue;
                float dx = p.root.position.x - origin.x;
                float dz = p.root.position.z - origin.z;
                float ahead = dx * fx + dz * fz;
                if (ahead < 0.5f || ahead > maxDist) continue;
                float lat = Mathf.Abs(dx * fz - dz * fx);
                if (lat <= halfWidth) return true;
            }
            return false;
        }

        void OnDestroy()
        {
            if (GameServices.TryGet<IPedestrianQuery>(out var cur) && ReferenceEquals(cur, this))
                GameServices.Unregister<IPedestrianQuery>(this);
        }
    }

    public sealed class PedestriansInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public PedestriansInstaller() { }

        public int Order => 320;

        public void Install(GameContext context)
        {
            var go = new GameObject("PedestrianSystem");
            go.transform.SetParent(context.Root, false);
            var sys = go.AddComponent<PedestrianSystem>();
            GameServices.Register<IPedestrianQuery>(sys);
        }
    }
}
