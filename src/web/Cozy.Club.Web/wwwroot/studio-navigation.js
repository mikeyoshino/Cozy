(() => {
  const small = window.matchMedia("(max-width: 960px)");
  function setExpanded(shell, expanded) {
    shell.classList.toggle("menu-expanded", expanded);
    shell.classList.toggle("nav-compact", !expanded && !small.matches);
    for (const toggle of shell.querySelectorAll(".sidebar-toggle")) {
      toggle.setAttribute("aria-expanded", String(expanded));
      const label = expanded ? toggle.dataset.collapse : toggle.dataset.expand;
      toggle.setAttribute("aria-label", label);
      toggle.title = label;
    }
  }
  document.addEventListener("click", event => {
    const shell = event.target.closest(".studio-shell");
    if (!shell) return;
    const expanded = small.matches ? shell.classList.contains("menu-expanded") : !shell.classList.contains("nav-compact");
    if (event.target.closest(".sidebar-toggle, .menu-scrim")) {
      setExpanded(shell, !expanded);
      return;
    }
    const button = event.target.closest(".nav-group-button");
    const group = button?.closest(".nav-group");
    const children = group?.querySelector(".children-wrap");
    if (!children) return;
    if (!expanded) setExpanded(shell, true);
    const open = !expanded || !group.classList.contains("is-open");
    group.classList.toggle("is-open", open);
    button.classList.toggle("open", open);
    button.setAttribute("aria-expanded", String(open));
    children.inert = !open;
  });
  document.addEventListener("keydown", event => {
    const shell = document.querySelector(".studio-shell.menu-expanded");
    if (event.key === "Escape" && shell && small.matches) {
      setExpanded(shell, false);
      shell.querySelector(".compact-toggle")?.focus();
    }
  });
})();
