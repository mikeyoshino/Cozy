"use strict";
const view = document.getElementById("view");
let screen = {},
  labels = {},
  locale = "th-TH";
let previousPage = "",
  previousDate = "",
  previousKind = "";
const $ = (selector) => document.querySelector(selector);
const esc = (value) =>
  String(value ?? "").replace(
    /[&<>"']/g,
    (c) =>
      ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[
        c
      ],
  );
const t = (key, ...values) =>
  String(labels[key] ?? key).replace(
    /\{(\d+)(?:[^}]*)\}/g,
    (_, i) => values[i] ?? "",
  );
const txt = (key, ...values) => esc(t(key, ...values));
const amount = (n, currency = "THB") =>
  esc(
    (currency === "THB" ? "฿" : currency + " ") +
      Number(n).toLocaleString(locale, { maximumFractionDigits: 2 }),
  );
const ico = (name) =>
  '<svg class="icon" aria-hidden="true"><use href="#i-' +
  name +
  '"></use></svg>';
const disabled = (flag) => (flag ? " disabled" : "");
const action = (name, value = "") =>
  ' data-act="' + name + '" data-value="' + esc(value) + '"';
const button = (cls, name, label, value = "", off = false) =>
  '<button class="' +
  cls +
  '"' +
  action(name, value) +
  disabled(off) +
  ">" +
  label +
  "</button>";
const round = (name, icon, label, extra = "") =>
  '<button class="round ' +
  extra +
  '" aria-label="' +
  esc(label) +
  '"' +
  action(name) +
  ">" +
  ico(icon) +
  "</button>";
const send = (name, value = "") => {
  window.location.href =
    "https://booking.invalid/" + name + "?" + encodeURIComponent(value);
};
const imgUrl = (value) => {
  try {
    const u = new URL(value);
    return ["http:", "https:"].includes(u.protocol) ? u.href : "";
  } catch {
    return "";
  }
};
const safeImage = (src, cls = "") =>
  imgUrl(src)
    ? '<img alt="" class="' + cls + '" src="' + esc(imgUrl(src)) + '">'
    : "";
const topbar = (title, subtitle = screen.venue) =>
  '<header class="topbar">' +
  round("back", "back", t("Back")) +
  "<div><h2>" +
  txt(title) +
  "</h2><small>" +
  esc(subtitle) +
  "</small></div></header>";
const steps = (n) =>
  '<div class="steps">' +
  ["Choose", "ReviewStep", "Confirm"]
    .map(
      (x, i) =>
        (i ? "<i></i>" : "") +
        '<span class="' +
        (i + 1 === n ? "active" : "") +
        '"><b>' +
        (i + 1) +
        "</b>" +
        txt(x) +
        "</span>",
    )
    .join("") +
  "</div>";
const msg = () =>
  screen.error
    ? '<div class="live-msg" role="alert">' +
      esc(screen.error) +
      " " +
      button("text-button", "retry", txt("TryAgain")) +
      "</div>"
    : "";
const stateMessage = () =>
  screen.state ? '<p class="live-msg">' + esc(screen.state) + "</p>" : "";
const empty = (key) =>
  '<div class="empty-state">' +
  txt(key) +
  "<br>" +
  button("text-button", "kind", txt("ExploreTables") + " →", "Table") +
  "</div>";
