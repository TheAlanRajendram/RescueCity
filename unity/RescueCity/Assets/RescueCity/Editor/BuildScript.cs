using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RescueCity.EditorTools
{
    /// <summary>Windows player builds. Batch: -executeMethod RescueCity.EditorTools.BuildScript.BuildWindows [-buildOutput path] [-development]</summary>
    public static class BuildScript
    {
        [MenuItem("Rescue City/Build Windows (Release)")]
        public static void BuildWindowsMenu() => Build(DefaultOutput(), false);

        [MenuItem("Rescue City/Build Windows (Development)")]
        public static void BuildWindowsDevMenu() => Build(DefaultOutput(), true);

        public static void BuildWindows()
        {
            var args = Environment.GetCommandLineArgs();
            string output = DefaultOutput();
            bool dev = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-buildOutput" && i + 1 < args.Length) output = args[i + 1];
                if (args[i] == "-development") dev = true;
            }
            var report = Build(output, dev);
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        static string DefaultOutput() => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Windows", "RescueCity.exe"));

        public static BuildReport Build(string output, bool development)
        {
            RuntimeMaterialsBuilder.BuildAll();
            SceneBuilder.BuildMain();
            PlayerSettings.companyName = "Rescue City";
            PlayerSettings.productName = "Rescue City";
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Standalone, ApiCompatibilityLevel.NET_Standard);
            // Child-safety/privacy: no crash or usage reporting from the game.
            PlayerSettings.enableCrashReportAPI = false;

            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { SceneBuilder.MainScenePath },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[BuildScript] {report.summary.result}: {output} ({report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors)");
            return report;
        }
    }
}
