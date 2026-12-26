using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RescueCity.Art.EditorTools
{
    /// <summary>
    /// Poly Haven ground/facade texture sets -> tiling URP Lit materials (Art/Materials/Ground), Poly Haven HDRIs ->
    /// panoramic skybox materials (Art/Materials/Sky) and a generated tileable water normal map.
    /// Not catalog prefabs: the World / Look streams pick these up by path (RescueCity/Art/Materials/...).
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class GroundMaterials
    {
        public const string GroundDir = ArtLibrary.Out + "Materials/Ground/";
        public const string SkyDir = ArtLibrary.Out + "Materials/Sky/";
        public const string WaterNormalPath = ArtLibrary.Out + "Textures/Water_Normal.png";
        const string PolyHavenTex = ArtLibrary.ThirdParty + "PolyHaven/Textures/";
        const string PolyHavenHdri = ArtLibrary.ThirdParty + "PolyHaven/HDRI/";

        // material name, Poly Haven id, tiling (metres per texture repeat expressed as UV scale on a 1 m UV mesh)
        static readonly (string name, string id, float tiling)[] Sets =
        {
            ("Road_Asphalt", "asphalt_02", 0.25f),
            ("Sidewalk_Concrete", "concrete_pavement", 0.5f),
            ("Wall_RedBrick", "red_brick_03", 0.5f),
            ("Wall_WhitePlaster", "white_plaster_02", 0.5f),
            ("Roof_Tiles", "roof_tiles_14", 0.5f),
            ("Ground_Grass", "leafy_grass", 0.25f),
            ("Ground_Sand", "coast_sand_01", 0.25f),
            ("Ground_Dirt", "park_dirt", 0.25f),
        };

        public static void Build()
        {
            Directory.CreateDirectory(GroundDir);
            Directory.CreateDirectory(SkyDir);
            foreach (var (name, id, tiling) in Sets)
            {
                var dir = PolyHavenTex + id + "/";
                if (!Directory.Exists(dir)) continue;
                string Find(string token) => Directory.GetFiles(dir).Where(f => !f.EndsWith(".meta")).FirstOrDefault(f => Path.GetFileName(f).Contains(token))?.Replace('\\', '/');
                var mi = new GlbMaterialInfo
                {
                    name = name, baseColor = Color.white, metallic = 0, roughness = 1,
                    baseTex = Find("_diff_"), normalTex = Find("_nor_gl_"), ormTex = Find("_arm_"),
                };
                var mat = ArtLibraryBuilder.CreateOrUpdateMaterial(GroundDir + name + ".mat", mi);
                mat.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
                EditorUtility.SetDirty(mat);
            }

            var water = BuildWaterNormal();
            var wm = ArtLibraryBuilder.CreateOrUpdateMaterial(GroundDir + "Water.mat", new GlbMaterialInfo
            {
                name = "Water", baseColor = new Color(0.03f, 0.18f, 0.28f, 0.85f), metallic = 0, roughness = 0.05f, normalTex = water,
            });
            wm.SetTextureScale("_BaseMap", new Vector2(0.05f, 0.05f));
            EditorUtility.SetDirty(wm);

            foreach (var hdr in Directory.Exists(PolyHavenHdri) ? Directory.GetFiles(PolyHavenHdri, "*.hdr") : new string[0])
            {
                var path = hdr.Replace('\\', '/');
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var name = path.Contains("sunset") ? "Sky_Sunset" : "Sky_ClearDay";
                var matPath = SkyDir + name + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (!mat)
                {
                    mat = new Material(Shader.Find("Skybox/Panoramic"));
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                mat.shader = Shader.Find("Skybox/Panoramic");
                mat.SetTexture("_MainTex", tex);
                mat.SetFloat("_Mapping", 1);       // latitude-longitude
                mat.SetFloat("_ImageType", 0);     // 360
                mat.SetFloat("_Exposure", 1f);
                EditorUtility.SetDirty(mat);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Tileable 512² normal map from a few sine waves whose frequencies are whole numbers of periods.</summary>
        static string BuildWaterNormal()
        {
            if (File.Exists(WaterNormalPath)) return WaterNormalPath;
            Directory.CreateDirectory(Path.GetDirectoryName(WaterNormalPath)!);
            const int n = 512;
            var waves = new[] { (3, 2, 0.6f), (-2, 5, 0.4f), (7, -3, 0.25f), (11, 8, 0.12f), (-13, 17, 0.08f), (23, -19, 0.05f) };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = 0, dy = 0;
                foreach (var (kx, ky, a) in waves)
                {
                    float ph = 2 * Mathf.PI * (kx * x + ky * y) / n;
                    float c = Mathf.Cos(ph) * a * 2 * Mathf.PI / n * 40f;
                    dx += c * kx;
                    dy += c * ky;
                }
                var nrm = new Vector3(-dx, -dy, 1).normalized;
                px[y * n + x] = new Color32((byte)((nrm.x * 0.5f + 0.5f) * 255), (byte)((nrm.y * 0.5f + 0.5f) * 255), (byte)((nrm.z * 0.5f + 0.5f) * 255), 255);
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            File.WriteAllBytes(WaterNormalPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(WaterNormalPath, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(WaterNormalPath);
            ti.textureType = TextureImporterType.NormalMap;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.SaveAndReimport();
            return WaterNormalPath;
        }
    }
}

