using UnityEngine;

namespace RescueCity.Contracts
{
    /// <summary>Physics layers (defined in ProjectSettings/TagManager.asset; integrator-owned).</summary>
    public static class Layers
    {
        public const int Ground = 8;
        public const int Building = 9;
        public const int Vehicle = 10;
        public const int Character = 11;
        public const int Interactable = 12;
        public const int Prop = 13;
        public const int Trigger = 14;

        public static int Mask(params int[] layers)
        {
            int m = 0;
            foreach (var l in layers) m |= 1 << l;
            return m;
        }

        /// <summary>Things a camera or character should not pass through.</summary>
        public static readonly int Solid = Mask(Ground, Building, Vehicle, Prop);
    }
}