function dateButtons() {
  return (
    '<div class="dates" role="group" aria-label="' +
    txt("ServiceNight") +
    '">' +
    (screen.dates ?? [])
      .map(
        (d) =>
          '<button class="date ' +
          (d.selected ? "active" : "") +
          '" aria-pressed="' +
          d.selected +
          '" aria-label="' +
          esc(d.day + " " + d.shortDate + ", " + d.availability) +
          '"' +
          action("date", d.id) +
          "><small>" +
          esc(d.day) +
          "</small><strong>" +
          esc(d.shortDate) +
          "</strong></button>",
      )
      .join("") +
    (screen.next ? button("date", "append", txt("MoreDates")) : "") +
    "</div>"
  );
}
function artistRows() {
  if (!screen.acts?.length)
    return (
      '<div class="empty-state" style="padding:25px 10px">' +
      txt(screen.loading ? "Loading" : "QuietNight") +
      "</div>"
    );
  return (
    '<div class="lineup">' +
    screen.acts
      .map(
        (a, i) =>
          '<div class="artist"><div class="artist-art ' +
          ["", "gold", "blue"][i % 3] +
          '">' +
          (safeImage(a.image) ||
            esc(
              a.name
                .split(/\s+/)
                .map((w) => w[0])
                .slice(0, 2)
                .join(""),
            )) +
          '</div><div><div class="artist-name">' +
          esc(a.name) +
          '</div><div class="artist-genre">' +
          esc(a.info) +
          '</div></div><div class="artist-time">' +
          esc(a.time) +
          "<small>" +
          esc(a.duration) +
          (a.ends ? " · " + esc(a.ends) : "") +
          "</small></div></div>",
      )
      .join("") +
    "</div>"
  );
}
function venue() {
  const s = screen,
    tags = [
      s.acts?.length ? t("LiveMusic") : null,
      s.venueType,
      s.hours,
    ].filter(Boolean);
  return (
    '<div class="scroll fly-in"><div class="hero">' +
    round("back", "back", t("BackRadar"), "back") +
    '<button class="round bookmark" aria-pressed="' +
    s.saved +
    '" aria-label="' +
    txt("SaveVenue") +
    '"' +
    action("saved") +
    ">" +
    ico("bookmark") +
    '</button></div><div class="venue-info"><div class="row between"><h1>' +
    esc(s.venue) +
    '</h1></div><p class="venue-meta">' +
    esc(s.address) +
    '</p><div class="venue-tags">' +
    tags.map((x) => '<span class="pill">' + esc(x) + "</span>").join("") +
    '</div><div class="divider"></div><div class="row between"><h2 class="section-title">' +
    txt("Lineup") +
    '</h2><span class="sub">' +
    txt("ActCount", s.acts?.length ?? 0) +
    "</span></div>" +
    dateButtons() +
    msg() +
    stateMessage() +
    artistRows() +
    button("text-button settings", "legacy", txt("VenueOffers")) +
    '</div></div><footer class="sticky"><div class="row between"><div class="price"><small>' +
    txt(
      s.price?.kind === "Tickets" ? "AdmissionFromLabel" : "DepositFromLabel",
    ) +
    "</small><strong>" +
    (s.price ? amount(s.price.amount, s.price.currency) : "—") +
    "</strong></div>" +
    button(
      "primary",
      "book",
      txt("BookNight") + " " + ico("ticket"),
      "",
      !s.date,
    ) +
    "</div></footer>"
  );
}
function count(label, count, minus, plus, min, max) {
  return (
    '<div class="counter"><button aria-label="' +
    txt("Fewer", label) +
    '"' +
    minus +
    disabled(count <= min) +
    ">−</button><strong>" +
    count +
    '</strong><button aria-label="' +
    txt("More", label) +
    '"' +
    plus +
    disabled(count >= max) +
    ">+</button></div>"
  );
}
const row = (label, value, cls = "") =>
  '<div class="amount-line ' +
  cls +
  '"><span>' +
  esc(label) +
  "</span><strong>" +
  value +
  "</strong></div>";
