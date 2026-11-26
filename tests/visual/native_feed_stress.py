"""Local-fixture-only 1,000-post native feed scrolling probe.

Seeds uniquely marked text records, scrolls through UIAutomator/ADB, and deletes only
those records in finally. Requires psycopg and the local fixture config; never targets production.
Uses the test account from native_mobile's picker/draft verification. Image-heavy stress is separate.
"""
import json
import argparse
import re
import time
import uuid
import psycopg
import native_mobile as device

config = json.loads((device.ROOT / ".temp/native-migration/api/appsettings.Development.json").read_text(encoding="utf-8-sig"))
values = dict(part.strip().split("=", 1) for part in config["ConnectionStrings"]["Cozy"].split(";") if "=" in part)
assert values["Host"] in ("127.0.0.1", "localhost")
assert values["Database"] == "venue_booking_migration_probe", "This runner only supports the disposable local fixture"
prefix = "Native scroll " + uuid.uuid4().hex + " "
parser = argparse.ArgumentParser()
parser.add_argument("--swipes", type=int, default=300)
args = parser.parse_args()

with psycopg.connect(host=values["Host"], port=values["Port"], dbname=values["Database"],
                     user=values["Username"], password=values.get("Password"), autocommit=True) as db:
    source = db.execute("select id, author_user_id from posts where text=%s order by created_at desc limit 1",
                        ("Native MAUI upload and durable draft verification",)).fetchone()
    assert source, "Run the native image upload verification first"
    try:
        db.execute("""insert into posts (id,author_user_id,text,visibility,status,version,like_count,created_at,published_at)
            select gen_random_uuid(),%s,%s||n,0,0,0,0,now()-n*interval '1 millisecond',now()-n*interval '1 millisecond'
            from generate_series(1,1000) n""", (source[1], prefix))
        device.adb("shell", "am", "force-stop", "com.cozy.user")
        device.adb("shell", "am", "start", "-n", "com.cozy.user/crc64e51035900ed7e27b.MainActivity")
        device.find(prefix, contains=True, timeout=30)
        (device.OUT / "stress-before.txt").write_bytes(device.adb("shell", "dumpsys", "meminfo", "com.cozy.user"))
        highest = 0
        max_nodes = 0
        samples = []
        reached_end = False
        for step in range(args.swipes):
            device.adb("shell", "input", "swipe", "540", "2060", "540", "360", "55")
            time.sleep(.12)
            if step % 10 == 0:
                root, _ = device.tree()
                nodes = list(root.iter("node"))
                max_nodes = max(max_nodes, len(nodes))
                numbers = [int(m[1]) for n in nodes if (m := re.search(re.escape(prefix) + r"(\d+)", n.get("text", "")))]
                highest = max([highest, *numbers])
                samples.append({"swipes": step + 1, "highestPost": highest, "accessibleNodes": len(nodes)})
                print(samples[-1], flush=True)
                reached_end = highest >= 995 or (highest > 900 and any(
                    "Native MAUI upload and durable draft verification" in n.get("text", "") for n in nodes))
                if reached_end:
                    break
            if step == 299:
                (device.OUT / "stress-after-300.txt").write_bytes(device.adb("shell", "dumpsys", "meminfo", "com.cozy.user"))
        device.capture("feed-stress-end")
        (device.OUT / "stress-after.txt").write_bytes(device.adb("shell", "dumpsys", "meminfo", "com.cozy.user"))
        (device.OUT / "stress-results.json").write_text(json.dumps({"dataset": 1000, "highestObserved": highest,
            "maximumAccessibleNodes": max_nodes, "samples": samples,
            "completeTraversal": reached_end}, indent=2))
    finally:
        db.execute("delete from post_media where post_id in (select id from posts where text like %s)", (prefix + "%",))
        db.execute("delete from posts where text like %s", (prefix + "%",))
        device.adb("shell", "am", "force-stop", "com.cozy.user")
        device.adb("shell", "am", "start", "-n", "com.cozy.user/crc64e51035900ed7e27b.MainActivity")
