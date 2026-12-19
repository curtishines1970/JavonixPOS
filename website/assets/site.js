// JavonixPOS website. Edit CONFIG to change prices, the API address or the Cloudflare Turnstile site key.
const CONFIG = {
  api: "https://api.javonixone.com",          // RfidInventory.LicensingApi
  // Cloudflare dashboard → Turnstile → your widget → Site key. Add pos.javonixone.com to the widget's hostnames.
  turnstileSiteKey: "REPLACE_WITH_TURNSTILE_SITE_KEY",
  plans: [
    { id: "starter",  name: "Starter",  registers: "1 register",         month: 29,  year: 290,  blurb: "A single counter, stand or truck.",
      perks: ["Every feature included", "Unlimited items and sales", "Automatic updates", "Email support"] },
    { id: "pro",      name: "Pro",      registers: "Up to 3 registers",  month: 59,  year: 590,  blurb: "Busy counters and multi-register stands.", featured: true,
      perks: ["Everything in Starter", "Linked registers, one inventory", "Shared receipt printers", "Automatic updates", "Priority support"] },
    { id: "business", name: "Business", registers: "Up to 10 registers", month: 119, year: 1190, blurb: "Big tents, multiple lanes, events.",
      perks: ["Everything in Pro", "Up to 10 registers", "Phone setup help", "Automatic updates", "Priority support"] }
  ],
  season: 129
};

const $ = (s, el = document) => el.querySelector(s);
const money = n => "$" + n.toLocaleString("en-US");
let term = "month";

// ---------------------------------------------------------------- pricing
function renderPlans() {
  $("#plans").innerHTML = CONFIG.plans.map(p => `
    <div class="plan${p.featured ? " featured" : ""}">
      ${p.featured ? '<span class="badge">Most popular</span>' : ""}
      <h3>${p.name}</h3>
      <p class="muted">${p.blurb}</p>
      <div class="price">${money(term === "month" ? p.month : p.year)}<small> / ${term === "month" ? "month" : "year"}</small></div>
      <div class="per">${p.registers}${term === "year" ? ` · about ${money(Math.round(p.year / 12))}/mo` : ""}</div>
      <ul>${p.perks.map(x => `<li>${x}</li>`).join("")}</ul>
      <button class="btn ${p.featured ? "btn-amber" : "btn-ghost"} btn-block" data-buy="${p.id}">Choose ${p.name}</button>
    </div>`).join("");
  $("#season-price").textContent = money(CONFIG.season);
}

document.querySelectorAll(".toggle button").forEach(b => b.addEventListener("click", () => {
  document.querySelectorAll(".toggle button").forEach(x => x.classList.toggle("on", x === b));
  term = b.dataset.term;
  renderPlans();
}));

// Season Pass renewal from the app ("Start a new season"): ?renew=JXP-… restarts that same key.
const renewKey = (new URLSearchParams(location.search).get("renew") || "").trim().toUpperCase();
if (/^JXP-[A-Z0-9-]{5,28}$/.test(renewKey)) {
  const note = document.createElement("div");
  note.className = "renew-note";
  note.innerHTML = `Renewing <b>${renewKey}</b>. The Season Pass below restarts this same key for another 90 days — every item, price and sale on your registers stays put. After paying, open the register and tap <b>Check again</b>.`;
  const plans = document.getElementById("plans");
  plans?.parentNode.insertBefore(note, plans);
}

// Checkout: the licensing server opens a Stripe Checkout page.
document.addEventListener("click", async e => {
  const btn = e.target.closest("[data-buy]");
  if (!btn) return;
  const err = $("#checkout-error");
  err.textContent = "";
  const original = btn.innerHTML;
  btn.disabled = true;
  btn.textContent = "Opening secure checkout…";
  try {
    const res = await fetch(CONFIG.api + "/api/pos/checkout", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ plan: btn.dataset.buy, term: btn.dataset.termFixed || term,
                             licenseKey: (btn.dataset.termFixed === "season" && renewKey.startsWith("JXP-")) ? renewKey : undefined })
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok || !data.url) throw new Error(data.error || "Checkout isn't available right now.");
    location.href = data.url;
  } catch (ex) {
    err.textContent = ex.message + " You can also email sales@javonixone.com.";
    btn.disabled = false;
    btn.innerHTML = original;
  }
});

