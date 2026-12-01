using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Ferry.EditorTools
{
    // Сборка Windows-версии под ПК VR (Quest Link) и стенд Futurift
    public static class FerryBuild
    {
        private const string DesktopVrOutputPath = "Builds/Windows/MechatronicVR.exe";
        private const string VrOnlyOutputPath = "Builds/WindowsVR/MechatronicVR.exe";

        [MenuItem("Ferry/Build Windows")]
        public static void BuildWindows()
        {
            BuildPlayer(DesktopVrOutputPath, null, "Ferry build");
        }

        [MenuItem("Ferry/Build Windows VR")]
        public static void BuildWindowsVrOnly()
        {
            BuildPlayer(VrOnlyOutputPath, new[] { "FERRY_VR_ONLY" }, "Ferry VR build");
        }

        private static void BuildPlayer(string outputPath, string[] extraDefines, string label)
        {
            PlayerSettings.companyName = "MechatronicVR";
            PlayerSettings.productName = "Paromshchik";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
                extraScriptingDefines = extraDefines,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                string output = Path.GetDirectoryName(outputPath);
                foreach (string launcher in new[] { "Launch.cmd", "Play.cmd", "Play-Futurift.cmd" })
                    File.Copy(Path.Combine("Tools/Release", launcher), Path.Combine(output, launcher), true);
                File.Copy("Docs/Lab.md", Path.Combine(output, "Lab.md"), true);
            }
            Debug.Log($"{label}: {summary.result}, size {summary.totalSize / (1024 * 1024)} MB, errors {summary.totalErrors}");
        }
    }
}
