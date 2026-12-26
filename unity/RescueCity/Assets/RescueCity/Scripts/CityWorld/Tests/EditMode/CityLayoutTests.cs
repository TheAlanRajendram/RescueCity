using NUnit.Framework;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.CityWorld.Tests
{
    public class CityLayoutTests
    {
        static City _city;
        static City City => _city ??= CityGen.Generate(2026);

        [Test]
        public void GroundHeight_RoadIsZero_BlockIsRaised_SeaIsLow()
        {
            var b = City.blocks[CityGen.GRID * 4 + 4];
            Assert.AreEqual(0f, CityLayout.GroundHeight(City, CityGen.RoadPos(4), b.cz), 1e-4f, "road");
            Assert.AreEqual(CityLayout.CurbHeight, CityLayout.GroundHeight(City, b.x0 + 1.5f, b.cz), 1e-4f, "sidewalk");
            Assert.AreEqual(CityLayout.SeaLevel, CityLayout.GroundHeight(City, 0f, CityGen.WATER_Z - 5f), 1e-4f, "sea");
            Assert.AreEqual(0f, CityLayout.GroundHeight(City, CityGen.CITY_MAX + 30f, 0f), 1e-4f, "outskirts");
        }

        [Test]
        public void RoundedCorner_IsRoad()
        {
            var b = City.blocks[CityGen.GRID * 3 + 7];
            // Very corner of the block rectangle is outside the rounded curb.
            Assert.IsTrue(CityLayout.InCornerCut(b, b.x0 + 0.2f, b.z0 + 0.2f));
            Assert.IsTrue(CityLayout.IsOnRoad(City, b.x0 + 0.2f, b.z0 + 0.2f));
            Assert.AreEqual(0f, CityLayout.GroundHeight(City, b.x0 + 0.2f, b.z0 + 0.2f), 1e-4f);
            Assert.IsFalse(CityLayout.InCornerCut(b, b.x0 + 2.5f, b.z0 + 2.5f));
            Assert.IsFalse(CityLayout.IsOnRoad(City, b.cx, b.cz));
        }

        [Test]
        public void StationDriveway_SlopesFromRoadToSidewalk()
        {
            var st = City.StationFor(Core.Role.Fire);
            var b = City.blocks[st.block];
            float x = st.vehicle.x;
            Assert.AreEqual(0f, CityLayout.GroundHeight(City, x, b.z0 + 0.001f), 0.01f);
            Assert.AreEqual(CityLayout.CurbHeight * 0.5f, CityLayout.GroundHeight(City, x, b.z0 + CityGen.SIDEWALK / 2f), 0.01f);
            Assert.AreEqual(CityLayout.CurbHeight, CityLayout.GroundHeight(City, x, b.z0 + CityGen.SIDEWALK + 1f), 0.001f);
        }

        [Test]
        public void NightFromHour_DayNightAndTwilight()
        {
            Assert.AreEqual(0f, CityLayout.NightFromHour(12f));
            Assert.AreEqual(1f, CityLayout.NightFromHour(23f));
            Assert.AreEqual(1f, CityLayout.NightFromHour(2f));
            float dusk = CityLayout.NightFromHour(18.75f);
            Assert.That(dusk, Is.GreaterThan(0.2f).And.LessThan(0.8f));
            Assert.AreEqual(CityLayout.NightFromHour(26f), CityLayout.NightFromHour(2f), 1e-5f);
        }

        [Test]
        public void ChunkAt_ClampsToGrid()
        {
            int n = CityLayout.ChunkCount(4);
            Assert.AreEqual(3, n);
            Assert.AreEqual((0, 0), CityLayout.ChunkAt(-5000f, -5000f, 4));
            Assert.AreEqual((2, 2), CityLayout.ChunkAt(5000f, 5000f, 4));
        }
    }

    public class GeometryHelperTests
    {
        [Test]
        public void CatalogFit_RejectsStretchAndExtremeScale()
        {
            Assert.IsTrue(CatalogFit.TryFit(13f, 11f, 13.5f, 11.5f, out var s, out _));
            Assert.AreEqual(s.y, Mathf.Sqrt(s.x * s.z), 1e-4f, "height follows the uniform part");
            Assert.IsFalse(CatalogFit.TryFit(12f, 12f, 74f, 42f, out _, out _), "toy-sized station on a 74x42 lot");
            Assert.IsFalse(CatalogFit.TryFit(12f, 13.4f, 26f, 26f, out _, out _), "small shop on a big lot");
            Assert.IsFalse(CatalogFit.TryFit(10f, 10f, 12f, 8.5f, out _, out _), "more than 15% non-uniform stretch");
        }

        [Test]
        public void FloorRect_FacesUp_AndWallFacing_FacesOutward()
        {
            var acc = new MeshAccumulator();
            acc.FloorRect(null, 0, 0, 2, 2, 0, 1);
            acc.WallFacing(null, new Vector3(0, 0, 0), new Vector3(2, 0, 0), 0, 1, Vector3.back, 1, 1);
            acc.WallFacing(null, new Vector3(2, 0, 0), new Vector3(0, 0, 0), 0, 1, Vector3.back, 1, 1);
            var mesh = acc.ToSingleMesh("t");
            var n = mesh.normals;
            var t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                var geo = Vector3.Cross(mesh.vertices[t[i + 1]] - mesh.vertices[t[i]], mesh.vertices[t[i + 2]] - mesh.vertices[t[i]]).normalized;
                Assert.Greater(Vector3.Dot(geo, n[t[i]]), 0.99f, "winding must match the stored normal");
            }
            Assert.AreEqual(Vector3.up, n[0]);
            Assert.AreEqual(Vector3.back, n[4]);
            Assert.AreEqual(Vector3.back, n[8]);
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void Palette_SameColourSameCell_DifferentColoursDiffer()
        {
            var p = new Palette();
            var a = p.UV("#ff0000");
            Assert.AreEqual(a, p.UV("#ff0000"));
            Assert.AreNotEqual(a, p.UV("#00ff00"));
            Object.DestroyImmediate(p.Texture);
        }

        [Test]
        public void InstanceCollector_SplitsLargeSetsInto1023Batches()
        {
            var mesh = new Mesh();
            mesh.SetVertices(new[] { Vector3.zero, Vector3.right, Vector3.up });
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            var c = new InstanceCollector();
            for (int i = 0; i < 2500; i++) c.Add(mesh, null, i * 0.01f, 0, 0, 0, 1, 100, true);
            var batches = c.Build(out int total);
            Assert.AreEqual(2500, total);
            Assert.AreEqual(3, batches.Count);
            Assert.IsTrue(batches.TrueForAll(b => b.matrices.Length <= 1023));
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void BitmapFont_KnowsSignLetters()
        {
            Assert.AreEqual(35, BitmapFont.CellWidth("POLICE"), "6 glyphs * 6 cells - 1");
            var p = new TexPainter(64, 16);
            BitmapFont.DrawCentered(p, "FIRE STATION", 0, 0, 64, 16, Color.white);
            int lit = 0;
            foreach (var c in p.Albedo) if (c.r > 0.5f) lit++;
            Assert.Greater(lit, 20);
        }

        [Test]
        public void TextureBake_IsDeterministic()
        {
            var a = CityTextures.Pavers(out _);
            var b = CityTextures.Pavers(out _);
            CollectionAssert.AreEqual(a.px, b.px);
        }
    }
}
