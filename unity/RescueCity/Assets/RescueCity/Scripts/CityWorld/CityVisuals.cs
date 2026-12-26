using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueCity.CityWorld
{
    /// <summary>A group of identical meshes drawn with GPU instancing (no GameObjects).</summary>
    [Serializable]
    public sealed class InstanceBatch
    {
        public string name;
        public Mesh mesh;
        public int submesh;
        public Material material;
        public Matrix4x4[] matrices;
        public Bounds bounds;
        public float maxDistance = 500f;
        public bool castShadows = true;
        public int layer = Layers.Prop;
        /// <summary>-1 = none; otherwise axis * 3 + colour (0 red, 1 yellow, 2 green) of a traffic-signal lamp.</summary>
        public int signalGroup = -1;
    }

    /// <summary>Collects instance transforms per (mesh, material, chunk) and splits them into draw batches.</summary>
    public sealed class InstanceCollector
    {
        sealed class Key : IEquatable<Key>
        {
            public Mesh mesh;
            public int submesh;
            public Material mat;
            public int cx, cz, signal;
            public float maxDist;
            public bool shadows;

            public bool Equals(Key o) => o != null && o.mesh == mesh && o.submesh == submesh && o.mat == mat && o.cx == cx && o.cz == cz && o.signal == signal;
            public override bool Equals(object obj) => Equals(obj as Key);
            public override int GetHashCode() => HashCode.Combine(mesh, submesh, mat, cx, cz, signal);
        }

        /// <summary>Chunk size in meters for instanced culling groups.</summary>
        public float chunkSize = 750f;
        readonly Dictionary<Key, List<Matrix4x4>> _sets = new Dictionary<Key, List<Matrix4x4>>();
        readonly List<Key> _order = new List<Key>();

        public void Add(Mesh mesh, Material mat, float x, float y, float z, float yawRad, float scale, float maxDist, bool shadows, int signal = -1, int submesh = 0)
        {
            Add(mesh, mat, Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0, yawRad * Mathf.Rad2Deg, 0), Vector3.one * scale), maxDist, shadows, signal, submesh);
        }

        public void Add(Mesh mesh, Material mat, Matrix4x4 m, float maxDist, bool shadows, int signal = -1, int submesh = 0)
        {
            var p = m.GetColumn(3);
            var key = new Key
            {
                mesh = mesh, submesh = submesh, mat = mat, signal = signal, maxDist = maxDist, shadows = shadows,
                cx = Mathf.FloorToInt(p.x / chunkSize), cz = Mathf.FloorToInt(p.z / chunkSize),
            };
            if (!_sets.TryGetValue(key, out var list))
            {
                list = new List<Matrix4x4>();
                _sets[key] = list;
                _order.Add(key);
            }
            list.Add(m);
        }

        public List<InstanceBatch> Build(out int total)
        {
            const int max = 1023;
            var res = new List<InstanceBatch>();
            total = 0;
            foreach (var k in _order)
            {
                var list = _sets[k];
                total += list.Count;
                for (int start = 0; start < list.Count; start += max)
                {
                    int n = Mathf.Min(max, list.Count - start);
                    var arr = list.GetRange(start, n).ToArray();
                    var mb = k.mesh.bounds;
                    var b = new Bounds(arr[0].MultiplyPoint3x4(mb.center), Vector3.zero);
                    foreach (var m in arr) b.Encapsulate(TransformBounds(m, mb));
                    res.Add(new InstanceBatch
                    {
                        name = k.mesh.name, mesh = k.mesh, submesh = k.submesh, material = k.mat, matrices = arr, bounds = b,
                        maxDistance = k.maxDist, castShadows = k.shadows, signalGroup = k.signal,
                    });
                }
            }
            return res;
        }

        static Bounds TransformBounds(Matrix4x4 m, Bounds b)
        {
            var c = m.MultiplyPoint3x4(b.center);
            var e = b.extents;
            var ax = m.MultiplyVector(new Vector3(e.x, 0, 0));
            var ay = m.MultiplyVector(new Vector3(0, e.y, 0));
            var az = m.MultiplyVector(new Vector3(0, 0, e.z));
            var ext = new Vector3(Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x), Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y), Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(c, ext * 2f);
        }
    }

    /// <summary>
    /// Runtime visuals of the built city: draws instanced props every camera, drives traffic-signal lamps, night
    /// emission (windows, signs, street lamps) and water animation. Works in edit mode so a baked scene still renders.
    /// </summary>
    [ExecuteAlways]
    public sealed class CityVisuals : MonoBehaviour
    {
        [Serializable]
        public struct NightMaterial
        {
            public Material material;
            public Color day, night;

            public NightMaterial(Material m, Color day, Color night)
            {
                material = m;
                this.day = day;
                this.night = night;
            }
        }

        public List<InstanceBatch> batches = new List<InstanceBatch>();
        public Material[] signalOn = new Material[3];
        public Material[] signalOff = new Material[3];
        public List<NightMaterial> nightMaterials = new List<NightMaterial>();
        public Material sea, pond;
        public Vector3[] lampPositions = Array.Empty<Vector3>();
        public float propDistanceScale = 1f;
        /// <summary>Seed of the city this was built from (a baked scene is reused only for the same seed).</summary>
        public int citySeed;
        /// <summary>True when saved into a scene by the editor bake tool (assets on disk).</summary>
        public bool baked;
        [Range(0, 1)] public float night;
        public SignalColor northSouth = SignalColor.Green, eastWest = SignalColor.Red;

        // Runtime-created resources this component destroys with itself (empty for asset-backed baked cities).
        [NonSerialized] public List<Mesh> ownedMeshes = new List<Mesh>();
        [NonSerialized] public List<Material> ownedMaterials = new List<Material>();
        [NonSerialized] public List<Texture2D> ownedTextures = new List<Texture2D>();

        /// <summary>Number of instanced draw calls issued for the last rendered game camera (for stats).</summary>
        public int LastDrawCalls { get; private set; }

        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        float _waterT;

        void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnBeginCamera;

        void OnDestroy()
        {
            foreach (var m in ownedMeshes) Destroy(m);
            foreach (var m in ownedMaterials) Destroy(m);
            foreach (var t in ownedTextures) Destroy(t);
        }

        static void Destroy(UnityEngine.Object o)
        {
            if (!o) return;
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(o)) return;
#endif
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else DestroyImmediate(o);
        }

        /// <summary>0 = day .. 1 = night: lit windows, glowing signs and street lamps.</summary>
        public void SetNight(float f)
        {
            night = Mathf.Clamp01(f);
            foreach (var nm in nightMaterials)
                if (nm.material) nm.material.SetColor(EmissionColor, Color.Lerp(nm.day, nm.night, night));
        }

        public void SetSignals(SignalColor ns, SignalColor ew)
        {
            northSouth = ns;
            eastWest = ew;
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            _waterT += Time.deltaTime;
            if (sea) sea.SetTextureOffset("_BaseMap", new Vector2(_waterT * 0.012f, _waterT * 0.007f));
            if (pond) pond.SetTextureOffset("_BaseMap", new Vector2(_waterT * 0.02f, -_waterT * 0.01f));
        }

        void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (!cam || batches == null) return;
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            var camPos = cam.transform.position;
            int calls = 0;
            foreach (var b in batches)
            {
                if (b.mesh == null || b.material == null || b.matrices == null || b.matrices.Length == 0) continue;
                float maxD = b.maxDistance * propDistanceScale;
                if (b.bounds.SqrDistance(camPos) > maxD * maxD) continue;
                var mat = b.material;
                if (b.signalGroup >= 0)
                {
                    int axis = b.signalGroup / 3, color = b.signalGroup % 3;
                    var state = axis == 0 ? northSouth : eastWest;
                    mat = (int)state == color ? signalOn[color] : signalOff[color];
                    if (!mat) continue;
                }
                var rp = new RenderParams(mat)
                {
                    camera = cam,
                    layer = b.layer,
                    shadowCastingMode = b.castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true,
                    worldBounds = b.bounds,
                    lightProbeUsage = LightProbeUsage.Off,
                };
                Graphics.RenderMeshInstanced(rp, b.mesh, b.submesh, b.matrices);
                calls++;
            }
            if (cam.cameraType == CameraType.Game) LastDrawCalls = calls;
        }
    }
}
