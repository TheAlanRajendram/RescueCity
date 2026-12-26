using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.Vehicles
{
    public enum VehicleVisualSource
    {
        /// <summary>Catalog prefab when the slot is filled, otherwise procedural.</summary>
        Auto,
        /// <summary>Always the built-in procedural model.</summary>
        Procedural,
    }

    /// <summary>
    /// Chooses catalog art vs the procedural vehicle models per model, without touching the PrefabCatalog.
    /// Asset: Resources/RescueCity/Vehicles/VehicleVisualSettings (optional); code/tests can set <see cref="Override"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Rescue City/Vehicle Visual Settings", fileName = "VehicleVisualSettings")]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class VehicleVisualSettings : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public VehicleModel model;
            public VehicleVisualSource source;
        }

        public const string ResourcePath = "RescueCity/Vehicles/VehicleVisualSettings";

        [Tooltip("Used for models without an entry below.")]
        public VehicleVisualSource defaultSource = VehicleVisualSource.Auto;
        public List<Entry> perModel = new List<Entry>();

        static VehicleVisualSettings _instance;

        /// <summary>Forces one source for every model (null = use the asset).</summary>
        public static VehicleVisualSource? Override;

        public static VehicleVisualSettings Instance
        {
            get
            {
                if (_instance) return _instance;
                _instance = Resources.Load<VehicleVisualSettings>(ResourcePath);
                if (!_instance)
                {
                    _instance = CreateInstance<VehicleVisualSettings>();
                    _instance.hideFlags = HideFlags.DontSave;
                }
                return _instance;
            }
        }

        public VehicleVisualSource SourceFor(VehicleModel model)
        {
            foreach (var e in perModel)
                if (e.model == model) return e.source;
            return defaultSource;
        }

        public static bool UseCatalog(VehicleModel model) => (Override ?? Instance.SourceFor(model)) != VehicleVisualSource.Procedural;
    }
}
