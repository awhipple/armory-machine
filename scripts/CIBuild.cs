// Copied into unity-work/Assets/Editor/ by scripts/unity_build_webgl.sh.
// Headless entry point: Unity -executeMethod CIBuild.WebGL
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class CIBuild
{
    static string[] Scenes()
    {
        // The export has 3 scenes: Loading, Title, Main. Build them in that order
        // if they exist; fall back to whatever EditorBuildSettings has.
        string[] wanted = { "Assets/Scenes/Loading.unity", "Assets/Scenes/Title.unity", "Assets/Scenes/Main.unity" };
        var present = wanted.Where(s => System.IO.File.Exists(s)).ToArray();
        if (present.Length > 0) return present;
        return EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
    }

    public static void WebGL()
    {
        var scenes = Scenes();
        Debug.Log($"[CIBuild] scenes: {string.Join(", ", scenes)}");
        if (scenes.Length == 0) { Fail("no scenes to build"); return; }

        // Brotli needs a server that sets Content-Encoding; the dojo serves plain
        // static files, so use gzip (Unity emits a fallback decompressor for it).
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        // APPLICATION: = Unity's built-in templates. PROJECT: would look in
        // Assets/WebGLTemplates/, which this project doesn't have.
        PlayerSettings.WebGL.template = "APPLICATION:Default";
        PlayerSettings.runInBackground = true;

        var opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = "build/webgl",
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        var s = report.summary;
        Debug.Log($"[CIBuild] result={s.result} size={s.totalSize / (1024 * 1024)}MB " +
                  $"errors={s.totalErrors} warnings={s.totalWarnings} time={s.totalTime}");

        if (s.result != BuildResult.Succeeded) { Fail($"build result {s.result}"); return; }
        EditorApplication.Exit(0);
    }

    static void Fail(string why)
    {
        Debug.LogError($"[CIBuild] FAILED: {why}");
        EditorApplication.Exit(1);
    }
}