function moneyLines(m, full) {
  if (!m) return "";
  const table = ["FixedPackage", "MinimumSpend"].includes(m.basis);
  return (
    '<div class="amount-lines">' +
    (full && m.basis === "Admission" ? "" : row(t(m.basis), amount(m.basisAmount, m.currency))) +
    (table ? row(t("Deposit"), amount(m.deposit, m.currency)) : "") +
    (full
      ? row(t("Fee"), amount(m.fee, m.currency)) +
        row(t("PayNow"), amount(m.payNow, m.currency), "total")
      : "") +
    (table ? row(t("VenueBalance"), amount(m.venueBalance, m.currency)) : "") +
    "</div>"
  );
}
function floorPlan() {
  const s = screen,
    objects = s.floor ?? [],
    tables = s.tables ?? [],
    chosen = tables.find((x) => x.selected),
    deal = s.deals?.find((x) => x.id === s.selectedDeal);
  if (!objects.length)
    return '<div class="empty-state">' + txt("NoFloor") + "</div>";
  // Public rectangles use the same persistent SVG coordinate system as the Studio editor.
  const w = 900, h = 610;
  let body =
    '<div class="floor live-floor" aria-label="' +
    txt("FloorMap") +
    '">' +
    objects
      .map((o) => {
        const tb = tables.find((x) => x.id === o.tableId),
          style =
            "left:" +
            ((o.x + o.width / 2) / w) * 100 +
            "%;top:" +
            ((o.y + o.height / 2) / h) * 100 +
            "%;width:" +
            (o.width / w) * 100 +
            "%;height:" +
            (o.height / h) * 100 +
            "%";
        if (!tb)
          return (
            '<div class="furniture ' +
            (["stage", "bar", "entry"].includes(o.kind) ? o.kind : "") +
            '" style="' +
            style +
            '">' +
            esc(o.label) +
            "</div>"
          );
        return (
          '<button class="table ' +
          (tb.selected ? "selected" : !tb.eligible ? "unavailable" : "") +
          (o.kind === "sofa" ? " sofa" : "") +
          '" style="' +
          style +
          '" aria-pressed="' +
          tb.selected +
          '" aria-label="' +
          esc(tb.code + ", " + t("Seats", tb.capacity) + ", " + tb.reason) +
          '"' +
          action("table", tb.id) +
          disabled(!tb.eligible) +
          ">" +
          esc(tb.code) +
          "<small>" +
          txt("Seats", tb.capacity) +
          "</small></button>"
        );
      })
      .join("") +
    '</div><div class="legend"><span><i></i>' +
    txt("Available") +
    "</span><span><i></i>" +
    txt("Selected") +
    "</span><span><i></i>" +
    txt("Unavailable") +
    "</span></div>";
  if (chosen) {
    body +=
      '<div class="selection"><div class="row between"><h3>' +
      txt("TableName", chosen.code) +
      '</h3><span class="pill">' +
      txt("GuestsMax", chosen.capacity) +
      '</span></div><p class="sub">' +
      esc(deal?.name ?? chosen.zone) +
      "</p>" +
      moneyLines(s.money, false) +
      '<p class="helper">' +
      txt(s.money?.basis === "FixedPackage" ? "PackageHelp" : "MinimumHelp") +
      '</p><label class="section-label" for="arrivals">' +
      txt("ArrivalTime") +
      '</label><select id="arrivals" class="time-select">' +
      (s.arrivals ?? [])
        .map(
          (a, i) =>
            '<option value="' +
            i +
            '"' +
            (a.selected ? " selected" : "") +
            ">" +
            esc(a.label) +
            "</option>",
        )
        .join("") +
      "</select></div>";
  } else body += '<div class="empty-select">' + txt("TapTable") + "</div>";
  return (
    body +
    '<details class="table-list"><summary>' +
    txt("TableList") +
    "</summary>" +
    tables
      .map((tb) =>
        button(
          "",
          "table",
          esc(
            tb.code +
              " · " +
              tb.zone +
              " · " +
              t("Seats", tb.capacity) +
              " · " +
              tb.reason,
          ),
          tb.id,
          !tb.eligible,
        ),
      )
      .join("") +
    "</details>"
  );
}
function ticketPanel() {
  const s = screen,
    ev = s.events?.find((e) => e.id === s.selectedEvent);
  if (!ev) return empty("NoTickets");
  return (
    (s.events.length > 1
      ? "<label>" +
        txt("FirstShow") +
        '<select id="event">' +
        s.events
          .map(
            (e) =>
              '<option value="' +
              esc(e.id) +
              '"' +
              (e.id === ev.id ? " selected" : "") +
              ">" +
              esc(e.title) +
              "</option>",
          )
          .join("") +
        "</select></label>"
      : "") +
    '<div class="ticket-event"><span class="badge">' +
    esc(s.venue) +
    "</span><h2>" +
    esc(ev.title) +
    "</h2><p>" +
    s.acts.map((a) => esc(a.name)).join(" · ") +
    '</p><p style="margin-top:10px">' +
    esc(ev.starts) +
    "</p></div>" +
    (s.tiers ?? [])
      .map(
        (tr) =>
          '<section class="ticket-option"><div class="row between"><h3>' +
          esc(tr.name) +
          '</h3></div><p class="sub">' +
          esc(tr.zone) +
          "<br>" +
          txt("AdmissionOnly") +
          '</p><div class="row between"><strong class="ticket-price">' +
          esc(tr.price) +
          " <small>/ " +
          txt("Person") +
          "</small></strong>" +
          count(
            tr.name,
            tr.quantity,
            action("ticket", tr.id + ",-1"),
            action("ticket", tr.id + ",1"),
            0,
            tr.limit,
          ) +
          '</div><p class="helper">' +
          esc(
            tr.reason ??
              t("TicketsLeft", tr.capacityRemaining, tr.maxPerBooking),
          ) +
          "</p></section>",
      )
      .join("")
  );
}
function dealPanel() {
  const s = screen,
    deals = s.deals ?? [],
    picked = deals.find((d) => d.id === s.selectedDeal);
  if (!deals.length) return empty("NoDeals");
  if (picked)
    return (
      '<div class="row between" style="margin-bottom:17px"><div><div class="overline" style="font-size:8px;margin:0">' +
      txt("SelectedDeal") +
      '</div><h3 style="font-size:15px;margin-top:7px">' +
      esc(picked.name) +
      "</h3></div>" +
      button("text-button", "clear-deal", txt("Change")) +
      '</div><p class="sub" style="margin-bottom:18px">' +
      esc(picked.inclusions.join(" · ")) +
      (picked.deadline ? " · " + txt("ArriveBy", picked.deadline) : "") +
      "</p>" +
      floorPlan()
    );
  return deals
    .map(
      (d) =>
        '<section class="deal"><div class="deal-top"><small>' +
        txt(d.money?.basis ?? "Deal") +
        "</small><h2>" +
        esc(d.name) +
        '</h2><p class="sub">' +
        esc(d.terms) +
        '</p></div><div class="deal-body">' +
        (d.money
          ? '<div class="row between"><strong class="ticket-price">' +
            amount(d.money.basisAmount) +
            " <small>" +
            txt(d.money.basis) +
            "</small></strong></div>"
          : "") +
        "<ul>" +
        d.inclusions.map((x) => "<li>" + esc(x) + "</li>").join("") +
        (d.money
          ? "<li>" +
            txt(
              "ReserveDeposit",
              t("PriceAmount", String.fromCharCode(3647) + d.money.deposit),
            ) +
            "</li>"
          : "") +
        (d.deadline ? "<li>" + txt("ArriveBy", d.deadline) + "</li>" : "") +
        '</ul><p class="helper">' +
        [
          d.maxPartySize ? t("GuestsMax", d.maxPartySize) : "",
          d.remaining != null ? t("Remaining", d.remaining) : "",
          t("DealWindow", d.useFrom, d.useUntil),
          t("SaleUntil", d.saleUntil),
          d.reason,
          d.opens,
        ]
          .filter(Boolean)
          .map(esc)
          .join(" · ") +
        "</p>" +
        button(
          "secondary",
          "deal",
          txt("DealAndTable") + " →",
          d.id,
          !d.eligible,
        ) +
        "</div></section>",
    )
    .join("");
}
function booking() {
  const s = screen,
    m = s.money;
  const title =
    s.kind === "Tickets"
      ? "ChooseTickets"
      : s.kind === "Deal"
        ? "ChooseDealTable"
        : "ChooseTable";
  return (
    topbar("BookNight", [s.venue, s.dateLabel].filter(Boolean).join(" · ")) +
    '<div class="scroll fly-in"><div class="booking-head choices-head">' +
    steps(1) +
    '</div><div class="booking-controls">' +
    (s.kind !== "Tickets"
      ? '<div class="guest"><div>' +
        txt("Party") +
        '<small class="muted" style="display:block;font-size:9px;margin-top:4px">' +
        txt("ForTables") +
        "</small></div>" +
        count(
          t("Party"),
          s.party,
          action("guests", -1),
          action("guests", 1),
          1,
          s.partyLimit,
        ) +
        "</div>"
      : "") +
    '</div><div class="tabs" role="tablist">' +
    ["Table", "Tickets", "Deal"]
      .map(
        (k) =>
          '<button role="tab" aria-selected="' +
          (k === s.kind) +
          '" class="' +
          (k === s.kind ? "active" : "") +
          '"' +
          action("kind", k) +
          ">" +
          txt(k) +
          (k === "Deal" && s.deals?.length
            ? "<em>" + s.deals.length + "</em>"
            : "") +
          "</button>",
      )
      .join("") +
    '</div><div class="pad" role="tabpanel">' +
    msg() +
    stateMessage() +
    (s.loading
      ? '<p class="sub">' + txt("Loading") + "</p>"
      : s.kind === "Tickets"
        ? ticketPanel()
        : s.kind === "Deal"
          ? dealPanel()
          : floorPlan()) +
    (s.retries ?? [])
      .map((r) =>
        button("secondary", "recover", txt("ResumeHold", r.name), r.id),
      )
      .join("") +
    '</div></div><footer class="sticky"><div class="row"><div class="price"><small>' +
    txt(m ? "PayNow" : title) +
    "</small><strong>" +
    (m ? amount(m.payNow, m.currency) : "—") +
    "</strong></div>" +
    button("primary", "review", txt("Review") + " →", "", !s.review) +
    "</div>" +
    (m && s.kind !== "Tickets"
      ? '<p class="helper">' +
        amount(m.venueBalance, m.currency) +
        " " +
        txt("VenueBalance") +
        "</p>"
      : "") +
    "</footer>"
  );
}
