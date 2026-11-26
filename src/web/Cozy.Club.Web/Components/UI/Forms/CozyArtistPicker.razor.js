export function attach(root) {
  const input = root.querySelector("input");
  input.addEventListener("keydown", event => {
    if (["ArrowDown", "ArrowUp", "Enter"].includes(event.key)
        || (event.key === "Escape" && input.getAttribute("aria-expanded") === "true")) {
      event.preventDefault();
    }
  });
}

export function reveal(id) {
  document.getElementById(id)?.scrollIntoView({block: "nearest"});
}
