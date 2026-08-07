using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildPicoApk
{
    [MenuItem("NERO/Build PICO APK")]
    public static void Build()
    {
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        PlayerSettings.productName = "NERO PICO Teleop";
        PlayerSettings.companyName = "NERO";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.nero.picoteleop");
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        Directory.CreateDirectory("Builds");
        var report = BuildPipeline.BuildPlayer(
            new[] { "Assets/Scenes/PicoTeleop.unity" },
            "Builds/NeroPicoTeleop.apk",
            BuildTarget.Android,
            BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException(report.summary.ToString());
        Debug.Log("NERO PICO APK built: " + report.summary.outputPath);
    }
}
