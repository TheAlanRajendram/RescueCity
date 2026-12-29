using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RescueCity.Player
{
    /// <summary>
    /// Manages the 3 distinct playable heroes (Officer Maya, Firefighter Sam, EMT Leo).
    /// Each character stays physically in the world where you leave them, keeps their own uniform/identity,
    /// and swapping to a character (keys 1/2/3 or mission start) brings their service vehicle right next to them.
    /// </summary>
    public sealed class CharacterRoster : MonoBehaviour, ICharacterRoster
    {
        public static string NameFor(Role r) => r == Role.Police ? "Officer Maya" : r == Role.Fire ? "Firefighter Sam" : "EMT Leo";

        const float VehicleAlreadyNearDist = 16f;
        static readonly int ObstacleMask = Layers.Mask(Layers.Building, Layers.Prop, Layers.Vehicle);

        readonly Dictionary<Role, PlayerController> _chars = new Dictionary<Role, PlayerController>();
        PlayerCameraRig _cameraRig;
        GameMode _lastMode = GameMode.Loading;
        bool _syncedFromSave;

        public Role ActiveRole { get; private set; } = Role.Police;
        public event Action<Role, IPlayer> ActiveChanged;

        public void Init(PlayerCameraRig cameraRig, PlayerController police, PlayerController fire, PlayerController medic)
        {
            _cameraRig = cameraRig;
            _chars[Role.Police] = police;
            _chars[Role.Fire] = fire;
            _chars[Role.Medic] = medic;
            foreach (var kv in _chars)
            {
                var c = kv.Value;
                c.CharacterName = NameFor(kv.Key);
                c.ChangeRoleOnVehicleEnter = false;
                c.IsActive = kv.Key == Role.Police;
            }
            ActiveRole = Role.Police;
            GameEvents.ModeChanged += OnModeChanged;
        }

        public IPlayer GetCharacter(Role role) => _chars.TryGetValue(role, out var c) ? c : null;

        void OnDestroy()
        {
            GameEvents.ModeChanged -= OnModeChanged;
            if (GameServices.TryGet<ICharacterRoster>(out var r) && ReferenceEquals(r, this))
                GameServices.Unregister<ICharacterRoster>(this);
        }

        void OnModeChanged(GameMode mode)
        {
            // Restore the hero saved in Progress.lastRole once when entering Play from Title/Loading.
            if (mode == GameMode.Play && (_lastMode == GameMode.Title || _lastMode == GameMode.Loading) && !_syncedFromSave)
            {
                _syncedFromSave = true;
                var want = GameServices.TryGet<IGameState>(out var gs) && gs.Progress != null ? gs.Progress.lastRole : ActiveRole;
                if (want != ActiveRole) SwitchTo(want, true, false);
                else if (_chars.TryGetValue(ActiveRole, out var cur)) EnsureServiceVehicleNearby(ActiveRole, cur);
            }
            if (mode == GameMode.Title) _syncedFromSave = false;
            _lastMode = mode;
        }

        void Update()
        {
            if (GameServices.TryGet<IGameState>(out var gs) && gs.Mode != GameMode.Play) return;
            var active = _chars.TryGetValue(ActiveRole, out var cur) ? cur : null;
            if (active != null && active.InputLocked) return;

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) SwitchTo(Role.Police, true);
            else if (kb.digit2Key.wasPressedThisFrame) SwitchTo(Role.Fire, true);
            else if (kb.digit3Key.wasPressedThisFrame) SwitchTo(Role.Medic, true);
        }

        public bool SwitchTo(Role role, bool bringVehicle = true) => SwitchTo(role, bringVehicle, true);

        bool SwitchTo(Role role, bool bringVehicle, bool showToast)
        {
            if (!_chars.TryGetValue(role, out var target) || !target) return false;

            if (ActiveRole == role && target.IsActive)
            {
                if (bringVehicle) EnsureServiceVehicleNearby(role, target);
                return true;
            }

            if (_chars.TryGetValue(ActiveRole, out var prev) && prev)
            {
                prev.IsActive = false;
                prev.ParkAndIdle();
                prev.ClearPromptCache();
            }

            ActiveRole = role;
            target.IsActive = true;
            target.ClearPromptCache();
            GameServices.Register<IPlayer>(target);

            if (bringVehicle) EnsureServiceVehicleNearby(role, target);
            if (_cameraRig) _cameraRig.SetTarget(target);

            if (GameServices.TryGet<IGameState>(out var gs) && gs.Progress != null)
                gs.Progress.lastRole = role;

            GameEvents.RaiseRoleChanged(role);
            ActiveChanged?.Invoke(role, target);
            if (showToast)
            {
                GameEvents.RaiseToast($"Switched to {NameFor(role)}!", ToastKind.Info);
                GameEvents.RaiseSound(UiSound.Click);
            }
            return true;
        }

        /// <summary>Places the character's matching service vehicle right next to them unless they're in it or it's already nearby.</summary>
        public void EnsureServiceVehicleNearby(Role role, PlayerController character)
        {
            if (!character) return;
            if (character.InVehicle && character.Vehicle != null && character.Vehicle.IsService && character.Vehicle.ServiceRole == role)
                return;
            if (!GameServices.TryGet<IVehicleFactory>(out var vf)) return;
            var v = vf.GetServiceVehicle(role);
            if (v == null || !v.Transform) return;

            // Never snatch a vehicle that another hero is currently sitting inside.
            foreach (var kv in _chars)
                if (kv.Key != role && kv.Value && kv.Value.Vehicle == v)
                    return;

            var charPos = character.Position;
            if (Vector2.Distance(new Vector2(v.Transform.position.x, v.Transform.position.z), new Vector2(charPos.x, charPos.z)) <= VehicleAlreadyNearDist)
                return;

            float heading = character.Heading;
            var fwd = new Vector3(Mathf.Sin(heading), 0f, Mathf.Cos(heading));
            var right = new Vector3(fwd.z, 0f, -fwd.x);
            float sideDist = Mathf.Max(4.2f, v.Width * 0.5f + 2.4f);
            float backDist = Mathf.Max(6.0f, v.Length * 0.5f + 2.8f);

            var candidates = new[]
            {
                (pos: charPos + right * sideDist, h: heading),
                (pos: charPos - right * sideDist, h: heading),
                (pos: charPos - fwd * backDist, h: heading),
                (pos: charPos + fwd * backDist, h: heading),
            };

            Vector3 chosen = candidates[0].pos;
            float chosenHeading = heading;
            bool found = false;
            float halfW = v.Width * 0.55f;
            float halfL = v.Length * 0.55f;

            foreach (var c in candidates)
            {
                var p = c.pos;
                p.y = GroundY(p.x, p.z);
                if (!Physics.CheckBox(p + Vector3.up * 1.1f, new Vector3(halfW, 0.9f, halfL), WorldMath.HeadingToRotation(c.h), ObstacleMask, QueryTriggerInteraction.Ignore))
                {
                    chosen = p;
                    chosenHeading = c.h;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                var road = RoadGraph.SnapToRoad(charPos.x, charPos.z);
                bool vertical = Mathf.Abs(road.z - charPos.z) < 0.1f;
                chosen = vertical
                    ? new Vector3(road.x + 4.2f, GroundY(road.x + 4.2f, road.z), road.z)
                    : new Vector3(road.x, GroundY(road.x, road.z - 4.2f), road.z - 4.2f);
                chosenHeading = vertical ? 0f : Mathf.PI * 0.5f;
            }

            v.Teleport(chosen, chosenHeading);
            v.Driver = DriverKind.None;
            v.Controls = VehicleControls.Parked;
            v.Horn = false;
            v.Persistent = true;
        }

        static float GroundY(float x, float z) => GameServices.TryGet<IWorldQuery>(out var w) ? w.GroundHeight(x, z) + 0.05f : 0.05f;
    }
}
