using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SAIN.BurstBuild
{
    /// <summary>
    /// Builds a throwaway Windows player so Burst AOT emits lib_burst_generated.dll for SAIN.Burst, then copies
    /// it with the ILPP-processed managed assembly into References. Both files must come from the same build.
    /// </summary>
    public static class SAINBurstBuild
    {
        private const string PRODUCT_NAME = "SAINBurst";
        private const string SCENE_PATH = "Assets/Empty.unity";

        [MenuItem("SAIN/Build Burst Library")]
        public static void Build()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string buildDir = Path.Combine(projectRoot, "Build~");
            string referencesDir = Path.GetFullPath(Path.Combine(projectRoot, "..", "References"));

            if (!File.Exists(SCENE_PATH))
            {
                EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene), SCENE_PATH);
            }

            PlayerSettings.productName = PRODUCT_NAME;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.Standalone, ApiCompatibilityLevel.NET_Standard);
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone, ManagedStrippingLevel.Disabled);

            BuildReport report = BuildPipeline.BuildPlayer(
                new BuildPlayerOptions
                {
                    scenes = new[] { SCENE_PATH },
                    locationPathName = Path.Combine(buildDir, PRODUCT_NAME + ".exe"),
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                }
            );

            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new BuildFailedException($"[SAIN.Burst] Player build failed: {report.summary.result}");
            }

            string dataDir = Path.Combine(buildDir, PRODUCT_NAME + "_Data");
            Copy(Path.Combine(dataDir, "Managed", "SAIN.Burst.dll"), Path.Combine(referencesDir, "SAIN.Burst.dll"));
            Copy(
                Path.Combine(dataDir, "Plugins", "x86_64", "lib_burst_generated.dll"),
                Path.Combine(referencesDir, "SAIN.Burst_win_x86_64.dll")
            );
            Debug.Log($"[SAIN.Burst] Copied managed and native libraries to {referencesDir}");
        }

        private static void Copy(string from, string to)
        {
            if (!File.Exists(from))
            {
                throw new BuildFailedException($"[SAIN.Burst] Missing build output {from}");
            }

            File.Copy(from, to, true);
        }
    }
}
