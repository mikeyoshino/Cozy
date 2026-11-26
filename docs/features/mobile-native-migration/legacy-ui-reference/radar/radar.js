"use strict";
const $ = (id) => document.getElementById(id);
const app = $("app"),
  map = $("map"),
  dialog = $("dialog"),
  sheet = $("sheet");
const formatNumber = (n) =>
  Number(n).toLocaleString("th-TH", { maximumFractionDigits: 1 });
let state, current, activeFilters, overview, expandedCluster;
let mode = "map",
  zoom = 1,
  pan = { x: 0, y: 0 };
let lastCamera = "",
  drawFrame,
  scheduleKey,
  listKey,
  lastBack,
  pointer;
const commands = [];
let sending = false;
function send(...args) {
  if (args[0] === "camera" || args[0] === "filter") {
    const index = commands.findIndex((a) => a[0] === args[0]);
    if (index >= 0) commands.splice(index, 1);
  }
  commands.push(args);
  if (!sending) pump();
}
function pump() {
  sending = commands.length > 0;
  if (!sending) return;
  location.href =
    "https://radar.invalid/" +
    commands.shift().map(encodeURIComponent).join("/");
  setTimeout(pump, 30);
}
function element(tag, cls, text) {
  const el = document.createElement(tag);
  if (cls) el.className = cls;
  if (text != null) el.textContent = text;
  return el;
}
function button(text, action, cls) {
  const el = element("button", cls, text);
  el.onclick = action;
  return el;
}
function photo(el, url) {
  if (el.dataset.image === (url || "")) return;
  el.dataset.image = url || "";
  let img = el.querySelector("img");
  if (!/^https?:\/\//i.test(url || "")) {
    img?.remove();
    return;
  }
  if (!img) {
    img = new Image();
    img.alt = "";
    el.prepend(img);
  }
  img.onerror = () => img.remove();
  img.src = url;
}
function visible() {
  if ((state.resultGenreId ?? "all") !== activeFilters.genreId) return [];
  return state.venues.filter(v => v.distanceKm <= activeFilters.radiusKm);
}
function render(snapshot) {
  const initial = !state;
  activeFilters ??= { radiusKm: snapshot.radiusKm, genreId: snapshot.genreId || "all" };
  const choicesArrived = dialog.open && snapshot.genres.length !== state?.genres.length;
  if (
    initial ||
    snapshot.locationVersion !== state.locationVersion
  ) {
    zoom = 1;
    pan = { x: 0, y: 0 };
    overview = null;
    expandedCluster = null;
  }
  state = snapshot;
  if (choicesArrived) {
    const choices = dialog.querySelector(".genre-choices");
    if (choices) populateGenres(choices);
  }
  if (initial && state.selected) {
    current = state.venues.find((v) => v.id === state.selected);
    if (current) mode = "detail";
  }
  if (current) {
    current = state.venues.find((v) => v.id === current.id);
    if (!current) closeSheet();
  }
  app.classList.toggle("native", state.tilesReady ?? state.nativeMap);
  $("map-note").hidden = state.tilesReady ?? state.nativeMap;
  update();
  if (snapshot.mountMap && !mountScheduled) {
    mountScheduled = true;
    requestAnimationFrame(() => requestAnimationFrame(() => {
      mountScheduled = false;
      if (state.mountMap) send("mountMap");
    }));
  }
}
let mountScheduled = false;
function update() {
  const venues = visible();
  const status = $("status");
  const error = state.error;
  const loading = state.isBusy || (!error && (state.resultGenreId ?? "all") !== activeFilters.genreId);
  status.hidden = !(
    loading ||
    error ||
    (!venues.length && mode === "map")
  );
  status.classList.toggle("empty-state", !loading && !error);
  if (error) {
    status.replaceChildren(
      element("span", "", error),
      button("ลองใหม่", () => send("retry"), "chip"),
    );
  } else {
    status.textContent = loading
      ? "กำลังค้นหา…"
      : "ไม่พบร้านในรัศมีนี้ · ลองเพิ่มรัศมีค้นหา";
  }
  $("nearby").hidden = !venues.length || mode !== "map" || dialog.open;
  $("nearby").textContent =
    "●  " + formatNumber(venues.length) + " ร้านในรัศมีนี้";
  sheet.hidden = mode === "map";
  sheet.classList.toggle("booking-preview", mode === "detail");
  $("venue-list").hidden = mode !== "list";
  $("detail").hidden = mode !== "detail";
  if (mode === "detail" && current) updateSheet();
  if (mode === "list") showVenues();
  redraw();
  syncBack();
}
function select(v) {
  if (mode === "detail" && current?.id === v.id) return;
  if (displayedMap && !matchMedia("(prefers-reduced-motion: reduce)").matches) {
    const start = displayedMap.position(v);
    focusMotion = {
      x: start.x + pan.x - displayedMap.pan.x,
      y: start.y + pan.y - displayedMap.pan.y,
      scale: displayedMap.scale,
      level: displayedMap.level,
      started: performance.now(),
    };
  }
  if (mode !== "detail") overview = { zoom, pan: { ...pan } };
  current = v;
  mode = "detail";
  pan = { x: 0, y: 0 };
  zoom = 1;
  $("sheet-scroll").scrollTop = 0;
  send("venue", v.id);
  update();
}
function closeSheet() {
  focusMotion = null;
  if (mode === "detail") {
    zoom = overview?.zoom ?? 1;
    pan = overview?.pan ?? { x: 0, y: 0 };
    send("clear");
  }
  overview = null;
  current = null;
  mode = "map";
  listKey = scheduleKey = null;
  update();
}
function updateSheet() {
  const text = state.previewText;
  $("venue-title").textContent = current.name;
  $("meta").textContent = [current.addressLine || current.venueArea, text.distance.replace("{0}", formatNumber(current.distanceKm))].filter(Boolean).join(" · ");
  $("preview-action").textContent = text.explore.replace("{0}", () => current.name);
  $("preview-source").textContent = text.source;
  const portrait = $("preview-photo");
  photo(portrait, state.scheduleVenue === current.id ? state.detailCoverImageUrl : null);
  showSchedule();
}
function redraw() {
  if (drawFrame) return;
  drawFrame = requestAnimationFrame(() => {
    drawFrame = 0;
    if (state) drawMap();
  });
}
// Dragging translates the existing map layers; only data, scale and viewport
// changes require projecting venues, clustering them and measuring their icons.
const content = $("map-content");
const tiles = document.querySelector(".street-tiles");
let renderedPan = { x: 0, y: 0 };
let streetTile;
let moveCamera;
let lastSymbols;
let displayedMap, focusMotion;

