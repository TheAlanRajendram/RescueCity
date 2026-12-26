using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueCity.CityWorld
{
    /// <summary>
    /// Collects flat-shaded geometry grouped by material and turns it into one multi-submesh Mesh.
    /// Winding follows Unity (clockwise = front face); quads are given as p0..p3 clockwise seen from the front.
    /// </summary>
    public sealed class MeshAccumulator
    {
        readonly List<Vector3> _v = new List<Vector3>(1024);
        readonly List<Vector3> _n = new List<Vector3>(1024);
        readonly List<Vector2> _uv = new List<Vector2>(1024);
        readonly List<Material> _mats = new List<Material>();
        readonly List<List<int>> _tris = new List<List<int>>();
        readonly Dictionary<Material, int> _sub = new Dictionary<Material, int>();

        public int VertexCount => _v.Count;
        public bool IsEmpty => _v.Count == 0;

        List<int> Tris(Material m)
        {
            var key = m;
            if (key == null)
            {
                // Collision-only accumulators use a single null-material submesh.
                if (_nullSub < 0)
                {
                    _nullSub = _tris.Count;
                    _mats.Add(null);
                    _tris.Add(new List<int>(1024));
                }
                return _tris[_nullSub];
            }
            if (!_sub.TryGetValue(key, out int s))
            {
                s = _tris.Count;
                _sub[key] = s;
                _mats.Add(key);
                _tris.Add(new List<int>(1024));
            }
            return _tris[s];
        }

        int _nullSub = -1;

        public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            int i = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c);
            _n.Add(n); _n.Add(n); _n.Add(n);
            _uv.Add(ua); _uv.Add(ub); _uv.Add(uc);
            var t = Tris(m);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public void Quad(Material m, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
        {
            var n = Vector3.Cross(p1 - p0, p2 - p0);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(p2 - p0, p3 - p0);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            QuadN(m, p0, p1, p2, p3, u0, u1, u2, u3, n);
        }

        public void QuadN(Material m, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3, Vector3 n)
        {
            int i = _v.Count;
            _v.Add(p0); _v.Add(p1); _v.Add(p2); _v.Add(p3);
            _n.Add(n); _n.Add(n); _n.Add(n); _n.Add(n);
            _uv.Add(u0); _uv.Add(u1); _uv.Add(u2); _uv.Add(u3);
            var t = Tris(m);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        /// <summary>Quad with a single uv (flat palette color).</summary>
        public void Quad(Material m, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv) => Quad(m, p0, p1, p2, p3, uv, uv, uv, uv);

        /// <summary>Horizontal rectangle facing up with world-planar uvs (meters / tile).</summary>
        public void FloorRect(Material m, float x0, float z0, float x1, float z1, float y, float tile, Vector2 uvOffset = default)
        {
            Vector2 U(float x, float z) => new Vector2(x / tile, z / tile) + uvOffset;
            QuadN(m, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
                U(x0, z0), U(x0, z1), U(x1, z1), U(x1, z0), Vector3.up);
        }

        /// <summary>Horizontal rectangle facing up with a constant uv.</summary>
        public void FloorRectFlat(Material m, float x0, float z0, float x1, float z1, float y, Vector2 uv)
        {
            QuadN(m, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0), uv, uv, uv, uv, Vector3.up);
        }

        /// <summary>Upward-facing polygon fan (points clockwise seen from above) with planar uvs.</summary>
        public void FloorFan(Material m, Vector3 center, IReadOnlyList<Vector3> ring, float tile, bool closed)
        {
            int count = closed ? ring.Count : ring.Count - 1;
            for (int k = 0; k < count; k++)
            {
                var a = ring[k];
                var b = ring[(k + 1) % ring.Count];
                Tri(m, center, a, b, Planar(center, tile), Planar(a, tile), Planar(b, tile));
            }
        }

        public static Vector2 Planar(Vector3 p, float tile) => new Vector2(p.x / tile, p.z / tile);

        /// <summary>Triangle facing <paramref name="outward"/> (winding fixed automatically), constant uv.</summary>
        public void TriFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Vector2 uv)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0) (b, c) = (c, b);
            Tri(m, a, b, c, uv, uv, uv);
        }

        /// <summary>Quad facing <paramref name="outward"/> (winding fixed automatically), with uvs.</summary>
        public void QuadFacing(Material m, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
        {
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0)
            {
                (p1, p3) = (p3, p1);
                (u1, u3) = (u3, u1);
            }
            Quad(m, p0, p1, p2, p3, u0, u1, u2, u3);
        }

        /// <summary>Triangle whose winding is fixed so it faces up; planar uvs.</summary>
        public void TriUp(Material m, Vector3 a, Vector3 b, Vector3 c, float tile)
        {
            if (Vector3.Cross(b - a, c - a).y < 0) (b, c) = (c, b);
            Tri(m, a, b, c, Planar(a, tile), Planar(b, tile), Planar(c, tile));
        }

        /// <summary>Triangle whose winding is fixed so it faces up; constant uv.</summary>
        public void TriUpFlat(Material m, Vector3 a, Vector3 b, Vector3 c, Vector2 uv)
        {
            if (Vector3.Cross(b - a, c - a).y < 0) (b, c) = (c, b);
            Tri(m, a, b, c, uv, uv, uv);
        }

        /// <summary>Convex quad fixed to face up (points in any rotational order), planar uvs.</summary>
        public void QuadUp(Material m, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float tile)
        {
            if (Vector3.Cross(p1 - p0, p2 - p0).y < 0) (p1, p3) = (p3, p1);
            Quad(m, p0, p1, p2, p3, Planar(p0, tile), Planar(p1, tile), Planar(p2, tile), Planar(p3, tile));
        }

        /// <summary>Vertical wall between a and b facing <paramref name="outward"/> (winding fixed automatically).</summary>
        public void WallFacing(Material m, Vector3 a, Vector3 b, float y0, float y1, Vector3 outward, float tileU, float tileV)
        {
            var n = Vector3.Cross(Vector3.up, b - a);
            if (Vector3.Dot(n, outward) < 0) (a, b) = (b, a);
            // After the swap, a is on the left seen from outside.
            Wall(m, a, b, y0, y1, tileU, tileV, a.x * 0.37f + a.z * 0.61f);
        }

        /// <summary>Vertical wall with a constant uv.</summary>
        public void WallFacingFlat(Material m, Vector3 a, Vector3 b, float y0, float y1, Vector3 outward, Vector2 uv)
        {
            var n = Vector3.Cross(Vector3.up, b - a);
            if (Vector3.Dot(n, outward) < 0) (a, b) = (b, a);
            Quad(m, new Vector3(a.x, y0, a.z), new Vector3(a.x, y1, a.z), new Vector3(b.x, y1, b.z), new Vector3(b.x, y0, b.z), uv);
        }

        /// <summary>Vertical wall from a to b (seen from the side where a is on the left), between y0 and y1.</summary>
        public void Wall(Material m, Vector3 a, Vector3 b, float y0, float y1, float tileU, float tileV, float uStart = 0f)
        {
            float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            var p0 = new Vector3(a.x, y0, a.z);
            var p1 = new Vector3(a.x, y1, a.z);
            var p2 = new Vector3(b.x, y1, b.z);
            var p3 = new Vector3(b.x, y0, b.z);
            float u0 = uStart / tileU, u1 = (uStart + len) / tileU;
            Quad(m, p0, p1, p2, p3, new Vector2(u0, y0 / tileV), new Vector2(u0, y1 / tileV), new Vector2(u1, y1 / tileV), new Vector2(u1, y0 / tileV));
        }

        /// <summary>Axis-aligned box with world-planar uvs per face (meters / tile). Faces can be skipped by mask (bit order: +x,-x,+y,-y,+z,-z).</summary>
        public void Box(Material m, Vector3 min, Vector3 max, float tile = 1f, int skipMask = 0)
        {
            Box(m, min, max, tile, skipMask, false, default);
        }

        public void BoxFlat(Material m, Vector3 min, Vector3 max, Vector2 uv, int skipMask = 0) => Box(m, min, max, 1f, skipMask, true, uv);

        void Box(Material m, Vector3 min, Vector3 max, float tile, int skipMask, bool flat, Vector2 flatUv)
        {
            float x0 = min.x, y0 = min.y, z0 = min.z, x1 = max.x, y1 = max.y, z1 = max.z;
            Vector2 U(float a, float b) => flat ? flatUv : new Vector2(a / tile, b / tile);
            // +x
            if ((skipMask & 1) == 0)
                QuadN(m, new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), U(z0, y0), U(z0, y1), U(z1, y1), U(z1, y0), Vector3.right);
            // -x
            if ((skipMask & 2) == 0)
                QuadN(m, new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0), U(-z1, y0), U(-z1, y1), U(-z0, y1), U(-z0, y0), Vector3.left);
            // +y
            if ((skipMask & 4) == 0)
                QuadN(m, new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), U(x0, z0), U(x0, z1), U(x1, z1), U(x1, z0), Vector3.up);
            // -y
            if ((skipMask & 8) == 0)
                QuadN(m, new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), U(x0, z1), U(x0, z0), U(x1, z0), U(x1, z1), Vector3.down);
            // +z
            if ((skipMask & 16) == 0)
                QuadN(m, new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), U(-x1, y0), U(-x1, y1), U(-x0, y1), U(-x0, y0), Vector3.forward);
            // -z
            if ((skipMask & 32) == 0)
                QuadN(m, new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0), U(x0, y0), U(x0, y1), U(x1, y1), U(x1, y0), Vector3.back);
        }

        /// <summary>Box rotated around Y by <paramref name="yawRad"/> around its center, constant uv.</summary>
        public void OrientedBoxFlat(Material m, Vector3 center, Vector3 size, float yawRad, Vector2 uv)
        {
            var rot = Quaternion.Euler(0f, yawRad * Mathf.Rad2Deg, 0f);
            AddTransformed(m, UnitBoxCorners, Matrix4x4.TRS(center, rot, size), uv);
        }

        static readonly Vector3[] UnitBoxCorners =
        {
            new Vector3(-.5f, -.5f, -.5f), new Vector3(.5f, -.5f, -.5f), new Vector3(.5f, .5f, -.5f), new Vector3(-.5f, .5f, -.5f),
            new Vector3(-.5f, -.5f, .5f), new Vector3(.5f, -.5f, .5f), new Vector3(.5f, .5f, .5f), new Vector3(-.5f, .5f, .5f),
        };

        void AddTransformed(Material m, Vector3[] c, Matrix4x4 mtx, Vector2 uv)
        {
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++) p[i] = mtx.MultiplyPoint3x4(c[i]);
            Quad(m, p[0], p[3], p[2], p[1], uv); // -z
            Quad(m, p[5], p[6], p[7], p[4], uv); // +z
            Quad(m, p[4], p[7], p[3], p[0], uv); // -x
            Quad(m, p[1], p[2], p[6], p[5], uv); // +x
            Quad(m, p[3], p[7], p[6], p[2], uv); // +y
            Quad(m, p[4], p[0], p[1], p[5], uv); // -y
        }

        /// <summary>Copies a mesh (all submeshes into one material) with a transform; uvs are kept or replaced by a constant.</summary>
        public void AddMesh(Material m, Mesh mesh, Matrix4x4 mtx, Vector2? constUv = null)
        {
            var verts = mesh.vertices;
            var norms = mesh.normals;
            var uvs = mesh.uv;
            var tris = mesh.triangles;
            int baseIndex = _v.Count;
            var nm = mtx.inverse.transpose;
            for (int i = 0; i < verts.Length; i++)
            {
                _v.Add(mtx.MultiplyPoint3x4(verts[i]));
                _n.Add(norms.Length == verts.Length ? nm.MultiplyVector(norms[i]).normalized : Vector3.up);
                _uv.Add(constUv ?? (uvs.Length == verts.Length ? uvs[i] : Vector2.zero));
            }
            var t = Tris(m);
            bool flip = mtx.determinant < 0;
            for (int i = 0; i < tris.Length; i += 3)
            {
                t.Add(baseIndex + tris[i]);
                t.Add(baseIndex + (flip ? tris[i + 2] : tris[i + 1]));
                t.Add(baseIndex + (flip ? tris[i + 1] : tris[i + 2]));
            }
        }

        /// <summary>Builds the mesh. Materials are returned in submesh order.</summary>
        public Mesh ToMesh(string name, out Material[] materials)
        {
            var mesh = new Mesh { name = name };
            if (_v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_v);
            mesh.SetNormals(_n);
            mesh.SetUVs(0, _uv);
            mesh.subMeshCount = _tris.Count;
            for (int s = 0; s < _tris.Count; s++) mesh.SetTriangles(_tris[s], s, false);
            mesh.RecalculateBounds();
            materials = _mats.ToArray();
            return mesh;
        }

        /// <summary>Single-submesh mesh (e.g. for colliders or instancing templates).</summary>
        public Mesh ToSingleMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (_v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_v);
            mesh.SetNormals(_n);
            mesh.SetUVs(0, _uv);
            var all = new List<int>();
            foreach (var t in _tris) all.AddRange(t);
            mesh.SetTriangles(all, 0, true);
            return mesh;
        }

        public void Clear()
        {
            _v.Clear(); _n.Clear(); _uv.Clear(); _mats.Clear(); _tris.Clear(); _sub.Clear();
            _nullSub = -1;
        }
    }
}
