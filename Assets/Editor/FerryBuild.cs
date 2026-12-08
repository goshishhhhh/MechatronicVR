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
                bool vrOnly = extraDefines != null && System.Array.IndexOf(extraDefines, "FERRY_VR_ONLY") >= 0;
                string output = Path.GetDirectoryName(outputPath);
                CleanBuildOutput(output, vrOnly);
                if (!vrOnly)
                {
                    File.Copy(Path.Combine("Tools/Release", "Play-Futurift.cmd"), Path.Combine(output, "Play-Futurift.cmd"), true);
                    File.Copy("Docs/Lab.md", Path.Combine(output, "Lab.md"), true);
                }
            }
            Debug.Log($"{label}: {summary.result}, size {summary.totalSize / (1024 * 1024)} MB, errors {summary.totalErrors}");
        }

        private static void CleanBuildOutput(string outputDir, bool vrOnly)
        {
            if (string.IsNullOrEmpty(outputDir) || !Directory.Exists(outputDir))
            {
                return;
            }

            foreach (string dir in Directory.GetDirectories(outputDir))
            {
                string name = Path.GetFileName(dir);
                if (name.EndsWith("_ButDontShipItWithYourGame", System.StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith("_DoNotShip", System.StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(dir, true);
                }
            }

            foreach (string name in new[] { "UnityCrashHandler64.exe", "UnityCrashHandler32.exe", "Launch.cmd", "Play.cmd" })
            {
                string path = Path.Combine(outputDir, name);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }

            if (vrOnly)
            {
                foreach (string name in new[] { "Play-Futurift.cmd", "Lab.md" })
                {
                    string path = Path.Combine(outputDir, name);
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
            }

            foreach (string pdb in Directory.GetFiles(outputDir, "*.pdb", SearchOption.AllDirectories))
            {
                File.Delete(pdb);
            }

            string managedDir = Path.Combine(outputDir, "MechatronicVR_Data", "Managed");
            if (Directory.Exists(managedDir))
            {
                foreach (string xml in Directory.GetFiles(managedDir, "*.xml", SearchOption.AllDirectories))
                {
                    File.Delete(xml);
                }
            }
        }
    }
}
