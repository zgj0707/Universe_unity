using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using WeChatWASM;

/// <summary>
/// 微信小游戏转换的无头入口。
/// Configure 只写配置；Export 配置后执行转换（含 WebGL 构建）。
/// 用法：
///   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod WXMiniGameExport.Configure
///   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod WXMiniGameExport.Export
/// </summary>
public static class WXMiniGameExport
{
    const string ConfDir = "Assets/WX-WASM-SDK-V2/Editor";
    const string ConfPath = ConfDir + "/MiniGameConfig.asset";
    const string TemplateConf = "Packages/com.qq.weixin.minigame/Editor/MiniGameConfig.asset";

    const string AppId = "wx18436846a50cecaa";
    const string ProjectName = "Universe";

    public static void Configure()
    {
        EditorApplication.Exit(ApplyConfig() ? 0 : 1);
    }

    public static void Export()
    {
        int code = 1;
        try
        {
            if (!ApplyConfig())
                throw new Exception("配置写入失败");

            ApplyStrippingLevel();

            Debug.Log("[WXExport] 开始导出（含 WebGL 构建）…");
            var err = WXEditorWin.DoExport(true);
            Debug.Log("[WXExport] 导出结果: " + err);
            code = err.ToString() == "SUCCEED" ? 0 : 1;
        }
        catch (Exception e)
        {
            Debug.LogError("[WXExport] 异常: " + e);
        }
        EditorApplication.Exit(code);
    }

    static bool ApplyConfig()
    {
        try
        {
            if (!Directory.Exists(ConfDir))
                Directory.CreateDirectory(ConfDir);

            if (!File.Exists(ConfPath))
            {
                if (!AssetDatabase.CopyAsset(TemplateConf, ConfPath))
                    throw new Exception("复制配置模板失败: " + TemplateConf);
                AssetDatabase.Refresh();
            }

            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ConfPath);
            if (asset == null)
                throw new Exception("加载配置失败: " + ConfPath);

            var so = new SerializedObject(asset);
            var pc = so.FindProperty("ProjectConf");
            if (pc == null)
                throw new Exception("找不到 ProjectConf 字段");

            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var dstAbs = Path.GetFullPath("Build/MiniGame");

            SetStr(pc, "projectName", ProjectName);
            SetStr(pc, "Appid", AppId);
            SetStr(pc, "DST", dstAbs);
            SetStr(pc, "relativeDST", Path.GetRelativePath(projectRoot, dstAbs));
            SetStr(pc, "CDN", string.Empty);
            SetInt(pc, "assetLoadType", 1);        // 0=CDN, 1=小游戏包内
            SetInt(pc, "compressDataPackage", 1);  // 开启 brotli，压到 29MB 阈值内

            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            Debug.Log("[WXExport] 配置已写入: Appid=" + AppId + ", DST=" + Path.GetFullPath("Build/MiniGame")
                      + ", assetLoadType=1, compressDataPackage=1");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[WXExport] 配置异常: " + e);
            return false;
        }
    }

    /// <summary>
    /// Low 剥离级别会生成 11MB+ 的单个 il2cpp cpp，并行编译时进程反复僵死。
    /// 降到 Medium：仅裁剪未使用的代码，JsonUtility 序列化字段与 public API 均保留。
    /// </summary>
    static void ApplyStrippingLevel()
    {
        try
        {
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
            Debug.Log("[WXExport] WebGL 托管剥离级别已设为 Medium");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[WXExport] 设置剥离级别失败: " + e.Message);
        }
    }

    static void SetStr(SerializedProperty parent, string key, string value)
    {
        var p = parent.FindPropertyRelative(key);
        if (p == null) { Debug.LogWarning("[WXExport] 配置缺少字段: " + key); return; }
        p.stringValue = value;
    }

    static void SetInt(SerializedProperty parent, string key, int value)
    {
        var p = parent.FindPropertyRelative(key);
        if (p == null) { Debug.LogWarning("[WXExport] 配置缺少字段: " + key); return; }
        p.intValue = value;
    }
}
