"use strict";
let formKey = "",
  formName = "",
  accepted = false,
  deadline = 0;
function summaryCell(key, value) {
  return value == null || value === ""
    ? ""
    : "<div><small>" +
        txt(key) +
        "</small><strong>" +
        esc(value) +
        "</strong></div>";
}
function selectionSummary() {
  const s = screen;
  const ticketCount = (s.lines ?? []).reduce((sum, l) => sum + l.quantity, 0);
  return (
    '<div class="summary-grid">' +
    summaryCell("ServiceNight", s.date) +
    summaryCell(
      s.arrival ? "ArrivalTime" : "FirstShow",
      s.arrival || s.starts,
    ) +
    summaryCell("Choice", s.table ? t("TableName", s.table) : s.title) +
    summaryCell(
      s.kind === "Tickets" ? "Tickets" : "Guests",
      s.kind === "Tickets" ? ticketCount : s.guests,
    ) +
    "</div>"
  );
}
function lineSummary() {
  return (screen.lines ?? [])
    .map(
      (l) =>
        (screen.kind === "Tickets"
          ? row(
              l.name + " × " + l.quantity,
              amount(l.unitPrice * l.quantity, screen.money?.currency),
            )
          : '<p class="sub">' + esc(l.name) + " × " + l.quantity + "</p>") +
        (l.inclusions ?? [])
          .map((i) => '<p class="helper">' + esc(i) + "</p>")
          .join(""),
    )
    .join("");
}
function review() {
  const s = screen;
  return (
    topbar("ReviewTitle") +
    '<form class="scroll fly-in" id="reviewForm"><div class="booking-head"><h1>' +
    txt("LastLook") +
    '</h1><p class="sub">' +
    txt("NightTogether") +
    "</p>" +
    steps(2) +
    '</div><div class="pad" style="padding-top:17px"><div class="review-card"><div class="review-header"><div class="mini-photo"></div><div><h2>' +
    esc(s.venue) +
    '</h2><span class="sub">' +
    esc(s.title) +
    '</span></div></div><div class="review-body">' +
    selectionSummary() +
    (s.kind === "Deal"
      ? '<div class="pill" style="display:inline-block;margin-bottom:9px">' +
        esc(s.title) +
        "</div>"
      : "") +
    (s.kind === "Tickets" ? lineSummary() : "") +
    moneyLines(s.money, true) +
    '<p class="helper">' +
    txt(
      s.kind === "Tickets"
        ? "AdmissionOnly"
        : s.money?.basis === "FixedPackage"
          ? "PackageHelp"
          : "MinimumHelp",
    ) +
    '</p></div></div><label class="contact-label" for="bookingName">' +
    txt("BookingName") +
    '</label><input class="contact-input" id="bookingName" placeholder="' +
    txt("NameExample") +
    '" maxlength="60" required value="' +
    esc(formName) +
    '"><p class="helper">' +
    txt("NameHelp") +
    '</p><div class="notice">' +
    esc(s.terms) +
    '</div><label class="check"><input id="consent" type="checkbox" ' +
    (accepted ? "checked" : "") +
    " required><span>" +
    txt("Consent") +
    '</span></label><button class="text-button" type="button" data-local="policy">' +
    txt("ViewPolicy") +
    "</button>" +
    msg() +
    '</div></form><footer class="sticky"><div class="row"><div class="price"><small>' +
    txt("PayNow") +
    "</small><strong>" +
    amount(s.price, s.money?.currency) +
    '</strong></div><button id="pay" class="primary" type="submit" form="reviewForm">' +
    txt("PayAction") +
    " " +
    ico("check") +
    '</button></div><p class="helper" id="clock" aria-live="off"></p></footer>'
  );
}
function pass() {
  const s = screen;
  return (
    topbar("YourBooking") +
    '<div class="scroll fly-in"><div class="success"><div class="success-icon">' +
    ico("check") +
    '</div><div class="overline">' +
    txt("AllSet") +
    "</div><h1>" +
    txt("GoodNight") +
    '</h1><p class="sub">' +
    txt("Confirmed") +
    '</p><div class="pass"><div class="pass-top"><span class="badge">COZY / ' +
    txt(s.kind === "Tickets" ? "AdmissionBadge" : "Reservation") +
    "</span><h2>" +
    esc(s.venue) +
    '</h2><p class="sub">' +
    esc(s.title) +
    '</p></div><div class="pass-body"><div class="summary-grid">' +
    summaryCell("BookedFor", s.partyName) +
    summaryCell("Reference", s.reference) +
    summaryCell("ServiceNight", s.date) +
    summaryCell(
      s.arrival ? "ArrivalTime" : "FirstShow",
      s.arrival || s.starts,
    ) +
    summaryCell(
      s.table ? "Choice" : "Tickets",
      s.table
        ? s.table + " · " + t("GuestCount", s.guests)
        : (s.lines ?? []).reduce((sum, l) => sum + l.quantity, 0),
    ) +
    summaryCell(
      "Paid",
      s.money
        ? amount(s.paid, s.money.currency)
        : null,
    ) +
    "</div>" +
    (s.kind !== "Tickets" && s.money
      ? row(t("VenueBalance"), amount(s.money.venueBalance, s.money.currency))
      : "") +
    lineSummary() +
    (s.codes?.length ? '<button class="demo-stamp" data-local="qr">'+txt("ShowQR")+'</button>' :
      s.status ? '<div class="demo-stamp">'+esc(s.status)+'</div>' : "") +
    "</div></div>" +
    button("secondary wide", "history", txt("MyBookings")) +
    button("text-button roomy", "radar", txt("BackRadar") + " →") +
    "</div></div>"
  );
}
function payment() {
  const s = screen;
  return (
    topbar("YourBooking") +
    '<div class="scroll fly-in"><div class="booking-head"><h1>' +
    esc(s.state) +
    '</h1><p class="sub">' +
    esc(s.title) +
    '</p></div><div class="pad"><div class="review-card"><div class="review-body">' +
    selectionSummary() +
    row(t("Reference"), esc(s.reference)) +
    (s.support ? '<p class="helper">' + esc(s.support) + "</p>" : "") +
    (s.reason ? '<p class="notice">' + esc(s.reason) + "</p>" : "") +
    "</div></div>" +
    msg() +
    (s.hosted ? button("primary wide", "hosted", txt("OpenCheckout")) : "") +
    (s.recover
      ? button("secondary wide", "recover-checkout", txt("ResumeCheckout"))
      : "") +
    button("text-button roomy", "check", txt("CheckStatus")) +
    '</div></div><footer class="sticky"><div class="row">' +
    button("primary", "history", txt("MyBookings")) +
    button("text-button", "radar", txt("BackRadar")) +
    "</div></footer>"
  );
}
function updateForm() {
  if (screen.page !== "review") return;
  const remaining = Math.max(0, Math.ceil((deadline - Date.now()) / 1000));
  const label = $("#clock"),
    pay = $("#pay");
  if (label)
    label.textContent = remaining
      ? t(
          "HoldClock",
          Math.floor(remaining / 60),
          String(remaining % 60).padStart(2, "0"),
        )
      : t("Expired");
  if (pay)
    pay.disabled =
      !screen.enabled || !remaining || !formName.trim() || !accepted;
}
setInterval(updateForm, 1000);
const overlay = document.getElementById("overlay");
document.addEventListener("click", (e) => {
  const local = e.target.closest("[data-local]");
  if (local) {
    if (local.dataset.local === "policy")
      overlay.innerHTML =
        '<div class="overlay"><section class="modal" role="dialog" aria-modal="true"><button class="round" data-local="close" aria-label="' +
        txt("Close") +
        '">' +
        ico("close") +
        '</button><div class="grip"></div><h2>' +
        txt("ViewPolicy") +
        "</h2><p>" +
        esc(screen.terms) +
        "</p></section></div>";
    else if(local.dataset.local==="qr" && screen.page==="pass" && screen.codes?.length){
      const codes=screen.codes.map(c=>'<h3>'+esc(c.label)+'</h3><img class="qr" src="'+esc(c.img)+'" alt="'+esc(c.label)+'"><p class="code">'+esc(c.code)+'</p>').join("");
      overlay.innerHTML='<div class="overlay"><section class="modal" role="dialog" aria-modal="true"><button class="round" data-local="close" aria-label="'+txt("Close")+'">'+ico("close")+'</button><div class="grip"></div>'+codes+'</section></div>';
    }
    else if (local.dataset.local === "close") overlay.replaceChildren();
    return;
  }
  const b = e.target.closest("[data-act]");
  if (!b || b.disabled) return;
  e.preventDefault();
  send(b.dataset.act, b.dataset.value ?? "");
});
document.addEventListener("change", (e) => {
  if (e.target.id === "arrivals") send("arrival", e.target.value);
  else if (e.target.id === "event") send("event", e.target.value);
  else if (e.target.id === "consent") {
    accepted = e.target.checked;
    updateForm();
  }
});
document.addEventListener("input", (e) => {
  if (e.target.id === "bookingName") {
    formName = e.target.value;
    updateForm();
  }
});
document.addEventListener("submit", (e) => {
  if (e.target.id !== "reviewForm") return;
  e.preventDefault();
  if ($("#pay")?.disabled) return;
  $("#pay").disabled = true;
  send(
    "pay",
    JSON.stringify({
      name: formName.trim(),
      consent: accepted,
      policy: screen.policy,
    }),
  );
});
let appending = false;

