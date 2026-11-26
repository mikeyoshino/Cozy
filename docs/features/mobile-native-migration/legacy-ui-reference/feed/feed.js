(() => {
  "use strict";
  const $ = (q, r = document) => r.querySelector(q),
    $$ = (q, r = document) => [...r.querySelectorAll(q)];
  const esc = (v) =>
    String(v ?? "").replace(
      /[&<>"']/g,
      (c) =>
        ({
          "&": "&amp;",
          "<": "&lt;",
          ">": "&gt;",
          '"': "&quot;",
          "'": "&#39;",
        })[c],
    );
  const icon = (n) =>
    `<svg class="icon" aria-hidden="true"><use href="#i-${n}"></use></svg>`;
  let labels = {},
    locale = "th-TH",
    sequence = 0,
    epoch = 0,
    feedEpoch = 0,
    overlayEpoch = 0,
    focusBefore = null;
  const waiting = new Map(),
    queue = [];
  let sending = false;
  let bridgeSession = null;
  const galleryPositions = new Map();
  function dispatch() {
    if (sending || !queue.length) return;
    sending = true;
    const message = queue.shift();
    location.href =
      "https://feed.invalid/request?" +
      encodeURIComponent(JSON.stringify(message));
    setTimeout(() => {
      sending = false;
      dispatch();
    }, 35);
  }
  function native(action, body = {}) {
    return new Promise((resolve, reject) => {
      const id = String(++sequence);
      const timer = setTimeout(() => {
        waiting.delete(id);
        reject(new Error("NetworkError"));
      }, 120000);
      waiting.set(id, { resolve, reject, timer });
      queue.push({ id, action, body, session: bridgeSession });
      dispatch();
    });
  }
  const api = (method, path, data, key) =>
    native("api", { method, path, data, key });
  const get = (path) => api("GET", path),
    key = () =>
      globalThis.crypto?.randomUUID?.() ||
      "xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx".replace(/[xy]/g, (c) => {
        const r = (Math.random() * 16) | 0;
        return (c === "x" ? r : (r & 3) | 8).toString(16);
      });
  const t = (k) => labels[k] || labels.NetworkError || k;
  const btn = (action, label, extra = "", symbol = "") =>
    `<button data-action="${action}" ${extra}>${symbol ? icon(symbol) : ""}${esc(t(label))}</button>`;
  const emptyDraft = () => ({
    text: "",
    mentions: [],
    photos: [],
    venue: null,
    key: key(),
  });
  let state = {
      posts: [],
      cursor: null,
      hasMore: false,
      loading: false,
      mode: "all",
      q: "",
      saved: false,
      me: null,
      unread: 0,
      location: null,
    },
    draft = emptyDraft(),
    pending = [],
    reply = { text: "", mentions: [], rootId: null, key: key() },
    thread = null,
    profile = null,
    report = null,
    polling = false;
  function toast(message) {
    const el = $("#toast");
    el.textContent = message;
    el.classList.add("show");
    setTimeout(() => el.classList.remove("show"), 3200);
  }
  function error(e) {
    toast(t(e.message));
    const el = $("#sheetError");
    if (el) el.textContent = t(e.message);
  }
  function safeImage(url) {
    return /^(https?:|data:image\/)/.test(url || "") ? esc(url) : "";
  }
  function avatar(person) {
    return `<span class="avatar">${person?.avatarUrl ? `<img src="${safeImage(person.avatarUrl)}" alt="">` : esc((person?.displayName || "C").slice(0, 2))}</span>`;
  }
  function time(value) {
    return value
      ? new Date(value).toLocaleString(locale, {
          day: "numeric",
          month: "short",
          hour: "2-digit",
          minute: "2-digit",
        })
      : esc(t("Processing"));
  }
  function rich(text, mentions = []) {
    let at = 0,
      out = "";
    for (const m of [...mentions].sort((a, b) => a.start - b.start)) {
      if (m.start < at || m.start + m.length > text.length) continue;
      out +=
        esc(text.slice(at, m.start)) +
        `<button class="mention" data-action="person" data-id="${esc(m.userId)}">${esc(text.slice(m.start, m.start + m.length))}</button>`;
      at = m.start + m.length;
    }
    return out + esc(text.slice(at));
  }
  function card(p) {
    return `<article class="post" data-id="${p.id}" id="post-${p.id}"><header class="post-header"><button data-action="person" data-id="${p.author.id}" aria-label="${esc(p.author.displayName)}">${avatar(p.author)}</button><div><button class="author-name" data-action="person" data-id="${p.author.id}"><strong>${esc(p.author.displayName)}</strong></button><div class="post-meta">${p.venue ? `<button data-action="venue" data-id="${p.venue.id}" data-name="${esc(p.venue.name)}">${icon("pin")}${esc(p.venue.name)}</button>` : icon("globe") + esc(t("Everyone"))}</div></div><button class="post-more" data-action="menu" data-id="${p.id}" aria-label="${esc(t("More"))}">${icon("more")}</button></header>${
      p.media?.length
        ? `<div class="post-media carousel" data-gallery="${p.id}">${p.media
            .map((m, i) => {
              const v =
                m.variants.find((x) => x.type.toLowerCase() === "medium") ||
                m.variants.find((x) => x.type.toLowerCase().includes("feed")) ||
                [...m.variants].sort((a, b) => b.width - a.width)[0];
              return `<div class="gallery-slide"><img loading="lazy" src="${safeImage(v?.url)}" alt="${esc(t("Photo"))} ${i + 1}" data-retry-image></div>`;
            })
            .join(
              "",
            )}</div>${p.media.length > 1 ? `<div class="gallery-dots" id="dots-${p.id}">${p.media.map((_, i) => `<i class="${i ? "" : "active"}"></i>`).join("")}</div>` : ""}`
        : ""
    }<div class="post-actions"><button class="heart ${p.liked ? "active" : ""}" data-action="like" data-id="${p.id}" aria-label="${esc(t(p.liked ? "Unlike" : "Like"))}" aria-pressed="${p.liked}">${icon("heart")}</button><button class="like-count" data-action="likers" data-id="${p.id}">${p.likeCount || esc(t("Like"))}</button><button data-action="comments" data-id="${p.id}" aria-label="${esc(t("Comments"))}">${icon("comment")}<span>${p.commentCount || esc(t("Reply"))}</span></button><button class="saved ${p.saved ? "active" : ""}" data-action="save" data-id="${p.id}" aria-label="${esc(t(p.saved ? "Unsave" : "Save"))}" aria-pressed="${p.saved}">${icon("bookmark")}</button></div><div class="post-caption-area">${p.likeCount > 0 && p.likePreview?.length ? `<button class="liked-by" data-action="likers" data-id="${p.id}"><span class="liker-stack">${p.likePreview.slice(0, 3).map(avatar).join("")}</span><span>${esc(t("LikedBy"))} <strong>${esc(p.likePreview[0].displayName)}</strong>${p.likeCount > 1 ? " " + esc(t("AndOthers")) : ""}</span></button>` : ""}${p.text ? `<p class="post-copy"><strong>${esc(p.author.displayName)}</strong> ${rich(p.text, p.mentions)}</p>` : ""}${p.commentPreview ? `<button class="reply-preview" data-action="comments" data-id="${p.id}"><strong>${esc(p.commentPreview.author.displayName)}</strong> ${esc(p.commentPreview.text)}</button>` : ""}<p class="post-timestamp">${time(p.publishedAt)}</p></div></article>`;
  }
  function nav() {
    return `<nav class="social-nav" aria-label="${esc(t("Navigation"))}">${[
      ["home", "home", "Home"],
      ["radar", "pin", "Radar"],
      ["saved", "bookmark", "Saved"],
      ["tickets", "ticket", "Tickets"],
      ["me", "user", "You"],
    ]
      .map(
        ([a, i, l]) =>
          `<button data-action="${a}" class="${(state.saved ? a === "saved" : a === "home") ? "active" : ""}">${icon(i)}${esc(t(l))}</button>`,
      )
      .join("")}</nav>`;
  }
  function render() {
    const scroll = $("#feedScroll")?.scrollTop || 0;
    $$("#view [data-gallery]").forEach((gallery) =>
      galleryPositions.set(gallery.dataset.gallery, gallery.scrollLeft),
    );
    const galleries = new Map(
      $$("#view [data-gallery]").map((gallery) => [
        gallery.dataset.gallery,
        gallery,
      ]),
    );
    const template = document.createElement("template");
    template.innerHTML = `<section class="social compact-feed"><header class="home-header"><button class="round" data-action="compose" aria-label="${esc(t("CreatePost"))}"><svg class="icon" viewBox="0 0 24 24"><path d="M12 4v16M4 12h16"/></svg></button><button class="cozy-wordmark" data-action="search" aria-label="${esc(t("Search"))}">Cozy<span>.</span></button><button class="round activity-heart" data-action="notifications" aria-label="${esc(t("Notifications"))}">${icon("heart")}${state.unread ? '<span class="activity-dot"></span>' : ""}</button></header><div class="scroll" id="feedScroll">${state.saved ? `<div class="saved-heading"><h2>${esc(t("SavedPosts"))}</h2>${btn("home", "Back")}</div>` : ""}${pending.map((p) => `<div class="pending-card"><strong>${esc(t(p.status === "Failed" ? "PublishFailed" : "Processing"))}</strong><p>${esc(p.text)}</p>${p.status === "Failed" ? (p.retryable ? btn("retry-post", "Retry", `data-id="${p.postId}"`) : "") + btn("discard-pending", "Delete", `data-id="${p.postId}"`) : ""}</div>`).join("")}${state.posts.map(card).join("")}${state.loading && !state.posts.length ? '<div class="skeleton" aria-busy="true"></div>' : !state.posts.length ? `<div class="social-empty">${esc(t(state.saved ? "EmptySaved" : "EmptyFeed"))}</div>` : ""}${state.error ? `<div class="feed-error">${esc(t(state.error))}${btn("refresh", "Retry")}</div>` : state.hasMore ? `<div class="feed-end">${btn("more", "LoadMore", state.loading ? "disabled" : "")}</div>` : !state.loading ? `<div class="feed-end">${esc(t("CaughtUp"))}</div>` : ""}</div>${nav()}</section>`;
    $$("[data-gallery]", template.content).forEach((next) => {
      const previous = galleries.get(next.dataset.gallery);
      if (!previous) return;
      const before = $$("img", previous).map((img) => img.getAttribute("src"));
      const after = $$("img", next).map((img) => img.getAttribute("src"));
      if (JSON.stringify(before) === JSON.stringify(after))
        next.replaceWith(previous);
    });
    $("#view").replaceChildren(template.content);
    $("#feedScroll").scrollTop = scroll;
    $$("#view [data-gallery]").forEach((gallery) => {
      gallery.scrollLeft = galleryPositions.get(gallery.dataset.gallery) || 0;
      const index = Math.round(gallery.scrollLeft / gallery.clientWidth);
      $$(`#dots-${gallery.dataset.gallery} i`).forEach((dot, i) =>
        dot.classList.toggle("active", i === index),
      );
    });
    bindImages();
    $$("[data-gallery]").forEach((g) => {
      g.onscroll = () => {
        const index = Math.round(g.scrollLeft / g.clientWidth);
        $$(`#dots-${g.dataset.gallery} i`).forEach((dot, i) =>
          dot.classList.toggle("active", i === index),
        );
      };
    });
    $("#feedScroll").addEventListener(
      "scroll",
      () => {
        const el = $("#feedScroll");
        if (
          el.scrollTop + el.clientHeight > el.scrollHeight - 350 &&
          state.hasMore &&
          !state.loading
        )
          load(true);
      },
      { passive: true },
    );
  }
  function bindImages() {
    $$("img[data-retry-image]").forEach(
      (img) =>
        (img.onerror = () => {
          img.classList.add("failed");
          if (img.nextElementSibling) return;
          const b = document.createElement("button");
          b.className = "photo-retry";
          b.textContent = t("RetryImage");
          b.onclick = () => {
            b.remove();
            img.src = img.src;
          };
          img.after(b);
        }),
    );
  }
  async function load(more = false, retain = false) {
    const generation = ++feedEpoch;
    state.loading = true;
    state.error = null;
    if (!more) {
      state.cursor = null;
      if (!retain) state.posts = [];
    }
    render();
    try {
      const query = new URLSearchParams({
        limit: "20",
        mode: state.mode,
        q: state.q,
      });
      if (more && state.cursor) query.set("cursor", state.cursor);
      if (state.location) {
        query.set("latitude", state.location.latitude);
        query.set("longitude", state.location.longitude);
      }
      const page = await get(
        (state.saved ? "/api/v2/me/feed/saved" : "/api/v2/feed") + "?" + query,
      );
      if (generation !== feedEpoch) return;
      state.posts = more
        ? [
            ...state.posts,
            ...page.items.filter(
              (p) => !state.posts.some((x) => x.id === p.id),
            ),
          ]
        : page.items;
      state.cursor = page.nextCursor;
      state.hasMore = page.hasMore;
    } catch (e) {
      if (generation === feedEpoch) state.error = e.message;
    } finally {
      if (generation === feedEpoch) {
        state.loading = false;
        render();
      }
    }
  }
  function close() {
    overlayEpoch++;
    $("#overlay").innerHTML = "";
    focusBefore?.focus?.();
    focusBefore = null;
  }
  function modal(title, content, klass = "") {
    overlayEpoch++;
    focusBefore = focusBefore || document.activeElement;
    $("#overlay").innerHTML =
      `<div class="overlay"><section class="modal social-dialog ${klass}" role="dialog" aria-modal="true" aria-label="${esc(t(title))}" tabindex="-1"><div class="grip"></div><header><h2>${esc(t(title))}</h2><button class="round" data-action="close" aria-label="${esc(t("Close"))}">${icon("close")}</button></header>${content}<p class="state-error" id="sheetError" role="alert"></p></section></div>`;
    $(".modal").focus();
  }
  const saveDraft = () =>
    native("journal", {
      name: "draft",
      value: { ...draft, photos: draft.photos.map(({ preview, ...p }) => p) },
    });
  const savePending = () =>
    native("journal", { name: "pending", value: pending });
  function composer() {
    modal(
      "CreatePost",
      `<div class="compose-user">${avatar(state.me)}<strong>${esc(state.me?.displayName || t("You"))}</strong></div><textarea id="composeText" class="compose-input" maxlength="500" placeholder="${esc(t("ComposePlaceholder"))}" aria-label="${esc(t("PostText"))}">${esc(draft.text)}</textarea><div class="suggestions" id="mentions"></div><div class="compose-meta"><span>${esc(t("MentionHint"))}</span><span id="counter">${draft.text.length}/500</span></div><div class="photo-draft" id="draftPhotos"></div><div id="draftVenue">${draft.venue ? `<button data-action="checkin">${icon("pin")}${esc(draft.venue.name)}</button>${btn("remove-venue", "Remove")}` : ""}</div><div class="sheet-actions">${btn("photos", "Photos", "", "image")}${btn("checkin", "CheckIn", "", "pin")}${btn("emoji", "Emoji", "", "smile")}${btn("mention", "Mention", "", "at")}</div><div id="emoji"></div><button class="primary" data-action="publish" id="publish">${esc(t("Publish"))}</button><p class="helper">${esc(t("PhotoLimits"))}</p>`,
    );
    paintPhotos();
    $("#composeText").setSelectionRange(
      draft.caret ?? draft.text.length,
      draft.caret ?? draft.text.length,
    );
    $("#composeText").addEventListener("input", () => {
      draft.caret = $("#composeText").selectionStart;
      draft.text = $("#composeText").value;
      draft.mentions = draft.mentions.filter(
        (m) => draft.text.slice(m.start, m.start + m.length) === m.label,
      );
      draft.key = key();
      $("#counter").textContent = draft.text.length + "/500";
      saveDraft().catch(error);
      ready();
      suggest($("#composeText"), "compose");
    });
    ready();
  }
  function ready() {
    const b = $("#publish");
    if (b)
      b.disabled =
        draft.busy ||
        !(draft.text.trim() || draft.photos.length || draft.venue) ||
        draft.photos.some((p) => !p.mediaId) ||
        draft.text.length > 500;
  }
  function paintPhotos() {
    const el = $("#draftPhotos");
    if (!el) return;
    el.innerHTML = draft.photos
      .map(
        (p) =>
          `<figure>${p.preview ? `<img src="${safeImage(p.preview)}" alt="${esc(t("Photo"))}">` : icon("image")}<small>${esc(t(p.status || "Processing"))}</small>${p.status === "Failed" && p.retryable !== false ? btn("retry-photo", "Retry", `data-id="${p.id}"`) : ""}${btn("remove-photo", "Remove", `data-id="${p.id}"`)}</figure>`,
      )
      .join("");
    ready();
  }
  async function upload(p) {
    p.status = "Uploading";
    paintPhotos();
    try {
      Object.assign(p, await native("upload", { id: p.id }));
      await saveDraft();
      poll();
    } catch (e) {
      p.status = "Failed";
      await saveDraft();
      error(e);
    }
    paintPhotos();
  }
  async function pick() {
    if (draft.photos.length >= 4) return;
    try {
      const photos = await native("pick");
      draft.photos.push(...photos);
      await saveDraft();
      paintPhotos();
      for (const p of photos) await upload(p);
    } catch (e) {
      error(e);
    }
  }
  async function publish() {
    if (draft.busy) return;
    draft.busy = true;
    ready();
    const payload = {
      text: draft.text,
      venueId: draft.venue?.id || null,
      mediaIds: draft.photos.map((p) => p.mediaId),
      mentions: draft.mentions.map(({ userId, start, length }) => ({
        userId,
        start,
        length,
      })),
    };
    try {
      await saveDraft();
      const result = await api(
        "POST",
        "/api/v2/feed/posts",
        payload,
        draft.key,
      );
      pending.push({ ...result, text: draft.text });
      await savePending();
      for (const photo of draft.photos)
        await native("remove-photo", { id: photo.id });
      draft = emptyDraft();
      await saveDraft();
      close();
      await load(false, true);
      poll();
    } catch (e) {
      error(e);
    } finally {
      draft.busy = false;
      ready();
    }
  }
  async function poll() {
    if (polling) return;
    polling = true;
    const myEpoch = epoch;
    try {
      for (let i = 0; i < 60 && myEpoch === epoch; i++) {
        let active = false,
          changed = false;
        for (const p of pending) {
          if (p.status === "Published" || p.status === "Deleted") continue;
          try {
            const next = await get(`/api/v2/feed/posts/${p.postId}/status`);
            changed ||= p.status !== next.status || p.version !== next.version;
            Object.assign(p, next);
            if (p.status !== "Failed") active = true;
          } catch (e) {
            if (e.message === "LoginRequired") break;
          }
        }
        const previousCount = pending.length;
        pending = pending.filter(
          (p) => p.status !== "Published" && p.status !== "Deleted",
        );
        changed ||= previousCount !== pending.length;
        for (const p of draft.photos) {
          if (!p.mediaId || p.status === "Ready" || p.status === "Failed")
            continue;
          try {
            Object.assign(p, await get(`/api/v2/media/${p.mediaId}/status`));
            active ||= p.status !== "Ready" && p.status !== "Failed";
          } catch {}
        }
        await savePending();
        paintPhotos();
        if (changed) await load(false, true);
        if (!active) break;
        await new Promise((r) => setTimeout(r, 3000));
      }
    } finally {
      polling = false;
    }
  }
  let suggestionTimer,
    searchCounter = 0;
  function suggest(input, target) {
    clearTimeout(suggestionTimer);
    const match = input.value
      .slice(0, input.selectionStart)
      .match(/@([^\s@]*)$/);
    const host = $("#mentions");
    if (!host) return;
    if (!match) {
      host.innerHTML = "";
      return;
    }
    const serial = ++searchCounter,
      overlay = overlayEpoch,
      start = input.selectionStart - match[0].length;
    suggestionTimer = setTimeout(async () => {
      try {
        const result = await get(
          "/api/v2/feed/people?q=" + encodeURIComponent(match[1]),
        );
        if (serial !== searchCounter || overlay !== overlayEpoch) return;
        host.innerHTML = result.items
          .map(
            (p) =>
              `<button class="list-row" data-mention="${esc(p.id)}" data-handle="${esc(p.handle)}" data-start="${start}" data-end="${input.selectionStart}" data-target="${target}">${avatar(p)}${esc(p.displayName)}</button>`,
          )
          .join("");
      } catch (e) {
        error(e);
      }
    }, 220);
  }
  function insertMention(button) {
    const target = button.dataset.target,
      input = $(target === "compose" ? "#composeText" : "#replyText"),
      model = target === "compose" ? draft : reply,
      start = +button.dataset.start,
      end = +button.dataset.end,
      label = "@" + button.dataset.handle;
    input.value =
      input.value.slice(0, start) + label + " " + input.value.slice(end);
    model.text = input.value;
    model.mentions = model.mentions
      .filter((m) => m.start + m.length <= start || m.start >= end)
      .map((m) =>
        m.start >= end
          ? { ...m, start: m.start + label.length + 1 - (end - start) }
          : m,
      );
    model.mentions.push({
      userId: button.dataset.mention,
      start,
      length: label.length,
      label,
    });
    model.key = key();
    $("#mentions").innerHTML = "";
    input.focus();
    input.setSelectionRange(start + label.length + 1, start + label.length + 1);
    if (target === "compose") {
      saveDraft().catch(error);
      ready();
      $("#counter").textContent = draft.text.length + "/500";
    }
  }
  function emoji() {
    const target = $("#composeText") || $("#replyText");
    if (!target) return;
    const host = $("#emoji");
    host.innerHTML = [
      "❤️",
      "🔥",
      "✨",
      "🎶",
      "🥂",
      "🙌",
      "😍",
      "🌙",
      "😊",
      "🎉",
      "💃",
      "🫶",
    ]
      .map((e) => `<button data-emoji="${e}">${e}</button>`)
      .join("");
  }
  async function checkin() {
    modal(
      "CheckIn",
      `<input id="venueSearch" aria-label="${esc(t("SearchVenues"))}" placeholder="${esc(t("SearchVenues"))}"><div id="venues"></div>${btn("compose", "Back")}`,
    );
    let serial = 0;
    const search = async () => {
      const n = ++serial;
      try {
        const page = await get(
          "/api/v2/feed/venues?q=" +
            encodeURIComponent($("#venueSearch")?.value || ""),
        );
        if (n !== serial || !$("#venues")) return;
        $("#venues").innerHTML =
          page.items
            .map(
              (v) =>
                `<button class="list-row" data-venue="${v.id}" data-name="${esc(v.name)}">${icon("pin")}<span>${esc(v.name)}<small class="muted"> ${esc(v.area)}</small></span></button>`,
            )
            .join("") || `<p>${esc(t("NoResults"))}</p>`;
      } catch (e) {
        error(e);
      }
    };
    let timer;
    $("#venueSearch").oninput = () => {
      clearTimeout(timer);
      timer = setTimeout(search, 220);
    };
    await search();
  }
  const post = (id) =>
    state.posts.find((p) => p.id === id) ||
    profile?.posts?.find((p) => p.id === id) ||
    thread?.post;
  const reactions = new Map();
  async function like(id, comment = false) {
    const p = comment ? thread.items.find((c) => c.id === id) : post(id);
    if (!p || reactions.has(id)) return;
    const original = {
      liked: p.liked,
      likeCount: p.likeCount,
      likePreview: p.likePreview,
    };
    p.liked = !p.liked;
    p.likeCount += p.liked ? 1 : -1;
    if (!comment && state.me) {
      const others = (p.likePreview || []).filter(
        (person) => person.id !== state.me.id,
      );
      p.likePreview = p.liked ? [state.me, ...others].slice(0, 3) : others;
    }
    reactions.set(id, true);
    comment ? paintThread() : render();
    try {
      Object.assign(
        p,
        await api(
          p.liked ? "PUT" : "DELETE",
          `/api/v2/feed/${comment ? "comments" : "posts"}/${id}/likes/me`,
        ),
      );
    } catch (e) {
      Object.assign(p, original);
      error(e);
    } finally {
      reactions.delete(id);
      comment ? paintThread() : render();
    }
  }
  async function save(id) {
    const p = post(id);
    if (!p || reactions.has("s" + id)) return;
    reactions.set("s" + id, true);
    const old = p.saved;
    p.saved = !old;
    render();
    try {
      await api(
        p.saved ? "PUT" : "DELETE",
        `/api/v2/feed/posts/${id}/saved/me`,
      );
      if (state.saved && !p.saved)
        state.posts = state.posts.filter((x) => x.id !== id);
    } catch (e) {
      p.saved = old;
      error(e);
    } finally {
      reactions.delete("s" + id);
      render();
    }
  }
  async function peopleList(id, cursor = null) {
    if (!cursor) modal("Likes", '<div id="peopleList"></div>');
    const page = await get(
      `/api/v2/feed/posts/${id}/likes?limit=20${cursor ? "&cursor=" + encodeURIComponent(cursor) : ""}`,
    );
    if (!$("#peopleList")) return;
    $("#peopleMore")?.remove();
    $("#peopleList").insertAdjacentHTML(
      "beforeend",
      page.items
        .map(
          (p) =>
            `<button class="list-row" data-action="person" data-id="${p.id}">${avatar(p)}${esc(p.displayName)}</button>`,
        )
        .join("") || esc(t("NoResults")),
    );
    if (page.hasMore)
      $("#peopleList").insertAdjacentHTML(
        "beforeend",
        btn(
          "more-likers",
          "LoadMore",
          `id="peopleMore" data-id="${id}" data-cursor="${esc(page.nextCursor)}"`,
        ),
      );
  }
  async function comments(id) {
    if (thread?.id !== id)
      reply = { text: "", mentions: [], rootId: null, key: key() };
    thread = { id, post: post(id), items: [], cursor: null, hasMore: false };
    modal(
      "Comments",
      `<div class="thread" id="thread">${esc(t("Loading"))}</div><div class="reply-form"><div class="quick-emoji">${["❤️", "🙌", "🔥", "👏", "😍", "🥂", "✨", "🫶"].map((e) => `<button data-emoji="${e}">${e}</button>`).join("")}</div><div id="replyTo"></div><textarea id="replyText" maxlength="280" aria-label="${esc(t("Reply"))}" placeholder="${esc(t("ReplyPlaceholder"))}">${esc(reply.text)}</textarea><div id="mentions" class="suggestions"></div><div id="emoji"></div><div class="sheet-actions">${btn("emoji", "Emoji", "", "smile")}${btn("mention", "Mention", "", "at")}${btn("send-reply", "Send", 'class="primary"', "send")}</div></div>`,
      "comments-sheet",
    );
    $("#replyText").oninput = () => {
      reply.text = $("#replyText").value;
      reply.mentions = reply.mentions.filter(
        (m) => reply.text.slice(m.start, m.start + m.length) === m.label,
      );
      reply.key = key();
      suggest($("#replyText"), "reply");
    };
    await moreComments();
  }
  async function moreComments() {
    const id = thread.id;
    const page = await get(
      `/api/v2/feed/posts/${id}/comments?limit=20${thread.cursor ? "&cursor=" + encodeURIComponent(thread.cursor) : ""}`,
    );
    if (thread?.id !== id) return;
    thread.items.push(...page.items);
    thread.cursor = page.nextCursor;
    thread.hasMore = page.hasMore;
    paintThread();
  }
  function paintThread() {
    if (!$("#thread") || !thread) return;
    const scroll = $("#thread").scrollTop;
    $("#thread").innerHTML =
      thread.items
        .map(
          (c) =>
            `<div class="comment-item ${c.rootId ? "nested" : ""}"><button data-action="person" data-id="${c.author.id}">${avatar(c.author)}</button><div class="comment-body"><strong>${esc(c.author.displayName)}</strong><p>${rich(c.text, c.mentions)}</p><div class="comment-meta"><span>${time(c.createdAt)}</span>${btn("reply-to", "Reply", `data-id="${c.rootId || c.id}" data-name="${esc(c.author.displayName)}"`)}${c.replyCount && !c.expanded ? btn("replies", "ViewReplies", `data-id="${c.id}"`) : ""}</div></div><button class="comment-heart ${c.liked ? "active" : ""}" data-action="comment-like" data-id="${c.id}" aria-label="${esc(t("Like"))}" aria-pressed="${c.liked}">${icon("heart")}<small>${c.likeCount || ""}</small></button></div>${c.replyCursor ? btn("more-replies", "LoadMore", `data-id="${c.id}" data-cursor="${esc(c.replyCursor)}"`) : ""}`,
        )
        .join("") || `<p class="social-empty">${esc(t("EmptyComments"))}</p>`;
    if (thread.hasMore)
      $("#thread").insertAdjacentHTML(
        "beforeend",
        btn("more-comments", "LoadMore"),
      );
    $("#thread").scrollTop = scroll;
  }
  async function replies(id, cursor) {
    const root = thread.items.find((c) => c.id === id);
    const page = await get(
      `/api/v2/feed/comments/${id}/replies?limit=20${cursor ? "&cursor=" + encodeURIComponent(cursor) : ""}`,
    );
    root.expanded = true;
    root.replyCursor = page.hasMore ? page.nextCursor : null;
    const index = thread.items.findIndex((c) => c.id === id);
    thread.items.splice(
      index + 1,
      0,
      ...page.items.filter((c) => !thread.items.some((x) => x.id === c.id)),
    );
    paintThread();
  }
  async function sendReply() {
    if (!reply.text.trim() || reply.busy) return;
    reply.busy = true;
    const id = thread.id;
    try {
      const result = await api(
        "POST",
        `/api/v2/feed/posts/${id}/comments`,
        {
          text: reply.text,
          rootId: reply.rootId,
          mentions: reply.mentions.map(({ userId, start, length }) => ({
            userId,
            start,
            length,
          })),
        },
        reply.key,
      );
      if (thread.id === id) {
        thread.items.push(result);
        if (thread.post) thread.post.commentCount++;
        reply = { text: "", mentions: [], rootId: null, key: key() };
        $("#replyText").value = "";
        $("#replyTo").innerHTML = "";
        $("#sheetError").textContent = "";
        paintThread();
        render();
      }
    } catch (e) {
      error(e);
    } finally {
      reply.busy = false;
    }
  }
  function menu(id) {
    const p = post(id);
    modal(
      "PostOptions",
      `<div class="menu-list">${btn("save", p.saved ? "Unsave" : "Save", `class="list-row" data-id="${id}"`, "bookmark")}${btn("hide", "Hide", `class="list-row" data-id="${id}"`, "eye-off")}${p.author.id !== state.me?.id ? btn("mute", "Mute", `class="list-row" data-id="${p.author.id}"`) + btn("report", "Report", `class="list-row" data-id="${id}"`, "flag") : ""}${p.allowedActions?.some((a) => a.toLowerCase() === "delete") ? btn("delete-confirm", "Delete", `class="list-row" data-id="${id}"`, "trash") : ""}</div>`,
    );
  }
  async function remove(id, action) {
    const p = post(id);
    if (action === "delete")
      await api(
        "DELETE",
        `/api/v2/feed/posts/${id}?expectedVersion=${p.version}`,
      );
    else if (action === "mute")
      await api("PUT", `/api/v2/feed/people/${id}/muted/me`);
    else await api("PUT", `/api/v2/feed/posts/${id}/hidden/me`);
    state.posts = state.posts.filter((x) =>
      action === "mute" ? x.author.id !== id : x.id !== id,
    );
    close();
    render();
  }
  function reportForm(id) {
    report = { id, reason: null, key: key() };
    modal(
      "Report",
      `<form id="reportForm">${["harassment", "hate", "spam", "privacy", "other"].map((r) => `<label class="list-row"><input type="radio" name="reason" value="${r}" style="width:auto">${esc(t("Reason_" + r))}</label>`).join("")}<button type="submit" class="primary">${esc(t("SendReport"))}</button></form>`,
    );
    $("#reportForm").onsubmit = async (e) => {
      e.preventDefault();
      const reason = $("input[name=reason]:checked")?.value;
      if (!reason) return;
      try {
        await api(
          "POST",
          `/api/v2/feed/posts/${id}/reports`,
          { reason },
          report.key,
        );
        await remove(id, "hide");
        toast(t("ReportSent"));
      } catch (ex) {
        error(ex);
      }
    };
  }
  async function person(id) {
    modal("Profile", esc(t("Loading")));
    const generation = overlayEpoch;
    const p = await get(`/api/v2/feed/people/${id}`);
    if (generation !== overlayEpoch) return;
    profile = { ...p, posts: [], cursor: null };
    modal(
      "Profile",
      `<div class="profile-summary">${avatar(p)}<h2>${esc(p.displayName)}</h2><p class="muted">@${esc(p.handle)}</p><p>${esc(p.bio)}</p><p id="followers">${p.followerCount} ${esc(t("Followers"))}</p>${p.id !== state.me?.id ? btn("follow", p.following ? "Following" : "Follow", `class="primary" data-id="${p.id}" id="follow"`) : btn("account", "Account")}</div><div id="profilePosts"></div>`,
    );
    await profilePosts();
  }
  async function profilePosts() {
    const current = profile;
    const page = await get(
      `/api/v2/feed/people/${current.id}/posts?limit=20${current.cursor ? "&cursor=" + encodeURIComponent(current.cursor) : ""}`,
    );
    if (profile !== current || !$("#profilePosts")) return;
    current.posts.push(...page.items);
    current.cursor = page.nextCursor;
    $("#profilePosts").innerHTML =
      current.posts.map(card).join("") +
      (page.hasMore ? btn("profile-more", "LoadMore") : "");
    bindImages();
  }
  async function follow() {
    const p = profile;
    const b = $("#follow");
    b.disabled = true;
    try {
      Object.assign(
        p,
        await api(
          p.following ? "DELETE" : "PUT",
          `/api/v2/feed/people/${p.id}/followers/me`,
        ),
      );
      b.textContent = t(p.following ? "Following" : "Follow");
      $("#followers").textContent = p.followerCount + " " + t("Followers");
    } finally {
      b.disabled = false;
    }
  }
  let notices = [];
  let noticeCursor = null,
    cutoff = null;
  async function notifications(more = false) {
    if (!more) {
      notices = [];
      noticeCursor = null;
      modal(
        "Notifications",
        `<div class="row between">${btn("read-all", "ReadAll")}</div><div id="notices"></div>`,
      );
    }
    const page = await get(
      "/api/v2/me/feed/notifications?limit=20" +
        (more && noticeCursor
          ? "&cursor=" + encodeURIComponent(noticeCursor)
          : ""),
    );
    if (!$("#notices")) return;
    notices.push(...page.items);
    noticeCursor = page.nextCursor;
    if (!more) cutoff = page.cutoff;
    state.unread = page.unreadCount;
    render();
    $("#notices").innerHTML =
      notices
        .map(
          (n) =>
            `<button class="list-row" data-action="notification" data-id="${n.id}">${avatar(n.actor)}<span class="grow"><strong>${esc(n.actor.displayName)}</strong> ${esc(t("Notice_" + n.kind[0].toUpperCase() + n.kind.slice(1)))}<small class="muted"> ${time(n.createdAt)}</small></span>${n.readAt ? "" : '<span class="activity-dot" style="position:static"></span>'}</button>`,
        )
        .join("") ||
      `<p class="social-empty">${esc(t("EmptyNotifications"))}</p>`;
    if (page.hasMore)
      $("#notices").insertAdjacentHTML(
        "beforeend",
        btn("more-notifications", "LoadMore"),
      );
  }
  async function notification(id) {
    const n = notices.find((x) => x.id === id);
    const read = await api("PUT", `/api/v2/me/feed/notifications/${id}/read`);
    n.readAt = read.readAt;
    state.unread = read.unreadCount;
    render();
    if (!n.available || !n.postId) {
      toast(t("Unavailable"));
      return;
    }
    try {
      const p = await get(`/api/v2/feed/posts/${n.postId}`);
      if (!state.posts.some((x) => x.id === p.id)) state.posts.unshift(p);
      close();
      render();
      document.getElementById("post-" + p.id)?.scrollIntoView();
      if (n.commentId) await comments(p.id);
    } catch {
      toast(t("Unavailable"));
    }
  }
  function search() {
    modal(
      "Search",
      `<input id="feedSearch" value="${esc(state.q)}" placeholder="${esc(t("SearchPosts"))}" aria-label="${esc(t("SearchPosts"))}"><div class="search-tools">${["all", "following", "nearby"].map((m) => btn("mode", m === "all" ? "All" : m === "following" ? "Following" : "Nearby", `data-mode="${m}" class="pill ${state.mode === m ? "active" : ""}"`)).join("")}</div>${btn("apply-search", "Search", 'class="primary"')}`,
    );
  }
  async function mode(value) {
    if (value === "nearby") {
      const location = await native("location");
      if (!location.point) {
        toast(t("LocationDenied"));
        return;
      }
      state.location = location.point;
    }
    state.mode = value;
    search();
  }
  async function action(a, id, b) {
    if ($("#composeText")) draft.caret = $("#composeText").selectionStart;
    switch (a) {
      case "close":
        close();
        break;
      case "home":
        state.saved = false;
        close();
        await load();
        break;
      case "saved":
        state.saved = true;
        close();
        await load();
        break;
      case "compose":
        composer();
        break;
      case "photos":
        await pick();
        break;
      case "publish":
        await publish();
        break;
      case "checkin":
        await checkin();
        break;
      case "remove-venue":
        draft.venue = null;
        draft.key = key();
        await saveDraft();
        composer();
        break;
      case "emoji":
        emoji();
        break;
      case "mention": {
        const el = $("#composeText") || $("#replyText");
        if (el) {
          el.setRangeText("@", el.selectionStart, el.selectionEnd, "end");
          el.dispatchEvent(new Event("input"));
          el.focus();
        }
        break;
      }
      case "remove-photo": {
        const p = draft.photos.find((x) => x.id === id);
        if (p?.mediaId) await api("DELETE", "/api/v2/media/" + p.mediaId);
        await native("remove-photo", { id });
        draft.photos = draft.photos.filter((x) => x.id !== id);
        draft.key = key();
        await saveDraft();
        paintPhotos();
        break;
      }
      case "retry-photo":
        await upload(draft.photos.find((x) => x.id === id));
        break;
      case "discard-pending":
        modal(
          "Delete",
          `<p>${esc(t("DeleteConfirm"))}</p>${btn("remove-pending", "Delete", `class="primary" data-id="${id}"`)}`,
        );
        break;
      case "remove-pending": {
        const failed = pending.find((p) => p.postId === id);
        await api(
          "DELETE",
          `/api/v2/feed/posts/${id}?expectedVersion=${failed.version}`,
        );
        pending = pending.filter((p) => p.postId !== id);
        await savePending();
        close();
        render();
        break;
      }
      case "retry-post": {
        const p = pending.find((x) => x.postId === id);
        Object.assign(
          p,
          await api("POST", `/api/v2/feed/posts/${id}/retry`, {
            expectedVersion: p.version,
          }),
        );
        await savePending();
        poll();
        break;
      }
      case "like":
        await like(id);
        break;
      case "comment-like":
        await like(id, true);
        break;
      case "save":
        await save(id);
        break;
      case "likers":
        await peopleList(id);
        break;
      case "more-likers":
        await peopleList(id, b.dataset.cursor);
        break;
      case "comments":
        await comments(id);
        break;
      case "more-comments":
        await moreComments();
        break;
      case "replies":
      case "more-replies":
        await replies(id, b.dataset.cursor);
        break;
      case "reply-to":
        reply.rootId = id;
        reply.key = key();
        $("#replyTo").innerHTML =
          `<div class="reply-to">${esc(t("ReplyingTo"))} ${esc(b.dataset.name)}${btn("cancel-reply", "Cancel")}</div>`;
        $("#replyText").focus();
        break;
      case "cancel-reply":
        reply.rootId = null;
        reply.key = key();
        $("#replyTo").innerHTML = "";
        break;
      case "send-reply":
        await sendReply();
        break;
      case "menu":
        menu(id);
        break;
      case "hide":
      case "mute":
        await remove(id, a);
        break;
      case "delete-confirm":
        modal(
          "Delete",
          `<p>${esc(t("DeleteConfirm"))}</p>${btn("delete", "Delete", `class="primary" data-id="${id}"`)}`,
        );
        break;
      case "delete":
        await remove(id, a);
        break;
      case "report":
        reportForm(id);
        break;
      case "person":
        await person(id);
        break;
      case "me":
        if (state.me) await person(state.me.id);
        else await native("navigate", { route: "profile" });
        break;
      case "account":
        await native("navigate", { route: "profile" });
        break;
      case "follow":
        await follow();
        break;
      case "profile-more":
        await profilePosts();
        break;
      case "notifications":
        await notifications();
        break;
      case "more-notifications":
        await notifications(true);
        break;
      case "notification":
        await notification(id);
        break;
      case "read-all":
        await api("POST", "/api/v2/me/feed/notifications/read-all", {
          through: cutoff,
        });
        await notifications();
        break;
      case "search":
        search();
        break;
      case "mode":
        await mode(b.dataset.mode);
        break;
      case "apply-search":
        state.q = $("#feedSearch").value;
        state.saved = false;
        close();
        await load();
        break;
      case "refresh":
        await load();
        break;
      case "more":
        await load(true);
        break;
      case "venue":
        await native("navigate", { route: "venue", id, name: b.dataset.name });
        break;
      case "radar":
      case "tickets":
        await native("navigate", { route: a });
        break;
    }
  }
  document.addEventListener("click", (e) => {
    const mention = e.target.closest("[data-mention]");
    if (mention) {
      insertMention(mention);
      return;
    }
    const v = e.target.closest("[data-venue]");
    if (v) {
      draft.venue = { id: v.dataset.venue, name: v.dataset.name };
      draft.key = key();
      saveDraft().catch(error);
      composer();
      return;
    }
    const em = e.target.closest("[data-emoji]");
    if (em) {
      const input = $("#composeText") || $("#replyText");
      if (input) {
        input.setRangeText(
          em.dataset.emoji,
          input.selectionStart,
          input.selectionEnd,
          "end",
        );
        input.dispatchEvent(new Event("input"));
        input.focus();
      }
      return;
    }
    const b = e.target.closest("[data-action]");
    if (b && !b.disabled)
      action(b.dataset.action, b.dataset.id, b).catch(error);
    else if (e.target.classList.contains("overlay")) close();
  });
  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      close();
      return;
    }
    const dialog = $(".modal");
    if (e.key === "Tab" && dialog) {
      const focusable = $$(
        'button:not(:disabled),input,textarea,[tabindex="0"]',
        dialog,
      );
      if (!focusable.length) return;
      const first = focusable[0],
        last = focusable[focusable.length - 1];
      if (
        e.shiftKey &&
        (document.activeElement === first || document.activeElement === dialog)
      ) {
        e.preventDefault();
        last.focus();
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault();
        first.focus();
      }
    }
    if (
      (e.key === "ArrowDown" || e.key === "ArrowUp") &&
      $("#mentions")?.children.length
    ) {
      e.preventDefault();
      const items = $$("button", $("#mentions")),
        index = items.indexOf(document.activeElement);
      items[
        (index + (e.key === "ArrowDown" ? 1 : -1) + items.length) % items.length
      ].focus();
    }
  });
  window.cozyFeed = {
    receive(message) {
      const p = waiting.get(message.id);
      if (!p) return;
      waiting.delete(message.id);
      clearTimeout(p.timer);
      message.error
        ? p.reject(new Error(message.error))
        : p.resolve(message.data);
    },
    async start(data) {
      epoch++;
      close();
      for (const request of waiting.values()) clearTimeout(request.timer);
      waiting.clear();
      queue.length = 0;
      galleryPositions.clear();
      reactions.clear();
      bridgeSession = data.session;
      polling = false;
      thread = null;
      profile = null;
      reply = { text: "", mentions: [], rootId: null, key: key() };
      labels = data.labels;
      locale = data.locale || "th-TH";
      try {
        draft = JSON.parse(data.draft) || emptyDraft();
        pending = JSON.parse(data.pending) || [];
      } catch {
        draft = emptyDraft();
        pending = [];
      }
      draft.busy = false;
      draft.photos ||= [];
      for (const id of data.photos || [])
        if (!draft.photos.some((p) => p.id === id))
          draft.photos.push({ id, status: "Failed" });
      state = {
        posts: [],
        cursor: null,
        hasMore: false,
        loading: false,
        mode: "all",
        q: "",
        saved: false,
        me: null,
        unread: 0,
        location: null,
      };
      render();
      load();
      try {
        state.me = await get("/api/v2/feed/people/me");
        const n = await get("/api/v2/me/feed/notifications?limit=1");
        state.unread = n.unreadCount;
        render();
      } catch {}
      poll();
    },
    resume() {
      poll();
    },
    back() {
      if ($(".modal")) close();
      else if (state.saved || state.q || state.mode !== "all") {
        state.saved = false;
        state.q = "";
        state.mode = "all";
        load();
      } else native("navigate", { route: "profile" }).catch(error);
    },
  };
})();
