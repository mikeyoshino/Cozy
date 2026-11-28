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
import uuid
import xml.etree.ElementTree as ET

sys.stdout.reconfigure(encoding="utf-8")
ROOT = Path(__file__).resolve().parents[2]
OUT = Path(os.environ.get("COZY_NATIVE_OUTPUT", ROOT / ".temp/native-migration/device"))
OUT.mkdir(parents=True, exist_ok=True)
ADB = os.environ.get("ADB", r"C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe")
APP_PACKAGE = os.environ.get("COZY_NATIVE_PACKAGE", "com.cozy.user")
DEVICE = os.environ.get("COZY_NATIVE_DEVICE")


def adb(*args):
    target = ["-s", DEVICE] if DEVICE else []
    return subprocess.check_output([ADB, *target, *args], timeout=20)


def social_text(key):
    locale = os.environ.get("COZY_NATIVE_SOCIAL_LOCALE", "th")
    resource = "SocialStrings.resx" if locale == "en" else "SocialStrings.th.resx"
    labels = {node.get("name"): node.findtext("value") for node in ET.parse(
        ROOT / "src/mobile/Cozy.Mobile.Core/Social" / resource).findall("data")}
    assert key in labels, "Missing real Social resource: " + key
    return labels[key]


def launch_app():
    adb("shell", "input", "keyevent", "224")
    adb("shell", "input", "keyevent", "82")
    result = adb("shell", "cmd", "package", "resolve-activity",
                 "--brief", APP_PACKAGE).decode().strip().splitlines()
    activity = result[-1] if result else ""
    assert activity.startswith(APP_PACKAGE + "/"), \
        "No launcher activity resolved for " + APP_PACKAGE
    adb("shell", "am", "start", "-n", activity)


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
        try:
            root, _ = tree()
        except (subprocess.CalledProcessError, subprocess.TimeoutExpired, ET.ParseError):
            time.sleep(.5)
            continue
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
    assert re.fullmatch(r"[A-Za-z0-9 @._+-]+", value)
    adb("shell", "input", "text", value.replace(" ", "%s"))


def assert_signed_out():
    find("auth-identifier-editor", contains=True)
    root, _ = tree()
    assert not any(n.get("content-desc") == "สร้างโพสต์" for n in root.iter("node")), \
        "Protected app content is reachable before authentication"


def enter_field(identifier, value, replace=False):
    tap(identifier, contains=True)
    if replace:
        adb("shell", "input", "keyevent", "123", *(["67"] * 140))
    type_ascii(value)
    # Hide the IME without sending Back to the authentication stage.
    adb("shell", "input", "keyevent", "111")
    time.sleep(.3)


def logout():
    tap("ฉัน")
    tap("บัญชีของฉัน")
    tap("auth-logout", contains=True)
    assert_signed_out()


