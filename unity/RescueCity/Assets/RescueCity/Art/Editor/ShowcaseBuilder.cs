using System.Collections.Generic;
using System.IO;
using System.Linq;
using RescueCity.Contracts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueCity.Art.EditorTools
{
    /// <summary>Dev/Art/ArtShowcase.unity: every catalog prefab in rows under the Poly Haven sky, plus screenshot capture.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ShowcaseBuilder
    {
        public const string ScenePath = "Assets/RescueCity/Dev/Art/ArtShowcase.unity";
        public const string ShotsDir = "Logs/shots";

        static readonly (string group, string prefix, float z)[] Rows =
        {
            ("Buildings", "building/", 0f),
            ("Vehicles", "vehicle/", -40f),
            ("People", "character/", -55f),
            ("Animals", "animal/", -62f),
            ("Props", "prop/", -75f),
        };

        [MenuItem("Rescue City/Art/Build Showcase Scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sky = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterials.SkyDir + "Sky_ClearDay.mat");
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 2.2f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            RenderSettings.sun = sun;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(200, 1, 40);
            ground.transform.position = new Vector3(700, 0, -60);
            var groundMat = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterials.GroundDir + "Sidewalk_Concrete.mat");
            if (groundMat)
            {
                // scene-local copy with tiling matched to the 2 km plane (Plane UVs span the whole mesh)
                var path = Path.GetDirectoryName(ScenePath)!.Replace('\\', '/') + "/ShowcaseGround.mat";
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                AssetDatabase.DeleteAsset(path);
                var m = new Material(groundMat);
                m.SetTextureScale("_BaseMap", new Vector2(2000f / 4f, 400f / 4f));
                AssetDatabase.CreateAsset(m, path);
                ground.GetComponent<Renderer>().sharedMaterial = m;
            }

            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(ArtLibraryBuilder.CatalogPath);
            foreach (var (group, prefix, z) in Rows)
            {
                var parent = new GameObject(group).transform;
                float x = 0;
                foreach (var e in catalog.entries.Where(e => e.key.StartsWith(prefix)))
                foreach (var prefab in e.prefabs.Where(p => p))
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    inst.transform.localScale *= e.scale;
                    var b = ArtLibraryBuilder.RendererBounds(inst);
                    float half = b.extents.x;
                    x += half;
                    // rotate so the +Z front faces the showcase cameras (which look along +Z)
                    inst.transform.SetPositionAndRotation(new Vector3(x, 0, z), Quaternion.Euler(0, 180, 0));
                    Label(parent, $"{e.key}\n{prefab.name}", new Vector3(x, b.size.y * 1.04f + 0.1f, z - b.extents.z - 0.2f), Mathf.Clamp(b.size.y * 0.01f, 0.006f, 0.35f));
                    x += half + Mathf.Max(2f, half * 0.4f);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        static void Label(Transform parent, string text, Vector3 pos, float size)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.LowerCenter;
            tm.alignment = TextAlignment.Center;
            tm.characterSize = size;
            tm.fontSize = 48;
            tm.color = Color.black;
        }

        /// <summary>Renders one PNG per chunk of a row (and an overview) into Logs/shots.</summary>
        [MenuItem("Rescue City/Art/Capture Showcase Shots")]
        public static List<string> Capture()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            Directory.CreateDirectory(ShotsDir);
            var shots = new List<string>();
            var groups = Rows.Select(r => GameObject.Find(r.group)).Where(g => g).ToList();
            foreach (var (group, _, _) in Rows)
            {
                var parent = groups.FirstOrDefault(g => g.name == group);
                if (!parent) continue;
                foreach (var g in groups) g.SetActive(g == parent);
                var items = parent.transform.Cast<Transform>().Where(t => t.name != "Label").ToList();
                int per = group == "Buildings" ? 4 : group == "Props" ? 8 : 6;
                for (int i = 0; i < items.Count; i += per)
                {
                    var chunk = items.Skip(i).Take(per).ToList();
                    var b = ArtLibraryBuilder.RendererBounds(chunk[0].gameObject);
                    foreach (var c in chunk) b.Encapsulate(ArtLibraryBuilder.RendererBounds(c.gameObject));
                    var file = $"{ShotsDir}/{group}_{i / per + 1}.png";
                    Render(file, b, 1600, 900);
                    shots.Add(file);
                }
                if (group == "People") shots.AddRange(CapturePoses(items));
            }
            foreach (var g in groups) g.SetActive(true);
            return shots;
        }

        /// <summary>Samples the retargeted humanoid clips on every character to check the auto-rig.</summary>
        static IEnumerable<string> CapturePoses(List<Transform> people)
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(AnimationLibrary.CharacterControllerPath);
            var clips = ctrl.animationClips;
            foreach (var (clipName, t) in new[] { ("Walk_Loop", 0.3f), ("Sprint_Loop", 0.2f), ("Wave", 1.0f), ("Idle_Torch_Loop", 0.5f), ("Driving_Loop", 0.5f), ("Jump_Loop", 0.5f) })
            {
                var clip = clips.FirstOrDefault(c => c.name == clipName);
                if (!clip) continue;
                AnimationMode.StartAnimationMode();
                AnimationMode.BeginSampling();
                foreach (var p in people) AnimationMode.SampleAnimationClip(p.gameObject, clip, t);
                AnimationMode.EndSampling();
                var b = ArtLibraryBuilder.RendererBounds(people[0].gameObject);
                foreach (var p in people.Take(4)) b.Encapsulate(ArtLibraryBuilder.RendererBounds(p.gameObject));
                var file = $"{ShotsDir}/Pose_{clipName}.png";
                Render(file, b, 1600, 700, 10f, 8f);
                AnimationMode.StopAnimationMode();
                yield return file;
            }
        }

        public static void Render(string file, Bounds b, int w, int h, float yaw = 20f, float pitch = 14f)
        {
            var camGo = new GameObject("ShotCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 35f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 5000f;
            cam.clearFlags = CameraClearFlags.Skybox;
            float aspect = (float)w / h;
            float radius = Mathf.Max(b.extents.x / aspect, b.extents.y) * 1.15f + b.extents.z * 0.3f;
            float dist = radius / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) + b.extents.z;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            camGo.transform.position = b.center - rot * Vector3.forward * dist;
            camGo.transform.rotation = rot;

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
        }
    }
}