// ---------------------------------------------------------------- download (Turnstile + emailed link)
let turnstileWidget = null;
function renderTurnstile() {
  if (!window.turnstile || turnstileWidget !== null || !$("#dl-turnstile")) return;
  turnstileWidget = window.turnstile.render("#dl-turnstile", { sitekey: CONFIG.turnstileSiteKey, theme: "dark" });
}
window.addEventListener("load", () => { renderTurnstile(); setTimeout(renderTurnstile, 1500); });

$("#download-form")?.addEventListener("submit", async e => {
  e.preventDefault();
  const msg = $("#dl-msg"), btn = $("#dl-submit"), form = e.currentTarget;
  msg.textContent = "";
  const body = {
    name: form.name.value.trim(),
    email: form.email.value.trim(),
    company: form.company.value.trim(),
    website: form.website.value,                    // honeypot
    turnstileToken: window.turnstile ? window.turnstile.getResponse(turnstileWidget) : ""
  };
  if (body.name.length < 2) { msg.textContent = "Please enter your name."; return; }
  if (!/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(body.email)) { msg.textContent = "Please enter a valid email — the download link is sent there."; return; }
  if (!body.turnstileToken) { msg.textContent = "Please complete the human check."; return; }

  btn.disabled = true;
  const original = btn.innerHTML;
  btn.textContent = "Sending…";
  try {
    const res = await fetch(CONFIG.api + "/api/pos/web/download", {
      method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body)
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) throw new Error(data.error || "Something went wrong. Please try again.");
    $("#dl-fields").hidden = true;
    $("#dl-sent-to").textContent = body.email;
    $("#dl-sent").hidden = false;
  } catch (ex) {
    msg.textContent = ex.message;
    if (window.turnstile) window.turnstile.reset(turnstileWidget);
  } finally {
    btn.disabled = false;
    btn.innerHTML = original;
  }
});

// Emailed links that expired come back here with ?link=expired
(() => {
  const link = new URLSearchParams(location.search).get("link");
  if (!link) return;
  const n = document.createElement("div");
  n.className = "notice";
  n.textContent = link === "expired"
    ? "That download link has expired or was used too many times. Enter your details and we'll send a fresh one."
    : "That download link isn't valid. Enter your details and we'll send a new one.";
  $("#dl-fields")?.prepend(n);
  location.hash = "#download";
})();

// ---------------------------------------------------------------- screen tour
const SHOTS = {
  "register": ["JavonixPOS — Register", "Tap or scan, add-ons and ID checks when needed, rewards and promo codes right on the ticket."],
  "back-office-today": ["JavonixPOS — Back office · Today", "The day at a glance: sales by hour, payments, every register, the cash drawer, best sellers and what's running low."],
  "sales-tax-report": ["JavonixPOS — Sales tax report", "Pick the quarter: taxable and tax-free sales and the tax at each rate, ready to print, save as PDF or send to your accountant."],
  "products": ["JavonixPOS — Products", "Prices, barcodes, stock, ID checks, add-ons and button colors — change anything yourself, every register updates."]
};
document.querySelectorAll(".tour-tabs button").forEach(b => b.addEventListener("click", () => {
  const key = b.dataset.shot, img = $("#tour-img");
  document.querySelectorAll(".tour-tabs button").forEach(x => { x.classList.toggle("on", x === b); x.setAttribute("aria-selected", x === b); });
  img.classList.add("fade");
  const next = new Image();
  next.onload = () => {
    img.srcset = `assets/screens/${key}-sm.jpg 1200w, assets/screens/${key}.jpg 1800w`;
    img.src = `assets/screens/${key}.jpg`;
    img.classList.remove("fade");
  };
  next.src = `assets/screens/${key}${innerWidth < 1300 ? "-sm" : ""}.jpg`;
  $("#tour-title").textContent = SHOTS[key][0];
  $("#tour-cap").textContent = SHOTS[key][1];
  img.alt = SHOTS[key][0];
}));

// ---------------------------------------------------------------- polish
const header = $("#top");
const onScroll = () => header.classList.toggle("scrolled", scrollY > 10);
addEventListener("scroll", onScroll, { passive: true });
onScroll();

const io = new IntersectionObserver(entries => entries.forEach(en => {
  if (en.isIntersecting) { en.target.classList.add("in"); io.unobserve(en.target); }
}), { threshold: 0.12 });
document.querySelectorAll(".reveal").forEach((el, i) => { el.style.transitionDelay = (i % 4) * 70 + "ms"; io.observe(el); });

$("#year").textContent = new Date().getFullYear();
renderPlans();
