"""Historical browser comparison for the pre-migration mobile UI.
Native device checks are moving to tests/visual/native_mobile.py.

Exercise tapping a cluster in the archived Radar UI with Playwright."""
from pathlib import Path

from playwright.sync_api import sync_playwright


RADAR = (Path(__file__).resolve().parents[2]
         / "docs/features/mobile-native-migration/legacy-ui-reference/radar/index.html")


def check(browser, native, offsets):
    page = browser.new_page(viewport={"width": 390, "height": 800})
    page.goto(RADAR.as_uri())
    # Offset the group from the user. Two venues share coordinates, and the outer
    # pair are far enough apart that a fixed zoom-to-5-km would clip the group.
    venues = [
        dict(id=f"v{i}", name=f"Venue {i}", latitude=0, longitude=east / 111.32,
             eastKm=east, southKm=0, distanceKm=east, venueArea="District", addressLine="Main St")
        for i, east in enumerate(offsets)
    ]
    snapshot = dict(nativeMap=native, nativeSymbols=native, tilesReady=native,
                    center=dict(latitude=0, longitude=0), venues=venues, genres=[],
                    radiusKm=30, maxRadius=30, schedule=[], previewText=dict(
                        distance="{0} km", explore="{0}", quiet="Quiet", source="Venue"))
    page.evaluate("""s => {
        window.CozyMapCamera = {move(...args) {window.cameraPositions.push(args);},
            markers() {}, beginPan() { return false; }};
        window.cameraPositions = [];
        send = () => {};
        window.radar.render(s);
    }""", snapshot)

    def check_labels(mode):
        page.wait_for_function("mode => document.querySelector('#map').dataset.labels === mode", arg=mode)
        assert page.locator("#pins button").evaluate_all("""pins => pins.length > 0 &&
            pins.every(pin => pin.getAttribute('aria-label') && !pin.textContent.trim())""")
        if not native:
            expected = [] if mode == "overview" else ["สุขุมวิท 55"]
            assert page.locator("#world text:visible").all_text_contents() == expected

    group = page.locator(f'.pin[data-count="{len(venues)}"]')
    group.wait_for(state="visible")
    check_labels("overview")
    group.click()
    page.wait_for_function("n => document.querySelectorAll('.pin:not([data-count])').length === n",
                           arg=len(venues))
    assert page.locator("#sheet").is_hidden()
    check_labels("roads")
    assert page.evaluate("zoom > 1 && state.radiusKm === 30")
    for pin in page.locator(".pin").all():
        assert pin.evaluate("""el => {
            const r = el.getBoundingClientRect();
            return r.left >= 0 && r.right <= innerWidth && r.top >= 0 && r.bottom <= innerHeight
                && el.contains(document.elementFromPoint(r.x+r.width/2, r.y+r.height/2));
        }""")
    # Opening a single venue and closing it preserves the fitted camera.
    camera = page.evaluate("({zoom,pan})")
    page.locator("#pin-v1").click()
    check_labels("venue")
    assert page.locator("#venue-title").inner_text() == "Venue 1"
    assert "Main St" in page.locator("#meta").inner_text()
    page.locator("#close-sheet").click()
    check_labels("roads")
    assert page.evaluate("({zoom,pan})") == camera
    page.mouse.move(195, 400)
    for _ in range(12):
        if group.count():
            break
        page.mouse.wheel(0, 300)
        page.evaluate("new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))")
    group.wait_for(state="attached")
    check_labels("overview")
    page.locator("#nearby").click()
    assert page.locator(".venue-option").count() == len(venues)
    # Sample the actual marker position on successive paints, including a live
    # snapshot while the sheet opens. A jump yields only the end position.
    positions = page.evaluate("""async () => {
        window.cameraPositions = [];
        document.querySelector('.venue-option').click();
        const positions = new Set();
        const end = performance.now() + 1000;
        let refreshed = false;
        while (performance.now() < end) {
            await new Promise(requestAnimationFrame);
            const pin = document.querySelector('.pin[aria-pressed="true"]');
            if (pin) positions.add(Math.round(parseFloat(pin.style.top)));
            if (!refreshed && positions.size >= 2) {
                window.radar.render({...state});
                refreshed = true;
            }
        }
        return positions.size;
    }""")
    assert positions > 3, f"Venue focus jumped between {positions} marker positions"
    if native:
        assert page.evaluate("new Set(cameraPositions.map(p => p[2])).size") > 3
    page.locator("#close-sheet").click()
    # Back during flight must immediately restore the previous camera and
    # ignore frames from the interrupted trip.
    interrupted = page.evaluate("""async () => {
        const frame = () => new Promise(requestAnimationFrame);
        await frame();
        const original = lastCamera;
        openVenues();
        document.querySelector('.venue-option').click();
        await frame();
        closeSheet();
        await new Promise(resolve => setTimeout(resolve, 750));
        return mode === 'map' && lastCamera === original && !focusMotion;
    }""")
    assert interrupted
    page.emulate_media(reduced_motion="reduce")
    page.locator("#nearby").click()
    page.locator(".venue-option").first.click()
    check_labels("venue")
    assert page.evaluate("!focusMotion")
    page.close()


def check_live_filters(browser, native):
    page = browser.new_page(viewport={"width": 390, "height": 800})
    page.goto(RADAR.as_uri())
    page.evaluate("""native => {
        window.sent = [];
        send = (...args) => sent.push(args);
        window.CozyMapCamera = { move() {}, markers(layout) { window.markers = JSON.parse(layout); } };
        radar.render({nativeMap:native, nativeSymbols:native, tilesReady:native,
            center:{latitude:0, longitude:0}, radiusKm:8, minRadius:0.5, maxRadius:30,
            genres:[{id:'jazz', name:'Jazz'}], venues:[1,2,3].map(i => ({
                id:'v'+i, name:'Club '+i, latitude:0, longitude:i/2000,
                distanceKm:i/20, eastKm:i/20, southKm:0
            }))});
    }""", native)
    page.locator('.pin[data-count="3"]').click()
    page.locator("#filters").click()
    slider = page.get_by_role("slider")
    slider.fill("5")
    page.wait_for_function("document.querySelectorAll('.pin:not([data-count])').length === 3")
    slider.fill("5.5")
    page.locator('.pin[data-count="3"]').wait_for(state="attached", timeout=2000)
    assert page.locator("dialog").evaluate("el => el.open")
    assert page.get_by_role("button", name="แสดงผล").count() == 0
    assert page.evaluate("sent.some(a => a.join() === 'filter,5.5,all')")
    if native:
        assert page.evaluate("markers.radius === 5.5 && markers.markers[0].count === 3")
    page.get_by_role("button", name="Jazz").click()
    assert page.evaluate("sent.at(-1).join() === 'filter,5.5,jazz'")
    page.evaluate("radar.render({...state, radiusKm:5, genreId:null})")
    assert page.get_by_role("button", name="Jazz").get_attribute("aria-pressed") == "true"
    assert slider.input_value() == "5.5"
    page.locator("#close-dialog").click()
    page.locator("#filters").click()
    assert slider.input_value() == "5.5"
    assert page.get_by_role("button", name="Jazz").get_attribute("aria-pressed") == "true"
    page.close()


if __name__ == "__main__":
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch()
        for native in (False, True):
            check_live_filters(browser, native)
            check(browser, native, [16, 16, 7, 25])
            check(browser, native, [16 + i * .005 for i in range(46)])
        browser.close()
    print("Radar cluster tap, individual selection, zoom-out and venue list passed on both render paths.")
