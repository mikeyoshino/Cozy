const svgNS = "http://www.w3.org/2000/svg";
const transferType = "application/x-cozy-floor-object";

export function attach(root, component) {
  const svg = root.querySelector("[data-floor-canvas]");
  const preview = svg.querySelector("[data-preview]");
  let drag;
  let nativeKind;
  let suppressClick = false;

  function point(event) {
    return new DOMPoint(event.clientX, event.clientY).matrixTransform(svg.getScreenCTM().inverse());
  }

  function location(event, kind, dx = 0, dy = 0, object) {
    const p = point(event);
    const shape = svg.querySelector("#shape-" + kind + " rect:last-of-type");
    const width = object ? Number(object.dataset.width) : shape.width.baseVal.value;
    const height = object ? Number(object.dataset.height) : shape.height.baseVal.value;
    const inset = object ? Number(object.dataset.inset) : 45;
    return {
      x: Math.max(inset, Math.min(svg.viewBox.baseVal.width - inset - width, Math.round((p.x - dx) / 5) * 5)),
      y: Math.max(inset, Math.min(svg.viewBox.baseVal.height - inset - height, Math.round((p.y - dy) / 5) * 5))
    };
  }

  function show(kind, position, object) {
    if (!preview.firstChild) preview.append(document.createElementNS(svgNS, "use"));
    preview.firstChild.setAttribute("href", "#shape-" + kind);
    preview.firstChild.setAttribute("transform", object?.querySelector("use")?.getAttribute("transform") ?? "");
    preview.setAttribute("transform", "translate(" + position.x + " " + position.y + ")");
  }

  function commit(cell, kind, position = {}) {
    return component.invokeMethodAsync("Place", {cell, kind, x: position.x ?? null, y: position.y ?? null});
  }

  root.addEventListener("dragstart", event => {
    const tool = event.target.closest("[data-palette]");
    if (!tool) return;
    nativeKind = tool.dataset.palette;
    event.dataTransfer.setData(transferType, nativeKind);
    event.dataTransfer.effectAllowed = "copy";
  });
  svg.addEventListener("dragover", event => {
    if (!nativeKind) return;
    event.preventDefault();
    event.dataTransfer.dropEffect = "copy";
    show(nativeKind, location(event, nativeKind));
  });
  svg.addEventListener("dragleave", event => {
    if (!svg.contains(event.relatedTarget)) preview.replaceChildren();
  });
  svg.addEventListener("drop", event => {
    if (!nativeKind || event.dataTransfer.getData(transferType) !== nativeKind) return;
    event.preventDefault();
    commit(null, nativeKind, location(event, nativeKind));
    nativeKind = null;
    preview.replaceChildren();
  });
  root.addEventListener("dragend", () => { nativeKind = null; preview.replaceChildren(); });

  root.addEventListener("pointerdown", event => {
    if (!event.isPrimary || event.button !== 0) return;
    const object = event.target.closest("[data-object]");
    const tool = event.target.closest("[data-palette]");
    if (!object && (!tool || event.pointerType === "mouse")) return;
    const p = point(event);
    const target = object || tool;
    drag = {
      pointer: event.pointerId, cell: object ? Number(object.dataset.object) : null, object,
      kind: target.dataset.kind ?? target.dataset.palette,
      dx: object ? p.x - Number(object.dataset.x) : 0,
      dy: object ? p.y - Number(object.dataset.y) : 0,
      clientX: event.clientX, clientY: event.clientY, moved: false
    };
    target.setPointerCapture(event.pointerId);
  });
  function overCanvas(event) {
    const p = point(event);
    return p.x >= 0 && p.x <= 900 && p.y >= 0 && p.y <= 610;
  }
  root.addEventListener("pointermove", event => {
    if (event.pointerId !== drag?.pointer) return;
    if (!drag.moved && Math.hypot(event.clientX - drag.clientX, event.clientY - drag.clientY) < 4) return;
    drag.moved = true;
    if (overCanvas(event)) show(drag.kind, location(event, drag.kind, drag.dx, drag.dy, drag.object), drag.object);
    else preview.replaceChildren();
  });
  root.addEventListener("pointerup", event => {
    if (event.pointerId !== drag?.pointer) return;
    const active = drag;
    drag = null;
    preview.replaceChildren();
    if (active.moved) {
      suppressClick = true;
      setTimeout(() => { suppressClick = false; }, 0);
      if (overCanvas(event)) commit(active.cell, active.kind, location(event, active.kind, active.dx, active.dy, active.object));
    } else if (active.cell !== null) {
      commit(active.cell, active.kind);
    }
  });
  root.addEventListener("lostpointercapture", () => { drag = null; preview.replaceChildren(); });
  root.addEventListener("click", event => {
    if (suppressClick) {
      event.preventDefault();
      event.stopPropagation();
    }
  }, true);
  svg.addEventListener("keydown", event => {
    const object = event.target.closest("[data-object]");
    if (!object) return;
    const id = Number(object.dataset.object), kind = object.dataset.kind;
    const steps = {ArrowUp: [0,-5], ArrowDown: [0,5], ArrowLeft: [-5,0], ArrowRight: [5,0]};
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      commit(id, kind);
    } else if (Object.hasOwn(steps, event.key)) {
      event.preventDefault();
      const [dx, dy] = steps[event.key];
      commit(id, kind, {x: Number(object.dataset.x) + dx, y: Number(object.dataset.y) + dy});
    }
  });
}
