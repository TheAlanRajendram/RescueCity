using System.Collections.Generic;
using System.IO;
using System.Linq;
using RescueCity.Contracts;
using UnityEditor;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine;

namespace RescueCity.Art.EditorTools
{
    /// <summary>
    /// Turns the raw packs in Assets/ThirdParty (fetched by tools/fetch-assets.ps1) into catalog-ready prefabs:
    /// GLB texture extraction, URP Lit materials, ground-centred wrappers with colliders / vehicle rig names /
    /// Humanoid characters, and the PrefabCatalog entries. Safe to re-run.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ArtLibraryBuilder
    {
        public const string CatalogPath = "Assets/RescueCity/Resources/RescueCity/PrefabCatalog.asset";
        public const string PrefabRoot = ArtLibrary.Out + "Prefabs/";
        public const string MaterialRoot = ArtLibrary.Out + "Materials/";

        static Shader _lit;
        static Shader Lit => _lit ? _lit : (_lit = Shader.Find("Universal Render Pipeline/Lit"));

        [MenuItem("Rescue City/Art/Rebuild Art Library")]
        public static void BuildAll()
        {
            PrepareSources();
            AnimationLibrary.SetupUalImporter();
            AssetDatabase.DeleteAsset(AnimationLibrary.CharacterControllerPath);
            BuildPrefabs();
            FillCatalog();
            GroundMaterials.Build();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Art] Built {ArtLibrary.Items.Count} prefabs.");
        }

