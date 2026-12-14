#!/usr/bin/env python3
"""Runs AUTOTEST player scenarios from the test build and reports their results.

Usage: python tools/autotest.py EVIDENCE_SLUG [--exe PATH] [--timeout SECONDS] [--netstat SECONDS] SCENARIO[@DELAY][,ARG=VALUE] ...

Scenarios given together run at the same time; DELAY starts one later (for a client that joins a
host). Each process writes Logs/auto-<scenario>.log. Exit code is the number of failed processes.
"""
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent.parent
EXE = ROOT / "Builds" / "AutoTest" / "SkylineSquabble.exe"


def parse(argv):
    slug = argv[0]
    timeout = 300.0
    netstat_after = None
    exe = EXE
    items = []
    index = 1
    while index < len(argv):
        token = argv[index]
        if token == "--timeout":
            timeout = float(argv[index + 1])
            index += 2
        elif token == "--exe":
            exe = ROOT / argv[index + 1]
            index += 2
        elif token == "--netstat":
            netstat_after = float(argv[index + 1])
            index += 2
        else:
            head, *pairs = token.split(",")
            name, _, delay = head.partition("@")
            extra = []
            for pair in pairs:
                key, _, value = pair.partition("=")
                extra += ["--" + key, value]
            items.append((name, float(delay or 0), extra))
            index += 1
    return slug, exe, timeout, netstat_after, items


def main():
    slug, exe, timeout, netstat_after, items = parse(sys.argv[1:])
    evidence = (ROOT / "production" / "qa" / "evidence" / slug).as_posix()
    (ROOT / "Logs").mkdir(exist_ok=True)

    started = time.monotonic()
    pending = sorted(items, key=lambda item: item[1])
    running = []
    used = {}
    netstat_done = netstat_after is None
    while pending or any(proc.poll() is None for _, proc, _ in running):
        elapsed = time.monotonic() - started
        while pending and pending[0][1] <= elapsed:
            name, _, extra = pending.pop(0)
            # Two processes of one scenario (two players of a room) each keep a log of their own.
            used[name] = used.get(name, 0) + 1
            suffix = "" if used[name] == 1 else f"-{used[name]}"
            log = ROOT / "Logs" / f"auto-{name}{suffix}.log"
            command = [
                str(exe), "-screen-width", "1280", "-screen-height", "720", "-screen-fullscreen", "0",
                "-logFile", str(log), "--autotest", name, "--evidence", evidence, *extra,
            ]
            running.append((name, subprocess.Popen(command, cwd=ROOT), log))
        if not netstat_done and elapsed >= netstat_after:
            netstat_done = True
            output = subprocess.run(["netstat", "-ano", "-p", "udp"], capture_output=True, text=True).stdout
            pids = {str(proc.pid) for _, proc, _ in running}
            print("--- UDP sockets owned by game processes")
            for line in output.splitlines():
                if line.split() and line.split()[-1] in pids:
                    print(line.strip())
        if elapsed > timeout:
            print(f"TIMEOUT after {timeout}s; stopping game processes")
            for _, proc, _ in running:
                if proc.poll() is None:
                    proc.kill()
            break
        time.sleep(0.2)

    failed = 0
    for name, proc, log in running:
        code = proc.wait()
        print(f"=== {name}: exit code {code}")
        if code != 0:
            failed += 1
        text = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
        for line in text.splitlines():
            if "[AUTOTEST]" in line or "NullReference" in line or "Exception:" in line or line.startswith("[Netcode] [") or "error" in line.lower() and "shader" in line.lower():
                print(line.strip())
    return failed


if __name__ == "__main__":
    sys.exit(main())
