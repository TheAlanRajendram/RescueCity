using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Vehicles
{
    /// <summary>Fire truck with a turntable ladder (yaw / pitch / telescoping extension) and a hose mount.</summary>
    public sealed class FireTruck : Vehicle, IFireTruck
    {
        public const float MaxPitch = 1.25f;

        float _yaw, _pitch, _extend;
        readonly List<Vector3> _flyBase = new List<Vector3>();
        bool _ladderInit;

        public float LadderYaw
        {
            get => _yaw;
            set
            {
                _yaw = MathUtil.WrapAngle(value);
                ApplyLadder();
            }
        }

        public float LadderPitch
        {
            get => _pitch;
            set
            {
                _pitch = Mathf.Clamp(value, 0f, MaxPitch);
                ApplyLadder();
            }
        }

        public float LadderExtend
        {
            get => _extend;
            set
            {
                _extend = Mathf.Clamp01(value);
                ApplyLadder();
            }
        }

        /// <summary>True when the ladder is raised or extended (gameplay may want to stop driving).</summary>
        public bool LadderDeployed => _pitch > 0.05f || _extend > 0.02f;

        /// <summary>Distance from the turntable to the tip at full extension.</summary>
        public float MaxReach => rig ? rig.ladderBaseLength + rig.ladderFlies.Count * Mathf.Abs(rig.ladderFlyTravel) + (rig.ladderFlies.Count > 0 ? 0.6f : 0f) : 22f;

        public Vector3 LadderTip
        {
            get
            {
                ApplyLadder();
                if (rig && rig.ladderTip) return rig.ladderTip.position;
                if (rig && rig.ladderPivot) return rig.ladderPivot.TransformPoint(0f, 0f, rig.ladderBaseLength * rig.ladderDirection);
                return transform.position + Vector3.up * 3f;
            }
        }

        public Transform HoseMount => rig && rig.hoseMount ? rig.hoseMount : transform;

        void InitLadder()
        {
            if (_ladderInit || !rig) return;
            _ladderInit = true;
            _flyBase.Clear();
            foreach (var f in rig.ladderFlies) _flyBase.Add(f ? f.localPosition : Vector3.zero);
        }

        void ApplyLadder()
        {
            if (!rig || !rig.ladderPivot) return;
            InitLadder();
            rig.ladderPivot.localRotation = Quaternion.Euler(-_pitch * Mathf.Rad2Deg * (rig.ladderDirection < 0f ? -1f : 1f), _yaw * Mathf.Rad2Deg, 0f);
            if (rig.ladderFlies.Count > 0)
            {
                for (int i = 0; i < rig.ladderFlies.Count; i++)
                    if (rig.ladderFlies[i]) rig.ladderFlies[i].localPosition = _flyBase[i] + new Vector3(0f, 0f, _extend * rig.ladderFlyTravel);
            }
            else
            {
                // Art without separate sections: stretch the single ladder mesh (prototype behaviour).
                rig.ladderPivot.localScale = new Vector3(1f, 1f, 1f + _extend * 2.25f);
            }
        }

        internal override void ResetState()
        {
            base.ResetState();
            _yaw = _pitch = _extend = 0f;
            ApplyLadder();
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            ApplyLadder();
        }
    }
}
