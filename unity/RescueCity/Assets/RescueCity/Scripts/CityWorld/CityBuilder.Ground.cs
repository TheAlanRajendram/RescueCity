using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.CityWorld
{
    public static partial class CityBuilder
    {
        const float Far = 4000f;
        const int ArcSegments = 6;

        static void BuildGround(Ctx ctx)
        {
            BuildRoads(ctx);
            BuildMarkings(ctx);
            foreach (var b in ctx.city.blocks)
            {
                var (ci, cj) = ctx.Chunk(b);
                BlockSurface(ctx, b, ctx.ground[ci, cj], false);
                if (ctx.opt.colliders) BlockSurface(ctx, b, ctx.groundCol[ci, cj], true);
                BlockInterior(ctx, b, ctx.ground[ci, cj]);
            }
            BuildSurroundings(ctx);
        }

        // ------------------------------------------------------------------ roads

        static void BuildRoads(Ctx ctx)
        {
            int k = ctx.ChunkBlocks;
            const float hw = CityGen.ROAD_W / 2f;
            for (int ci = 0; ci < ctx.chunks; ci++)
            for (int cj = 0; cj < ctx.chunks; cj++)
            {
                int i0 = ci * k, i1 = Mathf.Min(CityGen.GRID, i0 + k);
                int j0 = cj * k, j1 = Mathf.Min(CityGen.GRID, j0 + k);
                float xa = CityGen.RoadPos(i0) - (i0 == 0 ? hw : 0), xb = CityGen.RoadPos(i1) + (i1 == CityGen.GRID ? hw : 0);
                float za = CityGen.RoadPos(j0) - (j0 == 0 ? hw : 0), zb = CityGen.RoadPos(j1) + (j1 == CityGen.GRID ? hw : 0);
                ctx.ground[ci, cj].FloorRect(ctx.asphalt, xa, za, xb, zb, 0f, 8f);
            }
        }

        static void Mark(Ctx ctx, float x0, float z0, float x1, float z1, Vector2 uv)
        {
            var (ci, cj) = ctx.ChunkAt((x0 + x1) / 2f, (z0 + z1) / 2f);
            ctx.ground[ci, cj].FloorRectFlat(ctx.pal, Mathf.Min(x0, x1), Mathf.Min(z0, z1), Mathf.Max(x0, x1), Mathf.Max(z0, z1), CityLayout.MarkingY, uv);
        }

        static void BuildMarkings(Ctx ctx)
        {
            var yellow = ctx.palette.UV("#efc232");
            var white = ctx.palette.UV("#f1f1ec");
            const float hw = CityGen.ROAD_W / 2f;
            for (int a = 0; a <= CityGen.GRID; a++)
            {
                float line = CityGen.RoadPos(a);
                for (int s = 0; s < CityGen.GRID; s++)
                {
                    float start = CityGen.RoadPos(s) + hw + 7f, end = CityGen.RoadPos(s + 1) - hw - 7f;
                    for (float p = start; p + 3f <= end + 0.01f; p += 6f)
                    {
                        Mark(ctx, line - 0.075f, p, line + 0.075f, p + 3f, yellow);
                        Mark(ctx, p, line - 0.075f, p + 3f, line + 0.075f, yellow);
                    }
                    float e0 = CityGen.RoadPos(s) + 12.45f, e1 = CityGen.RoadPos(s + 1) - 12.45f;
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float o = line + side * (hw - 0.55f);
                        Mark(ctx, o - 0.07f, e0, o + 0.07f, e1, white);
                        Mark(ctx, e0, o - 0.07f, e1, o + 0.07f, white);
                    }
                }
            }

            foreach (var n in ctx.city.nodes)
            {
                foreach (var (fx, fz) in Arms(ctx.city, n))
                {
                    float d = hw + 2.6f;
                    for (int s = -5; s <= 5; s++)
                    {
                        float off = s * 1.25f;
                        // Stripe centre; long side along the road (fx, fz).
                        float cx = n.x + fx * d + fz * off, cz = n.z + fz * d + fx * off;
                        float ax = Mathf.Abs(fx) > 0.5f ? 2.1f : 0.35f, az = Mathf.Abs(fz) > 0.5f ? 2.1f : 0.35f;
                        Mark(ctx, cx - ax, cz - az, cx + ax, cz + az, white);
                    }
                    // Stop line on the incoming (right-hand) lane.
                    float sd = hw + 5.2f;
                    float sx = n.x + fx * sd - fz * (CityGen.ROAD_W / 4f), sz = n.z + fz * sd + fx * (CityGen.ROAD_W / 4f);
                    float lx = Mathf.Abs(fx) > 0.5f ? 0.225f : 3.2f, lz = Mathf.Abs(fz) > 0.5f ? 0.225f : 3.2f;
                    Mark(ctx, sx - lx, sz - lz, sx + lx, sz + lz, white);
                }
            }
        }

        /// <summary>Unit directions (fx, fz) of the road arms leaving a node.</summary>
        static IEnumerable<(float fx, float fz)> Arms(City city, RoadNode n)
        {
            foreach (var id in n.neighbors)
            {
                var o = city.nodes[id];
                yield return (Math.Sign(o.x - n.x), Math.Sign(o.z - n.z));
            }
        }

        // ------------------------------------------------------------------ blocks

        static Vector3 ArcPoint(float cx, float cz, float sx, float sz, float t, float r, float y) =>
            new Vector3(cx + sx * Mathf.Cos(t * Mathf.PI / 2f) * r, y, cz + sz * Mathf.Sin(t * Mathf.PI / 2f) * r);

        /// <summary>Raised sidewalk ring with curbs and rounded corners (or its collision equivalent).</summary>
        static void BlockSurface(Ctx ctx, Block b, MeshAccumulator acc, bool collision)
        {
            const float R = CityLayout.CornerRadius, cw = CityLayout.CurbWidth, y = CityLayout.CurbHeight;
            Material walk = collision ? null : ctx.pavers, curb = collision ? null : ctx.curb;
            float x0 = b.x0, x1 = b.x1, z0 = b.z0, z1 = b.z1;
            float swR = collision ? R : R - cw;

            // Station driveway (curb cut) on the south edge.
            bool drive = b.hasSpecial;
            float dx0 = 0, dx1 = 0;
            if (drive)
            {
                float vx = CityLayout.DrivewayCenterX(ctx.city, b);
                dx0 = vx - CityLayout.DrivewayHalfWidth;
                dx1 = vx + CityLayout.DrivewayHalfWidth;
            }

            // Straight strips: south, north, west, east.
            void StripX(float xa, float xb, float za, float zb, Material m, float tile)
            {
                if (xb - xa > 0.001f) acc.FloorRect(m, xa, za, xb, zb, y, tile);
            }

            if (collision)
            {
                if (drive)
                {
                    StripX(x0 + R, dx0, z0, z1, null, 4f);
                    StripX(dx0, dx1, z0 + R, z1, null, 4f);
                    StripX(dx1, x1 - R, z0, z1, null, 4f);
                }
                else StripX(x0 + R, x1 - R, z0, z1, null, 4f);
                acc.FloorRect(null, x0, z0 + R, x0 + R, z1 - R, y, 4f);
                acc.FloorRect(null, x1 - R, z0 + R, x1, z1 - R, y, 4f);
            }
            else
            {
                // South (with optional driveway gap).
                if (drive)
                {
                    StripX(x0 + R, dx0, z0, z0 + cw, curb, 2f);
                    StripX(x0 + R, dx0, z0 + cw, z0 + R, walk, 4f);
                    StripX(dx1, x1 - R, z0, z0 + cw, curb, 2f);
                    StripX(dx1, x1 - R, z0 + cw, z0 + R, walk, 4f);
                }
                else
                {
                    StripX(x0 + R, x1 - R, z0, z0 + cw, curb, 2f);
                    StripX(x0 + R, x1 - R, z0 + cw, z0 + R, walk, 4f);
                }
                StripX(x0 + R, x1 - R, z1 - cw, z1, curb, 2f);
                StripX(x0 + R, x1 - R, z1 - R, z1 - cw, walk, 4f);
                acc.FloorRect(curb, x0, z0 + R, x0 + cw, z1 - R, y, 2f);
                acc.FloorRect(walk, x0 + cw, z0 + R, x0 + R, z1 - R, y, 4f);
                acc.FloorRect(curb, x1 - cw, z0 + R, x1, z1 - R, y, 2f);
                acc.FloorRect(walk, x1 - R, z0 + R, x1 - cw, z1 - R, y, 4f);
            }

            // Driveway ramp and its side triangles.
            if (drive)
            {
                var ramp = collision ? null : ctx.lot;
                acc.QuadUp(ramp, V(dx0, 0, z0), V(dx0, y, z0 + R), V(dx1, y, z0 + R), V(dx1, 0, z0), 4f);
                if (!collision)
                {
                    var uv = new Vector2(0.5f, 0.5f);
                    acc.TriFacing(curb, V(dx0, 0, z0), V(dx0, y, z0), V(dx0, y, z0 + R), Vector3.right, uv);
                    acc.TriFacing(curb, V(dx1, 0, z0), V(dx1, y, z0), V(dx1, y, z0 + R), Vector3.left, uv);
                }
            }

            // Corners: sidewalk fan, curb ring, curb wall.
            var corners = new[] { (x0 + R, z0 + R, -1f, -1f), (x1 - R, z0 + R, 1f, -1f), (x1 - R, z1 - R, 1f, 1f), (x0 + R, z1 - R, -1f, 1f) };
            foreach (var (cx, cz, sx, sz) in corners)
            {
                var c = V(cx, y, cz);
                for (int s = 0; s < ArcSegments; s++)
                {
                    float t0 = s / (float)ArcSegments, t1 = (s + 1) / (float)ArcSegments;
                    var a0 = ArcPoint(cx, cz, sx, sz, t0, swR, y);
                    var a1 = ArcPoint(cx, cz, sx, sz, t1, swR, y);
                    acc.TriUp(walk, c, a0, a1, 4f);
                    var o0 = ArcPoint(cx, cz, sx, sz, t0, R, y);
                    var o1 = ArcPoint(cx, cz, sx, sz, t1, R, y);
                    if (!collision) acc.QuadUp(curb, a0, o0, o1, a1, 2f);
                    var mid = (o0 + o1) * 0.5f - c;
                    acc.WallFacing(curb, o0, o1, 0f, y, mid, 2f, 2f);
                }
            }

            // Straight curb walls.
            if (drive)
            {
                acc.WallFacing(curb, V(x0 + R, 0, z0), V(dx0, 0, z0), 0f, y, Vector3.back, 2f, 2f);
                acc.WallFacing(curb, V(dx1, 0, z0), V(x1 - R, 0, z0), 0f, y, Vector3.back, 2f, 2f);
            }
            else acc.WallFacing(curb, V(x0 + R, 0, z0), V(x1 - R, 0, z0), 0f, y, Vector3.back, 2f, 2f);
            acc.WallFacing(curb, V(x0 + R, 0, z1), V(x1 - R, 0, z1), 0f, y, Vector3.forward, 2f, 2f);
            acc.WallFacing(curb, V(x0, 0, z0 + R), V(x0, 0, z1 - R), 0f, y, Vector3.left, 2f, 2f);
            acc.WallFacing(curb, V(x1, 0, z0 + R), V(x1, 0, z1 - R), 0f, y, Vector3.right, 2f, 2f);
        }

        /// <summary>District-specific surface inside the sidewalk ring.</summary>
        static void BlockInterior(Ctx ctx, Block b, MeshAccumulator acc)
        {
            const float R = CityGen.SIDEWALK, y = CityLayout.CurbHeight;
            float ix0 = b.x0 + R, ix1 = b.x1 - R, iz0 = b.z0 + R, iz1 = b.z1 - R;
            if (b.hasSpecial)
            {
                var st = ctx.city.StationFor(b.special);
                var bd = ctx.city.buildings[st.building];
                float front = bd.z - bd.d / 2f;
                acc.FloorRect(ctx.lot, ix0, iz0, ix1, front, y, 8f);
                acc.FloorRect(ctx.lawn, ix0, front, ix1, iz1, y, 6f);
                return;
            }
            switch (b.district)
            {
                case District.Downtown:
                case District.Commercial:
                    acc.FloorRect(ctx.plaza, ix0, iz0, ix1, iz1, y, 6f);
                    break;
                case District.Suburbs:
                    acc.FloorRect(ctx.lawn, ix0, iz0, ix1, iz1, y, 6f);
                    break;
                case District.Industrial:
                case District.Harbor:
                    acc.FloorRect(ctx.lot, ix0, iz0, ix1, iz1, y, 8f);
                    break;
                case District.Park:
                    ParkInterior(ctx, b, acc, ix0, ix1, iz0, iz1);
                    break;
            }
        }

        static void ParkInterior(Ctx ctx, Block b, MeshAccumulator acc, float ix0, float ix1, float iz0, float iz1)
        {
            const float y = CityLayout.CurbHeight, pw = 1.6f;
            float cx = b.cx, cz = b.cz;
            // Lawn quadrants around the cross paths.
            acc.FloorRect(ctx.lawn, ix0, iz0, cx - pw, cz - pw, y, 6f);
            acc.FloorRect(ctx.lawn, cx + pw, iz0, ix1, cz - pw, y, 6f);
            acc.FloorRect(ctx.lawn, ix0, cz + pw, cx - pw, iz1, y, 6f);
            acc.FloorRect(ctx.lawn, cx + pw, cz + pw, ix1, iz1, y, 6f);

            // Paths (cut where they would cross the pond).
            void PathX(float a, float bnd)
            {
                if (bnd - a > 0.05f) acc.FloorRect(ctx.path, a, cz - pw, bnd, cz + pw, y, 3f);
            }
            void PathZ(float a, float bnd)
            {
                if (bnd - a > 0.05f) acc.FloorRect(ctx.path, cx - pw, a, cx + pw, bnd, y, 3f);
            }
            void Split(float lo, float hi, float centre, float halfCut, Action<float, float> emit)
            {
                if (halfCut <= 0) { emit(lo, hi); return; }
                emit(lo, Mathf.Min(hi, centre - halfCut));
                emit(Mathf.Max(lo, centre + halfCut), hi);
            }
            float CutHalf(float offset)
            {
                if (!b.hasPond) return 0;
                float rr = b.pond.r + 1.2f;
                float d = Mathf.Abs(offset);
                return d < rr ? Mathf.Sqrt(rr * rr - d * d) : 0;
            }
            Split(ix0, ix1, b.hasPond ? b.pond.x : 0, CutHalf(b.hasPond ? cz - b.pond.z : 99), PathX);
            Split(iz0, cz - pw, b.hasPond ? b.pond.z : 0, CutHalf(b.hasPond ? cx - b.pond.x : 99), PathZ);
            Split(cz + pw, iz1, b.hasPond ? b.pond.z : 0, CutHalf(b.hasPond ? cx - b.pond.x : 99), PathZ);

            if (b.hasPond) Pond(ctx, acc, b.pond.x, b.pond.z, b.pond.r);
        }

        /// <summary>Raised pool: water disc, stone rim and outer wall.</summary>
        static void Pond(Ctx ctx, MeshAccumulator acc, float x, float z, float r)
        {
            const int seg = 40;
            float yw = CityLayout.PondLevel, yr = CityLayout.CurbHeight + 0.16f, rim = 0.7f;
            var c = V(x, yw, z);
            var stone = ctx.palette.UV("#c9c3b5");
            for (int s = 0; s < seg; s++)
            {
                float a0 = s * Mathf.PI * 2f / seg, a1 = (s + 1) * Mathf.PI * 2f / seg;
                var d0 = V(Mathf.Sin(a0), 0, Mathf.Cos(a0));
                var d1 = V(Mathf.Sin(a1), 0, Mathf.Cos(a1));
                acc.TriUp(ctx.pond, c, c + d0 * r, c + d1 * r, 1f);
                var i0 = V(x, yr, z) + d0 * r;
                var i1 = V(x, yr, z) + d1 * r;
                var o0 = V(x, yr, z) + d0 * (r + rim);
                var o1 = V(x, yr, z) + d1 * (r + rim);
                acc.QuadUp(ctx.curb, i0, o0, o1, i1, 2f);
                acc.WallFacingFlat(ctx.pal, o0, o1, CityLayout.CurbHeight, yr, (d0 + d1) * 0.5f, stone);
                acc.WallFacingFlat(ctx.pal, i0, i1, yw, yr, -(d0 + d1) * 0.5f, stone);
            }
        }

        // ------------------------------------------------------------------ outskirts, quay, sea

        static void BuildSurroundings(Ctx ctx)
        {
            var acc = ctx.surroundings;
            float cmin = CityGen.CITY_MIN, cmax = CityGen.CITY_MAX, wz = CityGen.WATER_Z;
            acc.FloorRect(ctx.lawn, -Far, wz, cmin, Far, 0f, 7f);
            acc.FloorRect(ctx.lawn, cmax, wz, Far, Far, 0f, 7f);
            acc.FloorRect(ctx.lawn, cmin, cmax, cmax, Far, 0f, 7f);

            // Quay with an edge stone and the sea wall.
            const float edge = 0.7f, edgeY = 0.08f;
            acc.FloorRect(ctx.quay, cmin, wz + edge, cmax, cmin, 0f, 8f);
            acc.FloorRect(ctx.curb, cmin, wz, cmax, wz + edge, edgeY, 2f);
            acc.WallFacing(ctx.curb, V(cmin, 0, wz + edge), V(cmax, 0, wz + edge), 0f, edgeY, Vector3.forward, 2f, 2f);
            acc.WallFacing(ctx.quay, V(cmin, 0, wz), V(cmax, 0, wz), CityLayout.SeaBed, edgeY, Vector3.back, 4f, 4f);
            acc.WallFacing(ctx.quay, V(-Far, 0, wz), V(cmin, 0, wz), CityLayout.SeaBed, 0f, Vector3.back, 4f, 4f);
            acc.WallFacing(ctx.quay, V(cmax, 0, wz), V(Far, 0, wz), CityLayout.SeaBed, 0f, Vector3.back, 4f, 4f);
            acc.FloorRect(ctx.sea, -Far, -Far, Far, wz, CityLayout.SeaLevel, 1f);

            // Bollards along the quay edge.
            var bollardMesh = PropMeshes.Bollard(ctx);
            for (float x = cmin + 2f; x < cmax - 1f; x += 4f)
                ctx.instances.Add(bollardMesh, ctx.palInst, x, edgeY, wz + 0.45f, 0f, 1f, 160f * ctx.opt.propDistanceScale, true);
        }
    }
}
