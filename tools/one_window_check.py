"""Release check for story 090 (one game window on Windows).

Starts the release game windowed, then a second copy. The second copy must close by itself within 20 s while the
first keeps running; then the first is closed. Prints what it saw and exits 0 on a pass, 1 on a failure.
Run it only when no copy of the game is running (it would be counted).

    python tools/one_window_check.py [path/to/SkylineSquabble3P.exe]
"""
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent.parent
EXE = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "Builds" / "ThirdPerson" / "SkylineSquabble3P.exe"
WINDOWED = ["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"]
FIRST_START_SECONDS = 15
SECOND_CLOSE_SECONDS = 20


def running():
    out = subprocess.run(["tasklist", "/FI", f"IMAGENAME eq {EXE.name}"], capture_output=True, text=True).stdout
    return out.count(EXE.name)


def main():
    if running():
        print("a copy of the game is already running: close it first")
        return 1

    first = subprocess.Popen([str(EXE), *WINDOWED])
    time.sleep(FIRST_START_SECONDS)
    print("after the first launch:", running(), "running")
    second = subprocess.Popen([str(EXE), *WINDOWED])
    waited = 0
    while second.poll() is None and waited < SECOND_CLOSE_SECONDS:
        time.sleep(1)
        waited += 1

    second_closed = second.poll() is not None
    print("second copy:", f"closed after {waited} s" if second_closed else f"still running after {waited} s")
    first_alive = first.poll() is None
    print("first copy still running:", first_alive, "- copies running:", running())
    for proc in (second, first):
        if proc.poll() is None:
            subprocess.run(["taskkill", "/PID", str(proc.pid)], capture_output=True)
    time.sleep(6)
    for proc in (second, first):
        if proc.poll() is None:
            subprocess.run(["taskkill", "/F", "/PID", str(proc.pid)], capture_output=True)

    passed = second_closed and first_alive
    print("PASS" if passed else "FAIL", "- one game window")
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
