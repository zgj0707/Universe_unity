#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
微信小游戏转换插件（com.qq.weixin.minigame 0.1.1）在 Unity 6000.6.x 下的兼容补丁。

插件源码位于 Library/PackageCache/（不进 Git，清缓存后会丢失），
因此把补丁固化成可重复执行的脚本。每次重新解析 UPM 依赖后运行一次即可。

用法：
    python scripts/patch_wxsdk.py

补丁内容：
  1) Runtime/WXRuntimeExtDef.cs
     Unity 6.4+ 把 UnityEngine.Object.GetInstanceID() 标为 error 级废弃，
     用 GetEntityId().GetHashCode() 替换（保留旧版本分支，条件编译）。
  2) Editor/WXConvertCore.cs
     Emscripten 已移除 writeStackCookie / checkStackCookie，
     从 EXPORTED_RUNTIME_METHODS 常量里去掉，否则链接期报
     "undefined exported symbol"。
  3) 同时检查 ProjectSettings/ProjectSettings.asset 里是否残留同名参数。
"""
import glob
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CACHE_GLOB = os.path.join(ROOT, "Library", "PackageCache", "com.qq.weixin.minigame@*")

OLD_1 = """                if (args is UnityEngine.Object unityObject)
                {
                    return unityObject.GetInstanceID();
                }"""
NEW_1 = """                if (args is UnityEngine.Object unityObject)
                {
#if UNITY_6000_4_OR_NEWER
                    // Unity 6.4+ 将 Object.GetInstanceID 标记为 error 级废弃，改用 GetEntityId
                    return unityObject.GetEntityId().GetHashCode();
#else
                    return unityObject.GetInstanceID();
#endif
                }"""

OLD_2 = '"stackTrace","writeStackCookie","checkStackCookie"'
NEW_2 = '"stackTrace"'


def report(name, state):
    print("[patch] {:<34} {}".format(name, state))


def patch_file(path, old, new, label, already_flag):
    if not os.path.isfile(path):
        report(label, "SKIP (文件不存在)")
        return False
    with open(path, "r", encoding="utf-8-sig", newline="") as f:
        text = f.read()
    if already_flag in text:
        report(label, "OK (已打过补丁)")
        return True
    if old not in text:
        report(label, "WARN (未找到待替换片段，插件版本可能已变化)")
        return False
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text.replace(old, new, 1))
    report(label, "APPLIED")
    return True


def main():
    dirs = sorted(glob.glob(CACHE_GLOB))
    if not dirs:
        print("[patch] 未找到插件缓存目录，请先用 Unity 打开工程解析 UPM 依赖")
        return 1
    pkg = dirs[-1]
    print("[patch] 插件目录: {}".format(os.path.relpath(pkg, ROOT)))

    patch_file(
        os.path.join(pkg, "Runtime", "WXRuntimeExtDef.cs"),
        OLD_1, NEW_1, "WXRuntimeExtDef.cs / GetInstanceID", "UNITY_6000_4_OR_NEWER",
    )
    p2 = os.path.join(pkg, "Editor", "WXConvertCore.cs")
    if os.path.isfile(p2):
        with open(p2, "r", encoding="utf-8-sig", newline="") as f:
            t = f.read()
        if "writeStackCookie" not in t:
            report("WXConvertCore.cs / 符号清理", "OK (已打过补丁)")
        elif OLD_2 in t:
            with open(p2, "w", encoding="utf-8", newline="") as f:
                f.write(t.replace(OLD_2, NEW_2, 1))
            report("WXConvertCore.cs / 符号清理", "APPLIED")
        else:
            report("WXConvertCore.cs / 符号清理", "WARN (未找到待替换片段)")

    p3 = os.path.join(ROOT, "ProjectSettings", "ProjectSettings.asset")
    if os.path.isfile(p3):
        with open(p3, "r", encoding="utf-8-sig", newline="") as f:
            t = f.read()
        if "writeStackCookie" in t:
            t2 = t.replace(',"writeStackCookie","checkStackCookie"', "")
            with open(p3, "w", encoding="utf-8", newline="") as f:
                f.write(t2)
            report("ProjectSettings.asset / 符号清理", "APPLIED")
        else:
            report("ProjectSettings.asset / 符号清理", "OK (已清理)")

    return 0


if __name__ == "__main__":
    sys.exit(main())
