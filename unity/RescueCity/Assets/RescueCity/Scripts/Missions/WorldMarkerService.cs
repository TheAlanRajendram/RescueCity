using System.Collections.Generic;
using System.Linq;
using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.Missions
{
    /// <summary>World-space objective beacons + ground rings that feed the minimap and big map.</summary>
    public sealed class WorldMarkerService : MonoBehaviour, IMarkerService
    {
        sealed class Entry : IMarker
        {
            public MarkerSpec Spec { get; set; }
            public Vector3 Position => Spec.follow ? Spec.follow.position : Spec.position;
            public GameObject beam;
            public Renderer beamRenderer;
            public GameObject ring;
            public Material beamMat;
            public Material ringMat;
        }

        readonly List<Entry> _entries = new List<Entry>();
        Material _templateMat;
        Shader _fallbackShader;

        public IReadOnlyList<IMarker> All => _entries;
        public IMarker GpsTarget => _entries.LastOrDefault(e => e.Spec.gps && e.Spec.style != MarkerStyle.Area);

        void Awake()
        {
            _templateMat = Resources.Load<Material>("RescueCity/Materials/MarkerTransparent");
            if (!_templateMat)
                _fallbackShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
        }

        Material MakeMat(Color color, float alpha)
        {
            Material m;
            if (_templateMat)
            {
                m = new Material(_templateMat);
            }
            else if (_fallbackShader)
            {
                m = new Material(_fallbackShader);
            }
            else
            {
                return null;
            }
            var c = new Color(color.r, color.g, color.b, alpha);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (alpha < 0.99f && m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            return m;
        }

        public IMarker Add(MarkerSpec spec)
        {
            var e = new Entry { Spec = spec };
            if (spec.style != MarkerStyle.Area)
            {
                e.beamMat = MakeMat(spec.color, 0.30f);
                if (e.beamMat)
                {
                    var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    beam.name = "MarkerBeam";
                    beam.transform.SetParent(transform, false);
                    Destroy(beam.GetComponent<Collider>());
                    beam.transform.localScale = new Vector3(Mathf.Clamp(spec.radius * 0.55f, 1.1f, 2.6f), 45f, Mathf.Clamp(spec.radius * 0.55f, 1.1f, 2.6f));
                    e.beamRenderer = beam.GetComponent<Renderer>();
                    e.beamRenderer.material = e.beamMat;
                    e.beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    e.beamRenderer.receiveShadows = false;
                    e.beam = beam;
                }

                e.ringMat = MakeMat(spec.color, 0.68f);
                if (e.ringMat)
                {
                    var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    ring.name = "MarkerRing";
                    ring.transform.SetParent(transform, false);
                    Destroy(ring.GetComponent<Collider>());
                    float d = Mathf.Max(2.0f, spec.radius * 1.5f);
                    ring.transform.localScale = new Vector3(d, 0.08f, d);
                    var rr = ring.GetComponent<Renderer>();
                    rr.material = e.ringMat;
                    rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rr.receiveShadows = false;
                    e.ring = ring;
                }
            }
            _entries.Add(e);
            UpdateEntry(e, 0f, Camera.main ? Camera.main.transform.position : Vector3.zero);
            return e;
        }

        public void Remove(IMarker marker)
        {
            if (!(marker is Entry e)) return;
            _entries.Remove(e);
            if (e.beam) Destroy(e.beam);
            if (e.ring) Destroy(e.ring);
            if (e.beamMat) Destroy(e.beamMat);
            if (e.ringMat) Destroy(e.ringMat);
        }

        void Update()
        {
            var camPos = Camera.main ? Camera.main.transform.position : Vector3.zero;
            float t = Time.time;
            for (int i = _entries.Count - 1; i >= 0; i--)
                UpdateEntry(_entries[i], t, camPos);
        }

        static void UpdateEntry(Entry e, float t, Vector3 camPos)
        {
            var p = e.Position;
            if (e.beam)
            {
                e.beam.transform.position = new Vector3(p.x, p.y + 45f, p.z);
                float dist = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(camPos.x, camPos.z));
                e.beamRenderer.enabled = dist > 7f;
            }
            if (e.ring)
            {
                float s = 1f + Mathf.Sin(t * 4f) * 0.07f;
                float d = Mathf.Max(2.0f, e.Spec.radius * 1.5f) * s;
                e.ring.transform.position = new Vector3(p.x, p.y + 0.24f, p.z);
                e.ring.transform.localScale = new Vector3(d, 0.08f, d);
            }
        }

        void OnDestroy()
        {
            for (int i = _entries.Count - 1; i >= 0; i--) Remove(_entries[i]);
            if (GameServices.TryGet<IMarkerService>(out var cur) && ReferenceEquals(cur, this))
                GameServices.Unregister<IMarkerService>(this);
        }
    }
}
