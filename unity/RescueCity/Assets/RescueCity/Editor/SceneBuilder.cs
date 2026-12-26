using System.IO;
using RescueCity.Bootstrap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RescueCity.EditorTools
{
    /// <summary>
    /// Scenes are generated from code so parallel streams never merge scene YAML.
    /// Gameplay content is added at runtime by IGameInstaller implementations.
    /// </summary>
    public static class SceneBuilder
    {
        public const string MainScenePath = "Assets/RescueCity/Scenes/Main.unity";
        public const string DevRoot = "Assets/RescueCity/Dev";

        [MenuItem("Rescue City/Rebuild Main Scene")]
        public static string BuildMain()
        {
            CreateScene(MainScenePath, "Main", false, new string[0]);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScenePath, true) };
            Debug.Log($"[SceneBuilder] Wrote {MainScenePath}");
            return MainScenePath;
        }

        /// <summary>Creates Assets/RescueCity/Dev/&lt;stream&gt;/&lt;stream&gt;Dev.unity running only the given installers (plus stubs).</summary>
        public static string BuildDevScene(string stream, params string[] onlyInstallers)
        {
            string path = $"{DevRoot}/{stream}/{stream}Dev.unity";
            CreateScene(path, $"{stream}Dev", true, onlyInstallers);
            Debug.Log($"[SceneBuilder] Wrote {path}");
            return path;
        }

        static void CreateScene(string path, string name, bool dev, string[] onlyInstallers)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = name;

            var boot = new GameObject("GameBootstrap");
            var b = boot.AddComponent<GameBootstrap>();
            b.devScene = dev;
            b.onlyInstallers = onlyInstallers;

            // Fallback camera/light/volume so an empty install still renders; streams may replace them at runtime.
            var cam = new GameObject("Main Camera") { tag = "MainCamera" };
            var c = cam.AddComponent<Camera>();
            c.nearClipPlane = 0.3f;
            c.farClipPlane = 3000f;
            cam.AddComponent<AudioListener>();
            cam.transform.SetPositionAndRotation(new Vector3(-330f, 60f, -60f), Quaternion.Euler(30f, 20f, 0f));

            var sun = new GameObject("Sun");
            var l = sun.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 2f;
            l.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/DefaultVolumeProfile.asset");
            if (profile)
            {
                var vol = new GameObject("Global Volume").AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            EditorSceneManager.SaveScene(scene, path);
        }

        /// <summary>Batch-mode entry: -executeMethod RescueCity.EditorTools.SceneBuilder.BuildMainBatch</summary>
        public static void BuildMainBatch() => BuildMain();
    }
}
