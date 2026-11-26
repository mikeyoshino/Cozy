document.documentElement.classList.add("js");

const observer = new IntersectionObserver(entries => {
  for (const entry of entries) {
    if (entry.isIntersecting) {
      entry.target.classList.add("visible");
      observer.unobserve(entry.target);
    }
  }
}, { threshold: 0.08 });
document.querySelectorAll(".reveal").forEach(section => observer.observe(section));

const motion = document.querySelector("#motion");
let paused = matchMedia("(prefers-reduced-motion: reduce)").matches;
let pending = false;
function updateScroll() {
  document.documentElement.style.setProperty("--scroll", paused ? 0 : Math.min(scrollY, 3500));
  pending = false;
}
function syncMotion() {
  document.body.classList.toggle("paused", paused);
  motion.setAttribute("aria-pressed", String(paused));
  motion.setAttribute("aria-label", paused ? motion.dataset.playLabel : motion.dataset.pauseLabel);
  motion.firstChild.textContent = paused ? "▷ " : "Ⅱ ";
  motion.querySelector("span").textContent = paused ? motion.dataset.play : motion.dataset.pause;
  updateScroll();
}
addEventListener("scroll", () => {
  if (!pending) {
    pending = true;
    requestAnimationFrame(updateScroll);
  }
}, { passive: true });
motion.addEventListener("click", () => {
  paused = !paused;
  syncMotion();
});
syncMotion();

const tables = document.querySelector("#tables");
tables.addEventListener("click", event => {
  const table = event.target.closest(".table");
  if (!table) return;
  for (const item of tables.children) {
    item.classList.toggle("selected", item === table);
    item.setAttribute("aria-pressed", String(item === table));
  }
  document.querySelector("#table-detail strong").textContent = table.dataset.title;
  document.querySelector("#table-detail p").textContent = table.dataset.detail;
});
