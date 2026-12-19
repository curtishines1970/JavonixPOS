#!/usr/bin/env python3
"""Builds website/docs/*.html from the Markdown files in website/docs-src.

    pip install markdown
    python website/docs-src/build_docs.py

Edit the .md files (and _nav.json for the menu order), then re-run. docs.css, docs.js and the
pictures in website/docs are hand-written and are not touched by this script."""
import json, re, html, pathlib, markdown

SRC = pathlib.Path(__file__).resolve().parent
OUT = SRC.parent / "docs"
OUT.mkdir(parents=True, exist_ok=True)
ICONS = json.load(open(SRC / "icons.json", encoding="utf-8"))
ICONS.update({
 "search": "M9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.44,13.73L14.71,14H15.5L20.5,19L19,20.5L14,15.5V14.71L13.73,14.44C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3M9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5Z",
 "book": "M18,22A2,2 0 0,0 20,20V4C20,2.89 19.1,2 18,2H12V9L9.5,7.5L7,9V2H6A2,2 0 0,0 4,4V20A2,2 0 0,0 6,22H18Z",
 "help": "M15.07,11.25L14.17,12.17C13.45,12.89 13,13.5 13,15H11V14.5C11,13.39 11.45,12.39 12.17,11.67L13.41,10.41C13.78,10.05 14,9.55 14,9C14,7.89 13.1,7 12,7A2,2 0 0,0 10,9H8A4,4 0 0,1 12,5A4,4 0 0,1 16,9C16,9.88 15.64,10.67 15.07,11.25M13,19H11V17H13M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12C22,6.47 17.5,2 12,2Z",
 "play": "M10,16.5V7.5L16,12M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2Z",
 "alert": "M13,13H11V7H13M13,17H11V15H13M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2Z",
 "info": "M13,9H11V7H13M13,17H11V11H13M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2Z",
 "menu": "M3,6H21V8H3V6M3,11H21V13H3V11M3,16H21V18H3V16Z",
 "right": "M8.59,16.58L13.17,12L8.59,7.41L10,6L16,12L10,18L8.59,16.58Z",
 "left": "M15.41,16.58L10.83,12L15.41,7.41L14,6L8,12L14,18L15.41,16.58Z",
})
def icon(n, cls="i"): return f'<svg class="{cls}" viewBox="0 0 24 24" aria-hidden="true"><path d="{ICONS[n]}"/></svg>'

SECTION_ICON = {"Getting started": "play", "Selling": "cart", "Back office": "store", "Hardware": "printer",
                "Multiple registers": "lan", "Help": "help"}
NAV = json.load(open(SRC / "_nav.json", encoding="utf-8"))
ORDER = [slug for _, items in NAV for slug, _ in items]
TITLES = {slug: t for _, items in NAV for slug, t in items}
SECTION_OF = {slug: sec for sec, items in NAV for slug, _ in items}

def parse(path):
    text = path.read_text(encoding="utf-8")
    m = re.match(r"---\n(.*?)\n---\n", text, re.S)
    meta = dict(l.split(": ", 1) for l in m.group(1).splitlines())
    return meta, text[m.end():]

def callouts(h):
    def rep(m):
        inner = m.group(1)
        kind = re.search(r"<strong>(Tip|Note|Warning):</strong>", inner)
        k = kind.group(1).lower() if kind else "note"
        ic = {"tip": "bolt", "note": "info", "warning": "alert"}[k]
        inner = re.sub(r"<strong>(Tip|Note|Warning):</strong>\s*", "", inner, count=1)
        return f'<div class="callout {k}">{icon(ic)}<div><b class="ck">{k.capitalize()}</b>{inner}</div></div>'
    return re.sub(r"<blockquote>\s*(.*?)\s*</blockquote>", rep, h, flags=re.S)

