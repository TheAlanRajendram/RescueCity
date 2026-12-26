using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RescueCity.Vehicles.Dev
{
    /// <summary>
    /// Dev-only driver + chase camera. Keyboard: WASD/arrows drive, Space handbrake, Q siren, H horn, 1-8 switch model,
    /// T flat tyres, L headlights, N night, R reset, Tab jump to next station vehicle, Z/X ladder yaw, C/V pitch, B/G extend.
    /// Gamepad: left stick steer, RT/LT throttle/brake, A handbrake, Y siren, d-pad left/right model.
    /// </summary>
    public sealed class DevVehicleDriver : MonoBehaviour
    {
        public Vector3 spawnPoint;
        public float spawnHeading;
        public VehicleModel model = VehicleModel.Police;

        IVehicle _vehicle;
        float _steer;
        bool _parkedSpawned;
        int _stationIndex;
        Camera _cam;
        Vector3 _camVel;

        public IVehicle Vehicle => _vehicle;

        void Start()
        {
            if (!GameServices.TryGet<IVehicleFactory>(out var factory)) return;
            if (!_parkedSpawned)
            {
                _parkedSpawned = true;
                VehiclesDevArenaInstaller.SpawnParked(factory);
            }
            SpawnModel(model, spawnPoint, spawnHeading);
            _cam = Camera.main;
            if (_cam) _cam.fieldOfView = 60f;
        }

        void SpawnModel(VehicleModel m, Vector3 pos, float heading)
        {
            var factory = GameServices.Get<IVehicleFactory>();
            if (_vehicle != null)
            {
                _vehicle.Driver = DriverKind.None;
                if (!IsStationVehicle(_vehicle)) factory.Despawn(_vehicle);
            }
            model = m;
            _vehicle = factory.Spawn(m, pos, heading);
            _vehicle.Driver = DriverKind.Player;
            _vehicle.Persistent = true;
        }

        static bool IsStationVehicle(IVehicle v) =>
            GameServices.TryGet<IVehicleFactory>(out var f) && f is VehicleFactory vf && v is Vehicles.Vehicle veh && vf.ServiceVehicle(veh.ServiceRole) == veh;

        void Update()
        {
            if (_vehicle == null || !(_vehicle is Object o) || !o) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            float dt = Time.deltaTime;

            float throttle = 0f, brake = 0f, steerIn = 0f;
            bool handbrake = false;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle = 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) brake = 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steerIn -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steerIn += 1f;
                handbrake = kb.spaceKey.isPressed;
                if (kb.qKey.wasPressedThisFrame) _vehicle.SirenOn = !_vehicle.SirenOn;
                if (kb.tKey.wasPressedThisFrame) _vehicle.TireHealth = _vehicle.TireHealth > 0.5f ? 0f : 1f;
                if (kb.rKey.wasPressedThisFrame) _vehicle.Teleport(_vehicle.Transform.position + Vector3.up * 0.2f, WorldMath.RotationToHeading(_vehicle.Transform.rotation));
                if (kb.nKey.wasPressedThisFrame && GameServices.TryGet<IGameState>(out var state)) state.TimeOfDay = state.TimeOfDay > 7f && state.TimeOfDay < 19f ? 22f : 10f;
                if (kb.lKey.wasPressedThisFrame && _vehicle is Vehicles.Vehicle lv) lv.HeadlightsOverride = lv.HeadlightsOverride.HasValue ? (bool?)null : true;
                if (_vehicle is Vehicles.Vehicle hv) hv.Horn = kb.hKey.isPressed;
                if (kb.tabKey.wasPressedThisFrame) JumpToStation();
                for (int i = 0; i < 8; i++)
                {
                    if (!kb[Key.Digit1 + i].wasPressedThisFrame) continue;
                    var t = _vehicle.Transform;
                    SpawnModel((VehicleModel)i, t.position, WorldMath.RotationToHeading(t.rotation));
                    break;
                }
                if (_vehicle is IFireTruck ft)
                {
                    float yaw = (kb.xKey.isPressed ? 1f : 0f) - (kb.zKey.isPressed ? 1f : 0f);
                    float pitch = (kb.vKey.isPressed ? 1f : 0f) - (kb.cKey.isPressed ? 1f : 0f);
                    float ext = (kb.gKey.isPressed ? 1f : 0f) - (kb.bKey.isPressed ? 1f : 0f);
                    ft.LadderYaw += yaw * 0.8f * dt;
                    ft.LadderPitch += pitch * 0.5f * dt;
                    ft.LadderExtend += ext * 0.3f * dt;
                }
            }
            if (pad != null)
            {
                throttle = Mathf.Max(throttle, pad.rightTrigger.ReadValue());
                brake = Mathf.Max(brake, pad.leftTrigger.ReadValue());
                float stick = pad.leftStick.ReadValue().x;
                if (Mathf.Abs(stick) > Mathf.Abs(steerIn)) steerIn = stick;
                handbrake |= pad.buttonSouth.isPressed;
                if (pad.buttonNorth.wasPressedThisFrame) _vehicle.SirenOn = !_vehicle.SirenOn;
                if (pad.dpad.right.wasPressedThisFrame || pad.dpad.left.wasPressedThisFrame)
                {
                    int next = ((int)model + (pad.dpad.right.wasPressedThisFrame ? 1 : 7)) % 8;
                    var t = _vehicle.Transform;
                    SpawnModel((VehicleModel)next, t.position, WorldMath.RotationToHeading(t.rotation));
                }
            }
            // Keyboard steering ramps in and recentres quickly; sticks pass straight through.
            _steer = Mathf.MoveTowards(_steer, steerIn, dt * (Mathf.Abs(steerIn) > Mathf.Abs(_steer) ? 3.5f : 6f));
            _vehicle.Controls = new VehicleControls { throttle = throttle, brake = brake, steer = _steer, handbrake = handbrake };
        }

        void JumpToStation()
        {
            if (!(GameServices.Get<IVehicleFactory>() is VehicleFactory f)) return;
            _stationIndex = (_stationIndex + 1) % 3;
            var v = f.ServiceVehicle((Role)_stationIndex);
            if (!v) return;
            if (_vehicle != null)
            {
                _vehicle.Driver = DriverKind.None;
                _vehicle.Controls = VehicleControls.None;
            }
            _vehicle = v;
            model = v.Model;
            v.Driver = DriverKind.Player;
        }

        void LateUpdate()
        {
            if (!_cam || _vehicle == null || !(_vehicle is Object o) || !o) return;
            var t = _vehicle.Transform;
            float dist = Mathf.Max(6.5f, _vehicle.Length * 1.05f + 3.5f);
            float height = 2.2f + _vehicle.Length * 0.18f;
            var flatFwd = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
            if (_vehicle.ForwardSpeed < -2f) flatFwd = -flatFwd;
            var desired = t.position - flatFwd * dist + Vector3.up * height;
            _cam.transform.position = Vector3.SmoothDamp(_cam.transform.position, desired, ref _camVel, 0.25f);
            _cam.transform.rotation = Quaternion.LookRotation(t.position + Vector3.up * 1.3f - _cam.transform.position);
        }

        void OnGUI()
        {
            if (_vehicle == null) return;
            var s = $"{_vehicle.Model}  {_vehicle.SpeedKmh:0} km/h  tyres {_vehicle.TireHealth:0.0}  siren {(_vehicle.SirenOn ? "ON" : "off")}\n" +
                    "WASD drive  Space handbrake  Q siren  H horn  1-8 model  T flat tyres  L lights  N night  R reset  Tab station car\n" +
                    "Fire truck ladder: Z/X yaw  C/V pitch  B/G extend";
            GUI.color = Color.black;
            GUI.Label(new Rect(11, 11, 1200, 60), s);
            GUI.color = Color.white;
            GUI.Label(new Rect(10, 10, 1200, 60), s);
        }
    }
}
