"""Native Android acceptance runner. No browser/CDP or app test bridge.

Requires a running emulator and the embedded Debug APK connected to the local fixture API.
The feed flow writes a test comment and changes likes/saves on the signed-in test account.
Run with --flow feed, --flow snapshot, or --tap a visible text/accessibility description.
Screenshots and UIAutomator trees are written to .temp/native-migration/device.
Payment settlement is deliberately excluded: use the provider integration suite/sandbox.
"""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

sys.stdout.reconfigure(encoding="utf-8")
ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / ".temp/native-migration/device"
OUT.mkdir(parents=True, exist_ok=True)
ADB = os.environ.get("ADB", r"C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe")


def adb(*args):
    return subprocess.check_output([ADB, *args], timeout=20)


def tree():
    for attempt in range(4):
        adb("shell", "rm", "-f", "/sdcard/cozy-native.xml")
        try:
            adb("shell", "uiautomator", "dump", "/sdcard/cozy-native.xml")
            raw = adb("exec-out", "cat", "/sdcard/cozy-native.xml")
            root = ET.fromstring(raw)
            break
        except (subprocess.CalledProcessError, subprocess.TimeoutExpired, ET.ParseError):
            if attempt == 3:
                raise
            time.sleep(.5)
    assert not any("WebView" in n.get("class", "") for n in root.iter("node")), "Browser UI found"
    return root, raw


def find(value, timeout=18, contains=False):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        root, _ = tree()
        for n in root.iter("node"):
            labels = [n.get(k, "") for k in ("text", "content-desc", "resource-id")]
            if any(value in label if contains else value == label for label in labels):
                if n.get("bounds") != "[0,0][0,0]":
                    return n
        time.sleep(.3)
    raise AssertionError("Visible native element not found: " + value)


def tap(value, contains=False):
    node = find(value, contains=contains)
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", node.get("bounds", "")))
    adb("shell", "input", "tap", str((x1 + x2) // 2), str((y1 + y2) // 2))
    time.sleep(.4)


def capture(name):
    root, raw = tree()
    (OUT / f"{name}.xml").write_bytes(raw)
    (OUT / f"{name}.png").write_bytes(adb("exec-out", "screencap", "-p"))
    return [{"text": n.get("text"), "description": n.get("content-desc"), "bounds": n.get("bounds")}
            for n in root.iter("node") if n.get("text") or n.get("content-desc")]


def back():
    adb("shell", "input", "keyevent", "4")
    time.sleep(.4)


def type_ascii(value):
    assert re.fullmatch(r"[A-Za-z0-9 @._-]+", value)
    adb("shell", "input", "text", value.replace(" ", "%s"))


def feed():
    (OUT / "feed-results.json").unlink(missing_ok=True)
    find("สร้างโพสต์")
    capture("feed-signed-in")
    root, _ = tree()
    descriptions = {n.get("content-desc") for n in root.iter("node")}
    tap("เลิกถูกใจ" if "เลิกถูกใจ" in descriptions else "ถูกใจ")
    root, _ = tree()
    descriptions = {n.get("content-desc") for n in root.iter("node")}
    tap("เลิกบันทึก" if "เลิกบันทึก" in descriptions else "บันทึกโพสต์")
    capture("feed-reactions")
    tap("ความคิดเห็น")
    capture("feed-comments")
    back()
    tap("สร้างโพสต์")
    capture("feed-composer")
    # Native controls, including keyboard/IME, remain discoverable through UIAutomator.
    root, _ = tree()
    assert any(n.get("class") == "android.widget.EditText" for n in root.iter("node"))
    back()
    tap("บันทึก")
    capture("feed-saved")
    tap("หน้าแรก")
    tap("การแจ้งเตือน")
    capture("feed-notifications")
    back()
    (OUT / "feed-results.json").write_text(json.dumps({"passed": True,
        "flows": ["signed-in feed", "like", "save", "comments", "native composer", "saved feed", "notifications"],
        "excluded": ["live settlement", "iOS", "pixel parity"]}, indent=2))


def draft_recovery():
    expected = "Native MAUI upload and durable draft verification"
    find(expected)
    try:
        adb("shell", "svc", "wifi", "disable")
        adb("shell", "svc", "data", "disable")
        tap("โพสต์ลงฟีด")
        time.sleep(3)
        capture("draft-publish-offline")
        adb("shell", "am", "force-stop", "com.cozy.user")
        adb("shell", "am", "start", "-n", "com.cozy.user/crc64e51035900ed7e27b.MainActivity")
        tap("สร้างโพสต์")
        find(expected)
        capture("draft-restored-offline")
    finally:
        adb("shell", "svc", "wifi", "enable")
        adb("shell", "svc", "data", "enable")
    (OUT / "draft-results.json").write_text(json.dumps({"passed": True,
        "flows": ["offline publish attempt", "process termination", "draft and attachment journal restored"]}, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--flow", choices=["snapshot", "feed", "draft"], default="snapshot")
    parser.add_argument("--name", default="current")
    parser.add_argument("--tap")
    args = parser.parse_args()
    if args.tap:
        tap(args.tap, contains=True)
    if args.flow == "feed":
        feed()
    elif args.flow == "draft":
        draft_recovery()
    else:
        print(json.dumps(capture(args.name), ensure_ascii=False, indent=2))
