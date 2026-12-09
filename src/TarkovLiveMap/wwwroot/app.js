(() => {
  const viewport = document.getElementById("viewport");
  const stage = document.getElementById("stage");
  const mapHost = document.getElementById("mapHost");
  const markersEl = document.getElementById("markers");
  const playerEl = document.getElementById("player");
  const mapSelect = document.getElementById("mapSelect");
  const statusEl = document.getElementById("status");
  const toggleExtracts = document.getElementById("toggleExtracts");
  const toggleQuests = document.getElementById("toggleQuests");
  const toggleBosses = document.getElementById("toggleBosses");
  const toggleHazards = document.getElementById("toggleHazards");
  const toggleLoot = document.getElementById("toggleLoot");
  const layersBtn = document.getElementById("layersBtn");
  const layersSheet = document.getElementById("layersSheet");
  const layersBackdrop = document.getElementById("layersBackdrop");
  const layersCloseBtn = document.getElementById("layersCloseBtn");
  const fullscreenBtn = document.getElementById("fullscreenBtn");
  const exitFsBtn = document.getElementById("exitFsBtn");
  const markerLabel = document.getElementById("markerLabel");

  const state = {
    scale: 1,
    x: 0,
    y: 0,
    pointers: new Map(),
    lastPinch: null,
    dragging: false,
    moved: false,
    snapshot: null,
    mapWidth: 0,
    mapHeight: 0,
    loadingSvg: null,
    renderGen: 0,
    lastPlayerFile: null,
    immersive: false,
  };

  function setLayersOpen(open) {
    layersSheet.hidden = !open;
    layersBackdrop.hidden = !open;
    layersBtn.setAttribute("aria-expanded", open ? "true" : "false");
    document.body.classList.toggle("sheet-open", open);
  }

  function syncFullscreenUi() {
    const fs = Boolean(document.fullscreenElement) || state.immersive;
    document.body.classList.toggle("immersive", fs);
    fullscreenBtn.setAttribute("aria-pressed", fs ? "true" : "false");
    fullscreenBtn.textContent = fs ? "Exit" : "Full";
    exitFsBtn.hidden = !fs;
    if (fs) setLayersOpen(false);
    fitMap();
  }

  async function enterFullscreen() {
    try {
      if (document.documentElement.requestFullscreen) {
        await document.documentElement.requestFullscreen();
        state.immersive = false;
      } else {
        state.immersive = true;
      }
    } catch {
      state.immersive = true;
    }
    syncFullscreenUi();
  }

  async function exitFullscreen() {
    try {
      if (document.fullscreenElement && document.exitFullscreen) {
        await document.exitFullscreen();
      }
    } catch { /* ignore */ }
    state.immersive = false;
    syncFullscreenUi();
  }

  async function toggleFullscreen() {
    const fs = Boolean(document.fullscreenElement) || state.immersive;
    if (fs) await exitFullscreen();
    else await enterFullscreen();
  }

  function showMarkerLabel(text) {
    if (!text) {
      markerLabel.hidden = true;
      markerLabel.textContent = "";
      return;
    }
    markerLabel.textContent = text;
    markerLabel.hidden = false;
  }

  function applyTransform() {
    stage.style.transform = `translate(${state.x}px, ${state.y}px) scale(${state.scale})`;
  }

  function mapSize() {
    if (state.mapWidth > 0 && state.mapHeight > 0) {
      return { w: state.mapWidth, h: state.mapHeight };
    }
    const svg = mapHost.querySelector("svg");
    if (!svg) return null;
    const vb = svg.viewBox && svg.viewBox.baseVal;
    const w = Number(svg.getAttribute("width")) || (vb && vb.width) || svg.clientWidth;
    const h = Number(svg.getAttribute("height")) || (vb && vb.height) || svg.clientHeight;
    if (!w || !h) return null;
    return { w, h };
  }

  function fitMap() {
    const size = mapSize();
    if (!size) return;
    const pad = 24;
    const sx = (viewport.clientWidth - pad) / size.w;
    const sy = (viewport.clientHeight - pad) / size.h;
    state.scale = Math.min(sx, sy);
    state.x = (viewport.clientWidth - size.w * state.scale) / 2;
    state.y = (viewport.clientHeight - size.h * state.scale) / 2;
    applyTransform();
  }

  function prepareSvg(svg) {
    svg.classList.add("map-svg");
    svg.removeAttribute("style");
    const vb = svg.viewBox && svg.viewBox.baseVal;
    const w = (vb && vb.width) || Number(svg.getAttribute("width")) || 1000;
    const h = (vb && vb.height) || Number(svg.getAttribute("height")) || 1000;
    svg.setAttribute("width", String(w));
    svg.setAttribute("height", String(h));
    svg.style.display = "block";
    svg.style.width = `${w}px`;
    svg.style.height = `${h}px`;
    // Pin the overlay to the image. Percent positions must use this box,
    // not the gray viewport, or every dot drifts off the streets.
    stage.style.width = `${w}px`;
    stage.style.height = `${h}px`;
    markersEl.style.width = `${w}px`;
    markersEl.style.height = `${h}px`;
    svg.querySelectorAll("[filter], .shadow").forEach((el) => {
      el.removeAttribute("filter");
      el.classList.remove("shadow");
    });
    state.mapWidth = w;
    state.mapHeight = h;
  }

  async function loadSvg(url) {
    if (!url) {
      mapHost.innerHTML = "";
      state.mapWidth = 0;
      state.mapHeight = 0;
      return;
    }
    if (state.loadingSvg === url && mapHost.querySelector("svg")) {
      return;
    }
    state.loadingSvg = url;
    const res = await fetch(url);
    if (!res.ok) {
      throw new Error(`Map image HTTP ${res.status}`);
    }
    const text = await res.text();
    if (state.loadingSvg !== url) return;
    mapHost.innerHTML = text;
    const svg = mapHost.querySelector("svg");
    if (!svg) {
      throw new Error("Map response was not an SVG");
    }
    prepareSvg(svg);
    fitMap();
  }

  function renderMarkers(snapshot) {
    markersEl.innerHTML = "";
    const showExtracts = toggleExtracts.checked;
    const showQuests = toggleQuests.checked;
    const showBosses = toggleBosses.checked;
    const showHazards = toggleHazards.checked;
    const showLoot = toggleLoot.checked;
    for (const marker of snapshot.markers || []) {
      if (marker.x < -0.06 || marker.x > 1.06 || marker.y < -0.06 || marker.y > 1.06) continue;
      if (marker.kind === "extract" && !showExtracts) continue;
      if (marker.kind === "quest" && !showQuests) continue;
      if (marker.kind === "boss" && !showBosses) continue;
      if (marker.kind === "hazard" && !showHazards) continue;
      if (marker.kind === "loot" && !showLoot) continue;
      const el = document.createElement("div");
      const label = marker.faction ? `${marker.name} (${marker.faction})` : marker.name;
      el.className = `marker ${marker.kind}`;
      el.dataset.label = label;
      el.title = label;
      el.style.left = `${marker.x * 100}%`;
      el.style.top = `${marker.y * 100}%`;
      markersEl.appendChild(el);
    }

    if (snapshot.player) {
      const onMap = snapshot.player.x >= -0.04 && snapshot.player.x <= 1.04 &&
        snapshot.player.y >= -0.04 && snapshot.player.y <= 1.04;
      playerEl.hidden = !onMap;
      if (onMap) {
        playerEl.style.left = `${snapshot.player.x * 100}%`;
        playerEl.style.top = `${snapshot.player.y * 100}%`;
        playerEl.querySelector(".player-arrow").style.transform =
          `rotate(${snapshot.player.facing}deg)`;
      }
      state.lastPlayerFile = snapshot.player.file || null;
      state.playerOnMap = onMap;
    } else {
      playerEl.hidden = true;
      state.lastPlayerFile = null;
      state.playerOnMap = false;
    }
  }

  function fillMapSelect(snapshot) {
    const currentKey = mapSelect.value;
    mapSelect.innerHTML = "";
    for (const map of snapshot.maps || []) {
      const opt = document.createElement("option");
      opt.value = map.key;
      opt.textContent = map.name;
      mapSelect.appendChild(opt);
    }
    if (snapshot.map?.key) {
      mapSelect.value = snapshot.map.key;
    } else if (currentKey) {
      mapSelect.value = currentKey;
    }
  }

  async function render(snapshot) {
    const gen = ++state.renderGen;
    state.snapshot = snapshot;
    fillMapSelect(snapshot);

    // Update the player immediately so rapid screenshots never get stuck
    // behind a slow SVG load / older async render.
    renderMarkers(snapshot);
    if (snapshot.player?.file) {
      statusEl.textContent = state.playerOnMap
        ? `Live: ${snapshot.player.file}`
        : `Off this map: ${snapshot.player.file}`;
    } else {
      statusEl.textContent = snapshot.status || "";
    }

    const svgUrl = snapshot.map?.svgPath || "";
    try {
      if (svgUrl !== mapHost.dataset.src) {
        mapHost.dataset.src = svgUrl;
        await loadSvg(svgUrl);
      }
      if (gen !== state.renderGen) return;
      if (!snapshot.player?.file) {
        statusEl.textContent = snapshot.status || "Map ready";
      }
    } catch (err) {
      if (gen !== state.renderGen) return;
      statusEl.textContent = `Map art failed: ${err.message || err}`;
    }
  }

  async function selectMap(key) {
    const res = await fetch("/api/map", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ key }),
    });
    await render(await res.json());
  }

  mapSelect.addEventListener("change", () => selectMap(mapSelect.value));
  for (const toggle of [toggleExtracts, toggleQuests, toggleBosses, toggleHazards, toggleLoot]) {
    toggle.addEventListener("change", () => state.snapshot && renderMarkers(state.snapshot));
  }

  layersBtn.addEventListener("click", () => {
    setLayersOpen(layersSheet.hidden);
  });
  layersCloseBtn.addEventListener("click", () => setLayersOpen(false));
  layersBackdrop.addEventListener("click", () => setLayersOpen(false));
  fullscreenBtn.addEventListener("click", () => {
    toggleFullscreen();
  });
  exitFsBtn.addEventListener("click", () => {
    exitFullscreen();
  });
  document.addEventListener("fullscreenchange", () => {
    if (!document.fullscreenElement) state.immersive = false;
    syncFullscreenUi();
  });
  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      setLayersOpen(false);
      if (state.immersive) exitFullscreen();
    }
  });

  function resetPointerState() {
    state.pointers.clear();
    state.lastPinch = null;
    state.dragging = false;
    viewport.classList.remove("dragging");
  }

  function endPointer(e) {
    try {
      if (viewport.hasPointerCapture?.(e.pointerId)) {
        viewport.releasePointerCapture(e.pointerId);
      }
    } catch { /* ignore */ }
    state.pointers.delete(e.pointerId);
    if (state.pointers.size < 2) state.lastPinch = null;
    if (state.pointers.size === 0) {
      state.dragging = false;
      viewport.classList.remove("dragging");
    }
  }

  viewport.addEventListener("pointerdown", (e) => {
    if (e.target.closest(".exit-fs-btn") || e.target.closest(".marker-label")) return;
    // Drop any stale touches left behind by iOS quirks / interrupted gestures.
    if (state.pointers.size > 0 && e.isPrimary) {
      resetPointerState();
    }
    try {
      viewport.setPointerCapture(e.pointerId);
    } catch { /* iOS may ignore capture */ }
    state.pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    state.moved = false;
    if (state.pointers.size === 1) {
      state.dragging = true;
      viewport.classList.add("dragging");
    }
  });

  viewport.addEventListener("pointermove", (e) => {
    if (!state.pointers.has(e.pointerId)) return;
    const prev = state.pointers.get(e.pointerId);
    state.pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });

    if (state.pointers.size === 1 && state.dragging) {
      const dx = e.clientX - prev.x;
      const dy = e.clientY - prev.y;
      if (Math.abs(dx) > 2 || Math.abs(dy) > 2) state.moved = true;
      state.x += dx;
      state.y += dy;
      applyTransform();
      return;
    }

    if (state.pointers.size === 2) {
      const pts = [...state.pointers.values()];
      const dist = Math.hypot(pts[0].x - pts[1].x, pts[0].y - pts[1].y);
      const mid = { x: (pts[0].x + pts[1].x) / 2, y: (pts[0].y + pts[1].y) / 2 };
      if (state.lastPinch) {
        const ratio = dist / state.lastPinch.dist;
        const nextScale = Math.min(8, Math.max(0.2, state.scale * ratio));
        const scaleRatio = nextScale / state.scale;
        state.x = mid.x - (mid.x - state.x) * scaleRatio;
        state.y = mid.y - (mid.y - state.y) * scaleRatio;
        state.scale = nextScale;
        applyTransform();
      }
      state.lastPinch = { dist, mid };
    }
  });

  viewport.addEventListener("pointerup", (e) => {
    // With pointer capture, e.target is the viewport — hit-test the tap point.
    const hit = document.elementFromPoint(e.clientX, e.clientY);
    const marker = hit?.closest?.(".marker");
    if (!state.moved && marker?.dataset.label) {
      showMarkerLabel(marker.dataset.label);
    } else if (!state.moved) {
      showMarkerLabel("");
    }
    endPointer(e);
  });
  viewport.addEventListener("pointercancel", endPointer);
  viewport.addEventListener("lostpointercapture", (e) => {
    // Capture release after pointerup already cleaned up; only clear leftovers.
    if (state.pointers.has(e.pointerId)) endPointer(e);
  });
  viewport.addEventListener("wheel", (e) => {
    e.preventDefault();
    const factor = e.deltaY < 0 ? 1.1 : 0.9;
    const nextScale = Math.min(8, Math.max(0.2, state.scale * factor));
    const scaleRatio = nextScale / state.scale;
    state.x = e.clientX - (e.clientX - state.x) * scaleRatio;
    state.y = e.clientY - (e.clientY - state.y) * scaleRatio;
    state.scale = nextScale;
    applyTransform();
  }, { passive: false });

  window.addEventListener("resize", fitMap);

  async function pullState() {
    const res = await fetch("/api/state", { cache: "no-store" });
    if (!res.ok) return;
    const snap = await res.json();
    const file = snap.player?.file || null;
    const mapKey = snap.map?.key || null;
    const prevMapKey = state.snapshot?.map?.key || null;
    if (file !== state.lastPlayerFile || mapKey !== prevMapKey || !state.snapshot) {
      await render(snap);
    }
  }

  async function bootstrap() {
    try {
      await pullState();
    } catch {
      statusEl.textContent = "Failed to load state";
    }

    // SSE for push updates
    const es = new EventSource("/api/events");
    es.addEventListener("state", (ev) => {
      try {
        const snap = JSON.parse(ev.data);
        render(snap);
      } catch { /* ignore */ }
    });

    // Polling fallback — keeps the dot moving even if SSE stalls.
    setInterval(() => {
      pullState().catch(() => {});
    }, 750);
  }

  bootstrap();
})();
