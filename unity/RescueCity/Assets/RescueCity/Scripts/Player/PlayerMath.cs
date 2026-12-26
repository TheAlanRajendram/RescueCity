using UnityEngine;

namespace RescueCity.Player
{
    /// <summary>Pure movement / camera math used by the player controller and camera rig (EditMode tested).</summary>
    public static class PlayerMath
    {
        public const float MouseDegPerPixel = 0.1f;
        public const float StickDegPerSec = 160f;

        /// <summary>Frame-rate independent exponential smoothing factor.</summary>
        public static float DampFactor(float lambda, float dt) => 1f - Mathf.Exp(-lambda * dt);

        public static float Damp(float a, float b, float lambda, float dt) => Mathf.Lerp(a, b, DampFactor(lambda, dt));

        /// <summary>Smoothly turns an angle in degrees toward a target along the shortest arc.</summary>
        public static float DampAngle(float a, float b, float lambda, float dt) => a + Mathf.DeltaAngle(a, b) * DampFactor(lambda, dt);

        /// <summary>Converts stick/keys input into a horizontal world direction relative to the camera yaw (degrees). Magnitude is clamped to 1.</summary>
        public static Vector3 CameraRelative(Vector2 move, float cameraYawDeg)
        {
            if (move.sqrMagnitude > 1f) move.Normalize();
            float r = cameraYawDeg * Mathf.Deg2Rad;
            var fwd = new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
            var right = new Vector3(fwd.z, 0f, -fwd.x);
            return fwd * move.y + right * move.x;
        }

        /// <summary>Accelerates a horizontal velocity toward a target, braking faster than it accelerates.</summary>
        public static Vector3 Accelerate(Vector3 current, Vector3 target, float accel, float decel, float dt)
        {
            current.y = 0f;
            target.y = 0f;
            float rate = target.sqrMagnitude >= current.sqrMagnitude * 0.98f && target.sqrMagnitude > 1e-4f ? accel : decel;
            return Vector3.MoveTowards(current, target, rate * dt);
        }

        /// <summary>Clamps a position to a horizontal circle around an anchor (the fire-hose leash). Y is kept.</summary>
        public static Vector3 ClampToLeash(Vector3 position, Vector3 anchor, float length)
        {
            var d = new Vector2(position.x - anchor.x, position.z - anchor.z);
            float m = d.magnitude;
            if (m <= length || m < 1e-5f) return position;
            d *= Mathf.Max(0f, length) / m;
            return new Vector3(anchor.x + d.x, position.y, anchor.z + d.y);
        }

        /// <summary>Yaw in degrees of a horizontal direction (0 = +Z, 90 = +X).</summary>
        public static float YawOf(Vector3 dir) => Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;

        /// <summary>Chase-camera distance behind a vehicle of the given length at a speed (m/s).</summary>
        public static float ChaseDistance(float vehicleLength, float speed) => vehicleLength * 1.05f + 4.5f + Mathf.Min(Mathf.Abs(speed), 40f) * 0.06f;

        /// <summary>Chase-camera pivot height above the vehicle origin.</summary>
        public static float ChaseHeight(float vehicleLength) => 1.2f + vehicleLength * 0.15f;

        /// <summary>Vertical field of view (degrees) widening with speed (m/s).</summary>
        public static float ChaseFov(float baseFov, float speed) => baseFov + Mathf.Clamp01(Mathf.Abs(speed) / 45f) * 13f;

        /// <summary>
        /// Converts look input into (yaw, pitch) deltas in degrees. Mouse deltas are pixels per frame, stick values are rates.
        /// Positive pitch tilts the camera down (Unity X rotation), so pushing up looks up unless inverted.
        /// </summary>
        public static Vector2 LookDelta(Vector2 raw, bool isStick, float sensitivity, bool invertY, float dt)
        {
            var d = isStick ? raw * (StickDegPerSec * dt) : raw * MouseDegPerPixel;
            d *= Mathf.Max(0.05f, sensitivity);
            return new Vector2(d.x, invertY ? d.y : -d.y);
        }
    }
}