// Booking counters, availability and prices share one scroll surface. Preserve
// existing controls while applying the changed parts of a new snapshot.
function patchBookingChildren(parent, template) {
  const children = Array.from(template.childNodes);
  children.forEach((next, i) => {
    const node = parent.childNodes[i];
    if (!node) {
      parent.append(next);
    } else if (node.nodeName !== next.nodeName) {
      node.replaceWith(next);
    } else if (!node.isEqualNode(next)) {
      if (node.nodeType === Node.TEXT_NODE) {
        node.data = next.data;
        return;
      }
      for (const name of node.getAttributeNames()) {
        if (name === "open" && node.localName === "details") continue;
        if (!next.hasAttribute(name)) node.removeAttribute(name);
      }
      for (const attr of next.attributes) {
        if (node.getAttribute(attr.name) !== attr.value) node.setAttribute(attr.name, attr.value);
      }
      const selectedValue = node.localName === "select" ? next.value : null;
      patchBookingChildren(node, next);
      if (selectedValue !== null && node.value !== selectedValue) node.value = selectedValue;
    }
  });
  while (parent.childNodes.length > children.length) parent.lastChild.remove();
}

window.cozyBooking = {
  dismissOverlay() {
    if (!overlay.firstElementChild) return false;
    overlay.replaceChildren();
    return true;
  },
  render(data) {
    const s = data.screen,
      samePage = previousPage === s.page,
      sameNight = s.date === previousDate;
    const scroll = samePage ? $(".scroll")?.scrollTop || 0 : 0,
      strip = $(".dates")?.scrollLeft || 0;
    const focused = document.activeElement,
      focusId = focused?.id,
      focusAction = focused?.dataset.act,
      focusValue = focused?.dataset.value;
    const priorNotice = screen.notice,
      newCount = s.dates?.length || 0;
    if (
      !samePage ||
      newCount !== screen.dates?.length ||
      s.error ||
      s.notice !== screen.notice
    )
      appending = false;
    const listOpen = $(".table-list")?.open;
    if (overlay.querySelector(".qr") && JSON.stringify(screen.codes?.map(c => c.code)) !== JSON.stringify(s.codes?.map(c => c.code)))
      overlay.replaceChildren();
    labels = data.labels;
    locale = data.locale || "th-TH";
    screen = s;
    document.documentElement.lang = locale;
    if (s.page === "review") {
      const key = JSON.stringify([s.id, s.policy, s.terms, s.price, s.money]);
      if (key !== formKey) {
        formKey = key;
        formName = s.partyName || "";
        accepted = !!s.agreed;
      }
      deadline = Date.now() + s.remainingMs;
    }
    const html =
      s.page === "venue"
        ? venue()
        : s.page === "booking"
          ? booking()
          : s.page === "review"
            ? review()
            : s.page === "pass"
              ? pass()
              : s.page === "payment"
                ? payment()
                : s.page === "history"
                  ? historyView()
                  : topbar("YourBooking") +
                    '<div class="pad">' +
                    msg() +
                    "</div>";
    if (s.page !== "pass" || !s.codes?.length) {
      if (!overlay.querySelector("[data-local=close]") || overlay.querySelector(".qr")) overlay.replaceChildren();
    }
    if (s.page === "booking" && samePage && sameNight) {
      const template = document.createElement("template");
      template.innerHTML = html;
      patchBookingChildren(view, template.content);
    } else {
      view.innerHTML = html;
    }
    const hero = $(".hero"),
      cover = imgUrl(s.cover);
    if (hero && cover) {
      hero.style.backgroundImage = "url(" + JSON.stringify(cover) + ")";
      hero.style.backgroundSize = "cover";
      hero.style.backgroundPosition = "center";
    }
    const dates = $(".dates");
    if (dates) {
      dates.scrollLeft = strip;
      if (!samePage || !sameNight) {
        const current = dates.querySelector(".active");
        if (current)
          dates.scrollLeft = Math.max(
            0,
            current.offsetLeft -
              dates.clientWidth / 2 +
              current.offsetWidth / 2,
          );
      }
      dates.addEventListener(
        "scroll",
        () => {
          if (
            s.next &&
            !appending &&
            dates.scrollLeft > 0 &&
            dates.scrollLeft + dates.clientWidth >= dates.scrollWidth - 40
          ) {
            appending = true;
            send("append");
          }
        },
        { passive: true },
      );
    }
    if (
      $(".table-list") &&
      listOpen &&
      samePage &&
      sameNight &&
      previousKind === s.kind
    )
      $(".table-list").open = true;
    if (samePage && sameNight && $(".scroll")) $(".scroll").scrollTop = scroll;
    if (samePage && !focused?.isConnected && focusId)
      document.getElementById(focusId)?.focus({ preventScroll: true });
    else if (samePage && !focused?.isConnected && focusAction)
      [...document.querySelectorAll("[data-act]")]
        .find(
          (b) =>
            b.dataset.act === focusAction && b.dataset.value === focusValue,
        )
        ?.focus({ preventScroll: true });
    if (s.notice && s.notice !== priorNotice) {
      const toast = $("#toast");
      toast.textContent = s.notice;
      toast.classList.add("visible");
      clearTimeout(toast.timer);
      toast.timer = setTimeout(() => toast.classList.remove("visible"), 2000);
    }
    previousPage = s.page;
    previousDate = s.date;
    previousKind = s.kind;
    updateForm();
  },
};