def sidebar(current):
    out = ['<div class="d-search"><label class="sr" for="q">Search the docs</label>' + icon("search") +
           '<input id="q" type="search" placeholder="Search the docs" autocomplete="off"><div id="results" class="results" hidden></div></div>',
           f'<a class="d-home{" on" if current == "index" else ""}" href="index.html">{icon("book")} Overview</a>']
    for sec, items in NAV:
        out.append(f'<div class="d-sec">{icon(SECTION_ICON[sec])}<span>{sec}</span></div><ul>')
        for slug, t in items:
            out.append(f'<li><a href="{slug}.html"{" class=\"on\"" if slug == current else ""}>{html.escape(t)}</a></li>')
        out.append("</ul>")
    return "\n".join(out)

HEAD = """<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>{title}</title>
  <meta name="description" content="{desc}">
  <link rel="icon" href="../favicon.ico" sizes="any">
  <link rel="icon" type="image/png" sizes="32x32" href="../assets/favicon-32.png">
  <link rel="apple-touch-icon" href="../assets/apple-touch-icon.png">
  <link rel="stylesheet" href="docs.css">
</head>
<body class="{bodyclass}">
<header class="d-top">
  <div class="d-top-in">
    <button class="d-menu" aria-label="Menu" onclick="document.body.classList.toggle('nav-open')">{menu}</button>
    <a class="brand" href="../index.html"><img src="../assets/favicon.png" alt=""> JavonixPOS <span class="tag">Docs</span></a>
    <nav class="d-links">
      <a href="../index.html#features">Features</a>
      <a href="../index.html#pricing">Pricing</a>
      <a href="support.html">Support</a>
      <a class="btn-sm" href="../index.html#download">Free trial {arrow}</a>
    </nav>
  </div>
</header>
"""
FOOT = """<footer class="d-foot"><div>© <span id="yr"></span> Jitdesigns LLC · <a href="../index.html">pos.javonixone.com</a> · <a href="mailto:support@javonixone.com">support@javonixone.com</a></div></footer>
<script src="search.js"></script>
<script src="docs.js"></script>
</body>
</html>
"""

index_entries = []

def build_page(slug):
    meta, body = parse(SRC / f"{slug}.md")
    md = markdown.Markdown(extensions=["tables", "attr_list", "toc", "fenced_code", "sane_lists"],
                           extension_configs={"toc": {"toc_depth": "2"}})
    content = callouts(md.convert(body))
    content = content.replace("<table>", '<div class="tbl"><table>').replace("</table>", "</table></div>")
    toc = [(t["id"], t["name"]) for t in md.toc_tokens]
    i = ORDER.index(slug)
    prev_ = ORDER[i - 1] if i > 0 else None
    next_ = ORDER[i + 1] if i + 1 < len(ORDER) else None
    pn = '<nav class="d-pn">'
    pn += f'<a class="prev" href="{prev_}.html"><small>{icon("left")} Previous</small>{html.escape(TITLES[prev_])}</a>' if prev_ else "<span></span>"
    pn += f'<a class="next" href="{next_}.html"><small>Next {icon("right")}</small>{html.escape(TITLES[next_])}</a>' if next_ else "<span></span>"
    pn += "</nav>"
    toc_html = ""
    if len(toc) > 1:
        toc_html = '<aside class="d-toc"><div class="eyebrow">On this page</div>' + "".join(
            f'<a href="#{a}">{html.unescape(n)}</a>' for a, n in toc) + "</aside>"
    page = HEAD.format(title=html.escape(meta["title"]) + " — JavonixPOS Docs", desc=html.escape(meta["desc"]),
                       bodyclass="doc", menu=icon("menu"), arrow=icon("arrow"))
    page += f"""<div class="d-shell">
<nav class="d-side" aria-label="Documentation">{sidebar(slug)}</nav>
<main class="d-main">
  <div class="crumbs"><a href="index.html">Docs</a> {icon("right")} <span>{SECTION_OF[slug]}</span></div>
  <h1>{html.escape(meta["title"])}</h1>
  <p class="lead">{html.escape(meta["desc"])}</p>
  <article class="prose">{content}</article>
  {pn}
  <div class="d-help">{icon("mail")}<div><b>Still stuck?</b> Email <a href="mailto:support@javonixone.com">support@javonixone.com</a> — a person answers. Attach today's <a href="troubleshooting.html#logs">log file</a> if something went wrong.</div></div>
</main>
{toc_html}
</div>
"""
    page += FOOT
    (OUT / f"{slug}.html").write_text(page, encoding="utf-8")
    # search index: page, then each section
    plain = lambda s: re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", " ", s))).strip()
    index_entries.append({"u": f"{slug}.html", "t": meta["title"], "s": SECTION_OF[slug], "x": meta["desc"]})
    for part in re.split(r"(?=<h2)", content)[1:]:
        h = re.match(r'<h2 id="([^"]+)">(.*?)</h2>', part, re.S)
        if not h: continue
        index_entries.append({"u": f"{slug}.html#{h.group(1)}", "t": plain(h.group(2)), "s": meta["title"],
                              "x": plain(part[h.end():])[:600]})

