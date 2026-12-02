"""恢复被挂起的 clang 进程线程。

背景：Unity Bee 在并行编译 il2cpp 大文件时，clang 进程以 CREATE_SUSPENDED 创建后
未被 Resume，线程长期处于 Wait/Suspended，导致构建永久停在该节点。
本脚本枚举所有 clang.exe 的线程并调用 ResumeThread 解除挂起。

用法：python scripts/resume_suspended_clang.py
"""
import ctypes
import subprocess
import sys
from ctypes import wintypes

TH32CS_SNAPTHREAD = 0x00000004
THREAD_SUSPEND_RESUME = 0x0002
INVALID_HANDLE_VALUE = ctypes.c_void_p(-1).value


class THREADENTRY32(ctypes.Structure):
    _fields_ = [
        ("dwSize", wintypes.DWORD),
        ("cntUsage", wintypes.DWORD),
        ("th32ThreadID", wintypes.DWORD),
        ("th32OwnerProcessID", wintypes.DWORD),
        ("tpBasePri", ctypes.c_long),
        ("tpDeltaPri", ctypes.c_long),
        ("dwFlags", wintypes.DWORD),
    ]


k32 = ctypes.WinDLL("kernel32", use_last_error=True)
k32.CreateToolhelp32Snapshot.restype = ctypes.c_void_p
k32.CreateToolhelp32Snapshot.argtypes = [wintypes.DWORD, wintypes.DWORD]
k32.Thread32First.argtypes = [ctypes.c_void_p, ctypes.POINTER(THREADENTRY32)]
k32.Thread32Next.argtypes = [ctypes.c_void_p, ctypes.POINTER(THREADENTRY32)]
k32.OpenThread.restype = ctypes.c_void_p
k32.OpenThread.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
k32.ResumeThread.restype = wintypes.DWORD
k32.ResumeThread.argtypes = [ctypes.c_void_p]
k32.CloseHandle.argtypes = [ctypes.c_void_p]


def clang_pids():
    out = subprocess.run(
        ["tasklist", "/FI", "IMAGENAME eq clang.exe", "/FO", "CSV", "/NH"],
        capture_output=True, text=True, errors="ignore",
    ).stdout
    pids = set()
    for line in out.splitlines():
        parts = [p.strip('"') for p in line.split('","')]
        if len(parts) >= 2 and parts[0].lower() == "clang.exe":
            try:
                pids.add(int(parts[1]))
            except ValueError:
                pass
    return pids


def resume_threads(pids):
    if not pids:
        print("没有 clang 进程")
        return 0
    snap = k32.CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0)
    if snap == INVALID_HANDLE_VALUE:
        print("快照失败", ctypes.get_last_error())
        return 1
    te = THREADENTRY32()
    te.dwSize = ctypes.sizeof(THREADENTRY32)
    resumed = 0
    ok = k32.Thread32First(snap, ctypes.byref(te))
    while ok:
        if te.th32OwnerProcessID in pids:
            handle = k32.OpenThread(THREAD_SUSPEND_RESUME, False, te.th32ThreadID)
            if handle:
                prev = k32.ResumeThread(handle)
                if prev != 0xFFFFFFFF:
                    print(f"resume pid={te.th32OwnerProcessID} tid={te.th32ThreadID} prev_count={prev}")
                    resumed += 1
                k32.CloseHandle(handle)
        ok = k32.Thread32Next(snap, ctypes.byref(te))
    k32.CloseHandle(snap)
    return resumed


if __name__ == "__main__":
    pids = clang_pids()
    print("clang pids:", sorted(pids) or "none")
    n = resume_threads(pids)
    print(f"resumed threads: {n}")
    sys.exit(0 if n >= 0 else 1)
