using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Player
{
    /// <summary>
    /// The player: third-person CharacterController on foot, driver of an IVehicle otherwise.
    /// Reads an <see cref="IPlayerInput"/> (the shared controls asset by default) and talks to other systems only via contracts.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour, IPlayer
    {
        public const float WalkSpeed = 3.4f;
        public const float RunSpeed = 7.2f;
        public const float Gravity = 20f;
        public const float JumpSpeed = 6.4f;
        public const float Height = 1.8f;
        public const float Radius = 0.35f;
        /// <summary>The vehicle must be slower than this (km/h) to get out with the interact key.</summary>
        public const float ExitMaxKmh = 4f;
        public const string ExitPrompt = "Get out";

        static readonly int ExitBlockMask = Layers.Mask(Layers.Building, Layers.Vehicle, Layers.Prop);
        static readonly int GroundProbeMask = Layers.Mask(Layers.Ground);

        CharacterController _cc;
        Vector3 _velocity;
        float _vy;
        bool _grounded = true;
        Vector3 _groundNormal = Vector3.up;
        Vector3? _leashAnchor;
        float _leashLength;
        IVehicle _vehicle;
        Role _role = Role.Police;
        string _prompt;
        IHud _promptHud;

        public IPlayerInput Input { get; set; }
        public PlayerCameraRig CameraRig { get; set; }
        public PlayerVisual Visual { get; private set; }
        /// <summary>False for inactive heroes standing in the world while another character is controlled.</summary>
        public bool IsActive { get; set; } = true;
        /// <summary>False in multi-character mode so each hero keeps their own uniform when driving any vehicle.</summary>
        public bool ChangeRoleOnVehicleEnter { get; set; } = true;
        public string CharacterName { get; set; } = "";

        public Transform Transform => transform;
        public Vector3 Position => VehicleAlive ? _vehicle.Transform.position : transform.position;
        public float Heading => WorldMath.RotationToHeading(VehicleAlive ? _vehicle.Transform.rotation : transform.rotation);
        public Role Role => _role;
        public IVehicle Vehicle => _vehicle;
        public bool InVehicle => _vehicle != null;
        public bool InputLocked { get; set; }

        public bool Grounded => _grounded;
        /// <summary>Horizontal velocity on foot (m/s).</summary>
        public Vector3 Velocity => _velocity;
        public Vector3? LeashAnchor => _leashAnchor;
        public float LeashLength => _leashLength;
        /// <summary>Label of the interaction prompt currently shown, or null.</summary>
        public string CurrentPrompt => _prompt;
        /// <summary>True while the Use button is held on foot (hose spraying etc.).</summary>
        public bool UsingTool { get; private set; }

        bool VehicleAlive => _vehicle != null && (!(_vehicle is Object o) || o) && _vehicle.Transform;

        void Awake()
        {
            gameObject.layer = Layers.Character;
            _cc = GetComponent<CharacterController>();
            _cc.height = Height;
            _cc.radius = Radius;
            _cc.skinWidth = 0.04f;
            _cc.center = new Vector3(0f, Height * 0.5f + _cc.skinWidth, 0f);
            _cc.stepOffset = 0.45f;
            _cc.slopeLimit = 46f;
            _cc.minMoveDistance = 0f;
            _cc.excludeLayers = ~(Layers.Solid | Layers.Mask(Layers.Character));
            Visual = GetComponent<PlayerVisual>();
            if (!Visual) Visual = gameObject.AddComponent<PlayerVisual>();
            Visual.Build(_role);
        }

        void OnDestroy()
        {
            if (GameServices.TryGet<IPlayer>(out var p) && ReferenceEquals(p, this)) GameServices.Unregister<IPlayer>(this);
        }

        static bool Playing => !GameServices.TryGet<IGameState>(out var s) || s.Mode == GameMode.Play;

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (_vehicle != null && !VehicleAlive) DetachFromLostVehicle();

            bool control = IsActive && Playing && !InputLocked && Input != null;
            bool interact = control && Input.Pressed(PlayerButton.Interact);

            if (_vehicle != null)
            {
                if (IsActive) UpdateVehicle(control);
            }
            else UpdateFoot(dt, control);

            if (IsActive) UpdateInteraction(control, interact);

            float speed = InVehicle ? 0f : new Vector2(_cc.velocity.x, _cc.velocity.z).magnitude;
            Visual.Tick(speed, _grounded, InVehicle, UsingTool, dt);
        }

        void LateUpdate()
        {
            if (VehicleAlive) transform.SetPositionAndRotation(_vehicle.Transform.position, _vehicle.Transform.rotation);
        }

        void UpdateFoot(float dt, bool control)
        {
            Vector2 move = control ? Input.Move : Vector2.zero;
            float camYaw = CameraRig ? CameraRig.Yaw : transform.eulerAngles.y;
            var dir = PlayerMath.CameraRelative(move, camYaw);
            bool sprint = control && Input.Held(PlayerButton.Sprint);
            UsingTool = control && Input.Held(PlayerButton.Use);
            var target = dir * ((sprint ? RunSpeed : WalkSpeed) * (UsingTool ? 0.6f : 1f));
            _velocity = PlayerMath.Accelerate(_velocity, target, _grounded ? 28f : 9f, _grounded ? 36f : 4f, dt);

            // Slide off slopes that are too steep to stand on.
            if (_grounded && _groundNormal.y < Mathf.Cos(_cc.slopeLimit * Mathf.Deg2Rad))
                _velocity += new Vector3(_groundNormal.x, 0f, _groundNormal.z).normalized * (6f * dt);

            bool jump = control && Input.Pressed(PlayerButton.Handbrake);
            if (_grounded && jump)
            {
                _vy = JumpSpeed;
                _grounded = false;
                Visual.TriggerJump();
            }
            else if (_grounded) _vy = -2f;
            else _vy -= Gravity * dt;

            var pos = transform.position;
            var disp = (_velocity + Vector3.up * _vy) * dt;
            if (_leashAnchor.HasValue)
            {
                var next = PlayerMath.ClampToLeash(pos + disp, _leashAnchor.Value, _leashLength);
                disp = next - pos;
            }

            _groundNormal = Vector3.up;
            _cc.Move(disp);
            bool wasGrounded = _grounded;
            _grounded = _cc.isGrounded;
            if (_vy > 0f && (_cc.collisionFlags & CollisionFlags.Above) != 0) _vy = 0f;

            // The world's ground height is a floor even where no collider exists yet (stub world, unloaded tiles).
            pos = transform.position;
            float floor = GroundHeight(pos.x, pos.z);
            if (pos.y < floor + 0.001f && _vy <= 0f)
            {
                if (pos.y < floor) SetPosition(new Vector3(pos.x, floor, pos.z));
                _grounded = true;
            }
            if (_grounded && !wasGrounded) _vy = -2f;

            // Keep the leash even if the anchor moved or we were pushed.
            if (_leashAnchor.HasValue)
            {
                pos = transform.position;
                var clamped = PlayerMath.ClampToLeash(pos, _leashAnchor.Value, _leashLength);
                if ((clamped - pos).sqrMagnitude > 1e-6f) SetPosition(clamped);
            }

            // Turn toward motion (or the camera direction while using a tool).
            float yaw = transform.eulerAngles.y;
            if (UsingTool) yaw = PlayerMath.DampAngle(yaw, camYaw, 14f, dt);
            else if (_velocity.sqrMagnitude > 0.04f) yaw = PlayerMath.DampAngle(yaw, PlayerMath.YawOf(_velocity), 12f, dt);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > 0.1f && hit.point.y < transform.position.y + _cc.radius) _groundNormal = hit.normal;
        }

        void UpdateVehicle(bool control)
        {
            UsingTool = false;
            var c = VehicleControls.Parked;
            if (control)
            {
                c = new VehicleControls
                {
                    throttle = Input.Accelerate,
                    brake = Input.Brake,
                    steer = Input.Steer,
                    handbrake = Input.Held(PlayerButton.Handbrake),
                };
                if (Input.Pressed(PlayerButton.Siren) && _vehicle.IsService) _vehicle.SirenOn = !_vehicle.SirenOn;
            }
            _vehicle.Horn = control && Input.Held(PlayerButton.Horn);
            _vehicle.Controls = c;
        }

        void UpdateInteraction(bool control, bool interact)
        {
            IInteractable best = null;
            string prompt = null;
            if (control)
            {
                if (GameServices.TryGet<IInteractionRegistry>(out var reg)) best = reg.FindBest(Position, InVehicle);
                prompt = best?.Label;
                if (best == null && InVehicle && CanExitNow) prompt = ExitPrompt;
            }

            GameServices.TryGet<IHud>(out var hud);
            if (prompt != _prompt || !ReferenceEquals(hud, _promptHud))
            {
                _prompt = prompt;
                _promptHud = hud;
                hud?.SetPrompt(prompt, PlayerControls.Interact);
            }

            if (!interact) return;
            if (best != null)
            {
                bool onFoot = !InVehicle;
                best.Use();
                if (onFoot && !InVehicle) Visual.TriggerWave();
            }
            else if (InVehicle && CanExitNow)
            {
                ExitVehicle();
            }
        }

        bool CanExitNow => VehicleAlive && Mathf.Abs(_vehicle.SpeedKmh) < ExitMaxKmh;

        public void SetRole(Role role)
        {
            if (role == _role && Visual && Visual.Model) return;
            _role = role;
            Visual.Build(role);
            Visual.SetVisible(!InVehicle);
            GameEvents.RaiseRoleChanged(role);
        }

        public bool EnterVehicle(IVehicle vehicle)
        {
            if (vehicle == null || _vehicle != null) return false;
            if (vehicle is Object o && !o) return false;
            _vehicle = vehicle;
            vehicle.Driver = DriverKind.Player;
            vehicle.Persistent = true;
            vehicle.Controls = VehicleControls.None;
            _velocity = Vector3.zero;
            _vy = 0f;
            UsingTool = false;
            _cc.enabled = false;
            Visual.SetVisible(false);
            if (ChangeRoleOnVehicleEnter && vehicle.IsService) SetRole(vehicle.ServiceRole);
            LateUpdate();
            if (IsActive && CameraRig) CameraRig.OnEnterVehicle(vehicle);
            if (IsActive) GameEvents.RaisePlayerEnteredVehicle(vehicle);
            return true;
        }

        public bool ExitVehicle()
        {
            if (_vehicle == null) return false;
            if (!VehicleAlive)
            {
                DetachFromLostVehicle();
                return true;
            }
            if (!TryFindExit(_vehicle, out var pose)) return false;
            var v = _vehicle;
            v.Controls = VehicleControls.Parked;
            v.Horn = false;
            v.Driver = DriverKind.None;
            Leave(pose.position, pose.rotation.eulerAngles.y);
            GameEvents.RaisePlayerExitedVehicle(v);
            return true;
        }

        /// <summary>Finds a free spot beside the vehicle: driver side first, then passenger side.</summary>
        public bool TryFindExit(IVehicle vehicle, out Pose pose)
        {
            Physics.SyncTransforms();
            foreach (bool passenger in new[] { false, true })
            {
                pose = vehicle.ExitPose(passenger);
                var p = pose.position;
                p.y = ProbeGround(p, vehicle.Transform.position.y);
                pose.position = p;
                var bottom = p + Vector3.up * (Radius + 0.1f);
                var top = p + Vector3.up * (Height - Radius);
                if (!Physics.CheckCapsule(bottom, top, Radius * 0.9f, ExitBlockMask, QueryTriggerInteraction.Ignore)) return true;
            }
            pose = default;
            return false;
        }

        float ProbeGround(Vector3 p, float fallback)
        {
            float floor = GroundHeight(p.x, p.z);
            if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var hit, 4f, GroundProbeMask, QueryTriggerInteraction.Ignore))
                return Mathf.Max(hit.point.y, floor);
            return Mathf.Max(Mathf.Min(fallback, p.y), floor);
        }

        void DetachFromLostVehicle()
        {
            var v = _vehicle;
            var p = transform.position;
            Leave(new Vector3(p.x, GroundHeight(p.x, p.z), p.z), transform.eulerAngles.y);
            GameEvents.RaisePlayerExitedVehicle(v);
        }

        void Leave(Vector3 position, float yaw)
        {
            _vehicle = null;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            _cc.enabled = true;
            _velocity = Vector3.zero;
            _vy = 0f;
            _grounded = true;
            Visual.SetVisible(true);
            if (CameraRig) CameraRig.OnExitVehicle();
        }

        public void Teleport(Vector3 position, float heading)
        {
            if (VehicleAlive)
            {
                _vehicle.Teleport(position, heading);
                LateUpdate();
            }
            else
            {
                SetPosition(position);
                transform.rotation = WorldMath.HeadingToRotation(heading);
                _velocity = Vector3.zero;
                _vy = 0f;
            }
            if (CameraRig) CameraRig.Snap();
        }

        public void ClearPromptCache()
        {
            _prompt = null;
            _promptHud = null;
        }

        public void ParkAndIdle()
        {
            UsingTool = false;
            _velocity = Vector3.zero;
            if (VehicleAlive)
            {
                _vehicle.Controls = VehicleControls.Parked;
                _vehicle.Horn = false;
            }
        }

        public void SetLeash(Vector3? anchor, float length)
        {
            _leashAnchor = anchor;
            _leashLength = Mathf.Max(0f, length);
        }

        void SetPosition(Vector3 p)
        {
            bool was = _cc.enabled;
            _cc.enabled = false;
            transform.position = p;
            _cc.enabled = was && _vehicle == null;
        }

        static float GroundHeight(float x, float z) => GameServices.TryGet<IWorldQuery>(out var w) ? w.GroundHeight(x, z) : float.NegativeInfinity;

        /// <summary>Spawns the player in front of the given station entrance, facing away from the door.</summary>
        public void SpawnAt(Pose entrance)
        {
            var fwd = entrance.rotation * Vector3.forward;
            var p = entrance.position + fwd * 0.5f;
            p.y = Mathf.Max(p.y, GroundHeight(p.x, p.z));
            Teleport(p, WorldMath.RotationToHeading(entrance.rotation));
        }
    }
}
