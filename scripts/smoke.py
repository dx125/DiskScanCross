#!/usr/bin/env python3
"""End-to-end check of the web API against a real tree: starts the built web app, scans a synthetic tree made by
tools/gen-tree, and compares what the API reports with what Python measures on the same folder.

Prerequisite: `dotnet build DiskScanCross.sln -c Release` (scripts/check.sh does it).
Usage: scripts/smoke.py [--port 5088]
Prints one line per check and exits with a non-zero status on the first failure."""
import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WEB_DLL = os.path.join(ROOT, "src", "DiskScanCross.Web", "bin", "Release", "net8.0", "DiskScanCross.Web.dll")
GEN_DLL = os.path.join(ROOT, "tools", "gen-tree", "bin", "Release", "net8.0", "gen-tree.dll")


def fail(message):
    print("FAIL: " + message)
    sys.exit(1)


def check(condition, message):
    if not condition:
        fail(message)
    print("ok  " + message)


def call(base, method, path, body=None):
    data = json.dumps(body).encode() if body is not None else None
    request = urllib.request.Request(base + path, data=data, method=method,
                                     headers={"Content-Type": "application/json"} if data else {})
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            text = response.read().decode()
            is_json = "json" in response.headers.get("Content-Type", "")  # GET / answers with HTML
            return response.status, (json.loads(text) if text and is_json else text)
    except urllib.error.HTTPError as error:
        text = error.read().decode()
        return error.code, (json.loads(text) if text.startswith("{") else text)


def wait_until_done(base, url, timeout=120):
    deadline = time.time() + timeout
    while time.time() < deadline:
        _, status = call(base, "GET", url)
        if status["state"] != "running":
            return status
        time.sleep(0.2)
    fail("timed out waiting for " + url)


def measure(folder):
    total, files, largest = 0, 0, 0
    for current, _, names in os.walk(folder):
        for name in names:
            size = os.path.getsize(os.path.join(current, name))
            total += size
            files += 1
            largest = max(largest, size)
    return total, files, largest


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--port", type=int, default=5088)
    options = parser.parse_args()

    for dll in (WEB_DLL, GEN_DLL):
        if not os.path.exists(dll):
            fail("not built: " + dll)

    work = tempfile.mkdtemp(prefix="diskscancross-smoke-")
    server = None
    try:
        tree = os.path.join(work, "tree")
        subprocess.run(["dotnet", GEN_DLL, "--root", tree, "--files", "3000", "--dirs", "60", "--seed", "7"],
                       check=True, stdout=subprocess.DEVNULL)
        expected_total, expected_files, expected_largest = measure(tree)

        base = f"http://127.0.0.1:{options.port}"
        server = subprocess.Popen(["dotnet", WEB_DLL, "--urls", base],
                                  stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)
        for _ in range(100):
            try:
                if call(base, "GET", "/api/info")[0] == 200:
                    break
            except OSError:
                time.sleep(0.2)
        else:
            fail("server did not start")

        status, page = call(base, "GET", "/")
        check(status == 200, "GET / serves the page")

        status, started = call(base, "POST", "/api/scans", {"paths": [tree]})
        check(status == 200 and started["id"], "POST /api/scans starts a scan")
        scan = wait_until_done(base, "/api/scans/" + started["id"])
        check(scan["state"] == "completed", "scan completed")
        check(scan["totalSize"] == expected_total, f"total size equals the measured {expected_total} bytes")
        check(scan["files"] == expected_files, f"file count equals the measured {expected_files}")

        _, node = call(base, "GET", f"/api/scans/{started['id']}/node")
        sizes = [child["size"] for child in node["children"]]
        check(node["node"]["size"] == expected_total, "root node size equals the total")
        check(sizes == sorted(sizes, reverse=True), "children are sorted by size, largest first")
        check(sum(sizes) + node["otherSize"] == expected_total, "children plus the rest add up to the total")

        _, largest = call(base, "GET", f"/api/scans/{started['id']}/largest-files?limit=5")
        check(len(largest) == 5 and largest[0]["size"] == expected_largest, "largest file matches the measured one")

        status, _ = call(base, "GET", f"/api/scans/{started['id']}/node?path=" + urllib.parse.quote(tree + "/../.."))
        check(status == 404, "a path outside the scan is rejected")

        status, _ = call(base, "POST", "/api/scans", {"paths": [os.path.join(work, "missing")]})
        check(status == 400, "a missing path is rejected")

        left, right = os.path.join(work, "A"), os.path.join(work, "B")
        os.makedirs(left)
        os.makedirs(right)
        for folder, name in ((left, "one.dat"), (right, "other.dat")):
            with open(os.path.join(folder, name), "wb") as file:
                file.write(b"x" * 1000)
        with open(os.path.join(right, "different.dat"), "wb") as file:
            file.write(b"y" * 1000)

        _, search = call(base, "POST", "/api/duplicates", {"left": left, "right": right})
        result = wait_until_done(base, "/api/duplicates/" + search["id"])
        check(result["state"] == "completed" and result["groupCount"] == 1, "duplicate search finds the one pair")
        check(result["reclaimableBytes"] == 1000, "reclaimable bytes are one copy's size")

        status, _ = call(base, "DELETE", "/api/scans/" + started["id"])
        check(status == 204, "a scan can be dropped")
        print("smoke OK")
    finally:
        if server is not None:
            server.terminate()
            try:
                server.wait(timeout=10)
            except subprocess.TimeoutExpired:
                server.kill()
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    main()
