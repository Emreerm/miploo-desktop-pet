// Builds one 2880 x 1800 frame: frames.html?frame=1-hero&lang=en (frames 1-hero, 2-make, 3-touch, 4-meet, 5-quiet;
// lang en or tr). All positions are in output pixels, measured from the Mac App Store set.
(function () {
  "use strict";

  const params = new URLSearchParams(location.search);
  const frame = params.get("frame") || "1-hero";
  const lang = params.get("lang") === "tr" ? "tr" : "en";
  const copy = window.COPY[lang];
  const text = copy[frame];
  document.documentElement.lang = lang;

  const ROOT = "../../../../"; // repository root, from docs/microsoft-store/screenshots/src
  const CAP = "captures/";
  const APP_ICON = ROOT + "assets/app-logo.png";
  const SHEET = ROOT + "docs/prototype/sample-grid8-chatgpt.png";

  // Captured sizes (px): sprites cut by the app's importer, bubbles at one pixel per bubble pixel.
  const SPRITES = {
    idle: [194, 131, "dog-idle-1"],
    petted: [151, 148, "dog-petted-1"],
    fall: [143, 146, "dog-fall-1"],
    sleep: [189, 75, "dog-sleep-1"],
    cat: [257, 120, "cat-walk-1"],
  };
  const BUBBLES = {
    en: { landed: [73, 26], petted: [100, 26], greeting: [72, 26], asleep: [37, 26] },
    tr: { landed: [56, 26], petted: [91, 26], greeting: [91, 26], asleep: [37, 26] },
  };

  function el(tag, cls, parent, style) {
    const node = document.createElement(tag);
    if (cls) node.className = cls;
    if (style) Object.assign(node.style, style);
    (parent || document.body).appendChild(node);
    return node;
  }

  const px = (n) => n + "px";

  function headline(parent, source, left, top) {
    const node = el("div", "head", parent, { top: px(top) });
    if (left !== null) node.style.left = px(left);
    source.split("|").forEach((line, index) => {
      if (index > 0) el("br", null, node);
      line.split(/(\[\[.*?\]\])/).forEach((part) => {
        if (!part) return;
        const yellow = part.startsWith("[[");
        const span = el("span", yellow ? "y" : null, node);
        span.textContent = yellow ? part.slice(2, -2) : part;
      });
    });
    return node;
  }

  function badge(left, top) {
    const node = el("div", "badge", null, { top: px(top) });
    if (left !== null) node.style.left = px(left);
    const icon = el("img", null, node);
    icon.src = APP_ICON;
    el("span", null, node).textContent = copy.badge;
  }

  function sub(left, top, width) {
    const node = el("div", "sub", null, { top: px(top) });
    if (left !== null) {
      node.style.left = px(left);
      node.style.width = px(width);
    }
    node.textContent = text.sub;
  }

  // A pet sprite with its bottom edge on `floor`; returns its box. Facing left mirrors it like the app does.
  function pet(parent, name, scale, left, floor, faceLeft) {
    const [w, h, file] = SPRITES[name];
    const width = Math.round(w * scale);
    const height = Math.round(h * scale);
    const top = floor - height;
    const img = el("img", "px pet" + (faceLeft ? " flip" : ""), parent, {
      left: px(left), top: px(top), width: px(width), height: px(height),
    });
    img.src = CAP + "sprites/" + file + ".png";
    return { left, top, width, height, faceLeft };
  }

  // A bubble above the pet's head: the tail (centred in the capture) over the middle of the half of the pet it faces
  // (BubbleLayout.HeadArea), `gap` px above its top, as BubblePlacement places it.
  function bubble(parent, name, scale, box, gap) {
    const [w, h] = BUBBLES[lang][name];
    const width = w * scale;
    const height = h * scale;
    const head = box.faceLeft ? box.left + box.width * 0.25 : box.left + box.width * 0.75;
    const img = el("img", "px bubble", parent, {
      left: px(Math.round(head - width / 2)), top: px(box.top - gap - height), width: px(width), height: px(height),
    });
    img.src = CAP + "bubbles/" + lang + "-" + name + ".png";
  }

  function laptop(bezel, inset, radius, base, wallpaper, u) {
    el("div", "bezel", null, {
      left: px(bezel.x), top: px(bezel.y), width: px(bezel.w), height: px(bezel.h), borderRadius: px(radius),
    });
    const screen = el("div", "screen " + wallpaper, null, {
      left: px(bezel.x + inset.x), top: px(bezel.y + inset.top),
      width: px(bezel.w - 2 * inset.x), height: px(bezel.h - inset.top - inset.bottom),
      borderRadius: px(inset.radius),
    });
    screen.style.setProperty("--u", u);
    if (base) {
      const node = el("div", "base", null, { left: px(base.x), top: px(base.y), width: px(base.w), height: px(base.h) });
      el("div", "groove", node);
    }
    return screen;
  }

  // A placeholder window; `u` scales only its chrome, its content rows keep the Mac set's spacing.
  function placeholderWindow(parent, x, y, w, h, u, lines) {
    const node = el("div", "win", parent, { left: px(x), top: px(y), width: px(w), height: px(h) });
    node.style.setProperty("--u", u);
    const caption = el("div", "caption", node);
    ["min", "max", "close"].forEach((name) => el("span", name, caption));
    el("div", "bar title", node, { top: px(66), width: px(w * 0.36) });
    lines.forEach((fraction, index) => {
      el("div", "bar", node, { top: px(124 + index * 40), width: px(w * fraction) });
    });
  }

  const ICON_SEARCH =
    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6"><circle cx="6.8" cy="6.8" r="4.8"/><path d="M10.4 10.4 14.5 14.5" stroke-linecap="round"/></svg>';
  const ICON_CHEVRON =
    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M4 10 8 6l4 4"/></svg>';
  const ICON_WIFI =
    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"><path d="M1.5 6.2a9.5 9.5 0 0 1 13 0"/><path d="M3.8 8.8a6.2 6.2 0 0 1 8.4 0"/><path d="M6.1 11.3a2.9 2.9 0 0 1 3.8 0"/><circle cx="8" cy="13.4" r=".6" fill="currentColor"/></svg>';
  const ICON_SPEAKER =
    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linejoin="round" stroke-linecap="round"><path d="M2 6h2.6L8 3.2v9.6L4.6 10H2z"/><path d="M10.6 5.6a3.4 3.4 0 0 1 0 4.8"/><path d="M12.4 3.8a6 6 0 0 1 0 8.4"/></svg>';
  const ICON_BATTERY =
    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.3"><rect x="1" y="4.5" width="12.4" height="7" rx="1.6"/><rect x="2.8" y="6.3" width="7.4" height="3.4" rx=".6" fill="currentColor" stroke="none"/><path d="M14.6 7v2" stroke-linecap="round"/></svg>';

  // Neutral placeholder app squares: soft tints only, no real app icons.
  const APP_TINTS = [
    "linear-gradient(150deg,#b9aef0,#8f7fd8)",
    "linear-gradient(150deg,#a9c4f2,#7f9fe0)",
    "linear-gradient(150deg,#f1cba9,#d9a57f)",
    "linear-gradient(150deg,#b5dcc8,#86bba2)",
    "linear-gradient(150deg,#d9b8ea,#b58fd2)",
  ];

  // The taskbar, `u` times a 50 px Windows 11 bar; returns its height.
  function taskbar(screen, dark, u, noTray) {
    const bar = el("div", "taskbar" + (dark ? " dark" : ""), screen);
    bar.style.setProperty("--u", u);
    const mid = el("div", "mid", bar);
    const search = el("div", "search", mid);
    search.innerHTML = ICON_SEARCH + "<span></span>";
    search.lastChild.textContent = copy.search;
    APP_TINTS.forEach((tint) => {
      const app = el("div", "app", mid);
      el("i", null, app, { background: tint, opacity: dark ? "0.75" : "0.9" });
    });
    if (noTray) return Math.round(50 * u); // off the frame's edge (5-quiet): only a sliver would show
    const tray = el("div", "tray", bar);
    el("div", "ico", tray).innerHTML = ICON_CHEVRON;
    const paw = el("div", "ico on", tray);
    const pawImg = el("img", "paw", paw);
    pawImg.src = CAP + "paw-icon.png";
    el("div", "ico", tray).innerHTML = ICON_WIFI + ICON_SPEAKER + ICON_BATTERY;
    const clock = el("div", "clock", tray);
    clock.innerHTML = "<div></div><div></div>";
    clock.children[0].textContent = copy.clock[0];
    clock.children[1].textContent = copy.clock[1];
    return Math.round(50 * u);
  }

  // Windows arrow pointer: white with a dark outline.
  function cursor(parent, x, y, size) {
    const node = el("div", "cursor", parent, { left: px(x), top: px(y), width: px(size * 0.62), height: px(size) });
    node.innerHTML =
      '<svg viewBox="0 0 12.4 20" width="100%" height="100%"><path d="M1 1v15.6l3.9-3.7 2.5 5.9 2.6-1.1-2.5-5.8h5.4z" fill="#fff" stroke="#111" stroke-width="1.1" stroke-linejoin="round"/></svg>';
  }

  el("div", "grid");
  document.body.classList.add(frame === "2-make" || frame === "5-quiet" ? "left" : "center");

  // Screen-relative helper: content inside a laptop screen is positioned in frame pixels minus the screen's origin.
  function inScreen(screen) {
    const r = { x: parseFloat(screen.style.left), y: parseFloat(screen.style.top) };
    return (x, y) => [x - r.x, y - r.y];
  }

  if (frame === "1-hero") {
    badge(null, 119);
    headline(null, text.head, null, 235);
    sub(null, 584);
    const u = 1;
    const screen = laptop({ x: 688, y: 739, w: 1503, h: 963 }, { x: 28, top: 28, bottom: 30, radius: 22 }, 52,
      { x: 560, y: 1702, w: 1758, h: 34 }, "wall-day", u);
    const at = inScreen(screen);
    placeholderWindow(screen, ...at(1470, 885), 577, 397, 1, [0.74, 0.58, 0.66, 0.5]);
    placeholderWindow(screen, ...at(1585, 1039), 492, 379, 1, [0.68, 0.54, 0.72, 0.44]);
    const floor = 963 - 28 - 30 - taskbar(screen, false, 1.3);
    const dog = pet(screen, "idle", 2, at(978, 0)[0], floor, false);
    bubble(screen, "landed", 5, dog, 8);
  }

  if (frame === "3-touch" || frame === "4-meet") {
    badge(null, 119);
    headline(null, text.head, null, 235);
    sub(null, 584);
    const u = 1.78;
    const meet = frame === "4-meet";
    const screen = laptop({ x: 136, y: 696, w: 2607, h: 1300 }, { x: 15, top: 14, bottom: 0, radius: 40 }, 62,
      null, meet ? "wall-blue" : "wall-day", u);
    screen.style.height = px(1800 - 710);
    screen.style.borderBottomLeftRadius = "0";
    screen.style.borderBottomRightRadius = "0";
    const at = inScreen(screen);
    const floor = 1090 - taskbar(screen, false, u);
    if (!meet) {
      placeholderWindow(screen, ...at(1131, 836), 462, 334, 1.15, [0.74, 0.58, 0.66, 0.5]);
      // Petted: the pointer rests on the pet, which sits and looks up, and says so.
      const petted = pet(screen, "petted", 3, at(640, 0)[0], floor, true);
      bubble(screen, "petted", 7, petted, 12);
      cursor(screen, ...at(792, 1392), 84);
      // Dropped a moment ago: falling back to the taskbar (no bubble: one bubble at a time, SpeechFloor).
      const falling = pet(screen, "fall", 3.5, at(1760, 0)[0], at(0, 1560)[1], true);
      void falling;
    } else {
      placeholderWindow(screen, ...at(357, 869), 875, 448, 1.15, [0.8, 0.64, 0.73, 0.51]);
      placeholderWindow(screen, ...at(1958, 836), 615, 334, 1.15, [0.7, 0.58, 0.75]);
      // The left pet greets first (EncounterSession); the reply waits for the floor.
      const cat = pet(screen, "cat", 3.5, at(550, 0)[0], floor, false);
      bubble(screen, "greeting", 8, cat, 12);
      pet(screen, "idle", 3, at(1609, 0)[0], floor, true);
    }
  }

  if (frame === "2-make") {
    badge(170, 151);
    headline(null, text.head, 170, 267);
    sub(170, 616, 1100);
    text.steps.forEach(([title, detail], index) => {
      const card = el("div", "step", null, { top: px(801 + index * 224) });
      el("div", "num", card).textContent = String(index + 1);
      el("div", "t", card).textContent = title;
      el("div", "s", card).textContent = detail;
    });
    const sheet = el("div", "sheetcard", null, {
      left: px(1829 - 447), top: px(497 - 306), width: px(895), height: px(612), transform: "rotate(-4.4deg)",
    });
    const sheetImg = el("img", null, sheet, { width: px(855), height: px(572) });
    sheetImg.src = SHEET;
    const win = el("div", "appwin", null, { left: px(1640), top: px(431), width: px(1088) });
    const bar = el("div", "titlebar", win);
    const icon = el("img", null, bar);
    icon.src = CAP + "paw-icon.png";
    // The window's own title (L10n.Key.ImportWindowTitle), as the capture read it from ImportWindow.Title.
    el("span", null, bar).textContent = lang === "tr" ? "Sprite Sayfası İçe Aktar" : "Import Sprite Sheet";
    const caption = el("div", "caption", bar);
    ["min", "max", "close"].forEach((name) => el("span", name, caption));
    const client = el("img", "client", win, { width: px(1086) });
    client.src = CAP + "import-window-" + lang + "@2x.png";
  }

  if (frame === "5-quiet") {
    document.body.classList.add("night");
    badge(170, 151);
    headline(null, text.head, 170, 267);
    sub(170, 616, 1100);
    const tops = [881, 1167];
    text.cards.forEach(([title, detail], index) => {
      const card = el("div", "card", null, {
        left: px(index % 2 === 0 ? 170 : 759), top: px(tops[Math.floor(index / 2)]),
        height: px(index < 2 ? 253 : 209),
      });
      el("div", "t", card).textContent = title;
      el("div", "s", card).textContent = detail;
    });
    const u = 1.139;
    const screen = laptop({ x: 1490, y: 518, w: 1712, h: 1097 }, { x: 25, top: 26, bottom: 30, radius: 24 }, 58,
      { x: 1360, y: 1615, w: 2002, h: 34 }, "wall-night", u);
    const at = inScreen(screen);
    [[1918, 640], [2386, 672], [1718, 734], [2151, 776], [2586, 819], [2018, 901], [2285, 942], [1652, 964]]
      .forEach(([x, y]) => el("div", "star", screen, { left: px(at(x, y)[0]), top: px(at(x, y)[1]) }));
    el("div", "moon", screen, { left: px(at(2350, 0)[0]), top: px(at(0, 700)[1]), width: "150px", height: "150px" });
    const floor = 1097 - 26 - 30 - taskbar(screen, true, 1.4, true);
    const dog = pet(screen, "sleep", 3, at(1790, 0)[0], floor, false);
    bubble(screen, "asleep", 7, dog, 10);
  }

  document.title = frame + " " + lang;
  document.fonts.ready.then(() => document.body.setAttribute("data-ready", "1"));
})();