for slug in ORDER: build_page(slug)

# ------------------------------------------------------------------ home
meta, _ = parse(SRC / "index.md")
blurbs = {"Getting started": "Install, the setup wizard, your trial and license.",
          "Selling": "Ring up, take payment, discounts, rewards, refunds and end of day.",
          "Back office": "Products, inventory import, tax, employees, your look and reports.",
          "Hardware": "Receipt printers, cash drawers, scanners, card readers and screens.",
          "Multiple registers": "Link registers over a switch, work offline, back up your data.",
          "Help": "Troubleshooting, questions and answers, and how to reach us."}
cards = ""
for sec, items in NAV:
    links = "".join(f'<li><a href="{s}.html">{html.escape(t)}</a></li>' for s, t in items)
    cards += f'<section class="hcard"><div class="hic">{icon(SECTION_ICON[sec])}</div><h2>{sec}</h2><p>{blurbs[sec]}</p><ul>{links}</ul></section>'
popular = [("setup", "Set up your first register"), ("import", "Import inventory from Excel"), ("printers", "Connect a receipt printer"),
           ("card-readers", "Take cards"), ("multi-register", "Link several registers"), ("troubleshooting", "Fix a problem")]
pop = "".join(f'<a href="{s}.html">{html.escape(t)} {icon("right")}</a>' for s, t in popular)
page = HEAD.format(title="JavonixPOS Documentation", desc=html.escape(meta["desc"]), bodyclass="home", menu=icon("menu"), arrow=icon("arrow"))
page += f"""<div class="d-shell">
<nav class="d-side" aria-label="Documentation">{sidebar("index")}</nav>
<main class="d-main wide">
  <section class="d-hero">
    <div class="eyebrow">Documentation</div>
    <h1>How can we <em>help?</em></h1>
    <p class="lead">Everything JavonixPOS does — from the first install to the end-of-day count — with fixes for when something isn't right.</p>
    <div class="d-hero-search">{icon("search")}<input id="q2" type="search" placeholder="Try “printer”, “promo code” or “join register”" autocomplete="off"><div id="results2" class="results" hidden></div></div>
    <div class="pop">{pop}</div>
  </section>
  <div class="hgrid">{cards}</div>
  <div class="d-help">{icon("mail")}<div><b>Can't find it?</b> Email <a href="mailto:support@javonixone.com">support@javonixone.com</a> — a person answers, usually the same business day.</div></div>
</main>
</div>
"""
page += FOOT
(OUT / "index.html").write_text(page, encoding="utf-8")
(OUT / "search.js").write_text("window.DOCS_INDEX=" + json.dumps(index_entries, ensure_ascii=False, separators=(",", ":")) + ";", encoding="utf-8")
print("built", len(ORDER) + 1, "pages,", len(index_entries), "search entries")
