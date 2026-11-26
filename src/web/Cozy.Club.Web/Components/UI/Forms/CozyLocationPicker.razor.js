const sessions = new Map();

function withTimeout(promise) {
  let timeout;
  return Promise.race([
    promise,
    new Promise((_, reject) => { timeout = setTimeout(() => reject(new Error("timeout")), 15000); })
  ]).finally(() => clearTimeout(timeout));
}

async function loadMaps(frame, options, onDenied) {
  const scope = frame.contentWindow;
  scope.gm_authFailure = onDenied;
  const script = scope.document.createElement("script");
  const callback = "cozyLocationMapsReady";
  const query = new URLSearchParams({
    key: options.browserKey, v: "weekly", loading: "async",
    language: options.language, region: "TH", callback
  });
  await withTimeout(new Promise((resolve, reject) => {
    scope[callback] = resolve;
    script.async = true;
    script.src = "https://maps.googleapis.com/maps/api/js?" + query;
    script.onerror = () => reject(new Error("network"));
    scope.document.head.append(script);
  }));
  return scope.google.maps;
}

export function open(id, dialog, dotNet, generation, options) {
  close(id);
  dialog.showModal();
  let request = 0;
  let failed = false;
  let marker;
  const listeners = [];
  let events;
  const host = dialog.querySelector("[data-location-map]");
  const session = {
    fail(status) {
      if (current()) {
        report(status);
        failed = true;
        release();
      }
    },
    close() {
      release();
      dialog.removeEventListener("keydown", confirmOnEnter);
      dialog.removeEventListener("cancel", cancel);
      dialog.close();
    }
  };
  sessions.set(id, session);
  dialog.addEventListener("keydown", confirmOnEnter);
  dialog.addEventListener("cancel", cancel);
  function cancel(event) {
    event.preventDefault();
    dialog.querySelector("[data-location-cancel]").click();
  }
  function confirmOnEnter(event) {
    if (event.key === "Enter" && !event.isComposing && event.target.matches(".location-fields input")) {
      // These fields live inside the calling form. Enter confirms only the dialog.
      event.preventDefault();
      dialog.querySelector("[data-location-save]").click();
    }
  }

  function current(serial = request) {
    return !failed && sessions.get(id) === session && dialog.open && serial === request;
  }

  function release() {
    request++;
    events?.abort();
    listeners.forEach(listener => listener.remove());
    if (marker) {
      marker.map = null;
    }
    host.replaceChildren();
  }

  function report(status, replace = false, position = null, address = null) {
    if (current()) {
      dotNet.invokeMethodAsync("UpdateMap", generation, status, replace,
        position?.lat ?? null, position?.lng ?? null, address).catch(() => {
          // A disconnected Blazor circuit can no longer receive events.
        });
    }
  }

  async function initialize() {
    if (!options.browserKey) {
      return;
    }
    // Google Maps loads once per window. A fresh viewport lets a corrected key
    // take effect after an authentication failure without reloading the form.
    const frame = document.createElement("iframe");
    frame.title = options.mapLabel;
    frame.src = options.frameUrl;
    await withTimeout(new Promise((resolve, reject) => {
      frame.onload = resolve;
      frame.onerror = () => reject(new Error("frame"));
      host.append(frame);
    }));
    if (!current()) {
      return;
    }
    const frameDocument = frame.contentDocument;
    frameDocument.documentElement.lang = options.language;
    frameDocument.title = options.mapLabel;
    const canvas = frameDocument.getElementById("map");
    const searchHost = frameDocument.getElementById("search");
    const sdk = await loadMaps(frame, options, () => session.fail("AccessDenied"));
    if (!current()) {
      return;
    }
    const [{ Map }, { AdvancedMarkerElement }, { PlaceAutocompleteElement }, { Geocoder }] =
      await withTimeout(Promise.all(["maps", "marker", "places", "geocoding"].map(
        library => sdk.importLibrary(library)
      )));
    if (!current()) {
      return;
    }

    const map = new Map(canvas, {
      center: options.position ?? { lat: 13.7563, lng: 100.5018 },
      zoom: options.position ? 17 : 12,
      mapId: options.mapId || "DEMO_MAP_ID",
      mapTypeControl: false, streetViewControl: false, fullscreenControl: false
    });
    await withTimeout(new Promise(resolve => {
      const rendered = map.addListener("tilesloaded", () => {
        rendered.remove();
        resolve();
      });
      listeners.push(rendered);
    }));
    if (!current()) {
      return;
    }
    if (!map.getMapCapabilities().isAdvancedMarkersAvailable) {
      session.fail("LoadFailed");
      return;
    }
    marker = new AdvancedMarkerElement({
      map, position: options.position, gmpDraggable: true, title: options.marker
    });
    const geocoder = new Geocoder();
    events = new frame.contentWindow.AbortController();
    const search = new PlaceAutocompleteElement();
    search.placeholder = options.search;
    search.setAttribute("aria-label", options.search);
    searchHost.append(search);
    listeners.push(map.addListener("bounds_changed", () => {
      search.locationBias = map.getBounds() ?? null;
    }));

    async function reverseGeocode(point) {
      if (!point || !current()) {
        return;
      }
      const serial = ++request;
      const position = typeof point.toJSON === "function" ? point.toJSON() : { lat: point.lat, lng: point.lng };
      marker.position = position;
      report("Searching", true, position);
      try {
        const { results } = await withTimeout(geocoder.geocode({ location: position }));
        if (current(serial)) {
          const address = results[0]?.formatted_address;
          report(address ? "Selected" : "MissingAddress", true, position, address ?? null);
        }
      } catch {
        if (current(serial)) {
          report("MissingAddress", true, position);
        }
      }
    }

    listeners.push(map.addListener("click", event => reverseGeocode(event.latLng)));
    listeners.push(marker.addListener("dragstart", () => {
      ++request;
      report("Searching", true);
    }));
    listeners.push(marker.addListener("dragend", () => reverseGeocode(marker.position)));
    search.addEventListener("gmp-select", async ({ placePrediction }) => {
      const serial = ++request;
      marker.position = null;
      report("Searching", true);
      try {
        const place = placePrediction.toPlace();
        await withTimeout(place.fetchFields({ fields: ["location", "formattedAddress"] }));
        if (!current(serial)) {
          return;
        }
        if (!place.location) {
          report("SearchFailed");
          return;
        }
        map.setCenter(place.location);
        map.setZoom(17);
        marker.position = place.location;
        if (place.formattedAddress) {
          report("Selected", true, place.location.toJSON(), place.formattedAddress);
        } else {
          await reverseGeocode(place.location);
        }
      } catch {
        if (current(serial)) {
          report("SearchFailed");
        }
      }
    }, { signal: events.signal });
    search.addEventListener("gmp-error", () => session.fail("LoadFailed"), { signal: events.signal });
    report("Ready");
  }

  initialize().catch(() => session.fail("LoadFailed"));
}

export function close(id) {
  const session = sessions.get(id);
  if (session) {
    sessions.delete(id);
    session.close();
  }
}
