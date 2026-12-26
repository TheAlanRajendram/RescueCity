using UnityEngine;
using UnityEngine.InputSystem;

namespace RescueCity.Dev.City
{
    /// <summary>
    /// Dev-scene inspection camera. Free-fly: hold right mouse to look, WASD/QE to move, Shift = fast.
    /// Orbit: hold Alt + left mouse to orbit the pivot, scroll to zoom. Does nothing without input, so scripts can place it.
    /// </summary>
    public sealed class CityDevCamera : MonoBehaviour
    {
        public float speed = 30f;
        public float fastMultiplier = 5f;
        public float lookSensitivity = 0.15f;
        public Vector3 pivot;
        float _yaw, _pitch;

        void OnEnable()
        {
            var e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180 ? e.x - 360 : e.x;
            pivot = transform.position + transform.forward * 80f;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;
            float dt = Time.unscaledDeltaTime;
            bool alt = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
            var delta = mouse.delta.ReadValue();

            if (alt && mouse.leftButton.isPressed)
            {
                _yaw += delta.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -89f, 89f);
                float dist = Vector3.Distance(transform.position, pivot);
                var rot = Quaternion.Euler(_pitch, _yaw, 0);
                transform.SetPositionAndRotation(pivot - rot * Vector3.forward * dist, rot);
            }
            else if (mouse.rightButton.isPressed)
            {
                _yaw += delta.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -89f, 89f);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
            }

            var move = Vector3.zero;
            if (kb.wKey.isPressed) move += Vector3.forward;
            if (kb.sKey.isPressed) move += Vector3.back;
            if (kb.dKey.isPressed) move += Vector3.right;
            if (kb.aKey.isPressed) move += Vector3.left;
            if (kb.eKey.isPressed) move += Vector3.up;
            if (kb.qKey.isPressed) move += Vector3.down;
            float s = speed * (kb.leftShiftKey.isPressed ? fastMultiplier : 1f);
            if (move != Vector3.zero)
            {
                var step = transform.rotation * move * (s * dt);
                transform.position += step;
                pivot += step;
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f) transform.position += transform.forward * Mathf.Sign(scroll) * s * 0.25f;
        }

        /// <summary>Places the camera at a position looking at a target (used by screenshot scripts).</summary>
        public void LookAt(Vector3 position, Vector3 target)
        {
            transform.position = position;
            transform.LookAt(target);
            var e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180 ? e.x - 360 : e.x;
            pivot = target;
        }
    }
}
