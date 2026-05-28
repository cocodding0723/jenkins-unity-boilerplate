// =============================================================================
// BuildScript.cs — Unity Editor Build Script for Jenkins CI/CD
// =============================================================================
// Place this file at:  Assets/Editor/BuildScript.cs
//
// Jenkins calls these static methods via:
//   Unity.exe -batchmode -executeMethod BuildScript.BuildAndroid ...
//   Unity.exe -batchmode -executeMethod BuildScript.BuildWindows ...
//   Unity.exe -batchmode -executeMethod BuildScript.BuildWebGL   ...
//
// Supported command-line arguments (passed by Jenkins):
//   -outputPath    <path>    Full path (or directory) for the build output
//   -buildVersion  <string>  PlayerSettings.bundleVersion (e.g. "1.2.3")
//   -buildNumber   <int>     Android versionCode / iOS buildNumber
// =============================================================================

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    // =========================================================================
    // Public Build Methods (called by Jenkins via -executeMethod)
    // =========================================================================

    /// <summary>
    /// Build for Android (.apk).
    /// Jenkins invocation:
    ///   -executeMethod BuildScript.BuildAndroid
    ///   -outputPath    Builds/Android/MyGame.apk
    ///   -buildVersion  1.0.0
    ///   -buildNumber   42
    /// </summary>
    public static void BuildAndroid()
    {
        Debug.Log("[BuildScript] === Starting Android build ===");

        string outputPath   = GetArg("-outputPath")   ?? Path.Combine("Builds", "Android", "build.apk");
        string buildVersion = GetArg("-buildVersion") ?? "1.0.0";
        int    buildNumber  = int.TryParse(GetArg("-buildNumber"), out int bn) ? bn : 1;

        // Ensure output directory exists
        string outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        // Apply version info
        PlayerSettings.bundleVersion             = buildVersion;
        PlayerSettings.Android.bundleVersionCode = buildNumber;

        // Android-specific settings
        PlayerSettings.Android.useCustomKeystore  = false; // set true + fill keystore fields for release
        EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;

        var options = new BuildPlayerOptions
        {
            scenes           = GetScenes(),
            locationPathName = outputPath,
            target           = BuildTarget.Android,
            targetGroup      = BuildTargetGroup.Android,
            options          = BuildOptions.None
        };

        Debug.Log($"[BuildScript] Output    : {outputPath}");
        Debug.Log($"[BuildScript] Version   : {buildVersion} ({buildNumber})");
        Debug.Log($"[BuildScript] Scenes    : {string.Join(", ", options.scenes)}");

        ExecuteBuild(options, "Android");
    }

    /// <summary>
    /// Build for Windows (StandaloneWindows64 .exe).
    /// Jenkins invocation:
    ///   -executeMethod BuildScript.BuildWindows
    ///   -outputPath    Builds/Windows/MyGame.exe
    ///   -buildVersion  1.0.0
    ///   -buildNumber   42
    /// </summary>
    public static void BuildWindows()
    {
        Debug.Log("[BuildScript] === Starting Windows build ===");

        string outputPath   = GetArg("-outputPath")   ?? Path.Combine("Builds", "Windows", "build.exe");
        string buildVersion = GetArg("-buildVersion") ?? "1.0.0";
        int    buildNumber  = int.TryParse(GetArg("-buildNumber"), out int bn) ? bn : 1;

        string outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        PlayerSettings.bundleVersion = buildVersion;

        var options = new BuildPlayerOptions
        {
            scenes           = GetScenes(),
            locationPathName = outputPath,
            target           = BuildTarget.StandaloneWindows64,
            targetGroup      = BuildTargetGroup.Standalone,
            options          = BuildOptions.None
        };

        Debug.Log($"[BuildScript] Output    : {outputPath}");
        Debug.Log($"[BuildScript] Version   : {buildVersion} ({buildNumber})");
        Debug.Log($"[BuildScript] Scenes    : {string.Join(", ", options.scenes)}");

        ExecuteBuild(options, "Windows");
    }

    /// <summary>
    /// Build for WebGL.
    /// Jenkins invocation:
    ///   -executeMethod BuildScript.BuildWebGL
    ///   -outputPath    Builds/WebGL
    ///   -buildVersion  1.0.0
    ///   -buildNumber   42
    ///
    /// NOTE: outputPath is a directory for WebGL (not a single file).
    /// </summary>
    public static void BuildWebGL()
    {
        Debug.Log("[BuildScript] === Starting WebGL build ===");

        string outputPath   = GetArg("-outputPath")   ?? Path.Combine("Builds", "WebGL");
        string buildVersion = GetArg("-buildVersion") ?? "1.0.0";
        int    buildNumber  = int.TryParse(GetArg("-buildNumber"), out int bn) ? bn : 1;

        if (!Directory.Exists(outputPath))
        {
            Directory.CreateDirectory(outputPath);
        }

        PlayerSettings.bundleVersion = buildVersion;

        // WebGL-specific settings
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.linkerTarget       = WebGLLinkerTarget.Wasm;

        var options = new BuildPlayerOptions
        {
            scenes           = GetScenes(),
            locationPathName = outputPath,
            target           = BuildTarget.WebGL,
            targetGroup      = BuildTargetGroup.WebGL,
            options          = BuildOptions.None
        };

        Debug.Log($"[BuildScript] Output    : {outputPath}");
        Debug.Log($"[BuildScript] Version   : {buildVersion} ({buildNumber})");
        Debug.Log($"[BuildScript] Scenes    : {string.Join(", ", options.scenes)}");

        ExecuteBuild(options, "WebGL");
    }

    // =========================================================================
    // Private Helpers
    // =========================================================================

    /// <summary>
    /// Execute a BuildPlayerOptions and throw on failure so Unity exits non-zero.
    /// Jenkins detects the non-zero exit and marks the build as FAILED.
    /// </summary>
    private static void ExecuteBuild(BuildPlayerOptions options, string platformLabel)
    {
        BuildReport  report  = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        Debug.Log($"[BuildScript] {platformLabel} build finished.");
        Debug.Log($"[BuildScript]   Result   : {summary.result}");
        Debug.Log($"[BuildScript]   Duration : {summary.totalTime}");
        Debug.Log($"[BuildScript]   Size     : {summary.totalSize / 1024 / 1024} MB");
        Debug.Log($"[BuildScript]   Errors   : {summary.totalErrors}");
        Debug.Log($"[BuildScript]   Warnings : {summary.totalWarnings}");
        Debug.Log($"[BuildScript]   Output   : {summary.outputPath}");

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"[BuildScript] {platformLabel} build SUCCEEDED.");
        }
        else
        {
            // Throw so Unity exits with a non-zero code — Jenkins detects failure
            throw new Exception(
                $"[BuildScript] {platformLabel} build FAILED with result: {summary.result}. " +
                $"Errors: {summary.totalErrors}"
            );
        }
    }

    /// <summary>
    /// Returns enabled scenes from EditorBuildSettings in order.
    /// Falls back to discovering all scenes in the project if none are configured.
    /// </summary>
    private static string[] GetScenes()
    {
        var configuredScenes = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();

        if (configuredScenes.Length > 0)
        {
            return configuredScenes;
        }

        // Fallback: collect all *.unity files via AssetDatabase
        var allScenes = AssetDatabase.FindAssets("t:Scene")
            .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
            .Where(path => !string.IsNullOrEmpty(path))
            .ToArray();

        if (allScenes.Length == 0)
        {
            throw new Exception(
                "[BuildScript] No scenes found in the project. " +
                "Add at least one scene to File > Build Settings."
            );
        }

        Debug.LogWarning(
            $"[BuildScript] No enabled scenes in EditorBuildSettings. " +
            $"Using all {allScenes.Length} scene(s) found in Assets/."
        );
        return allScenes;
    }

    /// <summary>
    /// Read a named argument from the Unity command-line arguments.
    /// Returns the value immediately following the flag, or null if absent.
    ///
    /// Example: Unity.exe ... -outputPath Builds/Android/app.apk
    ///   GetArg("-outputPath")  =>  "Builds/Android/app.apk"
    /// </summary>
    private static string GetArg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        Debug.LogWarning($"[BuildScript] Command-line argument '{name}' not found; using default.");
        return null;
    }
}
