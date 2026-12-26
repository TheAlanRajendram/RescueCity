using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RescueCity.Contracts
{
    /// <summary>
    /// Asset slots. Gameplay code asks for a slot key; the art stream fills prefabs in later.
    /// Empty slots fall back to a placeholder so everything works before real art exists.
    /// Key naming: "area/name", e.g. "building/tower", "vehicle/police", "prop/hydrant", "character/adult".
    /// </summary>
    [CreateAssetMenu(menuName = "Rescue City/Prefab Catalog", fileName = "PrefabCatalog")]
    public sealed class PrefabCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string key;
            [Tooltip("Variants; one is chosen per spawn.")]
            public List<GameObject> prefabs = new List<GameObject>();
            [Tooltip("Uniform scale applied after spawning.")]
            public float scale = 1f;
            [TextArea] public string notes;
        }

        public List<Entry> entries = new List<Entry>();

        public const string ResourcePath = "RescueCity/PrefabCatalog";

        static PrefabCatalog _instance;

        /// <summary>The catalog at Resources/RescueCity/PrefabCatalog, or an empty in-memory one.</summary>
        public static PrefabCatalog Instance
        {
            get
            {
                if (_instance) return _instance;
                _instance = Resources.Load<PrefabCatalog>(ResourcePath);
                if (!_instance) _instance = CreateInstance<PrefabCatalog>();
                return _instance;
            }
        }

        public Entry Find(string key) => entries.FirstOrDefault(e => e.key == key);

        public bool Has(string key)
        {
            var e = Find(key);
            return e != null && e.prefabs.Any(p => p);
        }

        /// <summary>Instantiates a variant for the key (deterministic by variant index), or null if the slot is empty.</summary>
        public GameObject Instantiate(string key, Vector3 position, Quaternion rotation, Transform parent = null, int variant = 0)
        {
            var e = Find(key);
            if (e == null) return null;
            var list = e.prefabs.Where(p => p).ToList();
            if (list.Count == 0) return null;
            var go = UnityEngine.Object.Instantiate(list[Mathf.Abs(variant) % list.Count], position, rotation, parent);
            if (!Mathf.Approximately(e.scale, 1f)) go.transform.localScale *= e.scale;
            return go;
        }
    }
}
