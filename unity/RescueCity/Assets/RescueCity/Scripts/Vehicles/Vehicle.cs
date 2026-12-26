using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.Vehicles.Visuals;
using UnityEngine;

namespace RescueCity.Vehicles
{
    /// <summary>
    /// A drivable vehicle: arcade <see cref="CarBody"/> model driving a non-kinematic Rigidbody (Unity handles collisions),
    /// plus visuals (wheels, body roll, lamps, siren). Created by <see cref="VehicleFactory"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class Vehicle : MonoBehaviour, IVehicle
    {
        static PhysicsMaterial _physicsMaterial;
        static int _nextSerial;
        int _serial;
        Vector3 _size, _center;
        static readonly int GroundMask = 1 << Layers.Ground;

        [SerializeField] VehicleModel model;
        CarSpec _spec;
        CarBody _body;
        Rigidbody _rb;
        BoxCollider _box;
        protected VehicleRig rig;
        Transform _visual;

        DriverKind _driver;
        VehicleControls _controls;
        bool _siren;
        float _sirenT;
        float _wheelSpin;
        float _pitch, _roll, _joltPitch, _joltRoll, _joltPitchVel, _joltRollVel;
        float _darkCheck;
        bool _dark;
        readonly List<(Transform t, bool front, Quaternion rot, Vector3 pos)> _wheels = new List<(Transform, bool, Quaternion, Vector3)>();
        LightGroup _head, _brakeLamps, _reverse, _red, _blue;
        Light _redLight, _blueLight, _headLight;
        Vector3 _bodyBasePos;

        public event Action<IVehicle, float, Vector3> Impacted;
        // ------------------------------------------------------------------ IVehicle

        public Transform Transform => transform;
        public VehicleModel Model => model;
        public bool IsService => VehicleSpecs.IsService(model);
        public Role ServiceRole => VehicleSpecs.RoleFor(model);
        public CarSpec Spec => _spec;
        public CarBody Body => _body;
        public VehicleRig Rig => rig;
        public Rigidbody Rigidbody => _rb;
        public Color Paint { get; private set; }

        public DriverKind Driver
        {
            get => _driver;
            set
            {
                _driver = value;
                if (_rb && value != DriverKind.None) _rb.WakeUp();
            }
        }

        public VehicleControls Controls
        {
            get => _controls;
            set
            {
                _controls = value;
                if (_rb && (value.throttle > 0.01f || value.brake > 0.01f)) _rb.WakeUp();
            }
        }

        public Vector3 Velocity => _rb ? _rb.linearVelocity : Vector3.zero;
        public float ForwardSpeed => Vector3.Dot(Velocity, transform.forward);
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * 3.6f;
        public float Length => _size.z > 0f ? _size.z : _spec.length;
        public float Width => _size.x > 0f ? _size.x : _spec.width;

        public bool SirenOn
        {
            get => _siren;
            set
            {
                if (_siren == value) return;
                _siren = value && IsService;
                _sirenT = 0f;
                UpdateSiren(0f);
            }
        }

        /// <summary>Horn pressed (state only; the Audio stream plays the sound).</summary>
        public bool Horn { get; set; }

        /// <summary>Forces headlights on/off; null = automatic (driven at night or in rain).</summary>
        public bool? HeadlightsOverride { get; set; }

        public bool HeadlightsOn { get; private set; }
        public bool BrakeLightsOn { get; private set; }
        public bool ReverseLightsOn { get; private set; }
        public bool SirenRedLit { get; private set; }
        public bool SirenBlueLit { get; private set; }

        public float TireHealth
        {
            get => _body?.tireHealth ?? 1f;
            set { if (_body != null) _body.tireHealth = Mathf.Clamp01(value); }
        }

        public bool Persistent { get; set; }
        public string Tag { get; set; }

        /// <summary>True while the vehicle sits in the factory pool.</summary>
        public bool Pooled { get; internal set; }

        // ------------------------------------------------------------------ setup

        internal void Init(VehicleModel vehicleModel, Color paint, Transform visual, VehicleRig vehicleRig, Bounds? modelBounds = null)
        {
            model = vehicleModel;
            Paint = paint;
            _serial = ++_nextSerial;
            _spec = VehicleSpecs.For(vehicleModel);
            _body = new CarBody(_spec);
            _visual = visual;
            rig = vehicleRig;
            gameObject.layer = Layers.Vehicle;
            // Catalog art may differ from the spec footprint: size the collider (and Length/Width) from the model.
            if (modelBounds.HasValue && modelBounds.Value.size.x > 0.5f && modelBounds.Value.size.z > 1f && modelBounds.Value.size.y > 0.5f)
            {
                var b = modelBounds.Value;
                _size = new Vector3(Mathf.Min(b.size.x, _spec.width * 1.35f), b.max.y, b.size.z);
                _center = new Vector3(b.center.x, 0f, b.center.z);
            }
            else
            {
                _size = new Vector3(_spec.width, _spec.height, _spec.length);
                _center = Vector3.zero;
            }

            if (!TryGetComponent(out _rb)) _rb = gameObject.AddComponent<Rigidbody>();
            _rb.mass = _spec.mass;
            _rb.linearDamping = 0f;
            _rb.angularDamping = 0f;
            _rb.useGravity = false;
            _rb.isKinematic = false;
            _rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _rb.maxDepenetrationVelocity = 6f;
            _rb.centerOfMass = new Vector3(0f, 0.4f, 0f);

            float clearance = Mathf.Min(Clearance(vehicleModel), _size.y * 0.25f);
            if (!TryGetComponent(out _box)) _box = gameObject.AddComponent<BoxCollider>();
            _box.center = new Vector3(_center.x, clearance + (_size.y - clearance) / 2f, _center.z);
            _box.size = new Vector3(_size.x, _size.y - clearance, _size.z);
            _box.sharedMaterial = PhysicsMat;

            SetupRig();
            SetupLights();
        }

        static PhysicsMaterial PhysicsMat
        {
            get
            {
                if (_physicsMaterial) return _physicsMaterial;
                _physicsMaterial = new PhysicsMaterial("VehicleBody")
                {
                    dynamicFriction = 0.05f,
                    staticFriction = 0.05f,
                    bounciness = 0.15f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Average,
                };
                return _physicsMaterial;
            }
        }

        static float Clearance(VehicleModel m)
        {
            switch (m)
            {
                case VehicleModel.Bus:
                case VehicleModel.FireTruck: return 0.5f;
                case VehicleModel.Van:
                case VehicleModel.Pickup:
                case VehicleModel.Ambulance: return 0.38f;
                default: return 0.26f;
            }
        }

        /// <summary>Driver-seat position along the length (meters from centre), used for exit poses.</summary>
        float SeatZ()
        {
            float zf = _center.z + Length / 2f;
            switch (model)
            {
                case VehicleModel.Bus: return zf - 1.4f;
                case VehicleModel.FireTruck: return zf - 1.3f;
                case VehicleModel.Ambulance:
                case VehicleModel.Van: return zf - 1.6f;
                case VehicleModel.Pickup: return _center.z + 0.4f;
                default: return _center.z + 0.1f;
            }
        }

        void SetupRig()
        {
            if (!rig) rig = VehicleRig.AutoMap(_visual.gameObject);
            foreach (var c in _visual.GetComponentsInChildren<Collider>(true))
                if (c != _box) c.enabled = false;
            if (!rig.body)
            {
                var pivot = new GameObject("Body").transform;
                pivot.SetParent(_visual, false);
                var move = new List<Transform>();
                foreach (Transform child in _visual)
                    if (child != pivot && !rig.wheels.Exists(w => w.transform == child)) move.Add(child);
                foreach (var child in move) child.SetParent(pivot, true);
                rig.body = pivot;
            }
            _bodyBasePos = rig.body.localPosition;
            _wheels.Clear();
            foreach (var w in rig.wheels)
            {
                if (!w.transform) continue;
                if (w.transform.IsChildOf(rig.body)) w.transform.SetParent(_visual, true);
                _wheels.Add((w.transform, w.front, w.transform.localRotation, w.transform.localPosition));
            }
            foreach (var t in _visual.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.Vehicle;
        }

        void SetupLights()
        {
            // Generated / procedural lenses use the palette lamp material (white tint, faint base glow); art lamps get colours.
            var lamp = VehicleMaterials.Lamp;
            LightGroup Group(List<Renderer> list, Color artTint)
            {
                bool pal = list.Count > 0 && list.TrueForAll(r => r && r.sharedMaterial == lamp);
                var g = new LightGroup(list, pal ? Color.white : artTint, pal ? LightLevels.Off : 0f)
                {
                    HideWhenOff = list.Count > 0 && list.TrueForAll(r => r && r.GetComponent<VehicleRigGenerated>()),
                };
                g.Set(pal ? LightLevels.Off : 0f);
                return g;
            }
            _head = Group(rig.headlights, new Color(1f, 0.95f, 0.82f));
            _brakeLamps = Group(rig.brakeLights, new Color(1f, 0.05f, 0.04f));
            _reverse = Group(rig.reverseLights, Color.white);
            _red = Group(rig.sirenRed, new Color(1f, 0.05f, 0.04f));
            _blue = Group(rig.sirenBlue, new Color(0.1f, 0.3f, 1f));

            if (!IsService) return;
            var bar = rig.lightbar ? rig.lightbar : rig.body;
            Light MakeLight(string name, Color color, Transform parent, Vector3 local)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = local;
                go.layer = Layers.Vehicle;
                var l = go.AddComponent<Light>();
                l.color = color;
                l.shadows = LightShadows.None;
                l.enabled = false;
                return l;
            }
            _redLight = MakeLight("SirenLight_Red", new Color(1f, 0.1f, 0.08f), bar, new Vector3(-0.6f, 0.1f, 0f));
            _blueLight = MakeLight("SirenLight_Blue", new Color(0.15f, 0.35f, 1f), bar, new Vector3(0.6f, 0.1f, 0f));
            foreach (var l in new[] { _redLight, _blueLight })
            {
                l.type = LightType.Point;
                l.range = 16f;
                l.intensity = 6f;
            }
            _headLight = MakeLight("HeadlightBeam", new Color(1f, 0.94f, 0.82f), rig.body, new Vector3(0f, 1.0f, _center.z + Length / 2f + 0.2f));
            _headLight.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
            _headLight.type = LightType.Spot;
            _headLight.spotAngle = 80f;
            _headLight.innerSpotAngle = 40f;
            _headLight.range = 40f;
            _headLight.intensity = 6f;
        }

        /// <summary>Back to a parked, undriven state (used when pooling and respawning).</summary>
        internal virtual void ResetState()
        {
            _driver = DriverKind.None;
            _controls = VehicleControls.None;
            SirenOn = false;
            Horn = false;
            HeadlightsOverride = null;
            Persistent = false;
            Tag = null;
            Impacted = null;
            if (_body != null)
            {
                _body.tireHealth = 1f;
                _body.Stop();
                _body.steerAngle = 0f;
            }
            _joltPitch = _joltRoll = _joltPitchVel = _joltRollVel = 0f;
        }

        // ------------------------------------------------------------------ physics

        VehicleControls EffectiveControls => _driver == DriverKind.None ? VehicleControls.Parked : _controls;

        void FixedUpdate()
        {
            if (_body == null) return;
            float dt = Time.fixedDeltaTime;
            var pos = _rb.position;
            var v = _rb.linearVelocity;
            float groundY = GroundHeight(pos);
            float gap = groundY - pos.y;
            var c = EffectiveControls;
            bool idle = _driver == DriverKind.None && new Vector2(v.x, v.z).sqrMagnitude < 0.0025f && Mathf.Abs(_rb.angularVelocity.y) < 0.01f;
            if (idle && Mathf.Abs(gap) < 0.01f)
            {
                if (!_rb.IsSleeping() && v.sqrMagnitude > 0f)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
                _body.Stop();
                return;
            }

            _body.x = pos.x;
            _body.z = pos.z;
            _body.heading = _rb.rotation.eulerAngles.y * Mathf.Deg2Rad;
            _body.vx = v.x;
            _body.vz = v.z;
            _body.yawRate = _rb.angularVelocity.y;
            _body.Step(dt, c);

            // Ride height follows the ground (no gravity; bumps stay cosmetic).
            float vy = gap > 0 ? Mathf.Min(gap / dt * 0.5f, 8f) : Mathf.Max(gap / dt * 0.5f, Mathf.Min(v.y, 0f) - 25f * dt);
            _rb.linearVelocity = new Vector3(_body.vx, vy, _body.vz);
            _rb.angularVelocity = new Vector3(0f, _body.yawRate, 0f);
        }

        float GroundHeight(Vector3 pos)
        {
            if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out var hit, 8f, GroundMask, QueryTriggerInteraction.Ignore)) return hit.point.y;
            if (GameServices.TryGet<IWorldQuery>(out var world)) return world.GroundHeight(pos.x, pos.z);
            return 0f;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (collision.gameObject.layer == Layers.Ground || collision.contactCount == 0) return;
            var contact = collision.GetContact(0);
            float strength = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (strength < 0.5f) return;
            var other = collision.rigidbody ? collision.rigidbody.GetComponent<Vehicle>() : null;
            RegisterImpact(strength, contact.point, contact.normal);
            // Only one of the two cars reports a car-vs-car crash globally.
            if (other && other._serial < _serial) return;
            bool byPlayer = _driver == DriverKind.Player || (other && other._driver == DriverKind.Player);
            GameEvents.RaiseImpact(contact.point, strength, byPlayer);
        }

        void RegisterImpact(float strength, Vector3 point, Vector3 normal)
        {
            var local = transform.InverseTransformDirection(normal);
            float k = Mathf.Min(strength, 15f) * 0.6f;
            _joltPitchVel += -local.z * k;
            _joltRollVel += local.x * k;
            Impacted?.Invoke(this, strength, point);
        }

        // ------------------------------------------------------------------ visuals

        protected virtual void LateUpdate()
        {
            if (_body == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float speed = ForwardSpeed;

            _wheelSpin = (_wheelSpin + speed / Mathf.Max(0.1f, rig.wheelRadius) * dt * Mathf.Rad2Deg) % 360f;
            float steerDeg = _body.steerAngle * Mathf.Rad2Deg;
            float sag = (1f - _body.tireHealth) * 0.07f;
            foreach (var w in _wheels)
            {
                if (!w.t) continue;
                w.t.localRotation = Quaternion.Euler(0f, w.front ? steerDeg : 0f, 0f) * Quaternion.Euler(_wheelSpin, 0f, 0f) * w.rot;
                w.t.localPosition = w.pos - new Vector3(0f, sag, 0f);
            }

            // Body pitch (nose up when accelerating) and roll (outward in turns), plus a damped jolt on impacts.
            float pitchT = Mathf.Clamp(-_body.accelLong * 0.006f, -0.045f, 0.045f) * Mathf.Rad2Deg;
            float rollT = Mathf.Clamp(_body.accelLat * 0.008f, -0.06f, 0.06f) * Mathf.Rad2Deg;
            float k = Mathf.Min(1f, dt * 6f);
            _pitch += (pitchT - _pitch) * k;
            _roll += (rollT - _roll) * k;
            _joltPitchVel += (-120f * _joltPitch - 9f * _joltPitchVel) * dt;
            _joltRollVel += (-120f * _joltRoll - 9f * _joltRollVel) * dt;
            _joltPitch = Mathf.Clamp(_joltPitch + _joltPitchVel * dt, -3f, 3f);
            _joltRoll = Mathf.Clamp(_joltRoll + _joltRollVel * dt, -3f, 3f);
            if (rig.body)
            {
                rig.body.localRotation = Quaternion.Euler(_pitch + _joltPitch, 0f, _roll + _joltRoll);
                rig.body.localPosition = _bodyBasePos + new Vector3(0f, Mathf.Abs(_roll) * Mathf.Deg2Rad * 0.3f - sag, 0f);
            }

            UpdateLamps(dt, speed);
            UpdateSiren(dt);
        }

        bool IsDark()
        {
            _darkCheck -= Time.deltaTime;
            if (_darkCheck > 0f) return _dark;
            _darkCheck = 0.5f;
            _dark = false;
            if (GameServices.TryGet<IGameState>(out var state))
            {
                float t = state.TimeOfDay;
                _dark = t < 6.8f || t > 19.3f || state.Rain > 0.35f;
            }
            return _dark;
        }

        void UpdateLamps(float dt, float v)
        {
            var c = _controls;
            bool driven = _driver != DriverKind.None;
            HeadlightsOn = HeadlightsOverride ?? (driven && IsDark());
            BrakeLightsOn = driven && ((c.brake > 0.05f && v > -0.3f) || (c.handbrake && Mathf.Abs(v) > 0.5f) || (c.throttle > 0.05f && v < -0.5f));
            ReverseLightsOn = driven && v < -0.4f && c.brake > 0.05f && !c.handbrake;

            _head.Set(HeadlightsOn ? LightLevels.On : _head.BaseLevel);
            _brakeLamps.Set(BrakeLightsOn ? LightLevels.On : HeadlightsOn ? LightLevels.Dim : _brakeLamps.BaseLevel);
            _reverse.Set(ReverseLightsOn ? LightLevels.On : _reverse.BaseLevel);
            if (_headLight) _headLight.enabled = HeadlightsOn;
        }

        void UpdateSiren(float dt)
        {
            bool red = false, blue = false;
            if (_siren)
            {
                _sirenT += dt;
                SirenPattern.Evaluate(model, _sirenT, out red, out blue);
            }
            SirenRedLit = red;
            SirenBlueLit = blue;

            _red?.Set(red ? LightLevels.Siren : _red.BaseLevel);
            _blue?.Set(blue ? LightLevels.Siren : _blue.BaseLevel);
            if (_redLight) _redLight.enabled = red;
            if (_blueLight) _blueLight.enabled = blue;
        }

        // ------------------------------------------------------------------ helpers

        public Pose ExitPose(bool passengerSide)
        {
            float side = passengerSide ? 1f : -1f;
            float seat = SeatZ();
            float hw = Width / 2f, hl = Length / 2f;
            var candidates = new[]
            {
                new Vector3(side * (hw + 0.85f), 0f, seat),
                new Vector3(-side * (hw + 0.85f), 0f, seat),
                new Vector3(side * (hw + 0.85f), 0f, seat - 1.5f),
                new Vector3(-side * (hw + 0.85f), 0f, seat - 1.5f),
                new Vector3(0f, 0f, _center.z - hl - 1.1f),
                new Vector3(0f, 0f, _center.z + hl + 1.1f),
                new Vector3(side * (hw + 1.8f), 0f, seat),
                new Vector3(-side * (hw + 1.8f), 0f, seat),
            };
            var rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            int mask = Layers.Solid | (1 << Layers.Character);
            Vector3 first = Vector3.zero;
            for (int i = 0; i < candidates.Length; i++)
            {
                var p = transform.position + rot * candidates[i];
                p.y = GroundHeight(p);
                if (i == 0) first = p;
                bool blocked = Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.6f, 0.35f, mask & ~(1 << Layers.Ground), QueryTriggerInteraction.Ignore);
                if (!blocked) return new Pose(p, rot);
            }
            return new Pose(first, rot);
        }

        public void Teleport(Vector3 position, float heading)
        {
            var rot = WorldMath.HeadingToRotation(heading);
            transform.SetPositionAndRotation(position, rot);
            if (_rb)
            {
                _rb.position = position;
                _rb.rotation = rot;
                if (!_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
            }
            if (_body != null)
            {
                _body.x = position.x;
                _body.z = position.z;
                _body.heading = heading;
                _body.Stop();
            }
            _pitch = _roll = _joltPitch = _joltRoll = _joltPitchVel = _joltRollVel = 0f;
            Physics.SyncTransforms();
        }
    }
}
