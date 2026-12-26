using System;
using System.Collections.Generic;
using UnityEngine;

namespace RescueCity.Vehicles.Visuals
{
    /// <summary>
    /// Tiny procedural mesh builder (bevelled extrusions, boxes, cylinders, lathes, struts, decal quads).
    /// Colours are encoded as UVs into <see cref="VehiclePalette"/> so a whole vehicle renders with a handful of shared materials.
    /// Triangle winding is fixed up automatically from the supplied normals.
    /// </summary>
    public sealed class MeshKit
    {
        public const int Paint = 0, Detail = 1, Chrome = 2, Glass = 3, Lamp = 4, Decal = 5;
        public const int ChannelCount = 6;

        readonly List<Vector3> _v = new List<Vector3>();
        readonly List<Vector3> _n = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<int>[] _t = new List<int>[ChannelCount];
        readonly Stack<Matrix4x4> _stack = new Stack<Matrix4x4>();
        Matrix4x4 _m = Matrix4x4.identity;
        int _ch = Detail;
        Vector2 _uvCur;

        public MeshKit()
        {
            for (int i = 0; i < ChannelCount; i++) _t[i] = new List<int>();
            _uvCur = VehiclePalette.Uv(Color.white);
        }

        public bool Empty => _v.Count == 0;

        /// <summary>Sets channel + colour for following primitives.</summary>
        public MeshKit C(int channel, Color color)
        {
            _ch = channel;
            _uvCur = VehiclePalette.Uv(color);
            return this;
        }

        /// <summary>Sets colour on the current channel.</summary>
        public MeshKit C(Color color)
        {
            _uvCur = VehiclePalette.Uv(color);
            return this;
        }

        /// <summary>Lamp lens: dim look when off, glow colour when the light group is on.</summary>
        public MeshKit Lens(Color off, Color glow)
        {
            _ch = Lamp;
            _uvCur = VehiclePalette.Uv(off, glow);
            return this;
        }

        public void At(Vector3 pos, Vector3 euler, Action body)
        {
            _stack.Push(_m);
            _m = _m * Matrix4x4.TRS(pos, Quaternion.Euler(euler), Vector3.one);
            try { body(); }
            finally { _m = _stack.Pop(); }
        }

        public void At(Matrix4x4 m, Action body)
        {
            _stack.Push(_m);
            _m = _m * m;
            try { body(); }
            finally { _m = _stack.Pop(); }
        }

        /// <summary>Runs body twice: as given and mirrored across x = 0.</summary>
        public void MirrorX(Action body)
        {
            body();
            At(Matrix4x4.Scale(new Vector3(-1, 1, 1)), body);
        }

        int V(Vector3 p, Vector3 n, Vector2? uv = null)
        {
            _v.Add(_m.MultiplyPoint3x4(p));
            var nn = _m.inverse.transpose.MultiplyVector(n);
            _n.Add(nn.sqrMagnitude > 1e-12f ? nn.normalized : Vector3.up);
            _uv.Add(uv ?? _uvCur);
            return _v.Count - 1;
        }

        void Tri(int a, int b, int c)
        {
            var pa = _v[a];
            var fn = Vector3.Cross(_v[b] - pa, _v[c] - pa);
            if (fn.sqrMagnitude < 1e-14f) return;
            var want = _n[a] + _n[b] + _n[c];
            var list = _t[_ch];
            if (Vector3.Dot(fn, want) < 0) { list.Add(a); list.Add(c); list.Add(b); }
            else { list.Add(a); list.Add(b); list.Add(c); }
        }

        void Quad(int a, int b, int c, int d)
        {
            Tri(a, b, c);
            Tri(a, c, d);
        }

        // ------------------------------------------------------------------ primitives

        /// <summary>
        /// Extrudes a closed profile drawn in the (z, y) side plane across x = x0 ± hw, with chamfered cap edges.
        /// Optional tumble narrows the shape toward the top (greenhouse glass).
        /// </summary>
        public void Extrude(IList<Vector2> profile, float hw, float bevel = 0f, float smoothDeg = 0f, float x0 = 0f, float tumbleY0 = 0f, float tumbleY1 = 0f, float tumble = 0f)
        {
            var p = Clean(profile);
            int n = p.Count;
            if (n < 3) return;
            float orient = SignedArea(p) >= 0 ? 1f : -1f;
            var en = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                var d = (p[(i + 1) % n] - p[i]).normalized;
                en[i] = orient > 0 ? new Vector2(d.y, -d.x) : new Vector2(-d.y, d.x);
            }
            var vn = new Vector2[n];
            var smooth = new bool[n];
            float cosSmooth = Mathf.Cos(smoothDeg * Mathf.Deg2Rad);
            for (int i = 0; i < n; i++)
            {
                var a = en[(i - 1 + n) % n];
                var b = en[i];
                vn[i] = (a + b).sqrMagnitude > 1e-8f ? (a + b).normalized : b;
                smooth[i] = smoothDeg > 0 && Vector2.Dot(a, b) >= cosSmooth;
            }

