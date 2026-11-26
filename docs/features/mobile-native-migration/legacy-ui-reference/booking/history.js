"use strict";

function historyBackground(backdrop) {
  if (!backdrop) {
    return '<div class="radar" aria-hidden="true" inert style="background:#15171a url(../radar/streets.svg) center/cover"></div>';
  }
  return '<div aria-hidden="true" inert><header class="topbar">' + ico("back") + '<h2>' + txt("YourBooking") + '</h2></header>' +
    '<div class="success"><div class="success-icon">' + ico("check") + '</div><div class="overline">' + txt("AllSet") +
    '</div><h1>' + txt("GoodNight") + '</h1><p class="sub">' + txt("Confirmed") + '</p><div class="pass"><div class="pass-top">' +
    '<span class="badge">COZY</span><h2>' + esc(backdrop.venue) + '</h2><p class="sub">' + esc(backdrop.title) + '</p></div>' +
    '<div class="pass-body"><div class="summary-grid">' + summaryCell("ServiceNight", backdrop.date) +
    summaryCell("Paid", typeof backdrop.paid === "number" ? amount(backdrop.paid) : backdrop.paid) +
    summaryCell("VenueBalance", typeof backdrop.balance === "number" ? amount(backdrop.balance) : backdrop.balance) + '</div></div></div></div></div>';
}

function historyRow(item, online) {
  const booking = [item.date, item.tableCode ? t("TableName", item.tableCode) : "", item.guests ? t("GuestCount", item.guests) : "",
    item.tickets ? t("Tickets") + " × " + item.tickets : ""].filter(Boolean).map(esc).join(" · ");
  const detail = [item.title !== item.venue ? item.title : "", item.amount].filter(Boolean).map(esc).join(" · ");
  return '<article class="saved-item"><span class="badge">' + txt(item.state) + '</span><h3 style="font-size:15px;margin:7px 0">' +
    esc(item.venue) + '</h3>' + (booking ? '<p>' + booking + '</p>' : "") + (detail ? '<p>' + detail + '</p>' : "") +
    (!online && item.reference ? '<p>' + txt("Reference") + ' · ' + esc(item.reference) + '</p>' : "") +
    (online ? button("text-button", "open", txt(item.state === "Confirmed" ? "ViewPass" : "ViewBooking") + " →", item.id) : "") + '</article>';
}

function historyView() {
  const s = screen;
  const rows = s.rows ?? [];
  if (previousPage !== "history") {
    requestAnimationFrame(() => document.querySelector(".modal .round")?.focus({preventScroll: true}));
  }
  let body = s.status ? '<p role="status">' + esc(s.status) + '</p>' : "";
  if (s.mode === "signedOut") {
    body += button("primary", "login", txt("SignIn"));
  } else if (s.mode === "offline" || s.mode === "online") {
    if (s.mode === "online") {
      body += '<p>' + txt(rows.length ? "HistoryIntro" : "HistoryEmpty") + '</p>';
    }
    for (const alert of s.alerts ?? []) {
      body += '<article class="saved-item"><h3 style="font-size:15px;margin:7px 0">' + esc(alert.title) + '</h3><p>' +
        esc(alert.delivered) + '</p>' + (alert.unread ? button("text-button", "read", txt("MarkRead"), alert.id) : "") + '</article>';
    }
    body += rows.map(item => historyRow(item, s.mode === "online")).join("");
    if (s.mode === "offline") {
      body += button("primary", "retry", txt("TryAgain"));
    } else if (!rows.length) {
      body += button("primary", "radar", txt("BrowseRadar"));
    }
  }
  return historyBackground(s.backdrop) + '<div class="overlay">' +
    '<button tabindex="-1" aria-hidden="true" style="position:absolute;inset:0" data-act="back"></button>' +
    '<section class="modal scroll fly-in" style="position:relative" role="dialog" aria-modal="true" aria-labelledby="historyTitle">' +
    round("back", "close", t("Close")) + '<div class="grip"></div><h2 id="historyTitle" tabindex="-1">' + txt("HistoryTitle") + '</h2>' +
    body + '</section></div>';
}
