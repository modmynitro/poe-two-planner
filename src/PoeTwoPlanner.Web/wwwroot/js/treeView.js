// Pan/zoom and pointer handling for the passive tree SVG.
// Blazor renders the nodes; this module owns the view and forwards node clicks/hovers to .NET,
// so thousands of nodes need no individual Blazor event handlers.
//
// Repainting the tree (about 11,000 sprites) is slow, so panning and zooming don't repaint it. The SVG is drawn
// MARGIN viewports larger than the visible area on every side, and while the view moves only a CSS transform on the
// SVG changes, which the compositor applies to the pixels already drawn. The drawing is redone ("committed") for the
// new view once the view nears the edge of what is drawn, zooms far enough to blur, or comes to rest.

const DRAG_THRESHOLD = 4;
const MARGIN = 1;          // drawn area beyond the visible one, in viewports per side (must match app.css)
const MAX_SCALE = 1.6;     // zooming in further than this before a commit would look blurry
const SETTLE_MS = 150;     // commit once the view has not moved for this long

export function init(svg, dotnet, bounds) {
    const viewport = svg.parentElement;
    const full = {
        x: bounds.minX - 500,
        y: bounds.minY - 500,
        w: bounds.maxX - bounds.minX + 1000,
        h: bounds.maxY - bounds.minY + 1000,
    };
    const state = { svg, viewport, dotnet, full, size: { w: 1, h: 1 }, vb: null, live: null, settle: 0,
                    drag: null, hovered: null, suppressClick: false, pointers: new Map(), pinch: null,
                    lastPointerType: "mouse" };
    measure(state);
    state.live = fitted(state, full);
    commit(state);

    // Sizes are cached so moving the view never forces a layout; a resize redraws for the new shape.
    new ResizeObserver(() => { measure(state); commit(state); }).observe(viewport);

    svg.addEventListener("wheel", e => {
        e.preventDefault();
        const factor = Math.exp(e.deltaY * (e.deltaMode === 1 ? 0.05 : 0.0015));
        zoomAt(state, e.clientX, e.clientY, factor);
    }, { passive: false });

    svg.addEventListener("pointerdown", e => {
        if (e.button !== 0) return;
        state.lastPointerType = e.pointerType;
        state.pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (state.pointers.size === 2) {
            // Second finger down: switch from panning to pinch zoom, and don't treat it as a tap.
            state.drag = null;
            state.suppressClick = true;
            state.pinch = pinchOf(state.pointers);
            for (const id of state.pointers.keys()) svg.setPointerCapture(id);
            return;
        }
        if (state.pointers.size > 2) return;
        state.suppressClick = false;
        state.drag = { id: e.pointerId, sx: e.clientX, sy: e.clientY, view: { ...state.live }, moved: false };
    });

    svg.addEventListener("pointermove", e => {
        // A mouse released outside the tree before the drag took capture never sent us its pointerup.
        if (e.pointerType === "mouse" && e.buttons === 0 && state.pointers.has(e.pointerId)) endDrag(e);
        if (state.pointers.has(e.pointerId)) state.pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (state.pinch && state.pointers.size === 2) {
            const now = pinchOf(state.pointers), before = state.pinch;
            zoomAt(state, now.x, now.y, before.dist / Math.max(now.dist, 1));
            const scale = state.live.w / state.size.w;
            move(state, { ...state.live, x: state.live.x - (now.x - before.x) * scale, y: state.live.y - (now.y - before.y) * scale });
            state.pinch = now;
            return;
        }
        const d = state.drag;
        if (d && d.id === e.pointerId) {
            const dx = e.clientX - d.sx, dy = e.clientY - d.sy;
            if (!d.moved && Math.hypot(dx, dy) > DRAG_THRESHOLD) {
                d.moved = true;
                svg.setPointerCapture(e.pointerId);
                svg.classList.add("dragging");
                if (state.hovered !== null) {
                    state.hovered = null;
                    dotnet.invokeMethodAsync("OnNodeLeave");
                }
            }
            if (d.moved) {
                const scale = d.view.w / state.size.w;
                move(state, { ...d.view, x: d.view.x - dx * scale, y: d.view.y - dy * scale });
                return;
            }
        }
        // Hover tooltips are for mice; on touch screens a tap selects the node instead.
        if (e.pointerType !== "mouse") return;
        const skill = nodeAt(e.target);
        if (skill !== state.hovered) {
            state.hovered = skill;
            if (skill === null) dotnet.invokeMethodAsync("OnNodeLeave");
            else dotnet.invokeMethodAsync("OnNodeHover", skill, e.clientX, e.clientY);
        }
    });

    function endDrag(e) {
        state.pointers.delete(e.pointerId);
        if (state.pointers.size < 2) state.pinch = null;
        if (svg.hasPointerCapture(e.pointerId)) svg.releasePointerCapture(e.pointerId);
        const d = state.drag;
        if (!d || d.id !== e.pointerId) return;
        state.drag = null;
        svg.classList.remove("dragging");
        if (d.moved) {
            state.suppressClick = true;
            if (svg.hasPointerCapture(e.pointerId)) svg.releasePointerCapture(e.pointerId);
        }
    }
    // On the window, so a press that started on the tree also ends when released over the sidebar or tooltip.
    window.addEventListener("pointerup", endDrag);
    window.addEventListener("pointercancel", endDrag);

    svg.addEventListener("click", e => {
        if (state.suppressClick) { state.suppressClick = false; return; }
        const skill = nodeAt(e.target);
        if (state.lastPointerType === "mouse") {
            if (skill !== null) dotnet.invokeMethodAsync("OnNodeClick", skill);
        } else {
            // Touch and pen: select first (a tap on empty space clears the selection), confirm with a second tap.
            dotnet.invokeMethodAsync("OnNodeTap", skill);
        }
    });

    svg.addEventListener("pointerleave", () => {
        if (state.hovered !== null) {
            state.hovered = null;
            dotnet.invokeMethodAsync("OnNodeLeave");
        }
    });

    return {
        fit: () => { state.live = fitted(state, state.full); commit(state); },
        focus: (x, y, width) => {
            const height = width * state.size.h / state.size.w;
            state.live = { x: x - width / 2, y: y - height / 2, w: width, h: height };
            commit(state);
        },
        zoom: factor => {
            const r = viewport.getBoundingClientRect();
            zoomAt(state, r.left + r.width / 2, r.top + r.height / 2, factor);
        },
    };
}

