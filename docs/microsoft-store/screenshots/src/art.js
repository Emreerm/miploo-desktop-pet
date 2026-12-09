// Builds one piece of Store listing art: art.html?art=poster&lang=en (art poster 1440 x 2160, box 2160 x 2160, both
// per language; hero 3840 x 2160, no text, lang ignored). Same background, grid, pixel type and captured pixels as
// the screenshots (frames.css, captures/). Rules from Microsoft's "Screenshots and images" page, see README.md:
// poster and box keep the name, the line and the pet in the top two thirds (the Store may overlay text on the bottom
// third); the hero has no text, keeps the pets out of the bottom third and in the centre, and shows no UI or device.
(function () {
  "use strict";

  const params = new URLSearchParams(location.search);
  const art = ["poster", "box", "hero"].includes(params.get("art")) ? params.get("art") : "poster";
  const lang = params.get("lang") === "tr" ? "tr" : "en";
  const copy = window.COPY[lang];
  document.documentElement.lang = lang;

  const SIZES = { poster: [1440, 2160], box: [2160, 2160], hero: [3840, 2160] };
  const [W, H] = SIZES[art];
  const CAP = "captures/";
  // Captured sizes (px), as in frames.js.
  const SPRITES = { idle: [194, 131, "dog-idle-1"], cat: [257, 120, "cat-walk-1"] };
  const GREETING = { en: [72, 26], tr: [91, 26] };

  const px = (n) => n + "px";
  for (const node of [document.documentElement, document.body]) {
    node.style.width = px(W);
    node.style.height = px(H);
  }

  function el(tag, cls, style) {
    const node = document.createElement(tag);
    if (cls) node.className = cls;
    if (style) Object.assign(node.style, style);
    document.body.appendChild(node);
    return node;
  }

  // A pet with its bottom edge on `floor`, centred on `cx`; mirrored when facing left, as the app does.
  function pet(name, scale, cx, floor, faceLeft) {
    const [w, h, file] = SPRITES[name];
    const width = w * scale;
    const height = h * scale;
    const box = { left: Math.round(cx - width / 2), top: floor - height, width, height, faceLeft };
    const img = el("img", "px pet" + (faceLeft ? " flip" : ""), {
      left: px(box.left), top: px(box.top), width: px(width), height: px(height),
    });
    img.src = CAP + "sprites/" + file + ".png";
    return box;
  }

  // The greeting bubble over the head half of the pet, as frames.js places it (BubbleLayout.HeadArea).
  function bubble(scale, box, gap) {
    const [w, h] = GREETING[lang];
    const width = w * scale;
    const height = h * scale;
    const head = box.faceLeft ? box.left + box.width * 0.25 : box.left + box.width * 0.75;
    const img = el("img", "px bubble", {
      left: px(Math.round(head - width / 2)), top: px(box.top - gap - height), width: px(width), height: px(height),
    });
    img.src = CAP + "bubbles/" + lang + "-greeting.png";
  }

  // A soft light pool under the pets, so they stand on something without a taskbar or a device.
  function glow(cx, floor, width) {
    el("div", "art-glow", { left: px(cx - width / 2), top: px(floor - width * 0.09), width: px(width), height: px(width * 0.18) });
  }

  el("div", "grid");

  if (art === "hero") {
    // Two pets meeting in the middle of the indigo field: the cat (left) and the sample dog (right) face each other.
    // Floor at 1380, above the bottom third (1440).
    const floor = 1380;
    glow(W / 2, floor, 3000);
    el("div", "art-spot", { left: px(W / 2 - 1500), top: px(200), width: px(3000), height: px(1300) });
    pet("cat", 6, 1260, floor, false);
    pet("idle", 6, 2620, floor, true);
  } else {
    // Name, one line, then the dog with the greeting bubble; everything above two thirds of the height (1440).
    const name = el("div", "art-name");
    name.textContent = "Miploo";
    el("div", "art-line").textContent = copy.art.line;
    const floor = 1436; // whole-number scales only, so every sprite pixel stays square
    glow(W / 2, floor, art === "box" ? 1500 : 1200);
    const dog = pet("idle", 5, W / 2 - 60, floor, false);
    bubble(7, dog, 12);
  }

  document.title = art + " " + lang;
  document.fonts.ready.then(() => document.body.setAttribute("data-ready", "1"));
})();
