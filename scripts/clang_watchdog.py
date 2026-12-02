"""clang 挂起看门狗。

构建期间常驻，每 5 秒扫描 clang 线程，发现 Suspended 立即 Resume。
对未挂起的线程调用 ResumeThread 无副作用（返回 0）。

用法：python scripts/clang_watchdog.py
"""
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
from resume_suspended_clang import clang_pids, resume_threads  # noqa: E402


def main():
    total = 0
    while True:
        try:
            pids = clang_pids()
            if pids:
                n = resume_threads(pids)
                if n:
                    total += n
                    print(f"{time.strftime('%H:%M:%S')} resumed {n} (total {total})", flush=True)
        except Exception as exc:  # noqa: BLE001
            print(f"{time.strftime('%H:%M:%S')} watchdog error: {exc}", flush=True)
        time.sleep(5)


if __name__ == "__main__":
    main()
