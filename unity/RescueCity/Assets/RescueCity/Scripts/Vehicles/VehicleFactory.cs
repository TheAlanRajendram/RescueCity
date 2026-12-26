using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.Vehicles.Visuals;
using UnityEngine;

namespace RescueCity.Vehicles
{
    /// <summary>
    /// Spawns and despawns vehicles (civilian models are pooled), owns the three parked service vehicles at the stations
    /// and their "Get in ..." interactables. Registered as <see cref="IVehicleFactory"/> by <see cref="VehiclesInstaller"/>.
    /// </summary>
    public sealed class VehicleFactory : MonoBehaviour, IVehicleFactory
    {
        [Tooltip("Max pooled (inactive) vehicles kept per civilian model.")]
        public int poolLimitPerModel = 16;

        readonly List<Vehicle> _active = new List<Vehicle>();
        readonly Dictionary<VehicleModel, Stack<Vehicle>> _pool = new Dictionary<VehicleModel, Stack<Vehicle>>();
        readonly Dictionary<Role, Vehicle> _service = new Dictionary<Role, Vehicle>();
        readonly Dictionary<Role, IInteractable> _interactables = new Dictionary<Role, IInteractable>();
        IInteractionRegistry _registry;
        System.Random _rng = new System.Random(2026);
        Transform _poolRoot;

        public IReadOnlyList<Vehicle> Active => _active;
        public IEnumerable<IInteractable> ServiceInteractables => _interactables.Values;

        void Awake()
        {
            _poolRoot = new GameObject("Pool").transform;
            _poolRoot.SetParent(transform, false);
            _poolRoot.gameObject.SetActive(false);
            GameServices.ServiceChanged += OnServiceChanged;
        }

        void OnDestroy()
        {
            GameServices.ServiceChanged -= OnServiceChanged;
            if (_registry != null)
                foreach (var i in _interactables.Values) _registry.Unregister(i);
            GameServices.Unregister<IVehicleFactory>(this);
        }

        // ------------------------------------------------------------------ IVehicleFactory

        public IVehicle Spawn(VehicleModel model, Vector3 position, float heading, Color? paint = null) => SpawnVehicle(model, position, heading, paint);

        public Vehicle SpawnVehicle(VehicleModel model, Vector3 position, float heading, Color? paint = null)
        {
            Color color = paint ?? (model == VehicleModel.Bus ? ProceduralVehicles.DefaultPaint(model) : ProceduralVehicles.CivilianColors[_rng.Next(ProceduralVehicles.CivilianColors.Length)]);
            Vehicle v = null;
            if (_pool.TryGetValue(model, out var stack))
            {
                // Reuse a pooled vehicle with the same paint when possible (paint is baked into the material choice).
                var keep = new List<Vehicle>();
                while (stack.Count > 0)
                {
                    var c = stack.Pop();
                    if (!c) continue;
                    if (v == null && (ProceduralVehicles.HasFixedPaint(model) || c.Paint == color)) v = c;
                    else keep.Add(c);
                }
                for (int i = keep.Count - 1; i >= 0; i--) stack.Push(keep[i]);
            }
            if (v != null)
            {
                v.Pooled = false;
                v.transform.SetParent(transform, false);
                v.gameObject.SetActive(true);
                v.Teleport(position, heading);
            }
            else v = Create(model, position, heading, color, transform, _rng.Next(1000));
            _active.Add(v);
            return v;
        }

        public void Despawn(IVehicle vehicle)
        {
            if (!(vehicle is Vehicle v) || !v) return;
            if (v.Driver == DriverKind.Player) Debug.LogWarning($"[Vehicles] Despawning {v.name} while the player drives it.");
            _active.Remove(v);
            foreach (var kv in _service)
            {
                if (kv.Value != v) continue;
                _service.Remove(kv.Key);
                break;
            }
            v.ResetState();
            if (!v.IsService && v.Model != VehicleModel.Bus)
            {
                if (!_pool.TryGetValue(v.Model, out var stack)) _pool[v.Model] = stack = new Stack<Vehicle>();
                if (stack.Count < poolLimitPerModel)
                {
                    v.Pooled = true;
                    v.transform.SetParent(_poolRoot, false);
                    stack.Push(v);
                    return;
                }
            }
            Destroy(v.gameObject);
        }

        /// <summary>Creates a vehicle GameObject: catalog art if the slot is filled (and allowed by <see cref="VehicleVisualSettings"/>), otherwise the procedural model.</summary>
        public static Vehicle Create(VehicleModel model, Vector3 position, float heading, Color paint, Transform parent, int variant = 0)
        {
            if (VehicleVisualSettings.UseCatalog(model))
            {
                Vehicle fromArt = null;
                try
                {
                    fromArt = CreateFromCatalog(model, position, heading, paint, parent, variant);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Vehicles] Catalog art for {model} could not be used ({e.Message}); using the procedural model.");
                    fromArt = null;
                }
                if (fromArt) return fromArt;
            }
            return CreateProcedural(model, position, heading, paint, parent);
        }

