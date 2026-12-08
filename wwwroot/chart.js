export function showEncounter(dialog, receiver) {
    dialog.addEventListener("close", () => receiver.invokeMethodAsync("CloseMystery"), { once: true });
    dialog.showModal();
}

export function connect(host) {
    const svg = host.querySelector(".chart");
    const marker = host.querySelector(".sailing-marker");
    const minimap = host.querySelector(".minimap-viewport");
    const route = host.querySelector(".chart-route");
    const cost = host.querySelector(".chart-route-cost");
    const worldWidth = Number(svg.dataset.worldWidth);
    const worldHeight = Number(svg.dataset.worldHeight);
    const visibleRatio = () => {
        const { width, height } = svg.getBoundingClientRect();
        return width && height ? height / width : .7;
    };
    let ratio = visibleRatio();
    const chartMargin = Math.min(worldWidth, worldHeight) / 18;
    const fullWidth = () => Math.max(worldWidth + chartMargin * 2, (worldHeight + chartMargin * 2) / ratio);
    const localWidth = 650;
    const regionWidth = 1120;
    const minimumWidth = 245;
    const listeners = new AbortController();
    const { signal } = listeners;
    let view;
    let drag;
    let blockClick = false;
    let previewed;

    function limitPan(start, span, worldSize) {
        return span >= worldSize + chartMargin * 2
            ? (worldSize - span) / 2
            : Math.max(-chartMargin, Math.min(worldSize + chartMargin - span, start));
    }

    function setView(x, y, width) {
        const height = width * ratio;
        view = {
            x: limitPan(x, width, worldWidth),
            y: limitPan(y, height, worldHeight),
            width,
            height
        };
        svg.setAttribute("viewBox", `${view.x} ${view.y} ${width} ${height}`);
        host.toggleAttribute("data-world-view", width >= fullWidth() * .95);
        host.toggleAttribute("data-region-view", width >= regionWidth);
        const mapLeft = Math.max(0, view.x);
        const mapTop = Math.max(0, view.y);
        minimap.setAttribute("x", mapLeft);
        minimap.setAttribute("y", mapTop);
        minimap.setAttribute("width", Math.min(worldWidth, view.x + width) - mapLeft);
        minimap.setAttribute("height", Math.min(worldHeight, view.y + height) - mapTop);
    }

    function zoom(factor, x = .5, y = .5) {
        const width = Math.max(minimumWidth, Math.min(fullWidth(), view.width * factor));
        const change = view.width - width;
        setView(view.x + change * x, view.y + change * ratio * y, width);
    }

    function getTile(id) {
        return svg.getElementById(`chart-tile-${id}`);
    }

    function tileCenter(tile) {
        return [tile.x.baseVal.value + tile.width.baseVal.value / 2,
            tile.y.baseVal.value + tile.height.baseVal.value / 2];
    }

    function focus(x, y, width = Math.min(view.width, localWidth)) {
        hideRoute();
        setView(x - width / 2, y - width * ratio / 2, width);
    }

    function centerOnShip(width) {
        const [x, y] = tileCenter(getTile(marker.dataset.position));
        focus(x, y, width);
    }

    function hideRoute() {
        if (!previewed) return;
        previewed = null;
        route.removeAttribute("points");
        cost.hidden = true;
    }

    function preview(target) {
        const tile = target.closest("rect[data-tile]");
        if (tile === previewed) return;
        if (!tile?.dataset.cost) {
            hideRoute();
            return;
        }

        const moves = Number(tile.dataset.cost);
        const points = [];
        let leg = tile;
        for (let step = 0; step <= moves; step++) {
            if (!leg) {
                hideRoute();
                return;
            }
            points.push(tileCenter(leg).join(","));
            if (step < moves) leg = getTile(leg.dataset.from);
        }
        route.setAttribute("points", points.reverse().join(" "));
        cost.value = `${moves} ${moves === 1 ? "move" : "moves"}`;
        cost.hidden = false;
        previewed = tile;
    }

    svg.addEventListener("wheel", event => {
        if (event.ctrlKey || !event.deltaY) return;
        event.preventDefault();
        hideRoute();
        const bounds = svg.getBoundingClientRect();
        const factor = Math.exp(Math.sign(event.deltaY) * .16);
        zoom(factor, (event.clientX - bounds.left) / bounds.width, (event.clientY - bounds.top) / bounds.height);
    }, { signal, passive: false });

    svg.addEventListener("pointerdown", event => {
        if (!event.isPrimary || event.button !== 0) return;
        blockClick = false;
        const bounds = svg.getBoundingClientRect();
        drag = { id: event.pointerId, x: event.clientX, y: event.clientY, view,
            scale: view.width / bounds.width, moved: false };
    }, { signal });

    svg.addEventListener("pointermove", event => {
        if (drag?.id !== event.pointerId) {
            if (event.pointerType !== "touch") preview(event.target);
            return;
        }
        const dx = event.clientX - drag.x;
        const dy = event.clientY - drag.y;
        if (!drag.moved) {
            if (Math.hypot(dx, dy) < 5) return;
            drag.moved = true;
            svg.setPointerCapture(event.pointerId);
            svg.classList.add("dragging");
            hideRoute();
        }
        setView(drag.view.x - dx * drag.scale, drag.view.y - dy * drag.scale, drag.view.width);
    }, { signal });

    function finishDrag(event) {
        if (drag?.id !== event.pointerId) return;
        blockClick = drag.moved;
        drag = null;
        svg.classList.remove("dragging");
    }

    for (const event of ["pointerup", "pointercancel", "lostpointercapture"])
        svg.addEventListener(event, finishDrag, { signal });
    svg.addEventListener("pointerleave", event => {
        if (drag && !drag.moved) finishDrag(event);
        hideRoute();
    }, { signal });

    svg.addEventListener("click", event => {
        if (blockClick && event.detail !== 0) {
            event.stopPropagation();
            blockClick = false;
        }
        hideRoute();
    }, { signal, capture: true });
    svg.addEventListener("focusin", event => preview(event.target), { signal });
    svg.addEventListener("focusout", hideRoute, { signal });
    svg.addEventListener("keydown", event => {
        if (event.target !== svg) {
            if (event.key === "Enter" || event.key === " ") hideRoute();
            return;
        }
        const step = view.width * .12;
        switch (event.key) {
            case "ArrowLeft": setView(view.x - step, view.y, view.width); break;
            case "ArrowRight": setView(view.x + step, view.y, view.width); break;
            case "ArrowUp": setView(view.x, view.y - step, view.width); break;
            case "ArrowDown": setView(view.x, view.y + step, view.width); break;
            case "+": zoom(.8); break;
            case "-": zoom(1.25); break;
            default: return;
        }
        event.preventDefault();
    }, { signal });

    host.addEventListener("click", event => {
        const action = event.target.closest("[data-camera]")?.dataset.camera;
        if (!action) return;
        hideRoute();
        switch (action) {
            case "zoom-in": zoom(.8); break;
            case "zoom-out": zoom(1.25); break;
            case "center": centerOnShip(view.width < regionWidth ? view.width : localWidth); break;
            case "world": setView(0, 0, fullWidth()); break;
        }
    }, { signal });

    centerOnShip(localWidth);
    const resize = new ResizeObserver(() => {
        const next = visibleRatio();
        if (Math.abs(next - ratio) < .002) return;
        const fitted = host.hasAttribute("data-world-view");
        const x = view.x + view.width / 2;
        const y = view.y + view.height / 2;
        ratio = next;
        if (fitted) setView(0, 0, fullWidth());
        else focus(x, y, Math.min(view.width, fullWidth()));
    });
    resize.observe(svg);
    return { focus, dispose() { resize.disconnect(); listeners.abort(); } };
}
