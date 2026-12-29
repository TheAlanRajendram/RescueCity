using RescueCity.Contracts;
using Unity.Cinemachine;
using UnityEngine;

namespace RescueCity.Player
{
    /// <summary>
    /// Cinemachine 3 rig: an orbiting shoulder camera on foot and a chase camera in vehicles, blended by priority.
    /// Both use ThirdPersonFollow on a pivot this rig rotates (yaw/pitch from look input); the follow's obstacle
    /// avoidance keeps the camera in front of solid geometry.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerCameraRig : MonoBehaviour
    {
        public const float FootFov = 55f;
        public const float CarFov = 58f;
        public const float RecenterDelay = 1.5f;
        public const float MinPitch = -35f;
        public const float MaxPitch = 70f;
        const int Active = 20, Inactive = 10;

        PlayerController _player;
        Transform _footPivot, _carPivot;
        CinemachineCamera _foot, _car;
        CinemachineThirdPersonFollow _footFollow, _carFollow;
        Camera _brainCamera;
        float _carYaw, _carPitch = 14f, _lookTimer, _carDist = 9f, _carFov = CarFov;

        /// <summary>Camera yaw in degrees used for camera-relative movement.</summary>
        public float Yaw { get; private set; }
        public float Pitch { get; private set; } = 12f;
        public float CarYaw => _carYaw;
        public float LookTimer => _lookTimer;
        public bool LookingBehind { get; private set; }
        public CinemachineCamera FootCamera => _foot;
        public CinemachineCamera CarCamera => _car;

        public void Init(PlayerController player)
        {
            _player = player;
            player.CameraRig = this;

            _footPivot = new GameObject("FootPivot").transform;
            _footPivot.SetParent(transform, false);
            _carPivot = new GameObject("CarPivot").transform;
            _carPivot.SetParent(transform, false);

            _foot = CreateCamera("CM Foot", _footPivot, FootFov, out _footFollow);
            _footFollow.ShoulderOffset = new Vector3(0.45f, 0.2f, 0f);
            _footFollow.VerticalArmLength = 0.25f;
            _footFollow.CameraDistance = 4.4f;
            _footFollow.Damping = new Vector3(0.1f, 0.25f, 0.3f);
            var footObstacles = _footFollow.AvoidObstacles;
            footObstacles.Enabled = true;
            footObstacles.CollisionFilter = Layers.Solid;
            footObstacles.CameraRadius = 0.25f;
            footObstacles.DampingIntoCollision = 0f;
            footObstacles.DampingFromCollision = 0.4f;
            _footFollow.AvoidObstacles = footObstacles;

            _car = CreateCamera("CM Vehicle", _carPivot, CarFov, out _carFollow);
            _carFollow.ShoulderOffset = Vector3.zero;
            _carFollow.VerticalArmLength = 0f;
            _carFollow.CameraDistance = _carDist;
            _carFollow.Damping = new Vector3(0.15f, 0.3f, 0.25f);
            var carObstacles = _carFollow.AvoidObstacles;
            carObstacles.Enabled = true;
            // The driven vehicle sits inside the arm, so vehicles are not obstacles for the chase camera.
            carObstacles.CollisionFilter = Layers.Mask(Layers.Ground, Layers.Building, Layers.Prop);
            carObstacles.CameraRadius = 0.3f;
            carObstacles.DampingIntoCollision = 0f;
            carObstacles.DampingFromCollision = 0.6f;
            _carFollow.AvoidObstacles = carObstacles;

            SetActive(false);
            EnsureBrain();
            Snap();
        }

        CinemachineCamera CreateCamera(string name, Transform pivot, float fov, out CinemachineThirdPersonFollow follow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var cam = go.AddComponent<CinemachineCamera>();
            cam.Follow = pivot;
            var lens = cam.Lens;
            lens.FieldOfView = fov;
            lens.NearClipPlane = 0.2f;
            lens.FarClipPlane = 3000f;
            cam.Lens = lens;
            follow = go.AddComponent<CinemachineThirdPersonFollow>();
            follow.CameraSide = 1f;
            return cam;
        }

        void EnsureBrain()
        {
            var cam = Camera.main;
            if (cam == _brainCamera && cam) return;
            if (!cam)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                go.transform.SetParent(transform, false);
                cam = go.AddComponent<Camera>();
                cam.nearClipPlane = 0.2f;
                cam.farClipPlane = 3000f;
                go.AddComponent<AudioListener>();
            }
            if (!cam.GetComponent<CinemachineBrain>())
            {
                var brain = cam.gameObject.AddComponent<CinemachineBrain>();
                brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.8f);
            }
            _brainCamera = cam;
        }

        void SetActive(bool vehicle)
        {
            _foot.Priority = vehicle ? Inactive : Active;
            _car.Priority = vehicle ? Active : Inactive;
        }

        public void OnEnterVehicle(IVehicle vehicle)
        {
            _carYaw = Yaw;
            _carPitch = Mathf.Clamp(Pitch, 5f, 25f);
            _carDist = PlayerMath.ChaseDistance(vehicle.Length, 0f);
            _carFollow.CameraDistance = _carDist;
            _lookTimer = 0f;
            UpdatePivots(0f);
            SetActive(true);
        }

        public void OnExitVehicle()
        {
            Yaw = _carYaw;
            Pitch = 12f;
            UpdatePivots(0f);
            SetActive(false);
        }

        /// <summary>Sets the on-foot orbit angles directly (cutscenes, dev tools).</summary>
        public void SetView(float yaw, float pitch)
        {
            Yaw = Mathf.Repeat(yaw, 360f);
            Pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
            _carYaw = yaw;
            _lookTimer = RecenterDelay;
        }

        public void SetTarget(PlayerController player)
        {
            if (!player) return;
            _player = player;
            player.CameraRig = this;
            if (player.InVehicle && player.Vehicle != null)
            {
                _carDist = PlayerMath.ChaseDistance(player.Vehicle.Length, 0f);
                _carFollow.CameraDistance = _carDist;
                SetActive(true);
            }
            else
            {
                SetActive(false);
            }
            Snap();
        }

        /// <summary>Puts the camera behind the player / vehicle immediately (after teleports).</summary>
        public void Snap()
        {
            if (!_player) return;
            float heading = _player.Heading * Mathf.Rad2Deg;
            Yaw = _carYaw = heading;
            Pitch = 12f;
            _lookTimer = 0f;
            UpdatePivots(0f);
            if (_foot) _foot.PreviousStateIsValid = false;
            if (_car) _car.PreviousStateIsValid = false;
        }

        void LateUpdate()
        {
            if (!_player) return;
            EnsureBrain();
            float dt = Time.deltaTime;
            bool playing = !GameServices.TryGet<IGameState>(out var s) || s.Mode == GameMode.Play;
            var input = playing ? _player.Input : null;
            var look = input?.Look ?? Vector2.zero;
            LookingBehind = input != null && _player.InVehicle && input.Held(PlayerButton.CameraBehind);

            if (_player.InVehicle)
            {
                if (look.sqrMagnitude > 1e-6f)
                {
                    _carYaw += look.x;
                    _carPitch = Mathf.Clamp(_carPitch + look.y, -10f, 50f);
                    _lookTimer = RecenterDelay;
                }
                else _lookTimer -= dt;
            }
            else
            {
                Yaw = Mathf.Repeat(Yaw + look.x, 360f);
                Pitch = Mathf.Clamp(Pitch + look.y, MinPitch, MaxPitch);
                // CameraBehind on foot swings the camera back behind the character.
                if (input != null && input.Held(PlayerButton.CameraBehind) && dt > 0f)
                {
                    Yaw = PlayerMath.DampAngle(Yaw, _player.transform.eulerAngles.y, 10f, dt);
                    Pitch = PlayerMath.Damp(Pitch, 12f, 10f, dt);
                }
            }
            UpdatePivots(dt);
        }

        void UpdatePivots(float dt)
        {
            if (!_player || !_footPivot) return;
            var v = _player.Vehicle;
            if (v != null && v.Transform)
            {
                float speed = v.ForwardSpeed;
                if (_lookTimer <= 0f && Mathf.Abs(speed) > 1f && dt > 0f)
                {
                    float vehicleYaw = v.Transform.eulerAngles.y;
                    float behind = speed < -2f ? vehicleYaw + 180f : vehicleYaw;
                    _carYaw = PlayerMath.DampAngle(_carYaw, behind, 2.5f, dt);
                    _carPitch = PlayerMath.Damp(_carPitch, 14f, 2f, dt);
                }
                float yaw = _carYaw + (LookingBehind ? 180f : 0f);
                _carPivot.SetPositionAndRotation(v.Transform.position + Vector3.up * PlayerMath.ChaseHeight(v.Length), Quaternion.Euler(_carPitch, yaw, 0f));
                float wantDist = PlayerMath.ChaseDistance(v.Length, speed);
                _carDist = dt > 0f ? PlayerMath.Damp(_carDist, wantDist, 4f, dt) : wantDist;
                _carFollow.CameraDistance = _carDist;
                _carFov = dt > 0f ? PlayerMath.Damp(_carFov, PlayerMath.ChaseFov(CarFov, speed), 3f, dt) : CarFov;
                var lens = _car.Lens;
                lens.FieldOfView = _carFov;
                _car.Lens = lens;
                // Keep the foot pivot near the vehicle so the blend back on exit is short.
                _footPivot.position = _carPivot.position;
            }
            else
            {
                _footPivot.SetPositionAndRotation(_player.transform.position + Vector3.up * 1.55f, Quaternion.Euler(Pitch, Yaw, 0f));
            }
        }
    }
}