        // ------------------------------------------------------------------------------------------
        // Sources
        // ------------------------------------------------------------------------------------------
        public static void PrepareSources()
        {
            foreach (var item in ArtLibrary.Items.Where(i => i.Source.EndsWith(".glb") && i.Source.Contains("/Grab3D/")))
                GlbTools.Prepare(item.Source);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var reimport = new List<TextureImporter>();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/ThirdParty" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.userData != ArtImportRules.Marker)
                {
                    ArtImportRules.ApplyTextureRules(ti, path, Path.GetFileNameWithoutExtension(path).ToLowerInvariant());
                    reimport.Add(ti);
                }
            }
            foreach (var item in ArtLibrary.Items.Where(i => i.Source.EndsWith(".glb") && i.Source.Contains("/Grab3D/")))
            {
                var info = GlbTools.Prepare(item.Source);
                foreach (var m in info.materials)
                foreach (var t in new[] { m.baseTex, m.normalTex, m.ormTex, m.emissiveTex })
                {
                    if (string.IsNullOrEmpty(t) || !(AssetImporter.GetAtPath(t) is TextureImporter ti) || ti.maxTextureSize == item.MaxTexture) continue;
                    ti.maxTextureSize = item.MaxTexture;
                    if (!reimport.Contains(ti)) reimport.Add(ti);
                }
            }
            AssetDatabase.StartAssetEditing();
            try { foreach (var ti in reimport) ti.SaveAndReimport(); }
            finally { AssetDatabase.StopAssetEditing(); }
        }

        // ------------------------------------------------------------------------------------------
        // Materials
        // ------------------------------------------------------------------------------------------
        public static Dictionary<string, Material> BuildGlbMaterials(ArtItem item)
        {
            var info = GlbTools.Prepare(item.Source);
            var folder = MaterialRoot + Path.GetFileNameWithoutExtension(item.Source);
            Directory.CreateDirectory(folder);
            var result = new Dictionary<string, Material>();
            var bySignature = new Dictionary<string, Material>();
            foreach (var mi in info.materials)
            {
                var sig = JsonUtility.ToJson(new GlbMaterialInfo
                {
                    baseColor = mi.baseColor, metallic = mi.metallic, roughness = mi.roughness, emissive = mi.emissive, alphaMode = mi.alphaMode,
                    doubleSided = mi.doubleSided, baseTex = mi.baseTex, normalTex = mi.normalTex, ormTex = mi.ormTex, emissiveTex = mi.emissiveTex,
                });
                if (!bySignature.TryGetValue(sig, out var mat))
                {
                    var baseName = System.Text.RegularExpressions.Regex.Replace(mi.name, @"\.\d{3}$", "");
                    mat = CreateOrUpdateMaterial($"{folder}/{Sanitize(baseName)}.mat", mi);
                    bySignature[sig] = mat;
                }
                result[mi.name] = mat;
            }
            return result;
        }

        public static Material CreateOrUpdateMaterial(string path, GlbMaterialInfo mi)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Lit);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = Lit;
            Texture2D T(string p) => string.IsNullOrEmpty(p) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(p);

            mat.SetColor("_BaseColor", mi.baseColor.gamma);
            mat.SetTexture("_BaseMap", T(mi.baseTex));
            var orm = T(mi.ormTex);
            mat.SetTexture("_MetallicGlossMap", orm);
            mat.SetFloat("_Metallic", orm ? 1f : mi.metallic);
            mat.SetFloat("_Smoothness", orm ? 1f - Mathf.Clamp01(mi.roughness - 1f) : 1f - mi.roughness);
            mat.SetFloat("_SmoothnessTextureChannel", 0);
            bool ao = orm && mi.ormTex.EndsWith("_orm.jpg") || orm && mi.ormTex.EndsWith("_orm.png") || orm && mi.ormTex.Contains("_arm_");
            mat.SetTexture("_OcclusionMap", ao ? orm : null);
            mat.SetFloat("_OcclusionStrength", 1f);
            var nrm = T(mi.normalTex);
            mat.SetTexture("_BumpMap", nrm);
            mat.SetFloat("_BumpScale", mi.normalScale);

            var emissiveTex = T(mi.emissiveTex);
            bool emissive = emissiveTex || mi.emissive.maxColorComponent > 0.001f;
            mat.SetTexture("_EmissionMap", emissiveTex);
            mat.SetColor("_EmissionColor", emissive ? (emissiveTex && mi.emissive.maxColorComponent < 0.001f ? Color.white : mi.emissive.gamma) : Color.black);
            mat.globalIlluminationFlags = emissive ? MaterialGlobalIlluminationFlags.BakedEmission : MaterialGlobalIlluminationFlags.EmissiveIsBlack;

            bool transparent = mi.alphaMode == "BLEND";
            mat.SetFloat("_Surface", transparent ? 1 : 0);
            mat.SetFloat("_Blend", 0);
            mat.SetFloat("_AlphaClip", mi.alphaMode == "MASK" ? 1 : 0);
            mat.SetFloat("_Cutoff", mi.alphaCutoff);
            mat.SetFloat("_Cull", mi.doubleSided ? 0 : 2);
            mat.SetFloat("_ReceiveShadows", 1);
            BaseShaderGUI.SetMaterialKeywords(mat, LitGUI.SetMaterialKeywords);
            if (emissive) mat.EnableKeyword("_EMISSION"); else mat.DisableKeyword("_EMISSION");
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static string Sanitize(string s) => string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_'));

        // ------------------------------------------------------------------------------------------
        // Prefabs
        // ------------------------------------------------------------------------------------------
        public static void BuildPrefabs()
        {
            foreach (var item in ArtLibrary.Items)
            {
                var go = BuildItem(item);
                if (!go) continue;
                var dir = PrefabRoot + Area(item.Key);
                Directory.CreateDirectory(dir);
                PrefabUtility.SaveAsPrefabAsset(go, $"{dir}/{item.Name}.prefab");
                Object.DestroyImmediate(go);
            }
        }

        public static string Area(string key)
        {
            var a = key.Split('/')[0];
            return char.ToUpperInvariant(a[0]) + a.Substring(1) + "s";
        }

        public static GameObject BuildItem(ArtItem item)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(item.Source);
            if (!src)
            {
                Debug.LogWarning($"[Art] Missing source {item.Source} - run tools/fetch-assets.ps1");
                return null;
            }
            switch (item.Kind)
            {
                case ArtKind.Character: return CharacterRigger.Build(item, src, BuildGlbMaterials(item));
                case ArtKind.Animal: return AnimalBuilder.Build(item, src);
            }

            var mats = BuildGlbMaterials(item);
            var model = InstantiateModel(src, mats);
            var root = Wrap(item.Name, model);
            switch (item.Kind)
            {
                case ArtKind.Building: FinishBuilding(root); break;
                case ArtKind.Vehicle: FinishVehicle(item, root, model); break;
                default: FinishProp(item, root); break;
            }
            return root;
        }

        public static GameObject InstantiateModel(GameObject src, Dictionary<string, Material> mats)
        {
            var inst = Object.Instantiate(src);
            inst.name = "Model";
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var arr = r.sharedMaterials;
                for (int i = 0; i < arr.Length; i++)
                {
                    var n = arr[i] ? arr[i].name : null;
                    if (n != null && mats != null && mats.TryGetValue(n, out var m)) arr[i] = m;
                    else if (mats != null && mats.Count > 0 && arr[i] && !arr[i].shader.name.StartsWith("Universal Render Pipeline"))
                        Debug.LogWarning($"[Art] {src.name}: no URP material for '{n}'");
                }
                r.sharedMaterials = arr;
            }
            return inst;
        }

        public static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Root at ground centre: X/Z centred on the renderer bounds, lowest point at Y=0.</summary>
        public static GameObject Wrap(string name, GameObject model)
        {
            var root = new GameObject(name);
            model.transform.SetParent(root.transform, false);
            var b = RendererBounds(model);
            model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            return root;
        }

        const StaticEditorFlags StaticFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic;

        static void SetLayerAndStatic(GameObject root, int layer, bool isStatic)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, isStatic ? StaticFlags : 0);
            }
        }

        static void FinishBuilding(GameObject root)
        {
            var b = RendererBounds(root);
            var box = root.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = b.size;
            SetLayerAndStatic(root, Layers.Building, true);
        }

        static void FinishProp(ArtItem item, GameObject root)
        {
            var b = RendererBounds(root);
            switch (item.Key)
            {
                case CatalogKeys.PropTree:
                {
                    var c = root.AddComponent<CapsuleCollider>();
                    var trunk = PointsCentre(root, 1.0f, b.center);
                    c.radius = Mathf.Clamp(b.size.x * 0.05f, 0.18f, 0.45f);
                    c.height = Mathf.Min(3.5f, b.size.y);
                    c.center = new Vector3(trunk.x, c.height * 0.5f, trunk.z);
                    break;
                }
                case CatalogKeys.PropLamp:
                case CatalogKeys.PropTrafficLight:
                case CatalogKeys.PropCrane:
                {
                    var c = root.AddComponent<CapsuleCollider>();
                    var pole = PointsCentre(root, 0.6f, b.center);
                    c.radius = item.Key == CatalogKeys.PropCrane ? 1.0f : 0.15f;
                    c.height = b.size.y;
                    c.center = new Vector3(pole.x, b.size.y * 0.5f, pole.z);
                    break;
                }
                default:
                {
                    var box = root.AddComponent<BoxCollider>();
                    box.center = b.center;
                    box.size = item.Kind == ArtKind.Bush ? Vector3.Scale(b.size, new Vector3(0.8f, 1f, 0.8f)) : b.size;
                    break;
                }
            }
            SetLayerAndStatic(root, Layers.Prop, true);
        }

        /// <summary>Centre (x/z) of all mesh vertices below the given height – finds poles and trunks.</summary>
        static Vector3 PointsCentre(GameObject root, float maxY, Vector3 fallback)
        {
            var sum = Vector3.zero;
            int n = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                var m = mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var w = m.MultiplyPoint3x4(v);
                    if (w.y > maxY) continue;
                    sum += w;
                    n++;
                }
            }
            return n > 0 ? sum / n : fallback;
        }

        static Transform FindSuffix(Transform root, string suffix) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith(suffix));

        static void FinishVehicle(ArtItem item, GameObject root, GameObject model)
        {
            var b = RendererBounds(root);
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);

            float wheelY = 0.35f;
            foreach (var (suffix, name) in new[] { ("_wheel_fl", "Wheel_FL"), ("_wheel_fr", "Wheel_FR"), ("_wheel_rl", "Wheel_RL"), ("_wheel_rr", "Wheel_RR") })
            {
                var pivot = new GameObject(name).transform;
                pivot.SetParent(root.transform, false);
                var wheel = FindSuffix(model.transform, suffix);
                if (wheel)
                {
                    pivot.position = wheel.position;
                    wheel.SetParent(pivot, true);
                    wheelY = wheel.position.y;
                }
                else
                {
                    bool front = name.Contains("_F"), left = name.EndsWith("L");
                    pivot.localPosition = new Vector3((left ? -1 : 1) * b.extents.x * 0.8f, wheelY, b.center.z + (front ? 1 : -1) * b.extents.z * 0.65f);
                }
            }

            var ladder = FindSuffix(model.transform, "_ladder");
            if (item.FireTruck)
            {
                var lp = new GameObject("LadderPivot").transform;
                lp.SetParent(root.transform, false);
                if (ladder)
                {
                    lp.position = ladder.position;
                    ladder.SetParent(lp, true);
                }
                else lp.localPosition = new Vector3(0, b.max.y - 0.2f, b.min.z + b.size.z * 0.3f);
                Marker(root, "HoseMount", new Vector3(0, Mathf.Min(1.2f, b.size.y * 0.4f), b.min.z + 0.15f));
            }
            model.transform.SetParent(body, true);

            float lightY = Mathf.Lerp(wheelY, b.size.y, 0.25f);
            Marker(root, "Headlights", new Vector3(0, lightY, b.max.z - 0.05f));
            Marker(root, "BrakeLights", new Vector3(0, lightY, b.min.z + 0.05f));

            if (item.Emergency)
            {
                var bar = root.GetComponentsInChildren<Renderer>(true).Where(r => r.name.Contains("lightbar") || r.name.Contains("beacon")).ToArray();
                Vector3 c;
                float halfW;
                if (bar.Length > 0)
                {
                    var bb = bar[0].bounds;
                    foreach (var r in bar) bb.Encapsulate(r.bounds);
                    c = new Vector3(bb.center.x, bb.max.y, bb.center.z);
                    halfW = bb.extents.x * 0.6f;
                }
                else
                {
                    c = new Vector3(0, b.max.y, b.center.z + b.size.z * 0.2f);
                    halfW = b.extents.x * 0.4f;
                }
                Marker(root, "Siren_Red", c + Vector3.left * halfW);
                Marker(root, "Siren_Blue", c + Vector3.right * halfW);
            }
            SetLayerAndStatic(root, 0, false);
        }

        static void Marker(GameObject root, string name, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            t.localPosition = localPos;
        }

        // ------------------------------------------------------------------------------------------
        // Catalog
        // ------------------------------------------------------------------------------------------
        public static void FillCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);
            foreach (var key in CatalogKeys.All)
            {
                var entry = catalog.entries.FirstOrDefault(e => e.key == key);
                if (entry == null) catalog.entries.Add(entry = new PrefabCatalog.Entry { key = key });
                entry.prefabs = ArtLibrary.Items.Where(i => i.Key == key)
                    .Select(i => AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}{Area(i.Key)}/{i.Name}.prefab"))
                    .Where(p => p).ToList();
                entry.scale = ArtLibrary.Scale.TryGetValue(key, out var s) ? s : 1f;
                entry.notes = entry.prefabs.Count > 0 && ArtLibrary.Notes.TryGetValue(key, out var n) ? n : "";
            }
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }
    }
}

