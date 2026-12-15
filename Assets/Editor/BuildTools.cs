// Build helpers. "Space Explorer/Build Quest APK" makes Builds/SpaceExplorer.apk for
// the Meta Quest. "Space Explorer/Build Windows" makes a desktop build that runs with
// a PC VR headset (OpenXR, for example through Quest Link) or with keyboard and mouse.
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildTools
{
    static string[] scenes()
    {
        return new[] { "Assets/Scenes/Lobby.unity", "Assets/Scenes/Cockpit.unity", "Assets/Scenes/Planet.unity" };
    }

    [MenuItem("Space Explorer/Build Quest APK")]
    public static void build_android()
    {
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        report(BuildPipeline.BuildPlayer(scenes(), "Builds/SpaceExplorer.apk", BuildTarget.Android, BuildOptions.None));
    }

    [MenuItem("Space Explorer/Build Windows")]
    public static void build_windows()
    {
        report(BuildPipeline.BuildPlayer(scenes(), "Builds/Windows/SpaceExplorer.exe", BuildTarget.StandaloneWindows64, BuildOptions.None));
    }

    static void report(BuildReport r)
    {
        Debug.Log("[BuildTools] " + r.summary.result + " " + r.summary.outputPath + " errors=" + r.summary.totalErrors);
        if (Application.isBatchMode && r.summary.result != BuildResult.Succeeded)
        {
            EditorApplication.Exit(1);
        }
    }
}
