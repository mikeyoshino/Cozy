export function attach(root) {
  const toggle = root.querySelector(".time-toggle");
  const expanded = () => toggle.getAttribute("aria-expanded") === "true";
  root.addEventListener("focusout", event => {
    if (expanded() && event.relatedTarget && !root.contains(event.relatedTarget)) toggle.click();
  });
  root.addEventListener("keydown", event => {
    if (expanded() && event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      toggle.focus({ preventScroll: true });
      toggle.click();
    }
  });
}

export function focusSelection(root) {
  for (const column of root.querySelectorAll(".time-scroll")) {
    const radio = column.querySelector(":checked");
    if (radio) column.scrollTop += radio.parentElement.getBoundingClientRect().top - column.getBoundingClientRect().top
        - (column.clientHeight - radio.parentElement.offsetHeight) / 2;
  }
  root.querySelector(".time-scroll :checked")?.focus({ preventScroll: true });
}
