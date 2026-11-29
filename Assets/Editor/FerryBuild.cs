using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Ferry.EditorTools
{
    /// <summary>Сборка Windows-версии (для ПК VR через Quest Link).</summary>
    public static class FerryBuild
    {
        private const string OutputPath = "Builds/Windows/MechatronicVR.exe";

        [MenuItem("Ferry/Build Windows")]
        public static void BuildWindows()
        {
            PlayerSettings.productName = "Paromshchik";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                string output = Path.GetDirectoryName(OutputPath);
                foreach (string launcher in new[] { "Launch.cmd", "Play.cmd", "Play-Futurift.cmd" })
                    File.Copy(Path.Combine("Tools/Release", launcher), Path.Combine(output, launcher), true);
                File.Copy("Docs/Lab.md", Path.Combine(output, "Lab.md"), true);
            }
            Debug.Log($"Ferry build: {summary.result}, size {summary.totalSize / (1024 * 1024)} MB, errors {summary.totalErrors}");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
            }
        }
    }
}
