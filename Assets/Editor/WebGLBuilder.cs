using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

public static class WebGLBuilder
{
    static readonly string[] Scenes = { "Assets/Scenes/Main.unity" };

    static void RunWithoutTestSaves(Action buildAction)
    {
        string srcDir = Path.GetFullPath("Assets/Resources/TestSaves");
        string srcMeta = srcDir + ".meta";
        string tmpDir = Path.GetFullPath("Temp/_TestSaves_Excluded");
        string tmpMeta = tmpDir + ".meta";
        bool movedDir = false, movedMeta = false;
        try
        {
            if (Directory.Exists(srcDir))
            {
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
                Directory.CreateDirectory(Path.GetDirectoryName(tmpDir));
                Directory.Move(srcDir, tmpDir);
                movedDir = true;
            }
            if (File.Exists(srcMeta))
            {
                if (File.Exists(tmpMeta)) File.Delete(tmpMeta);
                File.Move(srcMeta, tmpMeta);
                movedMeta = true;
            }
            if (movedDir || movedMeta) AssetDatabase.Refresh();
            buildAction();
        }
        finally
        {
            if (movedDir && Directory.Exists(tmpDir) && !Directory.Exists(srcDir))
                Directory.Move(tmpDir, srcDir);
            if (movedMeta && File.Exists(tmpMeta) && !File.Exists(srcMeta))
                File.Move(tmpMeta, srcMeta);
            if (movedDir || movedMeta) AssetDatabase.Refresh();
        }
    }

    public static void CompressResourcesForWebGL()
    {
        // 1. 压缩 Resources 下纹理（开启 Crunch 压缩，非地图大背景限制为 1024，地图保持 2048）
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources" });
        int texChanged = 0;
        foreach (string guid in texGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;
            bool isMap = path.IndexOf("/MapArt/", StringComparison.OrdinalIgnoreCase) >= 0;
            int targetMax = isMap ? 2048 : 1024;
            bool dirty = false;
            if (ti.maxTextureSize > targetMax) { ti.maxTextureSize = targetMax; dirty = true; }
            if (ti.textureCompression != TextureImporterCompression.Compressed) { ti.textureCompression = TextureImporterCompression.Compressed; dirty = true; }
            if (!ti.crunchedCompression) { ti.crunchedCompression = true; dirty = true; }
            if (ti.compressionQuality != 60) { ti.compressionQuality = 60; dirty = true; }
            if (dirty) { ti.SaveAndReimport(); texChanged++; }
        }

        // 2. 压缩 Resources 下音频（Vorbis quality 0.25，大幅削减 39MB 长 BGM 体积）
        string[] audGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources" });
        int audChanged = 0;
        foreach (string guid in audGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var ai = AssetImporter.GetAtPath(path) as AudioImporter;
            if (ai == null) continue;
            var settings = ai.defaultSampleSettings;
            bool dirty = false;
            if (settings.compressionFormat != AudioCompressionFormat.Vorbis) { settings.compressionFormat = AudioCompressionFormat.Vorbis; dirty = true; }
            if (Mathf.Abs(settings.quality - 0.25f) > 0.02f) { settings.quality = 0.25f; dirty = true; }
            if (settings.loadType != AudioClipLoadType.CompressedInMemory) { settings.loadType = AudioClipLoadType.CompressedInMemory; dirty = true; }
            if (dirty)
            {
                ai.defaultSampleSettings = settings;
                ai.SaveAndReimport();
                audChanged++;
            }
        }
        Debug.Log($"[WebGLBuilder] 素材压缩完成：纹理优化 {texChanged} 个，音频优化 {audChanged} 个");
    }

    public static void BuildWebGL()
    {
        CompressResourcesForWebGL();
        RunWithoutTestSaves(() =>
        {
            string outDir = Path.GetFullPath("Build/WebGL");
            Directory.CreateDirectory(outDir);
            string prevArgs = PlayerSettings.WebGL.emscriptenArgs ?? "";
            if (!prevArgs.Contains("-lidbfs.js"))
                PlayerSettings.WebGL.emscriptenArgs = string.IsNullOrWhiteSpace(prevArgs) ? "-lidbfs.js" : (prevArgs + " -lidbfs.js");
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Low);
            var opts = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception("WebGL build failed: " + report.summary.result + " errors=" + report.summary.totalErrors);
            }
            ApplyCustomWebGLTemplate(outDir);
        });
    }

    static void ApplyCustomWebGLTemplate(string outDir)
    {
        string templatePath = Path.GetFullPath("Assets/Editor/WebGLTemplate.html");
        if (File.Exists(templatePath))
        {
            File.Copy(templatePath, Path.Combine(outDir, "index.html"), true);
        }
    }

    public static void BuildTrailerWebGL()
    {
        string outDir = Path.GetFullPath("Build/_TrailerWebGL");
        Directory.CreateDirectory(outDir);
        string prevDefines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.WebGL);
        try
        {
            string nextDefines = string.IsNullOrEmpty(prevDefines)
                ? "TRAILER_PREVIEW"
                : (prevDefines.Contains("TRAILER_PREVIEW") ? prevDefines : prevDefines + ";TRAILER_PREVIEW");
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.WebGL, nextDefines);
            var opts = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception("Trailer WebGL build failed: " + report.summary.result + " errors=" + report.summary.totalErrors);
            }
        }
        finally
        {
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.WebGL, prevDefines);
        }
    }

    public static void BuildWindows()
    {
        RunWithoutTestSaves(() =>
        {
            string outDir = Path.GetFullPath("Build/Windows");
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, "StarlineMoon.exe");
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 720;
            PlayerSettings.defaultScreenHeight = 1280;
            PlayerSettings.resizableWindow = true;
            var opts = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception("Windows build failed: " + report.summary.result + " errors=" + report.summary.totalErrors);
            }
        });
    }

    public static void BuildWebGLAndWindows()
    {
        BuildWebGL();
        BuildWindows();
    }

    [MenuItem("Build/Export Android APK")]
    public static void BuildAndroid()
    {
        RunWithoutTestSaves(() =>
        {
            string outDir = Path.GetFullPath("Build/Android");
            Directory.CreateDirectory(outDir);
            string apkPath = Path.Combine(outDir, "StarlineMoon-v1.0.0.apk");
            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.starrail.cosmosline");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            var opts = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception("Android APK build failed: " + report.summary.result + " errors=" + report.summary.totalErrors);
            }
        });
    }
}
