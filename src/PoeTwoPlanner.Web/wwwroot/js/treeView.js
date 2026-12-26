// Pan/zoom and pointer handling for the passive tree SVG.
// Blazor renders the nodes; this module owns the viewBox and forwards node clicks/hovers to .NET,
// so thousands of nodes need no individual Blazor event handlers.

const DRAG_THRESHOLD = 4;

export function init(svg, dotnet, bounds) {
    const full = {
        x: bounds.minX - 500,
        y: bounds.minY - 500,
        w: bounds.maxX - bounds.minX + 1000,
        h: bounds.maxY - bounds.minY + 1000,
    };
    const state = { svg, dotnet, full, vb: fitted(svg, full), drag: null, hovered: null, suppressClick: false,
                    pointers: new Map(), pinch: null, lastPointerType: "mouse" };
    apply(state);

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
        state.drag = { id: e.pointerId, sx: e.clientX, sy: e.clientY, vb: { ...state.vb }, moved: false };
    });

    svg.addEventListener("pointermove", e => {
        // A mouse released outside the tree before the drag took capture never sent us its pointerup.
        if (e.pointerType === "mouse" && e.buttons === 0 && state.pointers.has(e.pointerId)) endDrag(e);
        if (state.pointers.has(e.pointerId)) state.pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (state.pinch && state.pointers.size === 2) {
            const now = pinchOf(state.pointers), before = state.pinch;
            zoomAt(state, now.x, now.y, before.dist / Math.max(now.dist, 1));
            const scale = state.vb.w / svg.clientWidth;
            state.vb.x -= (now.x - before.x) * scale;
            state.vb.y -= (now.y - before.y) * scale;
            apply(state);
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
                const scale = state.vb.w / svg.clientWidth;
                state.vb.x = d.vb.x - dx * scale;
                state.vb.y = d.vb.y - dy * scale;
                apply(state);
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
        fit: () => { state.vb = fitted(svg, state.full); apply(state); },
        focus: (x, y, width) => {
            const aspect = svg.clientHeight / Math.max(svg.clientWidth, 1);
            state.vb = { x: x - width / 2, y: y - (width * aspect) / 2, w: width, h: width * aspect };
            apply(state);
        },
        zoom: factor => {
            const r = svg.getBoundingClientRect();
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

function zoomAt(state, clientX, clientY, factor) {
    const { svg, vb, full } = state;
    const w = Math.min(Math.max(vb.w * factor, 800), fitted(svg, full).w * 1.5);
    const f = w / vb.w;
    const r = svg.getBoundingClientRect();
    const px = vb.x + ((clientX - r.left) / r.width) * vb.w;
    const py = vb.y + ((clientY - r.top) / r.height) * vb.h;
    state.vb = { x: px - (px - vb.x) * f, y: py - (py - vb.y) * f, w, h: vb.h * f };
    apply(state);
}

/** A view box that shows all of `full`, widened when the element is wider than the tree. */
function fitted(svg, full) {
    const aspect = svg.clientHeight / Math.max(svg.clientWidth, 1) || full.h / full.w;
    const w = Math.max(full.w, full.h / aspect);
    return { x: full.x + (full.w - w) / 2, y: full.y, w, h: full.h };
}

function apply(state) {
    const { svg, vb } = state;
    // Keep the aspect ratio of the element so zoom math stays simple.
    const aspect = svg.clientHeight / Math.max(svg.clientWidth, 1) || vb.h / vb.w;
    const cy = vb.y + vb.h / 2;
    vb.h = vb.w * aspect;
    vb.y = cy - vb.h / 2;
    svg.setAttribute("viewBox", `${vb.x} ${vb.y} ${vb.w} ${vb.h}`);
    svg.style.setProperty("--zoom", (vb.w / svg.clientWidth).toFixed(2));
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
