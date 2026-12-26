using System;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Player.Dev
{
    /// <summary>
    /// Stand-in IVehicle for the Player Dev scene and tests: a kinematic box that drives from its Controls with a
    /// simple bicycle model. The real cars come from the Vehicles stream.
    /// </summary>
    public sealed class MockVehicle : MonoBehaviour, IVehicle
    {
        const float MaxSpeed = 22f, MaxReverse = 6f;
        static readonly int BlockMask = Layers.Mask(Layers.Building, Layers.Prop, Layers.Vehicle);

        VehicleModel _model;
        bool _isService;
        Role _role;
        float _length = 4.6f, _width = 2f, _height = 1.5f;
        float _speed;
        Vector3 _velocity;
        Renderer _lightRed, _lightBlue;
        Material _redOn, _blueOn, _off;
        BoxCollider _box;

        public Transform Transform => transform;
        public VehicleModel Model => _model;
        public bool IsService => _isService;
        public Role ServiceRole => _role;
        public DriverKind Driver { get; set; }
        public VehicleControls Controls { get; set; } = VehicleControls.Parked;
        public Vector3 Velocity => _velocity;
        public float ForwardSpeed => _speed;
        public float SpeedKmh => _speed * 3.6f;
        public float Length => _length;
        public float Width => _width;
        public bool SirenOn { get; set; }
        public float TireHealth { get; set; } = 1f;
        public bool Persistent { get; set; }
        public string Tag { get; set; } = "";
        public bool Horn { get; set; }
        public event Action<IVehicle, float, Vector3> Impacted;

        public static MockVehicle Create(VehicleModel model, Vector3 position, float headingDeg, Transform parent)
        {
            var go = new GameObject($"MockVehicle ({model})") { layer = Layers.Vehicle };
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, headingDeg, 0f));
            var v = go.AddComponent<MockVehicle>();
            v.Setup(model);
            return v;
        }

        void Setup(VehicleModel model)
        {
            _model = model;
            _isService = model == VehicleModel.Police || model == VehicleModel.FireTruck || model == VehicleModel.Ambulance;
            _role = model == VehicleModel.FireTruck ? Role.Fire : model == VehicleModel.Ambulance ? Role.Medic : Role.Police;
            Color body;
            switch (model)
            {
                case VehicleModel.FireTruck: _length = 8.5f; _width = 2.5f; _height = 2.8f; body = new Color(0.8f, 0.12f, 0.1f); break;
                case VehicleModel.Ambulance: _length = 5.8f; _width = 2.2f; _height = 2.4f; body = new Color(0.95f, 0.95f, 0.95f); break;
                case VehicleModel.Police: body = new Color(0.12f, 0.2f, 0.45f); break;
                default: body = new Color(0.3f, 0.6f, 0.85f); break;
            }

            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            _box = gameObject.AddComponent<BoxCollider>();
            _box.size = new Vector3(_width, _height, _length);
            _box.center = new Vector3(0f, _height * 0.5f + 0.15f, 0f);

            var dark = new Color(0.1f, 0.1f, 0.12f);
            Block(new Vector3(0f, 0.25f + _height * 0.3f, 0f), new Vector3(_width, _height * 0.5f, _length), body);
            bool boxy = model == VehicleModel.FireTruck || model == VehicleModel.Ambulance;
            if (boxy)
            {
                Block(new Vector3(0f, 0.25f + _height * 0.75f, -_length * 0.12f), new Vector3(_width * 0.98f, _height * 0.45f, _length * 0.72f), model == VehicleModel.FireTruck ? body * 0.85f : Color.white);
                Block(new Vector3(0f, 0.25f + _height * 0.7f, _length * 0.38f), new Vector3(_width * 0.9f, _height * 0.35f, _length * 0.2f), new Color(0.6f, 0.8f, 0.95f));
                if (model == VehicleModel.Ambulance)
                {
                    Block(new Vector3(_width * 0.5f, _height * 0.8f, -_length * 0.1f), new Vector3(0.02f, 0.5f, 0.15f), Color.red);
                    Block(new Vector3(_width * 0.5f, _height * 0.8f, -_length * 0.1f), new Vector3(0.02f, 0.15f, 0.5f), Color.red);
                }
                if (model == VehicleModel.FireTruck)
                    Block(new Vector3(0f, _height + 0.35f, -_length * 0.1f), new Vector3(0.5f, 0.2f, _length * 0.6f), new Color(0.75f, 0.75f, 0.78f));
            }
            else
            {
                Block(new Vector3(0f, 0.25f + _height * 0.75f, -0.2f), new Vector3(_width * 0.85f, _height * 0.42f, _length * 0.5f), new Color(0.6f, 0.8f, 0.95f));
                if (model == VehicleModel.Police)
                {
                    Block(new Vector3(0f, 0.25f + _height * 0.3f, 0f), new Vector3(_width * 1.005f, _height * 0.2f, _length * 0.5f), Color.white);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -1 : 1) * (_width * 0.5f - 0.05f);
                float z = (i < 2 ? 1 : -1) * (_length * 0.32f);
                var w = Block(new Vector3(x, 0.38f, z), new Vector3(0.76f, 0.15f, 0.76f), dark, PrimitiveType.Cylinder);
                w.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            if (_isService)
            {
                float top = boxy ? 0.25f + _height + 0.05f : 0.25f + _height * 0.96f + 0.05f;
                float zBar = boxy ? _length * 0.38f : -0.2f;
                _off = Mat(new Color(0.25f, 0.25f, 0.28f));
                _redOn = Mat(new Color(1f, 0.15f, 0.1f));
                _blueOn = Mat(new Color(0.15f, 0.35f, 1f));
                _lightRed = Block(new Vector3(-0.3f, top, zBar), new Vector3(0.55f, 0.14f, 0.25f), Color.red).GetComponent<Renderer>();
                _lightBlue = Block(new Vector3(0.3f, top, zBar), new Vector3(0.55f, 0.14f, 0.25f), Color.blue).GetComponent<Renderer>();
            }
        }

        Transform Block(Vector3 pos, Vector3 size, Color color, PrimitiveType type = PrimitiveType.Cube)
        {
            var go = GameObject.CreatePrimitive(type);
            DestroyImmediate(go.GetComponent<Collider>());
            go.layer = Layers.Vehicle;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = Mat(color);
            return go.transform;
        }

        static Material Mat(Color c)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var m = new Material(tmp.GetComponent<Renderer>().sharedMaterial) { color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            DestroyImmediate(tmp);
            return m;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var c = Controls;
            float throttle = Mathf.Clamp01(c.throttle), brake = Mathf.Clamp01(c.brake);
            if (c.handbrake) _speed = Mathf.MoveTowards(_speed, 0f, 14f * dt);
            if (throttle > 0f) _speed += throttle * (_speed < 0f ? 12f : 6f) * dt;
            if (brake > 0f)
            {
                if (_speed > 0.3f) _speed -= brake * 12f * dt;
                else if (!c.handbrake) _speed -= brake * 4f * dt;
            }
            if (throttle <= 0f && brake <= 0f) _speed = Mathf.MoveTowards(_speed, 0f, 1.5f * dt);
            _speed = Mathf.Clamp(_speed, -MaxReverse, MaxSpeed);

            float steerRate = 70f * Mathf.Clamp01(Mathf.Abs(_speed) / 4f) * Mathf.Sign(_speed) * Mathf.Lerp(1f, 0.45f, Mathf.Abs(_speed) / MaxSpeed);
            var rot = transform.rotation * Quaternion.Euler(0f, Mathf.Clamp(c.steer, -1f, 1f) * steerRate * dt, 0f);
            var step = rot * Vector3.forward * (_speed * dt);

            if (Mathf.Abs(_speed) > 0.01f)
            {
                var half = _box.size * 0.5f - Vector3.one * 0.05f;
                var center = transform.TransformPoint(_box.center);
                foreach (var hit in Physics.BoxCastAll(center, half, step.normalized, rot, step.magnitude + 0.05f, BlockMask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.transform.IsChildOf(transform) || hit.distance <= 0f) continue;
                    Impacted?.Invoke(this, Mathf.Abs(_speed), hit.point);
                    _speed = 0f;
                    step = Vector3.zero;
                    break;
                }
            }
            transform.SetPositionAndRotation(transform.position + step, rot);
            _velocity = step / dt;

            if (_lightRed)
            {
                bool phase = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
                _lightRed.sharedMaterial = SirenOn && phase ? _redOn : _off;
                _lightBlue.sharedMaterial = SirenOn && !phase ? _blueOn : _off;
            }
        }

        public Pose ExitPose(bool passengerSide)
        {
            float side = passengerSide ? 1f : -1f;
            var p = transform.position + transform.right * (side * (_width * 0.5f + 0.8f)) + transform.forward * (_length * 0.12f);
            return new Pose(p, transform.rotation * Quaternion.Euler(0f, side * 90f, 0f));
        }

        public void Teleport(Vector3 position, float heading)
        {
            transform.SetPositionAndRotation(position, WorldMath.HeadingToRotation(heading));
            _speed = 0f;
            _velocity = Vector3.zero;
        }
    }
}
