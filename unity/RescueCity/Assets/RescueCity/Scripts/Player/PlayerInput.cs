using System.Collections.Generic;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RescueCity.Player
{
    public enum PlayerButton { Handbrake, Sprint, Interact, Use, Siren, Horn, Spikes, CameraBehind }

    /// <summary>What the player controller and camera read each frame. Swappable for tests and replays.</summary>
    public interface IPlayerInput
    {
        Vector2 Move { get; }
        /// <summary>Camera (yaw, pitch) change in degrees for this frame; sensitivity and invert-Y already applied.</summary>
        Vector2 Look { get; }
        float Accelerate { get; }
        float Brake { get; }
        float Steer { get; }
        bool Held(PlayerButton button);
        /// <summary>True on the frame the button went down. Call at most once per button per frame.</summary>
        bool Pressed(PlayerButton button);
    }

    /// <summary>Reads the Gameplay map of the shared controls asset.</summary>
    public sealed class InputActionPlayerInput : IPlayerInput
    {
        readonly InputAction _move, _look, _accel, _brake, _steer;
        readonly InputAction[] _buttons;

        public InputActionPlayerInput(InputActionAsset asset)
        {
            var map = asset.FindActionMap(PlayerControls.GameplayMap, true);
            _move = map.FindAction(PlayerControls.Move, true);
            _look = map.FindAction(PlayerControls.Look, true);
            _accel = map.FindAction(PlayerControls.Accelerate, true);
            _brake = map.FindAction(PlayerControls.Brake, true);
            _steer = map.FindAction(PlayerControls.Steer, true);
            _buttons = new[]
            {
                map.FindAction(PlayerControls.Handbrake, true),
                map.FindAction(PlayerControls.Sprint, true),
                map.FindAction(PlayerControls.Interact, true),
                map.FindAction(PlayerControls.Use, true),
                map.FindAction(PlayerControls.Siren, true),
                map.FindAction(PlayerControls.Horn, true),
                map.FindAction(PlayerControls.Spikes, true),
                map.FindAction(PlayerControls.CameraBehind, true),
            };
        }

        public Vector2 Move => Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);

        public Vector2 Look
        {
            get
            {
                var raw = _look.ReadValue<Vector2>();
                if (raw.sqrMagnitude < 1e-8f) return Vector2.zero;
                bool stick = _look.activeControl?.device is Gamepad;
                var s = GameServices.TryGet<ISettingsService>(out var svc) ? svc.Current : null;
                return PlayerMath.LookDelta(raw, stick, s?.lookSensitivity ?? 1f, s?.invertY ?? false, Time.unscaledDeltaTime);
            }
        }

        public float Accelerate => Mathf.Clamp01(_accel.ReadValue<float>());
        public float Brake => Mathf.Clamp01(_brake.ReadValue<float>());
        public float Steer => Mathf.Clamp(_steer.ReadValue<float>(), -1f, 1f);
        public bool Held(PlayerButton button) => _buttons[(int)button].IsPressed();
        public bool Pressed(PlayerButton button) => _buttons[(int)button].WasPressedThisFrame();
    }

    /// <summary>Input driven from code (tests, cutscenes, demo recordings).</summary>
    public sealed class ScriptedPlayerInput : IPlayerInput
    {
        readonly HashSet<PlayerButton> _held = new HashSet<PlayerButton>();
        readonly HashSet<PlayerButton> _pressed = new HashSet<PlayerButton>();

        public Vector2 Move { get; set; }
        public Vector2 Look { get; set; }
        public float Accelerate { get; set; }
        public float Brake { get; set; }
        public float Steer { get; set; }

        public void SetHeld(PlayerButton button, bool held)
        {
            if (held) _held.Add(button);
            else _held.Remove(button);
        }

        /// <summary>Queues a single press, reported by the next Pressed() call for that button.</summary>
        public void Press(PlayerButton button) => _pressed.Add(button);

        public bool Held(PlayerButton button) => _held.Contains(button);
        public bool Pressed(PlayerButton button) => _pressed.Remove(button);

        public void Clear()
        {
            _held.Clear();
            _pressed.Clear();
            Move = Look = Vector2.zero;
            Accelerate = Brake = Steer = 0f;
        }
    }
}
