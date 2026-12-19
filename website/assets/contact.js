// JavonixPOS contact form: Cloudflare Turnstile + hidden bot trap → POST /api/pos/web/contact
const CONTACT = {
  api: "https://api.javonixone.com",
  turnstileSiteKey: "0x4AAAAAAGNpwxBjA7nZX9M2"     // same site key as the download form (assets/site.js)
};
const $c = s => document.querySelector(s);
let topic = "Question", widget = null;

// ?topic=sales|support|billing from links (e.g. contact.html?topic=support)
const preset = { sales: "Pre-sales", presales: "Pre-sales", support: "Technical support", billing: "License or billing", feature: "Feature idea" }
  [(new URLSearchParams(location.search).get("topic") || "").toLowerCase()];

function pick(t) {
  topic = t;
  document.querySelectorAll(".topic").forEach(b => { b.classList.toggle("on", b.dataset.topic === t); b.setAttribute("aria-checked", b.dataset.topic === t); });
  $c("#ct-support-extra").hidden = !(t === "Technical support" || t === "License or billing");
  $c("#ct-message").placeholder = {
    "Pre-sales": "How many registers, what kind of business, and what card reader do you use today?",
    "Technical support": "What happened, what you expected, and which register. A photo of the screen helps.",
    "License or billing": "Your license key or purchase email, and what you need changed.",
    "Feature idea": "What would make JavonixPOS better for your business?"
  }[t] || "Tell us a little about your business and what you need.";
}
document.querySelectorAll(".topic").forEach(b => b.addEventListener("click", () => pick(b.dataset.topic)));
if (preset) pick(preset);

function renderTurnstile() {
  if (!window.turnstile || widget !== null) return;
  widget = window.turnstile.render("#ct-turnstile", { sitekey: CONTACT.turnstileSiteKey, theme: "dark" });
}
addEventListener("load", () => { renderTurnstile(); setTimeout(renderTurnstile, 1500); });

$c("#contact-form").addEventListener("submit", async e => {
  e.preventDefault();
  const f = e.currentTarget, msg = $c("#ct-msg"), btn = $c("#ct-submit");
  msg.textContent = "";
  const extra = [f.phone.value.trim() && `Phone: ${f.phone.value.trim()}`, f.license.value.trim() && `License / version: ${f.license.value.trim()}`]
    .filter(Boolean).join("\n");
  const body = {
    topic, name: f.name.value.trim(), email: f.email.value.trim(), company: f.company.value.trim(),
    message: (extra ? extra + "\n\n" : "") + f.message.value.trim(),
    website: f.website.value,
    turnstileToken: window.turnstile ? window.turnstile.getResponse(widget) : ""
  };
  if (body.name.length < 2) { msg.textContent = "Please enter your name."; return; }
  if (!/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(body.email)) { msg.textContent = "Please enter a valid email so we can reply."; return; }
  if (f.message.value.trim().length < 5) { msg.textContent = "Please tell us how we can help."; return; }
  if (!body.turnstileToken) { msg.textContent = "Please complete the human check."; return; }

  btn.disabled = true;
  const original = btn.innerHTML;
  btn.textContent = "Sending…";
  try {
    const res = await fetch(CONTACT.api + "/api/pos/web/contact", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) throw new Error(data.error || "Something went wrong. Please try again, or email support@javonixone.com.");
    $c("#ct-fields").hidden = true;
    $c("#ct-sent-to").textContent = body.email;
    $c("#ct-sent").hidden = false;
  } catch (ex) {
    msg.textContent = ex.message;
    if (window.turnstile) window.turnstile.reset(widget);
  } finally {
    btn.disabled = false;
    btn.innerHTML = original;
  }
});

$c("#year").textContent = new Date().getFullYear();
