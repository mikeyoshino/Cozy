"""Historical browser comparison for the pre-migration mobile UI.
Native device checks are moving to tests/visual/native_mobile.py.

Compare shared UI against the owner's local interactive mock in Chromium.

python tests/visual/booking_mobile.py --mock PATH --out TEMP_DIRECTORY [--reference-night-options A04_RESPONSE_JSON]
Requires Python 3.10+, playwright, Pillow and a Playwright Chromium installation.
Writes paired PNGs and JSON. Exit 1 denotes a shared-element mismatch.
"""

import argparse
import hashlib
import json
import tempfile
import xml.etree.ElementTree as ET
from io import BytesIO
from pathlib import Path

from PIL import Image, ImageChops
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / "src/mobile/Cozy.User.App"
LEGACY = ROOT / "docs/features/mobile-native-migration/legacy-ui-reference"
SCENES = ("venue", "tables", "tickets", "deals", "review", "pass", "history")
OPTION_SCENES = ("tables", "tickets", "deals")


def fixture(model, scene):
    night = model["dates"][0]
    dates = [
        {
            "id": d["id"],
            "day": d["label"],
            "shortDate": d["short"],
            "selected": i == 0,
            "availability": "Open",
        }
        for i, d in enumerate(model["dates"])
    ]
    acts = [{"name": a[1], "info": a[2], "time": a[3], "duration": a[4]} for a in night["artists"]]
    tables, floor = (
        [],
        [{"kind": "stage", "label": "MAIN STAGE", "x": 125, "y": 45, "width": 260, "height": 64}],
    )
    for i, table in enumerate(model["tables"]):
        code, seats = table["id"], table["seats"]
        tables.append(
            {
                "id": code,
                "code": code,
                "capacity": seats,
                "zone": "Main floor",
                "eligible": seats >= 4 and code not in {"T02", "T05", "T10"},
                "selected": False,
            }
        )
        # Supported editor object sizes and valid canvas coordinates (FloorPlanDetails).
        # The prototype arranges the same seats in a CSS grid without authored coordinates.
        floor.append(
            {
                "tableId": code,
                "kind": "sofa" if seats == 6 else "rect",
                "label": code,
                "x": 55 + (i % 4) * 132,
                "y": 150 + (i // 4) * 92,
                "width": 100 if seats == 6 else 76,
                "height": 64,
            }
        )
    floor.extend(
        [
            {"kind": "bar", "label": "BAR", "x": 55, "y": 415, "width": 160, "height": 64},
            {"kind": "entry", "label": "ENTRY", "x": 420, "y": 420, "width": 130, "height": 35},
        ]
    )
    money = {
        "currency": "THB",
        "basis": "MinimumSpend",
        "basisAmount": 2000,
        "deposit": 600,
        "fee": 0,
        "payNow": 600,
        "venueBalance": 1400,
    }
    deals = []
    for d in model["deals"]:
        deals.append(
            {
                "id": d["id"],
                "name": d["name"],
                "terms": d["subtitle"],
                "inclusions": [d["includes"]],
                "deadline": "20:30" if d["id"] == "early" else "21:00",
                "maxPartySize": 4,
                "eligible": True,
                "useFrom": "18:00",
                "useUntil": "02:00",
                "saleUntil": "20:30",
                "remaining": 2,
                "money": dict(
                    money,
                    basis="MinimumSpend" if d["id"] == "early" else "FixedPackage",
                    basisAmount=d["minimum"],
                    deposit=d["deposit"],
                    payNow=d["deposit"],
                    venueBalance=d["remaining"],
                ),
            }
        )
    tiers = [
        {
            "id": t["id"],
            "name": t["name"],
            "price": f"฿{t['price']}",
            "zone": t["description"],
            "limit": t["max"],
            "maxPerBooking": t["max"],
            "capacityRemaining": t["max"],
            "quantity": 0,
        }
        for t in model["ticketTypes"]
    ]
    data = {
        "page": "booking" if scene in {"tables", "tickets", "deals"} else scene,
        "venue": "MOON Bar",
        "address": "Thonglor Soi 10, Bangkok · 0.3 km away",
        "venueType": "Listening bar",
        "hours": "18:00 – 02:00",
        "saved": False,
        "dates": dates,
        "date": night["full"],
        "dateLabel": night["full"],
        "acts": acts,
        "party": 4,
        "partyLimit": 6,
        "floor": floor,
        "tables": tables,
        "kind": {"tickets": "Tickets", "deals": "Deal"}.get(scene, "Table"),
        "events": [{"id": "night", "title": night["event"], "starts": night["short"] + " · First set 20:30"}],
        "selectedEvent": "night",
        "tiers": tiers,
        "deals": deals,
        "review": False,
    }
    if scene == "venue":
        data["price"] = {"kind": "Tickets", "amount": 500, "currency": "THB"}
    if scene in {"review", "pass", "history"}:
        data.update(
            id="booking",
            title="Reserved table T01",
            table="T01",
            arrival="20:30",
            guests=4,
            partyName="Alex",
            reference="COZY-TEST-1001",
            paid=600,
            money=money,
            price=600,
            remainingMs=600000,
            enabled=True,
            agreed=True,
            policy=1,
            terms="Arrive at your selected time.",
            lines=[],
            codes=[{"label": "Group admission", "code": "TEST", "img": model["qr"]}]
            if scene == "pass"
            else [],
        )
    if scene == "history":
        data.update(
            mode="online",
            backdrop=dict(data, balance="฿1,400"),
            rows=[
                {
                    "id": "booking",
                    "venue": data["venue"],
                    "title": data["title"],
                    "date": data["date"],
                    "tableCode": data["table"],
                    "guests": 4,
                    "amount": "฿600",
                    "reference": data["reference"],
                    "state": "Confirmed",
                }
            ],
        )
    return data


REFERENCE_SCENE = """scene => {
  closeModal();
  Object.assign(state, {screen: ({tables:'booking',tickets:'booking',deals:'booking',pass:'confirmation',history:'confirmation'})[scene] || scene,
    tab: scene==='tickets'?'tickets':scene==='deals'?'deals':'tables',date:'24',guests:4,deal:null,
    table:['review','pass','history'].includes(scene)?'T01':null,contact:'Alex',consent:true,arrival:'20:30',
    quantities:{standing:0,front:0}});
  const b={...totals(),name:'Alex',reference:'COZY-TEST-1001',date:day().full,arrival:'20:30'};
  state.confirmed=b; state.bookings=[b]; render(); if(scene==='history') bookingsModal();
}"""

STYLE = (
    "display",
    "color",
    "backgroundColor",
    "borderColor",
    "borderWidth",
    "borderRadius",
    "fontFamily",
    "fontSize",
    "fontWeight",
    "padding",
    "margin",
    "opacity",
    "outlineStyle",
    "outlineWidth",
    "columnGap",
    "rowGap",
    "letterSpacing",
    "lineHeight",
    "boxShadow",
)
BOX = ("x", "y", "w", "h")
STATIC_PIXELS = {
    "venue": [".hero", ".venue-info h1", ".date.active", ".artist-name"],
    "tables": [".topbar .round", ".steps", ".guest .counter", ".tabs"],
    "tickets": [".topbar .round", ".ticket-event h2", ".ticket-option h3", ".ticket-option .counter"],
    "deals": [".topbar .round", ".deal-top h2", ".guest .counter"],
    "review": [".topbar .round", ".mini-photo", ".booking-head h1", ".steps"],
    "pass": [".success-icon", ".success h1", ".pass-top h2"],
    "history": [".grip", ".modal h2", ".modal .round"],
}
# A published floor carries absolute object geometry; the prototype uses a static CSS grid.
# These styles determine the layout method rather than painted colors or local control styling.
AUTHORED_GEOMETRY = {(".floor", "padding"), (".stage", "margin"), (".stage", "display")}


def checks(scene):
    all_box = lambda selectors: [(s, BOX) for s in selectors]
    found = (
        [(".sticky", BOX), (".sticky .primary", BOX)]
        if scene in {"venue", "tables", "deals", "tickets", "review"}
        else []
    )
    if scene in {"tables", "deals", "tickets", "review", "pass"}:
        found += all_box([".topbar", ".topbar .round", ".topbar .icon"])
    if scene == "review":
        found += all_box([".booking-head", ".booking-head h1", ".steps", ".steps b"])
    if scene == "venue":
        found += all_box([".dates", ".date", ".date.active"])
    if scene in OPTION_SCENES:
        found += all_box([".booking-head", ".steps", ".steps b", ".booking-controls", ".tabs", ".tabs .active"])
    if scene in {"tables", "deals"}:
        found += all_box([".guest", ".guest .counter"])
    if scene == "venue":
        found += all_box(
            [
                ".hero",
                ".hero .back",
                ".hero .bookmark",
                ".hero .bookmark .icon",
                ".venue-info h1",
                ".venue-meta",
                ".venue-tags",
                ".divider",
                ".section-title",
                ".artist",
                ".artist-art",
                ".artist-name",
            ]
        )
    if scene == "tables":
        found += all_box([".floor", ".legend"])
        found += [(".table", ()), (".table small", ()), (".table.unavailable", ()), (".stage", ())]
    if scene == "tickets":
        found += all_box(
            [
                ".ticket-event",
                ".ticket-event h2",
                ".ticket-option",
                ".ticket-option h3",
                ".ticket-option .counter",
            ]
        )
    if scene == "deals":
        found += all_box([".deal-top", ".deal-top h2"])
        # Product conditions/availability legitimately wrap over different numbers of lines.
        found += [
            (".deal", ("x", "y", "w")),
            (".deal-body", ("x", "y", "w")),
            (".deal-body .secondary", ("x", "w", "h")),
            (".deal-body .helper", ("x", "w")),
        ]
    if scene == "review":
        found += all_box(
            [
                ".review-card",
                ".review-header",
                ".mini-photo",
                ".review-body",
                ".summary-grid",
                ".amount-lines",
            ]
        )
    if scene == "pass":
        found += all_box(
            [
                ".success-icon",
                ".success-icon .icon",
                ".success h1",
                ".pass-top",
                ".pass-top h2",
                ".summary-grid",
            ]
        )
        # The mock has a demo disclaimer where the live pass presents its verifiable codes.
        found += [
            (".pass", ("x", "y", "w")),
            (".pass-body", ("x", "y", "w")),
            (".pass-body > .amount-line", BOX),
        ]
    if scene == "history":
        found += [
            (".modal", ("x", "w")),
            (".modal .round", ("x", "w", "h")),
            (".grip", ("x", "w", "h")),
            (".modal h2", ("x", "w", "h")),
            (".saved-item", ("x", "w")),
        ]
    return found


def pixel_comparison(mock_image, app_image, mock_rect, app_rect, app_offset):
    def crop(image, rect, offset):
        x, y = round(rect["x"]), round(rect["y"] + offset)
        w, h = round(rect["w"]), round(rect["h"])
        if x < 0 or y < 0 or x + w > image.width or y + h > image.height:
            raise ValueError(f"Static comparison region outside visible viewport: {rect}")
        return image.crop((x, y, x + w, y + h))

    left, right = crop(mock_image, mock_rect, 0), crop(app_image, app_rect, app_offset)
    if left.size != right.size:
        return {"mockSize": left.size, "appSize": right.size, "differentPixels": None}
    difference = ImageChops.difference(left, right)
    # L conversion can round tiny channel changes down; take the maximum channel instead.
    red, green, blue = difference.split()
    changed = ImageChops.lighter(ImageChops.lighter(red, green), blue).histogram()
    return {"size": left.size, "differentPixels": sum(changed[1:])}


def floor_geometry(reference, live, objects):
    """Keep the exact same-ID original comparison and the independent authored-layout check."""
    inspect = """()=>{const f=document.querySelector('.floor'), b=f.getBoundingClientRect();
        const elements=[...f.querySelectorAll('.table')].map(el=>[el.dataset.table ?? el.dataset.value,el]);
        elements.push(['stage',f.querySelector('.stage')],['bar',f.querySelector('.floor-bar,.furniture.bar')],
                      ['entry',f.querySelector('.floor-bar span,.furniture.entry')]);
        return {width:f.clientWidth,height:f.clientHeight,minWidth:parseFloat(getComputedStyle(f.querySelector('.table')).minWidth)||0,
          nodes:Object.fromEntries(elements.map(([key,el])=>{const r=el.getBoundingClientRect();
            return [key,{x:r.x-b.x-f.clientLeft,y:r.y-b.y-f.clientTop,w:r.width,h:r.height}];}))};}"""
    original, actual = reference.evaluate(inspect), live.evaluate(inspect)
    canvas_width = 900
    canvas_height = 610
    measurements = {}
    for authored in objects:
        key = authored.get("tableId", authored["kind"])
        if key not in original["nodes"]:
            continue
        left, right = original["nodes"][key], actual["nodes"][key]
        min_width = actual["minWidth"] if "tableId" in authored else 0
        width = max(min_width, authored["width"] * actual["width"] / canvas_width)
        height = authored["height"] * actual["height"] / canvas_height
        center_x = (authored["x"] + authored["width"] / 2) * actual["width"] / canvas_width
        center_y = (authored["y"] + authored["height"] / 2) * actual["height"] / canvas_height
        projected = {"x": center_x - width / 2, "y": center_y - height / 2, "w": width, "h": height}
        measurements[key] = {
            "authored": authored,
            "mock": left,
            "app": right,
            "deltaToMock": {k: right[k] - left[k] for k in BOX},
            "deltaToProjection": {k: right[k] - projected[k] for k in BOX},
        }
    return measurements


MEASURE = """({sels,keys,inset})=>Object.fromEntries(sels.map(s=>{
 const el=document.querySelector(s); if (!el) return [s,null];
 const r=el.getBoundingClientRect(), style=getComputedStyle(el);
 const use=el.matches('svg') && el.querySelector('use');
 const symbol=use && document.querySelector(use.getAttribute('href'));
 return [s,{x:r.x,y:r.y-inset,w:r.width,h:r.height,...Object.fromEntries(keys.map(k=>[k,style[k]])),
 icon:symbol ? Array.from(symbol.children).map(n=>[n.tagName,...Array.from(n.attributes).map(a=>[a.name,a.value])]) : null}];
}))"""


def reference_floor(path, expected_codes):
    """Load public BookingOptions with immutable IDs and match fixture seats by their public code."""
    body = json.loads(path.read_text(encoding="utf-8-sig"))
    options = body.get("data", body)
    codes = {t["tableId"]: t["code"] for t in options["tables"]}
    objects = []
    for o in options["floorObjects"]:
        obj = {key: o[key] for key in ("kind", "label", "x", "y", "width", "height")}
        if o.get("tableId"):
            obj["tableId"] = codes[o["tableId"]]
        objects.append(obj)
    actual_codes = [o["tableId"] for o in objects if "tableId" in o]
    if sorted(actual_codes) != sorted(expected_codes):
        raise ValueError("Reference night must contain precisely T01 through T12, each once")
    return objects


def resource_labels(filename):
    return {
        e.attrib["name"]: e.findtext("value")
        for e in ET.parse(APP / "Features/Bookings" / filename).findall("data")
    }


def check_booking_flow(live, model):
    """Exercise the localized bridge, uploaded venue cover and selected second night."""
    thai = resource_labels("NightStrings.th.resx")
    cover = "https://venue.test/cover.svg"
    live.route(
        cover,
        lambda route: route.fulfill(
            content_type="image/svg+xml",
            body='<svg xmlns="http://www.w3.org/2000/svg" width="160" height="80">'
                 '<rect width="100%" height="100%" fill="lime"/></svg>',
        ),
    )
    errors = []

    def check(label, actual, expected):
        if actual != expected:
            errors.append([label, "bookingFlow", expected, actual])

    second = model["dates"][1]
    for scene in ("venue", *OPTION_SCENES):
        screen = fixture(model, scene)
        for d in screen["dates"]:
            d["selected"] = d["id"] == second["id"]
        screen.update(date=second["id"], dateLabel=second["full"], cover=cover)
        # Omit locale to check the bundle's default even in our English-language browser.
        live.evaluate("data=>window.cozyBooking.render(data)", {"labels": thai, "screen": screen})
        check(scene + " default locale", live.locator("html").get_attribute("lang"), "th-TH")
        if scene == "venue":
            check("venue date choices", live.locator('[data-act="date"]').count(), len(screen["dates"]))
            pressed = live.locator('.date[aria-pressed="true"]')
            check("venue selected night", pressed.evaluate_all("nodes => nodes.map(n => n.dataset.value)"),
                  [second["id"]])
            check("venue booking action", live.locator('[data-act="book"]').inner_text(), thai["BookNight"])
            live.evaluate("async url=>{const img=new Image(); img.src=url; await img.decode()}", cover)
            # A bright green test image makes the uploaded cover distinguishable from the packaged fallback.
            hero = live.locator(".hero").screenshot()
            with Image.open(BytesIO(hero)) as banner:
                red, green, blue = banner.convert("RGB").getpixel((banner.width // 2, banner.height // 2))
            check("venue cover painted", green > max(red, blue), True)
        else:
            check(scene + " date controls", live.locator('.dates, [data-act="date"], [data-act="append"]').count(), 0)
            subtitle = live.locator(".topbar small").inner_text()
            check(scene + " venue and night", screen["venue"] in subtitle and screen["dateLabel"] in subtitle, True)
            check(scene + " localized tabs", live.get_by_role("tab").all_text_contents(),
                  [thai["Table"], thai["Tickets"], thai["Deal"] + str(len(screen["deals"]))])
            check(scene + " promotional elements", live.locator(".booking-head h1, .booking-head > p").count(), 0)
            if scene == "tables":
                check("table map promotional heading", live.locator(".pad > .row .section-title").count(), 0)
            if scene in ("tables", "tickets"):
                stable = live.evaluate("""({screen,labels}) => {
                    const scroll = document.querySelector('.scroll');
                    const panel = document.querySelector('.floor, .ticket-event');
                    const counter = document.querySelector('.counter strong');
                    const button = counter.nextElementSibling;
                    const list = document.querySelector('.table-list');
                    if (list) list.open = true;
                    button.focus({preventScroll:true});
                    scroll.scrollTop = 90;
                    const offset = scroll.scrollTop;
                    if (list) screen.party++;
                    else screen.tiers[0].quantity++;
                    window.cozyBooking.render({screen, labels});
                    return scroll.isConnected && scroll.scrollTop === offset && panel.isConnected
                        && counter.isConnected && document.activeElement === button
                        && (!list || list.open) && Number(counter.textContent) ===
                            (list ? screen.party : screen.tiers[0].quantity);
                }""", {"screen": screen, "labels": thai})
                check(scene + " inline counter, focus and scroll", stable, True)
    return errors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mock", type=Path, default=Path.home() / "Downloads/cozy-booking-flow.html")
    parser.add_argument(
        "--out", type=Path, default=Path(tempfile.gettempdir()) / "cozy-booking-visual-comparison"
    )
    parser.add_argument(
        "--reference-night-options",
        type=Path,
        help="Public BookingOptions JSON for the night authored to match the mock. "
        "Adds a 1 CSS px location/size gate for all 12 tables, stage, bar and entry.",
    )
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    labels = resource_labels("NightStrings.resx")
    report = {}
    with sync_playwright() as pw:
        browser = pw.chromium.launch()
        ctx = browser.new_context(
            viewport={"width": 411, "height": 914},
            device_scale_factor=1,
            locale="en-US",
            reduced_motion="reduce",
        )
        ref, live = ctx.new_page(), ctx.new_page()
        reference = args.mock.resolve().as_uri()
        original = args.mock.read_text(encoding="utf-8")
        marker = "\nrender();\n})();"
        if original.count(marker) != 1:
            raise ValueError("Unexpected mock script entry point")
        # Test-only bridge into the mock's private closure. Preserve all original DOM, styles and rendering functions.
        instrumented = original.replace(
            marker,
            "\nwindow.mockModel={dates,tables,deals,ticketTypes};\nwindow.showMock="
            + REFERENCE_SCENE
            + ";"
            + marker,
        )
        ref.route(
            reference, lambda route: route.fulfill(content_type="text/html; charset=utf-8", body=instrumented)
        )
        ref.goto(reference)
        ref.evaluate("document.fonts.ready")
        model = ref.evaluate("window.mockModel")
        published = (
            reference_floor(args.reference_night_options, [t["id"] for t in model["tables"]])
            if args.reference_night_options
            else None
        )
        # The pass mock has no QR. Preserve the real renderer's code area without embedding a live booking code.
        model["qr"] = (
            "data:image/svg+xml," + "%3Csvg xmlns='http://www.w3.org/2000/svg' width='200' height='200'/%3E"
        )
        reference_view = ref.locator(".view").bounding_box()
        inset = int(reference_view["y"])
        # Both device surfaces use the requested viewport. Derive their safe content boxes separately.
        target = (LEGACY / "booking/index.html").resolve().as_uri()
        live.goto(target)
        live.wait_for_function("typeof window.cozyBooking?.render === 'function'")
        for scene in SCENES:
            ref.evaluate("scene=>window.showMock(scene)", scene)
            screen = fixture(model, scene)
            if published is not None:
                screen["floor"] = published
            live.evaluate(
                "data=>window.cozyBooking.render(data)",
                {"labels": labels, "locale": "en-US", "screen": screen},
            )
            for page in [ref, live]:
                page.evaluate("document.fonts.ready")
                page.evaluate("()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))")
            a, b = (args.out / f"{scene}-{kind}.png" for kind in ["mock", "app"])
            ref.screenshot(path=a, clip={"x": 0, "y": inset, "width": 411, "height": 914 - inset})
            live.screenshot(path=b, clip={"x": 0, "y": inset, "width": 411, "height": 914 - inset})
            im1, im2 = Image.open(a).convert("RGB"), Image.open(b).convert("RGB")
            diff = ImageChops.difference(im1, im2)
            pair = Image.new("RGB", (im1.width * 3, im1.height))
            for i, im in enumerate([im1, im2, diff]):
                pair.paste(im, (i * im.width, 0))
            pair.save(args.out / f"{scene}-comparison.png")
            # Preserve the original screenshots above. Reflow the comparison copy after
            # deleting superseded controls so remaining text paints at the same subpixel origin.
            if scene in OPTION_SCENES:
                ref.evaluate("""() => {
                    document.querySelectorAll('.booking-head > h1, .booking-head > p, .booking-controls .dates')
                        .forEach(el => el.remove());
                    document.querySelector('.pad > .row > .section-title')?.parentElement.remove();
                    document.querySelector('.steps').style.marginTop = '0';
                    const controls = document.querySelector('.booking-controls');
                    if (controls.firstElementChild) controls.querySelector('.guest').style.marginTop = '0';
                    else controls.style.display = 'none';
                }""")
                crop = {"x": 0, "y": inset, "width": 411, "height": 914 - inset}
                im1 = Image.open(BytesIO(ref.screenshot(clip=crop))).convert("RGB")
            selectors = checks(scene)
            common = {"sels": [s for s, _ in selectors], "keys": STYLE}
            expected = ref.evaluate(MEASURE, dict(common, inset=inset))
            live_view = live.locator(".view").bounding_box()
            actual = live.evaluate(MEASURE, dict(common, inset=live_view["y"]))
            errors = []
            for s, fields in selectors:
                if expected[s] is None or actual[s] is None:
                    errors.append([s, "missing", expected[s] is not None, actual[s] is not None])
                    continue
                for field in (*fields, *STYLE, "icon"):
                    if scene == "tables" and (s, field) in AUTHORED_GEOMETRY:
                        continue
                    left, right = expected[s][field], actual[s][field]
                    if field == "y" and s.startswith(".sticky"):
                        left -= reference_view["height"]
                        right -= live_view["height"]
                    if left != right:
                        errors.append([s, field, left, right])
            if scene in OPTION_SCENES:
                rendered = live.locator(".view").inner_text().casefold()
                for phrase in ("make it your night", "pick a spot", "find your spot", "something extra"):
                    if phrase in rendered:
                        errors.append([phrase, "promotionalCopy", False, True])
            pixels = {}
            for selector in STATIC_PIXELS[scene]:
                region = pixel_comparison(
                    im1, im2, expected[selector], actual[selector], live_view["y"] - inset
                )
                pixels[selector] = region
                if region["differentPixels"] != 0:
                    errors.append([selector, "staticPixels", 0, region["differentPixels"]])
            if scene == "pass":
                paid = ".pass-body .summary-grid > :last-child strong"
                original_paid = ref.locator(paid).inner_text()
                live_paid = live.locator(paid).inner_text()
                if original_paid != live_paid:
                    errors.append([paid, "equalAmountText", original_paid, live_paid])
            report[scene] = {
                "mismatches": errors,
                "mock": expected,
                "app": actual,
                "mockView": reference_view,
                "appView": live_view,
                "staticPixels": pixels,
            }
            if scene == "tables":
                geometry = floor_geometry(ref, live, screen["floor"])
                report[scene]["floorGeometry"] = geometry
                # The two CSS percentage positions (center, translate) are each quantized
                # to Chromium's 1/64 CSS-pixel layout units.
                peak = max(abs(v) for table in geometry.values() for v in table["deltaToProjection"].values())
                if peak > 2 / 64:
                    errors.append([".table", "authoredGeometryError", 2 / 64, peak])
                matches = sum(
                    all(delta == 0 for delta in t["deltaToMock"].values()) for t in geometry.values()
                )
                budget_matches = sum(
                    all(abs(d) <= 1 for d in t["deltaToMock"].values()) for t in geometry.values()
                )
                if published is not None:
                    for key, table in geometry.items():
                        for axis, d in table["deltaToMock"].items():
                            if abs(d) > 1:
                                errors.append(
                                    [key, "publishedFloor." + axis, table["mock"][axis], table["app"][axis]]
                                )
                print(
                    f"Floor: {matches}/{len(geometry)} exact, {budget_matches}/{len(geometry)} within 1 CSS px "
                    f"of mock; max projection error {peak:.5f} CSS px"
                )
            print(f"{scene}: {len(errors)} measured differences")
        flow_errors = check_booking_flow(live, model)
        report["bookingFlow"] = {"mismatches": flow_errors}
        print(f"Thai booking flow: {len(flow_errors)} differences")
        browser.close()
    (args.out / "measurements.json").write_text(
        json.dumps(report, indent=2, ensure_ascii=False), encoding="utf8"
    )
    manifest = {
        "deviceCssPixels": [411, 914],
        "locale": "en-US",
        "referenceSha256": hashlib.sha256(args.mock.read_bytes()).hexdigest(),
        "publishedFloorSha256": hashlib.sha256(args.reference_night_options.read_bytes()).hexdigest()
        if published
        else None,
        "excludedFloorLayoutStyles": sorted(AUTHORED_GEOMETRY),
        "notes": [
            "Comparison images show original, live and raw absolute difference from left to right.",
            "Options measurements and pixel crops reflow the reference after removing the promotional rows, "
            "repeated date strip and their spacing. The saved original screenshots preserve the owner's mock.",
            "The bookingFlow checks use Thai labels with no bridge locale in an English browser and a synthetic uploaded cover.",
            (
                "The bundle is driven through its real render(data) bridge with English reference-night sample data. "
                "Supplying published options replaces floor geometry; it does not replace the comparison's names, inventory flags, or prices."
            ),
            "Raw screenshots include required differences such as real stock, consent, entitlements and production navigation.",
            "Fingerprint checks apply only to the named invariant crops, not the whole screenshot.",
        ],
    }
    (args.out / "fixture.json").write_text(json.dumps(manifest, indent=2), encoding="utf8")
    return int(any(r["mismatches"] for r in report.values()))


if __name__ == "__main__":
    raise SystemExit(main())