function translatePan() {
  // Android moves its camera and symbols together on the input thread.
  // The invisible HTML hit targets only need their new position at release.
  if (nativeDrag) return;
  const dx = pan.x - renderedPan.x;
  const dy = pan.y - renderedPan.y;
  content.style.transform = `translate3d(${dx}px,${dy}px,0)`;
  if (moveCamera) {
    moveCamera(pan);
    return;
  }
  if (streetTile) {
    // One extra repeating tile per axis lets the compositor pan indefinitely.
    // Crossing a tile boundary wraps to identical pixels without a repaint.
    const { width, height, originX, originY } = streetTile;
    const x = (((originX + dx) % width) + width) % width;
    const y = (((originY + dy) % height) + height) % height;
    tiles.style.transform = `translate3d(${x}px,${y}px,0)`;
  }
}

// Kilometres from the viewport center to the fitted search-circle edge.
const individualVenueScaleKm = 5;
const minimumCameraRadiusKm = 0.15;
const clusterSpacingPx = 63;
const worldSize = 40075016.686;
function mercator(lat) {
  const s = Math.sin((Math.max(-85, Math.min(85, lat)) * Math.PI) / 180);
  return 0.5 - Math.log((1 + s) / (1 - s)) / (4 * Math.PI);
}
function expandCluster(members, position, radius, width, height) {
  const points = members.map(position);
  const xs = points.map(p => p.x), ys = points.map(p => p.y);
  const left = Math.min(...xs), right = Math.max(...xs);
  const top = Math.min(...ys), bottom = Math.max(...ys);
  // Reserve space for markers, map controls and the nearby-venues button.
  const side = Math.min(86, width * 0.22);
  const upper = Math.min(116, height * 0.25), lower = Math.min(174, height * 0.30);
  const fit = Math.min((width - 2 * side) / Math.max(1, right - left),
    (height - upper - lower) / Math.max(1, bottom - top));
  const nextZoom = Math.min(radius / minimumCameraRadiusKm, zoom * fit);
  const factor = nextZoom / zoom;
  pan = {
    x: (width / 2 + pan.x - (left + right) / 2) * factor,
    y: (height / 2 + pan.y - (top + bottom) / 2) * factor + (upper - lower) / 2,
  };
  zoom = nextZoom;
  expandedCluster = { ids: new Set(members.map(v => v.id)), zoom, pan };
  redraw();
}
function drawMap() {
  const width = map.clientWidth,
    height = map.clientHeight;
  if (!width || !height) return;
  const radius = activeFilters.radiusKm;
  const searchR = Math.max(1, Math.min(width, height) / 2 - 12);
  const focused = mode === "detail" && !!current;
  const anchor = focused ? current : state.center;
  const screenY = focused ? height * 0.27 : height / 2;
  const center = { x: width / 2 + pan.x, y: screenY + pan.y };
  let scale = (searchR / (focused ? 0.45 : radius)) * zoom;
  let level = zoom * (focused ? 2.8 : 5 / radius);
  if (focused && focusMotion) {
    const progress = Math.min(1, (performance.now() - focusMotion.started) / 650);
    const t = progress * progress * (3 - 2 * progress);
    center.x = focusMotion.x + (center.x - focusMotion.x) * t;
    center.y = focusMotion.y + (center.y - focusMotion.y) * t;
    scale = focusMotion.scale * (scale / focusMotion.scale) ** t;
    level = focusMotion.level * (level / focusMotion.level) ** t;
    if (progress < 1) redraw();
    else focusMotion = null;
  }
  const pixels =
    (worldSize * Math.cos((anchor.latitude * Math.PI) / 180) * scale) / 1000;
  const cameraZoom = Math.log2(pixels / 256);
  const labelMode = focused ? "venue" : expandedCluster || cameraZoom >= 13 ? "roads" : "overview";
  if (map.dataset.labels !== labelMode) map.dataset.labels = labelMode;
  function position(v) {
    if (!state.nativeMap && (v === state.center || v.eastKm != null)) {
      return {
        x: center.x + ((v.eastKm || 0) - (anchor.eastKm || 0)) * scale,
        y: center.y + ((v.southKm || 0) - (anchor.southKm || 0)) * scale,
      };
    }
    const deltaLon = ((v.longitude - anchor.longitude + 540) % 360) - 180;
    return {
      x: center.x + (deltaLon / 360) * pixels,
      y: center.y + (mercator(v.latitude) - mercator(anchor.latitude)) * pixels,
    };
  }
  displayedMap = { position, scale, level, pan: { ...pan } };
  // Keep Google's attribution above the tab bar or the open sheet. The SDK
  // centers its camera in the padded viewport, while pins use the full map.
  const overlay = dialog.open ? dialog : !sheet.hidden ? sheet : null;
  const bottomInset = state.nativeMap
    ? Math.min(height - 1, Math.ceil(overlay?.getBoundingClientRect().height ?? 80))
    : 0;
  const nativeSymbols = state.nativeSymbols && window.CozyMapCamera && !focused;
  const showNativeSymbols = nativeSymbols && (state.tilesReady ?? true);
  content.classList.toggle("sdk-markers", !!showNativeSymbols);
  moveCamera = state.nativeMap
    ? (offset) => {
        const longitude = anchor.longitude + ((width / 2 - center.x + renderedPan.x - offset.x) / pixels) * 360;
        const y =
          mercator(anchor.latitude) +
          ((height - bottomInset) / 2 - center.y + renderedPan.y - offset.y) / pixels;
        const latitude =
          (Math.atan(Math.sinh(Math.PI * (1 - 2 * y))) * 180) / Math.PI;
        const camera = [
          latitude.toFixed(7),
          longitude.toFixed(7),
          cameraZoom.toFixed(4),
          bottomInset,
        ];
        if (lastCamera !== camera.join()) {
          lastCamera = camera.join();
          if (window.CozyMapCamera) {
            window.CozyMapCamera.move(+camera[0], +camera[1], +camera[2], bottomInset);
          } else {
            send("camera", ...camera);
          }
        }
      }
    : null;
  renderedPan = { ...pan };
  const user = position(state.center);
  const world = $("world");
  world.style.setProperty("--zoom", level);
  world.style.setProperty("--pan-x", user.x - width / 2 + "px");
  world.style.setProperty("--pan-y", user.y - height * 0.3 + "px");
  if (!(state.tilesReady ?? state.nativeMap)) {
    const tileWidth = 1.6 * width * level;
    const tileHeight = 1.05 * height * level;
    streetTile = {
      width: tileWidth,
      height: tileHeight,
      originX: user.x - tileWidth / 2,
      originY: user.y - tileHeight * 0.4,
    };
    tiles.style.left = -tileWidth + "px";
    tiles.style.top = -tileHeight + "px";
    tiles.style.backgroundSize = `${tileWidth}px ${tileHeight}px`;
  }
  translatePan();
  const ring = $("boundary"),
    dot = document.querySelector(".user-location");
  ring.hidden = dot.hidden = focused;
  ring.style.cssText =
    "left:" +
    user.x +
    "px;top:" +
    user.y +
    "px;width:" +
    2 * searchR * zoom +
    "px;height:" +
    2 * searchR * zoom +
    "px";
  dot.style.left = user.x + "px";
  dot.style.top = user.y + "px";
  const groups = [];
  const venues = focused ? [current] : visible();
  const canCluster = !focused && radius / zoom > individualVenueScaleKm;
  const expanded = focused ? null : expandedCluster;
  const coordinateCounts = new Map();
  // Use the compact marker footprint if full-size icons would fill the fitted viewport.
  // Zooming in again restores full-size icons.
  const compactCluster = expanded && zoom === expanded.zoom &&
    expanded.ids.size > Math.max(1, Math.floor(width / 120) * Math.floor((height - 205) / 96));
  const coordinateKey = (v) => v.latitude + "," + v.longitude;
  for (const v of venues) {
    const key = coordinateKey(v);
    coordinateCounts.set(key, (coordinateCounts.get(key) || 0) + 1);
    const pos = position(v);
    const separate = expanded?.ids.has(v.id) ?? false;
    const group =
      canCluster && !separate &&
      groups.find(
        (g) => !g.separate && Math.hypot(g.x - pos.x, g.y - pos.y) < clusterSpacingPx,
      );
    if (group) {
      group.members.push(v);
      continue;
    }
    groups.push({ ...pos, separate, members: [v] });
  }
  // Place icons against the viewport fitted to this cluster. Panning afterwards
  // translates the same arrangement together with the native map.
  const layoutX = expanded ? expanded.pan.x * zoom / expanded.zoom : 0;
  const layoutY = expanded ? expanded.pan.y * zoom / expanded.zoom : 0;
  const layer = $("pins"),
    keep = new Set(),
    occupied = focused ? [] : [{ x: user.x - pan.x + layoutX, y: user.y - pan.y + layoutY, w: 12, h: 12 }];
  // Place artists first so their portraits stay close to the performance venue.
  if (!canCluster || expanded)
    groups.sort(
      (a, b) =>
        Number(!!b.separate) - Number(!!a.separate) ||
        Number(!!b.members[0].artist?.hasArtist) -
          Number(!!a.members[0].artist?.hasArtist) ||
        a.members[0].id.localeCompare(b.members[0].id),
    );
  const badges = [];
  for (const g of groups) {
    const v =
      g.members.find((v) => v.id === current?.id) ||
      g.members.find((v) => v.artist?.isPerforming) ||
      g.members.find((v) => v.artist?.hasArtist) ||
      g.members[0];
    keep.add(v.id);
    let b = document.getElementById("pin-" + v.id);
    if (!b) {
      b = element("button", "pin");
      b.id = "pin-" + v.id;
      b.innerHTML =
        '<span class="orb"><i class="halo"></i><i class="orbit-line"></i><span class="photo"></span></span>';
      layer.append(b);
    }
    b.setAttribute("aria-pressed", v.id === current?.id);
    b.classList.toggle(
      "co-located",
      (g.separate && compactCluster) || (!focused &&
        (!canCluster || g.separate) &&
        !v.artist?.hasArtist &&
        coordinateCounts.get(coordinateKey(v)) > 1),
    );
    if (g.members.length > 1) b.dataset.count = g.members.length;
    else delete b.dataset.count;
    b.setAttribute(
      "aria-label",
      v.name + (g.members.length > 1 ? " · " + g.members.length + " ร้าน" : ""),
    );
    const portrait = b.querySelector(".photo");
    portrait.classList.toggle("store", !v.artist?.hasArtist);
    if (!showNativeSymbols) photo(portrait, v.artist?.imageUrl);
    b.onclick = () =>
      g.members.length > 1 ? expandCluster(g.members, position, radius, width, height) : select(v);
    badges.push({ g, b });
  }
  for (const b of [...layer.children]) if (!keep.has(b.id.slice(4))) b.remove();
  // Batch DOM measurements before positioning, including when a pinch changes scale.
  const measured = badges.map(({ g, b }) => ({
    g,
    b,
    w: b.offsetWidth,
    h: b.offsetHeight,
  }));
  const markers = [];
  for (const { g, b, w, h } of measured) {
    // Resolve collisions relative to the search area so a realtime update
    // during a drag cannot move an unchanged shop to another street.
    const placed = placeBadge({ x: g.x - pan.x + layoutX, y: g.y - pan.y + layoutY }, w, h, occupied, width, height, g.separate);
    const pt = { x: placed.x - layoutX, y: placed.y - layoutY };
    b.style.left = pt.x + pan.x + "px";
    b.style.top = pt.y + pan.y + "px";
    if (nativeSymbols) {
      const y = mercator(anchor.latitude) + (pt.y - screenY) / pixels;
      markers.push({
        id: b.id.slice(4),
        latitude: +((Math.atan(Math.sinh(Math.PI * (1 - 2 * y))) * 180) / Math.PI).toFixed(7),
        longitude: +(anchor.longitude + ((pt.x - width / 2) / pixels) * 360).toFixed(7),
        width: w, height: h, orb: b.querySelector(".orb").offsetWidth,
        count: g.members.length,
      });
    }
  }
  if (state.nativeSymbols && window.CozyMapCamera) {
    const data = JSON.stringify({ enabled: !!nativeSymbols, markers, center: state.center, radius });
    // A portrait can change without affecting marker geometry.
    const key = data + venues.map(v => [v.artist?.imageUrl, v.artist?.hasArtist].join()).join("|");
    if (key !== lastSymbols) {
      lastSymbols = key;
      window.CozyMapCamera.markers(data);
    }
  }
}

