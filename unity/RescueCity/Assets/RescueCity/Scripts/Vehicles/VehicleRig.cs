using System;
using System.Collections.Generic;
using UnityEngine;

namespace RescueCity.Vehicles
{
    /// <summary>
    /// Describes the moving / glowing parts of a vehicle model so procedural placeholders and imported art work the same way.
    /// Either fill the fields by hand on a catalog prefab, or name child objects by convention and let <see cref="AutoMap"/> find them
    /// (see Scripts/Vehicles/README.md): Body, Wheel_FL/FR/RL/RR(/RL2/RR2), Headlights, BrakeLights, ReverseLights,
    /// Siren_Red, Siren_Blue, Lightbar, LadderPivot, LadderFly1..3, LadderTip, HoseMount.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleRig : MonoBehaviour
    {
        [Serializable]
        public struct Wheel
        {
            public Transform transform;
            public bool front;
        }

        [Tooltip("Tilts for body roll/pitch. Wheels must NOT be children of it (they are re-parented automatically).")]
        public Transform body;
        public List<Wheel> wheels = new List<Wheel>();
        [Tooltip("Wheel radius in meters (spin speed).")]
        public float wheelRadius = 0.34f;

        public List<Renderer> headlights = new List<Renderer>();
        public List<Renderer> brakeLights = new List<Renderer>();
        public List<Renderer> reverseLights = new List<Renderer>();
        public List<Renderer> sirenRed = new List<Renderer>();
        public List<Renderer> sirenBlue = new List<Renderer>();
        [Tooltip("Where the real siren point lights go (defaults to the centre of the siren lenses).")]
        public Transform lightbar;

        [Header("Fire truck")]
        [Tooltip("Yaws (local Y) and pitches (local -X) the ladder. Ladder points along local +Z at rest.")]
        public Transform ladderPivot;
        [Tooltip("Telescoping sections, each slides along its parent's +Z by ladderFlyTravel * extension.")]
        public List<Transform> ladderFlies = new List<Transform>();
        public float ladderFlyTravel = 5.2f;
        [Tooltip("Length of the retracted ladder (used when there is no LadderTip transform).")]
        public float ladderBaseLength = 6.8f;
        [Tooltip("+1 when the ladder lies along local +Z at rest, -1 when it points along -Z.")]
        public float ladderDirection = 1f;
        public Transform ladderTip;
        public Transform hoseMount;

        /// <summary>True when the light-group renderers use the procedural palette (emission tint white); art uses group colours.</summary>
        public bool paletteLamps;

        public static readonly string[] WheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR", "Wheel_RL2", "Wheel_RR2", "Wheel_FL2", "Wheel_FR2" };

        /// <summary>Finds conventionally named children under root and fills a rig (keeps fields that are already assigned).</summary>
        public static VehicleRig AutoMap(GameObject root)
        {
            var rig = root.GetComponentInChildren<VehicleRig>(true);
            if (!rig) rig = root.AddComponent<VehicleRig>();
            var all = root.GetComponentsInChildren<Transform>(true);

            Transform Find(string name)
            {
                foreach (var t in all)
                    if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase)) return t;
                return null;
            }

            void Group(List<Renderer> list, string prefix)
            {
                if (list.Count > 0) return;
                foreach (var t in all)
                {
                    if (!t.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                        if (!list.Contains(r)) list.Add(r);
                }
            }

            if (!rig.body) rig.body = Find("Body");
            if (rig.wheels.Count == 0)
            {
                foreach (var t in all)
                {
                    if (!t.name.StartsWith("Wheel_", StringComparison.OrdinalIgnoreCase) || t.name.Length < 8) continue;
                    rig.wheels.Add(new Wheel { transform = t, front = char.ToUpperInvariant(t.name[6]) == 'F' });
                }
            }
            Group(rig.headlights, "Headlights");
            Group(rig.brakeLights, "BrakeLights");
            Group(rig.reverseLights, "ReverseLights");
            Group(rig.sirenRed, "Siren_Red");
            Group(rig.sirenBlue, "Siren_Blue");
            if (!rig.lightbar) rig.lightbar = Find("Lightbar");
            if (!rig.ladderPivot) rig.ladderPivot = Find("LadderPivot");
            if (rig.ladderFlies.Count == 0)
            {
                for (int i = 1; i <= 4; i++)
                {
                    var f = Find("LadderFly" + i);
                    if (f) rig.ladderFlies.Add(f);
                }
            }
            if (!rig.ladderTip) rig.ladderTip = Find("LadderTip");
            if (!rig.hoseMount) rig.hoseMount = Find("HoseMount");
            return rig;
        }
    }
}