function nodeAt(target) {
    const el = target.closest ? target.closest("[data-s]") : null;
    return el ? Number(el.getAttribute("data-s")) : null;
}

function pinchOf(pointers) {
    const [a, b] = [...pointers.values()];
    return { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, dist: Math.hypot(a.x - b.x, a.y - b.y) };
}

function measure(state) {
    const r = state.viewport.getBoundingClientRect();
    state.size = { w: Math.max(r.width, 1), h: Math.max(r.height, 1) };
}

function zoomAt(state, clientX, clientY, factor) {
    const { live, size } = state;
    const r = state.viewport.getBoundingClientRect();
    const w = Math.min(Math.max(live.w * factor, 800), fitted(state, state.full).w * 1.5);
    const f = w / live.w;
    const px = live.x + ((clientX - r.left) / size.w) * live.w;
    const py = live.y + ((clientY - r.top) / size.h) * live.h;
    move(state, { x: px - (px - live.x) * f, y: py - (py - live.y) * f, w, h: live.h * f });
}

/** A view that shows all of `full`, widened when the viewport is wider than the tree. */
function fitted(state, full) {
    const aspect = state.size.h / state.size.w || full.h / full.w;
    const w = Math.max(full.w, full.h / aspect);
    const h = w * aspect;
    return { x: full.x + (full.w - w) / 2, y: full.y + (full.h - h) / 2, w, h };
}

/** Shows `view` by transforming what is already drawn; redraws only when that would leave a gap or blur. */
function move(state, view) {
    state.live = view;
    const { vb } = state;
    const scale = vb.w / view.w;
    const drawn = { x: vb.x - MARGIN * vb.w, y: vb.y - MARGIN * vb.h, w: (1 + 2 * MARGIN) * vb.w, h: (1 + 2 * MARGIN) * vb.h };
    const outside = view.x < drawn.x || view.y < drawn.y
        || view.x + view.w > drawn.x + drawn.w || view.y + view.h > drawn.y + drawn.h;
    if (outside || scale > MAX_SCALE) { commit(state); return; }
    const tx = ((vb.x - view.x) / view.w) * state.size.w;
    const ty = ((vb.y - view.y) / view.h) * state.size.h;
    state.svg.style.transform = `translate(${tx}px, ${ty}px) scale(${scale})`;
    clearTimeout(state.settle);
    state.settle = setTimeout(() => commit(state), SETTLE_MS);
}

/** Redraws the SVG for the current view, with the margin around it, and drops the transform. */
function commit(state) {
    clearTimeout(state.settle);
    const { svg, size } = state;
    const live = state.live;
    // Keep the aspect ratio of the viewport so the zoom math stays simple.
    const h = live.w * size.h / size.w;
    const vb = { x: live.x, y: live.y + (live.h - h) / 2, w: live.w, h };
    state.vb = state.live = vb;
    svg.style.transformOrigin = `${MARGIN * size.w}px ${MARGIN * size.h}px`;
    svg.style.transform = "";
    svg.setAttribute("viewBox", `${vb.x - MARGIN * vb.w} ${vb.y - MARGIN * vb.h} ${(1 + 2 * MARGIN) * vb.w} ${(1 + 2 * MARGIN) * vb.h}`);
}

/** True when the phone layout is active (keep in sync with the media query in app.css). */
export function isNarrow() {
    return window.matchMedia("(max-width: 760px)").matches;
}

export function download(fileName, text) {
    const url = URL.createObjectURL(new Blob([text], { type: "application/json" }));
    const a = document.createElement("a");
    a.href = url;
    a.download = fileName;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function copyText(text) {
    return navigator.clipboard.writeText(text);
}

export function loadDraft(key) {
    return localStorage.getItem(key);
}

export function saveDraft(key, text) {
    localStorage.setItem(key, text);
}