// Keep each badge tappable, including venues that share coordinates.
function placeBadge(anchor, w, h, occupied, width, height, expandedMember) {
  if (mode === "detail") return anchor;
  const onScreen =
    anchor.x >= 0 && anchor.x <= width && anchor.y >= 0 && anchor.y <= height;
  const maxLocalOffset = expandedMember ? Math.hypot(width, height) : Math.min(width, height) * 0.7;
  const bottomInset = expandedMember ? 135 : 95;
  // An expanding ring also separates venues with exactly identical GPS coordinates.
  for (let distance = 0; ; distance += 12) {
    const steps = Math.max(1, Math.ceil((distance * 2 * Math.PI) / 20));
    for (let i = 0; i < steps; i++) {
      const angle = (i * 2 * Math.PI) / steps - Math.PI / 2;
      const x = anchor.x + distance * Math.cos(angle);
      const y = anchor.y + distance * Math.sin(angle);
      if (
        onScreen &&
        distance < maxLocalOffset &&
        (x - w / 2 < 2 ||
          x + w / 2 > width - 2 ||
          y - h / 2 < 70 ||
          y + h / 2 > height - bottomInset)
      )
        continue;
      if (
        occupied.some(
          (p) =>
            Math.abs(p.x - x) < (p.w + w) / 2 &&
            Math.abs(p.y - y) < (p.h + h) / 2,
        )
      )
        continue;
      occupied.push({ x, y, w, h });
      return { x, y };
    }
  }
}
function openVenues() {
  mode = "list";
  $("sheet-scroll").scrollTop = 0;
  update();
}
function showVenues() {
  const venues = visible();
  const key = JSON.stringify(venues);
  if (listKey === key) return;
  listKey = key;
  $("list-count").textContent = formatNumber(venues.length) + " ร้าน";
  const body = $("rows");
  body.replaceChildren();
  for (const v of venues) {
    const b = button("", () => select(v), "venue-option");
    const avatar = v.artist?.hasArtist
      ? element("span", "row-photo", "♫")
      : element("span", "row-photo store");
    photo(avatar, v.artist?.imageUrl);
    const info = element("span", "row-info");
    info.append(
      element("strong", "", v.name),
      element("small", "", v.addressLine),
    );
    if (v.artist?.hasArtist)
      info.append(element("small", "", v.artist.subtitle));
    b.append(
      avatar,
      info,
      element("small", "distance", formatNumber(v.distanceKm) + " กม."),
    );
    body.append(b);
  }
}
function showSchedule() {
  const text = state.previewText;
  const timeZone = current.timeZoneId || "Asia/Bangkok";
  const parts = new Intl.DateTimeFormat("en-GB", {
    timeZone, year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", hourCycle: "h23"
  }).formatToParts(new Date());
  const get = type => Number(parts.find(p => p.type === type).value);
  const date = new Date(Date.UTC(get("year"), get("month") - 1, get("day") - (get("hour") < 4 ? 1 : 0))).toISOString().slice(0, 10);
  const selected = state.scheduleVenue === current.id;
  const pending = !selected || state.isDetailLoading;
  const error = selected && state.detailError;
  const scheduled = selected ? state.schedule.filter(g => g.date >= date && g.status !== "Cancelled" && g.artists.length) : [];
  const nextDate = scheduled[0]?.date;
  const gigs = scheduled.filter(g => g.date === nextDate);
  const featured = (!gigs.length && (pending || error) && current.artist?.hasArtist) ? current.featuredArtist : null;
  const key = JSON.stringify([current.id, date, gigs, featured, error, pending]);
  if (key === scheduleKey) return;
  scheduleKey = key;
  const body = $("schedule");
  body.replaceChildren();
  if (nextDate && nextDate !== date) {
    const day = new Intl.DateTimeFormat(text.locale || "th", { dateStyle: "medium", timeZone: "UTC" });
    body.append(element("small", "lineup-date", day.format(new Date(nextDate + "T12:00:00Z"))));
  }
  const rows = element("ul", "lineup-list");
  for (const gig of gigs) {
    const time = gig.startsAt.slice(0, 5) + "–" + gig.endsAt.slice(0, 5);
    for (const artist of gig.artists) appendArtist(rows, artist.name, artist.imageUrl, time);
  }
  if (featured) {
    const clock = new Intl.DateTimeFormat("en-GB", { timeZone, hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
    const time = clock.format(new Date(featured.startsAtUtc)) + "–" + clock.format(new Date(featured.endsAtUtc));
    appendArtist(rows, featured.artistName, featured.artistImageUrl, time);
  }
  if (rows.childElementCount) body.append(rows);
  else body.append(element("small", "", error || (pending ? text.loading : text.quiet)));
}
function appendArtist(list, name, image, time) {
  const row = element("li");
  const portrait = element("span", "lineup-portrait", name.trim().slice(0, 1));
  portrait.setAttribute("aria-hidden", "true");
  photo(portrait, image);
  row.append(portrait, element("strong", "", name), element("small", "lineup-time", time));
  list.append(row);
}
function setFilters(radiusKm, genreId) {
  if (radiusKm === activeFilters.radiusKm && genreId === activeFilters.genreId) return;
  activeFilters = { radiusKm, genreId };
  if (mode === "detail") closeSheet();
  expandedCluster = null;
  zoom = 1;
  pan = { x: 0, y: 0 };
  update();
  send("filter", radiusKm, genreId);
}
function filters() {
  if (dialog.open) return;
  const body = $("dialog-body");
  body.replaceChildren();
  const title = element("h2", "", "รัศมีค้นหา");
  title.id = "filter-title";
  const radius = element("input");
  radius.type = "range";
  radius.min = state.minRadius;
  radius.max = state.maxRadius;
  radius.step = 0.5;
  radius.value = activeFilters.radiusKm;
  radius.setAttribute("aria-label", "รัศมีค้นหา");
  const value = element(
    "strong",
    "radius-value",
    Number(radius.value).toFixed(1),
  );
  const display = element("div", "radius-display");
  display.append(value, element("span", "", "กม."));
  const paintRange = () =>
    radius.style.setProperty(
      "--progress",
      (100 * (radius.value - radius.min)) / (radius.max - radius.min) + "%",
    );
  paintRange();
  radius.oninput = () => {
    paintRange();
    const km = Number(radius.value);
    value.textContent = km.toFixed(1);
    setFilters(km, activeFilters.genreId);
  };
  const limits = element("div", "range-labels");
  limits.append(
    element("span", "", state.minRadius + " กม."),
    element("span", "", state.maxRadius + " กม."),
  );
  const legend = element("h3", "", "แนวเพลง");
  const genres = element("div", "genre-choices");
  genres.setAttribute("role", "group");
  genres.setAttribute("aria-label", "แนวเพลง");
  populateGenres(genres);
  body.append(title, display, radius, limits, legend, genres);
  dialog.showModal();
  update();
}
function populateGenres(genres) {
  genres.replaceChildren();
  for (const genre of [{ id: "all", name: "ทั้งหมด" }, ...state.genres]) {
    const chip = button(
      genre.name,
      () => {
        for (const c of genres.children)
          c.setAttribute("aria-pressed", c === chip);
        setFilters(activeFilters.radiusKm, genre.id);
      },
      "chip",
    );
    chip.setAttribute("aria-pressed", activeFilters.genreId === genre.id);
    genres.append(chip);
  }
}
function syncBack() {
  const value = dialog.open || mode !== "map";
  if (value !== lastBack) {
    lastBack = value;
    send("back", value ? "1" : "0");
  }
}
function back() {
  if (dialog.open) dialog.close();
  else if (mode !== "map") closeSheet();
}
function notify(text) {
  $("toast").textContent = text;
  $("toast").classList.add("visible");
  clearTimeout(notify.timer);
  notify.timer = setTimeout(() => $("toast").classList.remove("visible"), 2600);
}
$("close-dialog").onclick = () => dialog.close();
dialog.onclose = update;
dialog.onclick = (e) => {
  if (e.target === dialog && e.clientY < dialog.getBoundingClientRect().top)
    dialog.close();
};
$("filters").onclick = () => state && filters();
$("nearby").onclick = () => state && openVenues();
$("locate").onclick = () => send("locate");
$("book").onclick = () => current && send("book", current.id);
$("close-sheet").onclick = closeSheet;
const handle = $("handle");
let handleY;
handle.onpointerdown = (e) => {
  handleY = e.clientY;
  handle.setPointerCapture(e.pointerId);
};
handle.onpointerup = (e) => {
  if (e.clientY - handleY > sheet.offsetHeight * 0.18) closeSheet();
};
let suppressPinClick = false;
map.addEventListener(
  "click",
  (e) => {
    if (suppressPinClick && e.detail > 0) {
      e.stopPropagation();
      suppressPinClick = false;
    }
  },
  true,
);
const contacts = new Map();
let pinch;
let nativeDrag = false;

function midpoint(a, b) {
  return { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 };
}
function setZoomAt(targetZoom, startFocus, endFocus, startZoom, startPan) {
  const radius = activeFilters.radiusKm;
  // The search filter stays independent of the camera. Its selected radius always fits at zoom 1.
  zoom = Math.max(
    radius / state.maxRadius,
    Math.min(radius / minimumCameraRadiusKm, targetZoom),
  );
  if (expandedCluster && zoom < expandedCluster.zoom) expandedCluster = null;
  const rect = map.getBoundingClientRect();
  const cx = rect.left + rect.width / 2,
    cy = rect.top + rect.height / 2;
  const factor = zoom / startZoom;
  pan = {
    x: endFocus.x - cx - (startFocus.x - cx - startPan.x) * factor,
    y: endFocus.y - cy - (startFocus.y - cy - startPan.y) * factor,
  };
  redraw();
}
function startPan(id, point, moved) {
  pointer = { id, x: point.x, y: point.y, pan: { ...pan }, moved };
}
map.onpointerdown = (e) => {
  if (e.button !== 0 || contacts.size >= 2) return;
  const point = { x: e.clientX, y: e.clientY };
  const target = e.target.closest(".pin") || map;
  target.setPointerCapture(e.pointerId);
  contacts.set(e.pointerId, point);
  if (contacts.size === 1) {
    nativeDrag = mode === "map" && state?.nativeSymbols && window.CozyMapCamera?.beginPan();
    suppressPinClick = false;
    startPan(e.pointerId, point, false);
  } else {
    nativeDrag = false;
    suppressPinClick = true;
    pointer = null;
    const [a, b] = contacts.values();
    pinch = {
      focus: midpoint(a, b),
      distance: Math.max(1, Math.hypot(a.x - b.x, a.y - b.y)),
      zoom,
      pan: { ...pan },
    };
  }
};
map.onpointermove = (e) => {
  if (!contacts.has(e.pointerId)) return;
  contacts.set(e.pointerId, { x: e.clientX, y: e.clientY });
  if (pinch) {
    if (mode !== "detail" && state) {
      const [a, b] = contacts.values();
      setZoomAt(
        (pinch.zoom * Math.hypot(a.x - b.x, a.y - b.y)) / pinch.distance,
        pinch.focus,
        midpoint(a, b),
        pinch.zoom,
        pinch.pan,
      );
    }
    return;
  }
  if (pointer?.id !== e.pointerId) return;
  const dx = e.clientX - pointer.x,
    dy = e.clientY - pointer.y;
  pointer.moved ||= Math.hypot(dx, dy) > 5;
  if (pointer.moved && mode !== "detail") {
    pan = { x: pointer.pan.x + dx, y: pointer.pan.y + dy };
    translatePan();
  }
};
function endPointer(e) {
  if (!contacts.delete(e.pointerId)) return;
  if (pinch) {
    pinch = null;
    const remaining = contacts.entries().next().value;
    if (remaining) startPan(remaining[0], remaining[1], true);
    return;
  }
  if (pointer?.id !== e.pointerId) return;
  if (e.type === "pointerup") {
    pointer.moved ||= Math.hypot(e.clientX - pointer.x, e.clientY - pointer.y) > 5;
  }
  if (nativeDrag && pointer.moved) lastCamera = "";
  nativeDrag = false;
  if (e.type === "pointercancel") translatePan();
  if (e.type === "pointerup") {
    if (pointer.moved && mode !== "detail") {
      pan = {
        x: pointer.pan.x + e.clientX - pointer.x,
        y: pointer.pan.y + e.clientY - pointer.y,
      };
      translatePan();
    }
    suppressPinClick = pointer.moved;
    if (!pointer.moved && mode !== "map" && !e.target.closest(".pin"))
      closeSheet();
  }
  pointer = null;
}
map.onpointerup = endPointer;
map.onpointercancel = endPointer;
map.addEventListener(
  "wheel",
  (e) => {
    if (!state || mode === "detail" || dialog.open) return;
    e.preventDefault();
    const focus = { x: e.clientX, y: e.clientY };
    const delta =
      e.deltaY *
      (e.deltaMode === 1 ? 16 : e.deltaMode === 2 ? map.clientHeight : 1);
    setZoomAt(
      zoom * Math.exp(-Math.max(-300, Math.min(300, delta)) * 0.003),
      focus,
      focus,
      zoom,
      pan,
    );
  },
  { passive: false },
);
new ResizeObserver(redraw).observe(app);
new ResizeObserver(redraw).observe(sheet);
window.radar = {
  render,
  back,
  actionFailed: () => notify("ไม่สามารถดำเนินการได้ กรุณาลองอีกครั้ง"),
};