def profile_scroll_to(value, upwards=False):
    """Find a real native profile control, scrolling the existing page only."""
    size = re.search(r"(\d+)x(\d+)", adb("shell", "wm", "size").decode())
    assert size
    width, height = map(int, size.groups())
    for attempt in range(8):
        root, _ = tree()
        for node in root.iter("node"):
            if any(value in node.get(key, "") for key in ("resource-id", "content-desc", "text", "class")) \
                    and node.get("bounds") not in {"", "[0,0][0,0]"}:
                return node
        start, end = (.32, .78) if upwards else (.78, .32)
        adb("shell", "input", "swipe", str(width // 2), str(int(height * start)),
            str(width // 2), str(int(height * end)), "350")
        time.sleep(.3)
    raise AssertionError("Native profile control not found: " + value)


def select_profile_genre():
    profile_scroll_to("android.widget.CheckBox")
    root, _ = tree()
    choices = [node for node in root.iter("node") if node.get("class") == "android.widget.CheckBox"]
    assert choices, "No real API genre choices rendered"
    first = choices[0]
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", first.get("bounds", "")))
    densities = re.findall(r"(?:Physical|Override) density:\s*(\d+)", adb("shell", "wm", "density").decode())
    assert densities and min(x2 - x1, y2 - y1) / (int(densities[-1]) / 160) >= 47, \
        "Genre checkbox must offer at least a 48 dp target"
    if first.get("checked") != "true":
        adb("shell", "input", "tap", str((x1 + x2) // 2), str((y1 + y2) // 2))


def complete_profile_preferences():
    """Required completion flags cannot be bypassed with a null birth date."""
    find("profile-name-editor", timeout=90, contains=True)
    enter_field("profile-name-editor", "Native Preferences", replace=True)
    profile_scroll_to("profile-bio")
    enter_field("profile-bio", "Real native profile preferences", replace=True)
    select_profile_genre()
    profile_scroll_to("profile-save")
    tap("profile-save", contains=True)
    error = find("profile-error", timeout=18, contains=True)
    labels = {node.get("name"): node.findtext("value") for node in ET.parse(
        ROOT / "src/mobile/Cozy.Mobile.Core/Profiles/ProfileStrings.th-TH.resx").findall("data")}
    assert labels["profile.completion.required.birth_date"] in error.get("text", ""), \
        "Completion must explicitly explain the remaining required birth date"
    root, _ = tree()
    assert not any(node.get("content-desc") == "สร้างโพสต์" for node in root.iter("node")), \
        "Null DOB bypassed required profile completion"
    capture("profile-null-dob-completion-blocked")
    profile_scroll_to("profile-birth-date", upwards=True)
    tap("profile-birth-date", contains=True)
    # Choosing today deliberately proves signup is not restricted to age 20+.
    tap("android:id/button1", contains=True)
    profile_scroll_to("profile-birth-date-text")
    date_node = find("profile-birth-date-text", contains=True)
    assert str(time.localtime().tm_year + 543) in date_node.get("text", ""), \
        "Thai date display must use the Buddhist year, not change the stored date"
    profile_scroll_to("profile-save")
    capture("profile-preferences-before-save")
    tap("profile-save", contains=True)
    find("สร้างโพสต์", timeout=90)


def auth():
    """Exercise mandatory gating and real email signup/login; never clear app data."""
    (OUT / "auth-results.json").unlink(missing_ok=True)
    launch_app()
    assert_signed_out()
    capture("auth-identifier")
    tap("auth-signup", contains=True)
    email = f"native-{uuid.uuid4().hex[:12]}@example.com"
    password = f"Cozy-native-{uuid.uuid4().hex[:16]}"
    enter_field("auth-email-editor", email)
    enter_field("auth-password-editor", password)
    capture("auth-signup-email")
    tap("auth-submit-email", contains=True)
    complete_profile_preferences()
    find("สร้างโพสต์", timeout=90)
    capture("auth-email-accepted")
    adb("shell", "am", "force-stop", APP_PACKAGE)
    launch_app()
    find("สร้างโพสต์", timeout=90)
    capture("auth-session-restored")
    logout()
    enter_field("auth-identifier-editor", email)
    tap("auth-continue", contains=True)
    enter_field("auth-password-editor", password)
    tap("auth-login", contains=True)
    find("สร้างโพสต์", timeout=30)
    capture("auth-email-login")
    (OUT / "auth-results.json").write_text(json.dumps({
        "passed": True,
        "package": APP_PACKAGE,
        "flows": ["mandatory gate", "email registration", "session restart", "logout", "email login"],
        "excluded": ["real SMS", "iOS", "password manager delivery"],
    }, indent=2))


def auth_lifecycle():
    """Reproduce live activity recreation after retiring an authenticated Shell."""
    (OUT / "auth-lifecycle-results.json").unlink(missing_ok=True)
    auth()
    logout()
    process = adb("shell", "pidof", APP_PACKAGE).decode().strip()
    original_font = adb("shell", "settings", "get", "system", "font_scale").decode().strip()
    assert original_font != "1.5", "Start this flow with normal system font size"
    try:
        adb("shell", "settings", "put", "system", "font_scale", "1.5")
        time.sleep(20)
        assert adb("shell", "pidof", APP_PACKAGE).decode().strip() == process, \
            "Post-logout activity recreation terminated the preview process"
        assert_signed_out()
        auth_inputs()
        capture("auth-live-large-text")
    finally:
        if original_font == "null":
            adb("shell", "settings", "delete", "system", "font_scale")
        else:
            adb("shell", "settings", "put", "system", "font_scale", original_font)
    time.sleep(15)
    assert adb("shell", "pidof", APP_PACKAGE).decode().strip() == process
    assert_signed_out()
    capture("auth-login-final")
    assert b"FATAL EXCEPTION" not in adb("logcat", "-b", "crash", "-d", "--pid=" + process)
    (OUT / "auth-lifecycle-results.json").write_text(json.dumps({
        "passed": True, "package": APP_PACKAGE,
        "flows": ["email session", "retired Shell logout", "live 150% font change",
                  "native inputs", "font restoration", "same process survives"],
    }, indent=2))


def auth_inputs():
    """Check real password masking, native editors and scalable touch targets."""
    (OUT / "auth-inputs-results.json").unlink(missing_ok=True)
    assert_signed_out()
    tap("auth-signup", contains=True)
    enter_field("auth-password-editor", "Native password sample")
    node = find("auth-password-editor", contains=True)
    assert node.get("class") == "android.widget.EditText", "Password must remain a native editor"
    assert node.get("password") == "true", "Password is not masked"
    root, _ = tree()
    actions = [n for n in root.iter("node") if n.get("class") == "android.widget.Button"
               and n.get("text") in {"Show", "แสดง"}]
    assert len(actions) == 1, "Localized password visibility action not found"
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", actions[0].get("bounds", "")))
    densities = re.findall(r"(?:Physical|Override) density:\s*(\d+)",
                           adb("shell", "wm", "density").decode())
    assert densities
    scale = int(densities[-1]) / 160
    assert min(x2 - x1, y2 - y1) / scale >= 43, "Password action is smaller than 44 dp"
    tap(actions[0].get("text"))
    node = find("auth-password-editor", contains=True)
    assert node.get("password") == "false", "Show action did not reveal the password"
    # MAUI's accessibility delegate prefixes the editable value with its field label.
    assert node.get("text", "").endswith("Native password sample"), "Visibility toggle changed the password"
    capture("auth-inputs-visible-password")
    back()
    assert_signed_out()
    tap("auth-signup", contains=True)
    assert "Native password sample" not in find("auth-password-editor", contains=True).get("text", ""), \
        "Password survived a stage exit"
    assert find("auth-password-editor", contains=True).get("password") == "true", \
        "A new password stage must restore masking"
    back()
    assert_signed_out()
    (OUT / "auth-inputs-results.json").write_text(json.dumps({
        "passed": True, "package": APP_PACKAGE,
        "flows": ["native password editor", "masked password", "localized visibility action",
                  "44 dp action", "text preservation", "secret cleared on stage exit"],
        "excluded": ["real autofill service", "iOS"],
    }, indent=2))


def auth_phone():
    """Exercise purpose-bound development OTP using only the server-returned hint."""
    (OUT / "auth-phone-results.json").unlink(missing_ok=True)
    logout()
    phone = "+668" + str(uuid.uuid4().int % 100000000).zfill(8)
    tap("auth-signup", contains=True)
    tap("auth-phone-tab", contains=True)
    enter_field("auth-phone-editor", phone)
    tap("auth-send-code", contains=True)
    hint = find("auth-development-code", timeout=90, contains=True)
    code = re.search(r"\b([0-9]{6})\b", hint.get("text", ""))
    assert code, "Development OTP must come from the API banner"
    otp = code.group(1)
    capture("auth-phone-challenge")
    find("auth-resend", timeout=90, contains=True)
    wrong = "000000" if otp != "000000" else "111111"
    enter_field("auth-otp-editor", wrong)
    tap("auth-verify", contains=True)
    labels = {n.get("name"): n.findtext("value") for n in ET.parse(
        ROOT / "src/mobile/Cozy.User.App/Features/Authentication/AuthStrings.th.resx").findall("data")}
    find(labels["auth.error.otp.invalid"], contains=True)
    capture("auth-phone-invalid-code")
    enter_field("auth-otp-editor", otp, replace=True)
    tap("auth-verify", contains=True)
    complete_profile_preferences()
    find("สร้างโพสต์", timeout=30)
    logout()
    enter_field("auth-identifier-editor", phone)
    tap("auth-continue", contains=True)
    # The signup/login cooldown is cross-purpose; wait for the real server limit.
    root, _ = tree()
    if not any("auth-otp-editor" in n.get("resource-id", "") for n in root.iter("node")):
        time.sleep(61)
        tap("auth-continue", contains=True)
    hint = find("auth-development-code", timeout=90, contains=True)
    code = re.search(r"\b([0-9]{6})\b", hint.get("text", ""))
    assert code
    enter_field("auth-otp-editor", code.group(1))
    tap("auth-verify", contains=True)
    find("สร้างโพสต์", timeout=30)
    capture("auth-phone-login")
    (OUT / "auth-phone-results.json").write_text(json.dumps({
        "passed": True, "package": APP_PACKAGE,
        "flows": ["phone signup", "server-provided development hint", "resend control",
                  "wrong OTP", "phone verification", "existing phone login"],
        "excluded": ["real SMS", "iOS"],
    }, indent=2))


def profile_preferences():
    """Real email onboarding, complete restore, then native profile editing."""
    (OUT / "profile-preferences-results.json").unlink(missing_ok=True)
    auth()
    tap("ฉัน")
    tap("บัญชีของฉัน")
    profile_scroll_to("profile-edit")
    tap("profile-edit", contains=True)
    find("profile-name-editor", timeout=90, contains=True)
    name = "Native Edit " + uuid.uuid4().hex[:8]
    enter_field("profile-name-editor", name, replace=True)
    profile_scroll_to("profile-bio")
    enter_field("profile-bio", "Edited with real native controls", replace=True)
    profile_scroll_to("profile-save")
    tap("profile-save", contains=True)
    find(name, timeout=90, contains=True)
    find("Edited with real native controls", contains=True)
    capture("profile-preferences-edited")
    (OUT / "profile-preferences-results.json").write_text(json.dumps({
        "passed": True, "package": APP_PACKAGE,
        "flows": ["real email signup", "guarded profile completion", "native DOB",
                  "null DOB cannot bypass onboarding",
                  "Thai Buddhist display", "real genre selection", "under-20 signup",
                  "complete session restore", "logout/login", "native editing"],
        "excluded": ["real SMS", "iOS", "chat", "private/public image publication"],
    }, indent=2))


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
    tap("ค้นหา")
    tap("โพสต์ที่บันทึก")
    capture("feed-saved")
    tap("หน้าแรก")
    tap("การแจ้งเตือน")
    capture("feed-notifications")
    back()
    (OUT / "feed-results.json").write_text(json.dumps({"passed": True,
        "flows": ["signed-in feed", "like", "save", "comments", "native composer", "saved feed", "notifications"],
        "excluded": ["live settlement", "iOS", "pixel parity"]}, indent=2))


def feed_layout(text_card=False):
    """Measure the compact header and floating navigation from the archived feed.css."""
    from PIL import Image

    (OUT / "feed-layout-results.json").unlink(missing_ok=True)
    root, _ = tree()
    labels = {n.get("name"): n.findtext("value") for n in ET.parse(
        ROOT / "src/mobile/Cozy.User.App/Features/Feed/FeedStrings.resx").findall("data")}

    def bounds(node):
        return tuple(map(int, re.findall(r"\d+", node.get("bounds", ""))))

    scrolls = [bounds(n) for n in root.iter("node")
               if n.get("class") == "androidx.recyclerview.widget.RecyclerView"]
    assert scrolls, "Native feed viewport not found"
    viewport = min(scrolls, key=lambda b: (b[2] - b[0]) * (b[3] - b[1]))
    compose = bounds(find("สร้างโพสต์"))
    navigation = bounds(find("หน้าแรก"))
    densities = re.findall(r"(?:Physical|Override) density:\s*(\d+)",
                           adb("shell", "wm", "density").decode())
    assert densities, "Android display density not found"
    scale = int(densities[-1]) / 160
    actual = {
        "compose_left": (compose[0] - viewport[0]) / scale,
        "compose_center_y": ((compose[1] + compose[3]) / 2 - viewport[1]) / scale,
        "compose_width": (compose[2] - compose[0]) / scale,
        "compose_height": (compose[3] - compose[1]) / scale,
    }
    expected = {"compose_left": 18, "compose_center_y": 33,
                "compose_width": 39, "compose_height": 40}
    if text_card:
        assert not any("ImageView" in n.get("class", "") for n in root.iter("node")), \
            "Text-card layout requires a Feed without media or avatar images"
        actions = [n for n in root.iter("node")
                   if n.get("content-desc") in {labels["Save"], labels["Unsave"]}]
        assert actions, "Native post actions not found"
        more = bounds(find(labels["More"]))
        actual["text_actions_gap"] = (bounds(actions[0])[1] - more[3]) / scale
        expected["text_actions_gap"] = 14
    tolerance = 1 / scale + .1
    errors = [f"{key}: expected {expected[key]} dp, got {value:.3f} dp"
              for key, value in actual.items() if abs(value - expected[key]) > tolerance]
    if viewport[3] <= navigation[3]:
        errors.append("Feed viewport stops above the floating navigation instead of continuing behind it")
    capture("feed-layout")
    footer = bounds(find(labels["CaughtUp"]))
    with Image.open(OUT / "feed-layout.png") as screenshot:
        rgb = screenshot.convert("RGB")
        colors = rgb.crop(footer).getcolors(
            maxcolors=(footer[2] - footer[0]) * (footer[3] - footer[1])) or []
        if not any(color == (119, 113, 126) for _, color in colors):
            errors.append("Caught-up footer does not use the archived muted #77717e text color")
        if text_card:
            separator = rgb.crop((viewport[0], more[3], viewport[2], footer[1]))
            pixels = separator.load()
            if not any(sum(pixels[x, y] == (34, 34, 35) for x in range(separator.width))
                       >= separator.width - 2 for y in range(separator.height)):
                errors.append("Post separator does not span the Feed with archived #ffffff12 color")
    (OUT / "feed-layout-results.json").write_text(json.dumps({
        "passed": not errors, "expected": expected, "actual": actual,
        "viewport": viewport, "navigation": navigation, "errors": errors,
        "reference": "legacy-ui-reference/feed/feed.css: compact-feed overrides",
        "excluded": ["full-screen pixel identity", "iOS"],
    }, indent=2))
    assert not errors, "\n".join(errors)


def draft_recovery():
    expected = "Native MAUI upload and durable draft verification"
    find(expected)
    try:
        adb("shell", "svc", "wifi", "disable")
        adb("shell", "svc", "data", "disable")
        tap("โพสต์ลงฟีด")
        time.sleep(3)
        capture("draft-publish-offline")
        adb("shell", "am", "force-stop", APP_PACKAGE)
        launch_app()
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
    parser.add_argument("--flow", choices=["snapshot", "feed", "feed-layout", "feed-text-layout", "draft", "auth", "auth-inputs", "auth-phone", "auth-lifecycle", "profile-preferences", "social"], default="snapshot")
    parser.add_argument("--name", default="current")
    parser.add_argument("--tap")
    args = parser.parse_args()
    if args.tap:
        tap(args.tap, contains=True)
    if args.flow == "feed":
        feed()
    elif args.flow in {"feed-layout", "feed-text-layout"}:
        feed_layout(text_card=args.flow == "feed-text-layout")
    elif args.flow == "draft":
        draft_recovery()
    elif args.flow == "auth":
        auth()
    elif args.flow == "auth-inputs":
        auth_inputs()
    elif args.flow == "auth-phone":
        auth_phone()
    elif args.flow == "auth-lifecycle":
        auth_lifecycle()
    elif args.flow == "profile-preferences":
        profile_preferences()
    elif args.flow == "social":
        launch_app()
        tap("สังคม", contains=True)
        find("SocialChatTab", timeout=45, contains=True)
        find("การจอง")
        capture("social-chat-home")
        tap("SocialFriendsTab", contains=True)
        capture("social-friends")
        tap("SocialPartyTab", contains=True)
        capture("social-party")
        tap("SocialCreateParty", contains=True)
        find(social_text("social.create_night"))
        capture("social-create-party")
    else:
        print(json.dumps(capture(args.name), ensure_ascii=False, indent=2))
