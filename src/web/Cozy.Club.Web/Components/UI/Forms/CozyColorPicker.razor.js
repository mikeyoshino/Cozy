const pickers = new WeakMap();

function fromHex(hex, previousHue) {
  const [r, g, b] = hex.slice(1).match(/../g).map(value => parseInt(value, 16) / 255);
  const max = Math.max(r, g, b), min = Math.min(r, g, b), delta = max - min;
  let hue = previousHue;
  if (delta) {
    const sector = max === r ? (g - b) / delta : max === g ? (b - r) / delta + 2 : (r - g) / delta + 4;
    hue = (sector * 60 + 360) % 360;
  }
  return { h: hue, s: max ? delta / max : 0, v: max };
}

function toHex({ h, s, v }) {
  function channel(n) {
    const k = (n + h / 60) % 6;
    return Math.round(255 * v * (1 - s * Math.max(0, Math.min(k, 4 - k, 1)))).toString(16).padStart(2, "0");
  }
  return ("#" + channel(5) + channel(3) + channel(1)).toUpperCase();
}

export function attach(root) {
  const pad = root.querySelector("[data-pad]");
  const hue = root.querySelector("[data-hue]");
  const input = root.querySelector("input[type=color]");
  const output = root.querySelector("[data-hex]");
  let hsv = fromHex(input.value, 0);
  let pointer = null;

  function paint() {
    const hex = toHex(hsv);
    root.style.setProperty("--hue", hsv.h);
    root.style.setProperty("--saturation", (hsv.s * 100) + "%");
    root.style.setProperty("--value-y", ((1 - hsv.v) * 100) + "%");
    hue.value = String(Math.round(hsv.h));
    input.value = hex;
    output.textContent = hex;
    for (const button of root.querySelectorAll("[data-swatch]")) {
      button.setAttribute("aria-pressed", String(button.dataset.swatch === hex));
    }
  }

  function read(hex) {
    if (hex.toUpperCase() !== toHex(hsv)) hsv = fromHex(hex, hsv.h);
    paint();
  }

  function commit() {
    input.dispatchEvent(new Event("change", { bubbles: true }));
  }

  root.addEventListener("click", event => {
    const button = event.target.closest("[data-swatch]");
    if (button && !input.matches(":disabled")) {
      read(button.dataset.swatch);
      commit();
    }
  });
  input.addEventListener("input", () => read(input.value));
  hue.addEventListener("input", () => {
    hsv.h = Number(hue.value);
    paint();
  });
  hue.addEventListener("change", commit);

  function sample(event) {
    const box = pad.getBoundingClientRect();
    hsv.s = Math.max(0, Math.min(1, (event.clientX - box.left) / box.width));
    hsv.v = 1 - Math.max(0, Math.min(1, (event.clientY - box.top) / box.height));
    paint();
  }
  pad.addEventListener("pointerdown", event => {
    if (event.button !== 0 || !event.isPrimary || input.matches(":disabled")) return;
    pointer = event.pointerId;
    pad.setPointerCapture(pointer);
    sample(event);
  });
  pad.addEventListener("pointermove", event => {
    if (event.pointerId === pointer) sample(event);
  });
  pad.addEventListener("pointerup", event => {
    if (event.pointerId !== pointer) return;
    sample(event);
    pointer = null;
    commit();
  });
  pad.addEventListener("lostpointercapture", () => {
    if (pointer !== null) {
      pointer = null;
      commit();
    }
  });
  pickers.set(root, read);
  paint();
}

export function sync(root, hex) {
  pickers.get(root)?.(hex);
}