            float tk = tumble > 0 && tumbleY1 > tumbleY0 ? tumble / (tumbleY1 - tumbleY0) : 0f;
            float Hw(float y) => tk > 0 ? hw - tumble * Mathf.Clamp01((y - tumbleY0) / (tumbleY1 - tumbleY0)) : hw;
            Vector3 N(Vector2 n2, float sx, float wx) => new Vector3(sx * wx, n2.y, n2.x);

            // Side surface.
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var nA = smooth[i] ? vn[i] : en[i];
                var nB = smooth[j] ? vn[j] : en[i];
                var pi = p[i];
                var pj = p[j];
                int a = V(new Vector3(x0 - (Hw(pi.y) - bevel), pi.y, pi.x), N(nA, 0, 0));
                int b = V(new Vector3(x0 + (Hw(pi.y) - bevel), pi.y, pi.x), N(nA, 0, 0));
                int c = V(new Vector3(x0 + (Hw(pj.y) - bevel), pj.y, pj.x), N(nB, 0, 0));
                int d = V(new Vector3(x0 - (Hw(pj.y) - bevel), pj.y, pj.x), N(nB, 0, 0));
                Quad(a, b, c, d);
            }

            var q = new List<Vector2>(n);
            if (bevel > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    float cos = Mathf.Max(0.6f, Vector2.Dot(vn[i], en[i]));
                    q.Add(p[i] - vn[i] * (bevel / cos));
                }
            }
            else q.AddRange(p);

            for (int s = -1; s <= 1; s += 2)
            {
                if (bevel > 0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        int j = (i + 1) % n;
                        var nA = smooth[i] ? vn[i] : en[i];
                        var nB = smooth[j] ? vn[j] : en[i];
                        int a = V(new Vector3(x0 + s * (Hw(p[i].y) - bevel), p[i].y, p[i].x), N(nA * 0.9f, s, 0.45f));
                        int b = V(new Vector3(x0 + s * (Hw(p[j].y) - bevel), p[j].y, p[j].x), N(nB * 0.9f, s, 0.45f));
                        int c = V(new Vector3(x0 + s * Hw(q[j].y), q[j].y, q[j].x), N(nB * 0.45f, s, 0.9f));
                        int d = V(new Vector3(x0 + s * Hw(q[i].y), q[i].y, q[i].x), N(nA * 0.45f, s, 0.9f));
                        Quad(a, b, c, d);
                    }
                }
                var capN = new Vector3(s, tk, 0);
                var idx = new int[n];
                for (int i = 0; i < n; i++) idx[i] = V(new Vector3(x0 + s * Hw(q[i].y), q[i].y, q[i].x), capN);
                var tris = Triangulate(q);
                for (int k = 0; k < tris.Count; k += 3) Tri(idx[tris[k]], idx[tris[k + 1]], idx[tris[k + 2]]);
            }
        }

        /// <summary>Axis-aligned box centred at (cx, cy, cz) with optional chamfered edges.</summary>
        public void Box(float w, float h, float d, float cx, float cy, float cz, float bevel = 0f)
        {
            bevel = Mathf.Min(bevel, Mathf.Min(w, Mathf.Min(h, d)) * 0.45f);
            float z0 = cz - d / 2, z1 = cz + d / 2, y0 = cy - h / 2, y1 = cy + h / 2;
            List<Vector2> prof;
            if (bevel > 0)
            {
                prof = new List<Vector2>
                {
                    new Vector2(z0 + bevel, y0), new Vector2(z1 - bevel, y0), new Vector2(z1, y0 + bevel), new Vector2(z1, y1 - bevel),
                    new Vector2(z1 - bevel, y1), new Vector2(z0 + bevel, y1), new Vector2(z0, y1 - bevel), new Vector2(z0, y0 + bevel),
                };
            }
            else prof = new List<Vector2> { new Vector2(z0, y0), new Vector2(z1, y0), new Vector2(z1, y1), new Vector2(z0, y1) };
            Extrude(prof, w / 2, bevel, 0f, cx);
        }

        /// <summary>Box stretched between two points (pillars, rails, wipers).</summary>
        public void Strut(Vector3 a, Vector3 b, float w, float h, float bevel = 0f)
        {
            var dir = b - a;
            float len = dir.magnitude;
            if (len < 1e-4f) return;
            var up = Mathf.Abs(Vector3.Dot(dir / len, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up;
            var m = Matrix4x4.TRS((a + b) * 0.5f, Quaternion.LookRotation(dir / len, up), Vector3.one);
            At(m, () => Box(w, h, len, 0, 0, 0, bevel));
        }

        /// <summary>Cylinder along an axis ('x', 'y' or 'z').</summary>
        public void Cyl(float r, float len, char axis, float cx, float cy, float cz, int seg = 16, float r2 = -1f)
        {
            if (r2 < 0) r2 = r;
            var rot = axis == 'y' ? Quaternion.Euler(0, 0, 90) : axis == 'z' ? Quaternion.Euler(0, -90, 0) : Quaternion.identity;
            At(Matrix4x4.TRS(new Vector3(cx, cy, cz), rot, Vector3.one), () =>
            {
                float h = len / 2;
                var ringA = new int[seg + 1];
                var ringB = new int[seg + 1];
                float slope = (r - r2) / Mathf.Max(len, 1e-4f);
                for (int k = 0; k <= seg; k++)
                {
                    float t = k * Mathf.PI * 2 / seg;
                    float cs = Mathf.Cos(t), sn = Mathf.Sin(t);
                    var nrm = new Vector3(slope, cs, sn);
                    ringA[k] = V(new Vector3(-h, cs * r, sn * r), nrm);
                    ringB[k] = V(new Vector3(h, cs * r2, sn * r2), nrm);
                }
                for (int k = 0; k < seg; k++) Quad(ringA[k], ringB[k], ringB[k + 1], ringA[k + 1]);
                for (int s = -1; s <= 1; s += 2)
                {
                    float rr = s < 0 ? r : r2;
                    int c = V(new Vector3(s * h, 0, 0), new Vector3(s, 0, 0));
                    var ring = new int[seg + 1];
                    for (int k = 0; k <= seg; k++)
                    {
                        float t = k * Mathf.PI * 2 / seg;
                        ring[k] = V(new Vector3(s * h, Mathf.Cos(t) * rr, Mathf.Sin(t) * rr), new Vector3(s, 0, 0));
                    }
                    for (int k = 0; k < seg; k++) Tri(c, ring[k], ring[k + 1]);
                }
            });
        }

        /// <summary>Surface of revolution around the X axis. Profile points are (radius, x).</summary>
        public void Lathe(IList<Vector2> prof, int seg, float smoothDeg = 0f, float anchorX = float.NaN, float anchorR = 0f)
        {
            int n = prof.Count;
            if (n < 2) return;
            if (float.IsNaN(anchorX))
            {
                anchorX = 0;
                foreach (var pt in prof) anchorX += pt.y;
                anchorX /= n;
            }
            // Edge normals in (x, r) space, pointing away from the anchor.
            var en = new Vector2[n - 1];
            for (int i = 0; i < n - 1; i++)
            {
                var a = new Vector2(prof[i].y, prof[i].x);
                var b = new Vector2(prof[i + 1].y, prof[i + 1].x);
                var d = (b - a).normalized;
                var nn = new Vector2(-d.y, d.x);
                var mid = (a + b) * 0.5f;
                if (Vector2.Dot(nn, mid - new Vector2(anchorX, anchorR)) < 0) nn = -nn;
                en[i] = nn;
            }
            float cosSmooth = Mathf.Cos(smoothDeg * Mathf.Deg2Rad);
            for (int i = 0; i < n - 1; i++)
            {
                var nA = en[i];
                var nB = en[i];
                if (i > 0 && smoothDeg > 0 && Vector2.Dot(en[i - 1], en[i]) >= cosSmooth) nA = (en[i - 1] + en[i]).normalized;
                if (i < n - 2 && smoothDeg > 0 && Vector2.Dot(en[i + 1], en[i]) >= cosSmooth) nB = (en[i + 1] + en[i]).normalized;
                var ra = new int[seg + 1];
                var rb = new int[seg + 1];
                for (int k = 0; k <= seg; k++)
                {
                    float t = k * Mathf.PI * 2 / seg;
                    float cs = Mathf.Cos(t), sn = Mathf.Sin(t);
                    ra[k] = V(new Vector3(prof[i].y, cs * prof[i].x, sn * prof[i].x), new Vector3(nA.x, cs * nA.y, sn * nA.y));
                    rb[k] = V(new Vector3(prof[i + 1].y, cs * prof[i + 1].x, sn * prof[i + 1].x), new Vector3(nB.x, cs * nB.y, sn * nB.y));
                }
                for (int k = 0; k < seg; k++) Quad(ra[k], rb[k], rb[k + 1], ra[k + 1]);
            }
        }

        /// <summary>Ring around the X axis.</summary>
        public void Torus(float r, float tube, float cx, float cy, float cz, int seg = 18, int tubeSeg = 6)
        {
            var prof = new List<Vector2>();
            for (int k = 0; k <= tubeSeg; k++)
            {
                float t = k * Mathf.PI * 2 / tubeSeg;
                prof.Add(new Vector2(r + Mathf.Cos(t) * tube, Mathf.Sin(t) * tube));
            }
            At(Matrix4x4.Translate(new Vector3(cx, cy, cz)), () => Lathe(prof, seg, 70f, 0f, r));
        }

        /// <summary>Flat textured quad (decals). Corners in order bottom-left, bottom-right, top-right, top-left of the texture.</summary>
        public void TexQuad(Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, Vector3 normal)
        {
            int prev = _ch;
            _ch = Decal;
            int a = V(bl, normal, new Vector2(0, 0));
            int b = V(br, normal, new Vector2(1, 0));
            int c = V(tr, normal, new Vector2(1, 1));
            int d = V(tl, normal, new Vector2(0, 1));
            Quad(a, b, c, d);
            _ch = prev;
        }

        // ------------------------------------------------------------------ output

        /// <summary>Builds a mesh with one submesh per non-empty channel; channels lists which channel each submesh uses.</summary>
        public Mesh ToMesh(string name, out int[] channels)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (_v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(_v);
            mesh.SetNormals(_n);
            mesh.SetUVs(0, _uv);
            var used = new List<int>();
            for (int i = 0; i < ChannelCount; i++)
                if (_t[i].Count > 0) used.Add(i);
            mesh.subMeshCount = used.Count;
            for (int s = 0; s < used.Count; s++) mesh.SetTriangles(_t[used[s]], s, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            channels = used.ToArray();
            return mesh;
        }

        // ------------------------------------------------------------------ helpers

        static List<Vector2> Clean(IList<Vector2> pts)
        {
            var list = new List<Vector2>(pts.Count);
            foreach (var pt in pts)
                if (list.Count == 0 || (list[list.Count - 1] - pt).sqrMagnitude > 1e-8f) list.Add(pt);
            while (list.Count > 1 && (list[0] - list[list.Count - 1]).sqrMagnitude < 1e-8f) list.RemoveAt(list.Count - 1);
            return list;
        }

        static float SignedArea(IList<Vector2> p)
        {
            float a = 0;
            for (int i = 0; i < p.Count; i++)
            {
                var u = p[i];
                var w = p[(i + 1) % p.Count];
                a += u.x * w.y - w.x * u.y;
            }
            return a * 0.5f;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
            return d1 > 1e-7f && d2 > 1e-7f && d3 > 1e-7f;
        }

        /// <summary>Ear-clipping triangulation of a simple polygon; returns index triples.</summary>
        public static List<int> Triangulate(IList<Vector2> pts)
        {
            var res = new List<int>();
            var idx = new List<int>();
            for (int i = 0; i < pts.Count; i++) idx.Add(i);
            if (SignedArea(pts) < 0) idx.Reverse();
            int guard = 0;
            while (idx.Count > 3 && guard++ < 20000)
            {
                bool clipped = false;
                int c = idx.Count;
                for (int k = 0; k < c; k++)
                {
                    int a = idx[(k - 1 + c) % c], b = idx[k], d = idx[(k + 1) % c];
                    if (Cross(pts[b] - pts[a], pts[d] - pts[b]) <= 1e-7f) continue;
                    bool inside = false;
                    for (int m = 0; m < c && !inside; m++)
                    {
                        int o = idx[m];
                        if (o == a || o == b || o == d) continue;
                        inside = InTri(pts[o], pts[a], pts[b], pts[d]);
                    }
                    if (inside) continue;
                    res.Add(a); res.Add(b); res.Add(d);
                    idx.RemoveAt(k);
                    clipped = true;
                    break;
                }
                if (clipped) continue;
                // No convex ear: drop a collinear vertex, otherwise fan the rest.
                bool dropped = false;
                for (int k = 0; k < c; k++)
                {
                    int a = idx[(k - 1 + c) % c], b = idx[k], d = idx[(k + 1) % c];
                    if (Mathf.Abs(Cross(pts[b] - pts[a], pts[d] - pts[b])) <= 1e-6f)
                    {
                        idx.RemoveAt(k);
                        dropped = true;
                        break;
                    }
                }
                if (dropped) continue;
                for (int k = 1; k < idx.Count - 1; k++) { res.Add(idx[0]); res.Add(idx[k]); res.Add(idx[k + 1]); }
                idx.Clear();
            }
            if (idx.Count == 3) { res.Add(idx[0]); res.Add(idx[1]); res.Add(idx[2]); }
            return res;
        }
    }
}