        static GameObject NewRoot(VehicleModel model, Vector3 position, Quaternion rot, Transform parent)
        {
            var go = new GameObject($"Vehicle_{model}") { layer = Layers.Vehicle };
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rot);
            return go;
        }

        static Vehicle CreateFromCatalog(VehicleModel model, Vector3 position, float heading, Color paint, Transform parent, int variant)
        {
            var rot = WorldMath.HeadingToRotation(heading);
            var go = NewRoot(model, position, rot, parent);
            try
            {
                var art = PrefabCatalog.Instance.Instantiate(VehicleSpecs.CatalogKey(model), position, rot, go.transform, variant);
                if (!art)
                {
                    DestroyNow(go);
                    return null;
                }
                art.name = "Model";
                var bounds = ArtRig.Prepare(art, model, go.transform);
                var rig = art.GetComponent<VehicleRig>();
                ApplyArtPaint(art, paint, model);
                var v = model == VehicleModel.FireTruck ? go.AddComponent<FireTruck>() : go.AddComponent<Vehicle>();
                v.Init(model, paint, art.transform, rig, bounds);
                v.Teleport(position, heading);
                return v;
            }
            catch
            {
                DestroyNow(go);
                throw;
            }
        }

        static Vehicle CreateProcedural(VehicleModel model, Vector3 position, float heading, Color paint, Transform parent)
        {
            var go = NewRoot(model, position, WorldMath.HeadingToRotation(heading), parent);
            var built = ProceduralVehicles.Build(model, paint, go.transform);
            var v = model == VehicleModel.FireTruck ? go.AddComponent<FireTruck>() : go.AddComponent<Vehicle>();
            v.Init(model, paint, built.transform, built.GetComponent<VehicleRig>());
            v.Teleport(position, heading);
            return v;
        }

        static void DestroyNow(GameObject go)
        {
            go.SetActive(false);
            Destroy(go);
        }

        /// <summary>
        /// Civilian art: if the main body renderer uses a material whose name contains "Paint", every "Paint" material is
        /// tinted with the requested colour. Texture-painted bodies keep their own colours (tinting trim only would clash).
        /// </summary>
        static void ApplyArtPaint(GameObject art, Color paint, VehicleModel model)
        {
            if (VehicleSpecs.IsService(model)) return;
            Renderer main = null;
            float best = -1f;
            foreach (var r in art.GetComponentsInChildren<Renderer>(true))
            {
                float vol = r.bounds.size.x * r.bounds.size.y * r.bounds.size.z;
                if (vol > best) { best = vol; main = r; }
            }
            static bool IsPaint(Material m) => m && m.name.IndexOf("Paint", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!main || !Array.Exists(main.sharedMaterials, IsPaint)) return;
            var mpb = new MaterialPropertyBlock();
            foreach (var r in art.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!IsPaint(mats[i])) continue;
                    r.GetPropertyBlock(mpb, i);
                    mpb.SetColor("_BaseColor", paint);
                    r.SetPropertyBlock(mpb, i);
                }
            }
        }

        // ------------------------------------------------------------------ service vehicles

        public IVehicle GetServiceVehicle(Role role) => ServiceVehicle(role);

        public Vehicle ServiceVehicle(Role role) => _service.TryGetValue(role, out var v) && v ? v : null;

        public void SpawnServiceVehicles()
        {
            foreach (Role role in Enum.GetValues(typeof(Role))) RespawnServiceVehicle(role);
        }

        /// <summary>Puts the role's vehicle back at its station spot (spawning it if needed). The player's own car is left alone.</summary>
        public IVehicle RespawnServiceVehicle(Role role)
        {
            if (!GameServices.TryGet<IWorldQuery>(out var world)) return null;
            var spot = world.StationVehicleSpot(role);
            float heading = WorldMath.RotationToHeading(spot.rotation);
            var pos = spot.position;
            pos.y = world.GroundHeight(pos.x, pos.z);
            var v = ServiceVehicle(role);
            if (v && v.Driver == DriverKind.Player)
            {
                Debug.LogWarning($"[Vehicles] Not respawning the {role} vehicle: the player is driving it.");
                return v;
            }
            if (!v)
            {
                v = SpawnVehicle(VehicleSpecs.ServiceModel(role), pos, heading);
                _service[role] = v;
            }
            else
            {
                v.ResetState();
                v.Teleport(pos, heading);
            }
            v.Persistent = true;
            v.Driver = DriverKind.None;
            v.name = $"Vehicle_{v.Model}_Station";
            EnsureInteractable(role);
            return v;
        }

        void EnsureInteractable(Role role)
        {
            if (_interactables.ContainsKey(role)) return;
            var model = VehicleSpecs.ServiceModel(role);
            float radius = VehicleSpecs.For(model).length / 2f + 2f;
            var item = new SimpleInteractable(
                $"Get in the {VehicleSpecs.DisplayName(model)}",
                () => { var v = ServiceVehicle(role); return v ? v.transform.position : Vector3.one * 1e6f; },
                () => EnterServiceVehicle(role),
                radius,
                false,
                5,
                () => { var v = ServiceVehicle(role); return v && v.Driver == DriverKind.None && v.isActiveAndEnabled; });
            _interactables[role] = item;
            if (GameServices.TryGet<IInteractionRegistry>(out var registry))
            {
                _registry = registry;
                registry.Register(item);
            }
        }

        void EnterServiceVehicle(Role role)
        {
            var v = ServiceVehicle(role);
            if (!v) return;
            if (GameServices.TryGet<IPlayer>(out var player)) player.EnterVehicle(v);
            else GameEvents.RaiseToast($"Hop in! (No player yet to drive the {VehicleSpecs.DisplayName(v.Model)})", ToastKind.Info);
        }

        void OnServiceChanged(Type type)
        {
            if (type != typeof(IInteractionRegistry)) return;
            GameServices.TryGet<IInteractionRegistry>(out var next);
            if (ReferenceEquals(next, _registry)) return;
            if (_registry != null)
                foreach (var i in _interactables.Values) _registry.Unregister(i);
            _registry = next;
            if (_registry != null)
                foreach (var i in _interactables.Values) _registry.Register(i);
        }
    }
}
