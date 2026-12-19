// JavonixPOS docs: search (index in search.js), active section in "On this page", mobile menu.
(() => {
  const idx = window.DOCS_INDEX || [];
  const esc = s => s.replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]));
  const words = q => q.toLowerCase().split(/\s+/).filter(w => w.length > 1);
  const reEsc = w => w.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  const has = (text, w) => new RegExp("(^|[^a-z0-9])" + reEsc(w)).test(text);

  function search(q) {
    const ws = words(q);
    if (!ws.length) return [];
    return idx.map(e => {
      const t = e.t.toLowerCase(), x = e.x.toLowerCase(), s = e.s.toLowerCase();
      let score = 0;
      for (const w of ws) {
        if (has(t, w)) score += t.startsWith(w) ? 12 : 8;
        else if (has(s, w)) score += 3;
        else if (has(x, w)) score += 2;
        else return null;                      // every word must appear somewhere
      }
      if (!e.u.includes("#")) score += 2;      // prefer whole pages a little
      return { e, score };
    }).filter(Boolean).sort((a, b) => b.score - a.score).slice(0, 10).map(r => r.e);
  }

  function snippet(text, ws) {
    const lower = text.toLowerCase();
    let at = -1;
    for (const w of ws) { const m = lower.search(new RegExp("(^|[^a-z0-9])" + reEsc(w))); if (m >= 0 && (at < 0 || m < at)) at = m; }
    let s = at > 60 ? "…" + text.slice(at - 50, at + 110) : text.slice(0, 160);
    if (s.length < text.length) s += "…";
    s = esc(s);
    for (const w of ws) s = s.replace(new RegExp("\\b(" + reEsc(w) + ")", "ig"), "<mark>$1</mark>");
    return s;
  }

  function wire(input, box) {
    if (!input || !box) return;
    let sel = -1;
    const render = () => {
      const q = input.value.trim();
      if (q.length < 2) { box.hidden = true; return; }
      const ws = words(q), res = search(q);
      sel = -1;
      box.innerHTML = res.length
        ? res.map(e => `<a href="${e.u}"><b>${esc(e.t)}</b><small><i>${esc(e.s)}</i> · ${snippet(e.x, ws)}</small></a>`).join("")
        : `<div class="none">Nothing found for “${esc(q)}”. Try a simpler word, or email support@javonixone.com.</div>`;
      box.hidden = false;
    };
    input.addEventListener("input", render);
    input.addEventListener("focus", render);
    input.addEventListener("keydown", ev => {
      const links = [...box.querySelectorAll("a")];
      if (ev.key === "ArrowDown" || ev.key === "ArrowUp") {
        ev.preventDefault();
        sel = Math.max(0, Math.min(links.length - 1, sel + (ev.key === "ArrowDown" ? 1 : -1)));
        links.forEach((a, i) => a.classList.toggle("sel", i === sel));
      } else if (ev.key === "Enter" && links.length) {
        location.href = (links[sel] || links[0]).href;
      } else if (ev.key === "Escape") { box.hidden = true; input.blur(); }
    });
    document.addEventListener("click", ev => { if (!box.contains(ev.target) && ev.target !== input) box.hidden = true; });
  }
  wire(document.getElementById("q"), document.getElementById("results"));
  wire(document.getElementById("q2"), document.getElementById("results2"));

  // "/" focuses search
  document.addEventListener("keydown", ev => {
    if (ev.key === "/" && !/input|textarea/i.test(document.activeElement.tagName)) {
      ev.preventDefault(); (document.getElementById("q2") || document.getElementById("q")).focus();
    }
  });

  // ?q= from the app's help button or the site
  const q0 = new URLSearchParams(location.search).get("q");
  if (q0) { const i = document.getElementById("q2") || document.getElementById("q"); i.value = q0; i.dispatchEvent(new Event("input")); i.focus(); }

  // highlight the current section in "On this page"
  const toc = [...document.querySelectorAll(".d-toc a")];
  if (toc.length && "IntersectionObserver" in window) {
    const map = new Map(toc.map(a => [decodeURIComponent(a.hash.slice(1)), a]));
    const io = new IntersectionObserver(entries => entries.forEach(en => {
      if (en.isIntersecting) { toc.forEach(a => a.classList.remove("on")); map.get(en.target.id)?.classList.add("on"); }
    }), { rootMargin: "-80px 0px -70% 0px" });
    document.querySelectorAll(".prose h2[id]").forEach(h => io.observe(h));
  }

  document.querySelectorAll(".d-side a").forEach(a => a.addEventListener("click", () => document.body.classList.remove("nav-open")));
  const y = document.getElementById("yr"); if (y) y.textContent = new Date().getFullYear();
})();
