(() => {
  "use strict";

  const bridge = window.chrome && window.chrome.webview;
  const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");
  const options = { width: 1, height: 1, backgroundAlpha: 0, antialias: true, autoDensity: true,
    autoStart: false, sharedTicker: false, powerPreference: "low-power", eventMode: "none" };
  let app;
  try { app = new PIXI.Application(options); }
  catch (error) {
    try { app = new PIXI.Application({ ...options, forceCanvas: true }); }
    catch (fallbackError) { if (bridge) bridge.postMessage("unavailable"); return; }
  }

  const canvas = app.view;
  document.body.appendChild(canvas);
  canvas.dataset.renderer = app.renderer.type === PIXI.RENDERER_TYPE.CANVAS ? "canvas" : "webgl";
  for (const ticker of [PIXI.Ticker.shared, PIXI.Ticker.system]) {
    ticker.autoStart = false;
    ticker.stop();
  }
  const overlay = new PIXI.Graphics();
  app.stage.eventMode = "none";
  app.stage.addChild(overlay);
  app.ticker.maxFPS = 60;
  let width, height, headerHeight = 0, active = !bridge;
  let ink = 0x266668, spark = 0x955e1d;
  const effects = [];
  const unit = value => Math.min(1, Math.max(0, Number(value) || 0));
  const enabled = () => active && !document.hidden && (!!bridge || !reducedMotion.matches);

  // Keep the orbit within the logo gutter. Nothing travels across the list.
  function orbit(t, fade) {
    const a = -2.89 + 2.63 * (1 - (1 - t) ** 2);
    const point = angle => [31.5 + 20 * Math.cos(angle), headerHeight / 2 + 2.5 +
      15 * Math.sin(angle) - 3 * Math.cos(angle)];
    const tail = a - fade;
    overlay.lineStyle(1, ink, .5 * fade).moveTo(...point(tail));
    for (let i = 1; i <= 12; i++) overlay.lineTo(...point(tail + fade * i / 12));
    const [x, y] = point(a), r = 2.9 * fade;
    overlay.lineStyle(0).beginFill(spark, .94 * fade)
      .moveTo(x, y - 1.45 * r).lineTo(x + .28 * r, y - .28 * r).lineTo(x + r, y)
      .lineTo(x + .28 * r, y + .28 * r).lineTo(x, y + 1.45 * r)
      .lineTo(x - .28 * r, y + .28 * r).lineTo(x - r, y)
      .lineTo(x - .28 * r, y - .28 * r).lineTo(x, y - 1.45 * r).endFill();
  }

  function pageEdge(e, t, fade) {
    const portion = unit(e.offset * (1 - t) ** 2 + (e.offset < 0 ? 1 : 0));
    const x = (e.x + portion * e.width) * width;
    const y = (e.y + e.height) * height + .5;
    const tail = x + Math.sign(e.offset) * Math.min(38, width * e.width *
      (e.offset < 0 ? portion : 1 - portion));
    overlay.lineStyle(1, ink, .73 * fade).moveTo(tail, y).lineTo(x, y);
    overlay.lineStyle(0).beginFill(ink, .85 * fade).drawCircle(x, y, 1.7).endFill();
  }

  function paint() {
    overlay.clear();
    const now = performance.now();
    for (let i = effects.length - 1; i >= 0; i--) {
      const e = effects[i], t = unit((now - e.start) / e.duration);
      if (t >= 1) { effects.splice(i, 1); continue; }
      const fade = Math.sin(t * Math.PI), eased = 1 - (1 - t) ** 3;
      switch (e.type) {
        case "turn": pageEdge(e, t, fade); break;
        case "press":
          overlay.lineStyle(1, ink, .4 * (1 - t)).beginFill(ink, .06 * (1 - t))
            .drawCircle(e.x * width, e.y * height, 3 + eased * 12).endFill();
          break;
        case "bar":
          overlay.lineStyle(0).beginFill(ink, .36 * fade)
            .drawCircle((e.x + e.width * eased) * width, e.y * height, 2.2).endFill();
          break;
        case "search": {
          const y = Math.min(headerHeight + 38.5, height);
          const edge = 29 + (width - 58) * eased;
          overlay.lineStyle(1, ink, .44 * fade).moveTo(Math.max(29, edge - 54), y).lineTo(edge, y);
          break;
        }
        default: {
          orbit(e.type === "close" ? 1 - t : t, fade);
        }
      }
    }
    // Pixi's lower-priority render callback presents this final transparent frame.
    if (!effects.length) { app.stop(); canvas.dataset.animating = "false"; }
  }
  app.ticker.add(paint);

  function reset() {
    effects.length = 0;
    app.stop();
    overlay.clear();
    app.render();
    canvas.dataset.animating = "false";
  }
  function syncActivity() {
    canvas.dataset.active = String(enabled());
    if (!enabled()) reset();
  }
  function resize() {
    width = Math.max(1, innerWidth);
    height = Math.max(1, innerHeight);
    app.renderer.resolution = Math.min(devicePixelRatio || 1, 2);
    app.renderer.resize(width, height);
    paint();
    app.render();
  }
  function receive(m) {
    if (!m || typeof m !== "object") return;
    if (m.type === "active") { active = m.active === true; syncActivity(); return; }
    if (m.type === "layout") {
      ink = m.dark ? 0xc3eceb : 0x266668;
      spark = m.dark ? 0xffe8b6 : 0x955e1d;
      headerHeight = Math.max(0, Number(m.headerHeight) || 0);
      resize();
      return;
    }
    if (!enabled()) return;
    if (m.type === "endTurn" || m.type === "turn" || m.type === "search") {
      const replace = m.type === "search" ? "search" : "turn";
      for (let i = effects.length - 1; i >= 0; i--) if (effects[i].type === replace) effects.splice(i, 1);
      if (m.type === "endTurn") {
        paint();
        app.render();
        return;
      }
    }
    let duration;
    switch (m.type) {
      case "turn":
        if (!(m.width > 0 && m.height > 0 && Number.isFinite(m.offset) && m.duration > 0)) return;
        duration = m.duration * 1000; break;
      case "bar": if (!(m.width > 0)) return; duration = 230; break;
      case "press": duration = 178; break;
      case "search": duration = 200; break;
      case "open": effects.length = 0; duration = 345; break;
      case "close": effects.length = 0; duration = 120; break;
      case "page": case "edit": case "stats": duration = 200; break;
      default: return;
    }
    if (effects.length >= 12) effects.shift();
    effects.push({ type: m.type, x: unit(m.x), y: unit(m.y), width: unit(m.width), height: unit(m.height),
      offset: m.offset, duration, start: performance.now() });
    canvas.dataset.animating = "true";
    app.start();
  }

  window.addEventListener("resize", resize);
  document.addEventListener("visibilitychange", syncActivity);
  reducedMotion.addEventListener("change", syncActivity);
  if (bridge) bridge.addEventListener("message", e => receive(e.data));
  resize();
  syncActivity();
  if (bridge) bridge.postMessage("ready");
})();
