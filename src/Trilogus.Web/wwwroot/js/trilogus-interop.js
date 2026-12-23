(() => {
    const keydownHandlers = new WeakMap();
    const edgeTrackers = new WeakMap();
    const SVG_NS = "http://www.w3.org/2000/svg";

    function createSvgEl(tag, attrs) {
        const el = document.createElementNS(SVG_NS, tag);
        for (const [k, v] of Object.entries(attrs)) {
            el.setAttribute(k, String(v));
        }
        return el;
    }

    function drawEdgeLines(wrapEl, svgEl, edges) {
        if (!wrapEl || !svgEl) {
            return;
        }

        const wrapRect = wrapEl.getBoundingClientRect();
        const width = Math.max(0, Math.round(wrapRect.width));
        const height = Math.max(0, Math.round(wrapRect.height));
        svgEl.setAttribute("viewBox", `0 0 ${width} ${height}`);
        svgEl.setAttribute("width", String(width));
        svgEl.setAttribute("height", String(height));

        while (svgEl.firstChild) {
            svgEl.removeChild(svgEl.firstChild);
        }

        if (!Array.isArray(edges) || edges.length === 0) {
            return;
        }

        const cardInfoMap = new Map();
        const cards = wrapEl.querySelectorAll("[data-node-id]");
        for (const card of cards) {
            const id = card.getAttribute("data-node-id");
            if (id) {
                const laneCardsEl = card.closest(".lane-cards");
                cardInfoMap.set(id, {
                    rect: card.getBoundingClientRect(),
                    laneRect: laneCardsEl ? laneCardsEl.getBoundingClientRect() : wrapRect
                });
            }
        }

        const firstLaneCards = wrapEl.querySelector(".lane-cards");
        let renderRoot = svgEl;
        if (firstLaneCards) {
            const lcRect = firstLaneCards.getBoundingClientRect();
            const clipTop = Math.max(0, lcRect.top - wrapRect.top);
            const clipHeight = Math.max(0, lcRect.bottom - lcRect.top);
            const clipId = "trilogus-edge-clip";

            const defs = createSvgEl("defs", {});
            const clipPath = createSvgEl("clipPath", { id: clipId });
            clipPath.appendChild(createSvgEl("rect", {
                x: 0,
                y: clipTop,
                width,
                height: clipHeight
            }));
            defs.appendChild(clipPath);
            svgEl.appendChild(defs);

            renderRoot = createSvgEl("g", { "clip-path": `url(#${clipId})` });
            svgEl.appendChild(renderRoot);
        }

        // Draw dimmed/default edges first, active edges last so active lines sit on top.
        const sorted = [...edges].sort((a, b) => (a.state === "active" ? 1 : 0) - (b.state === "active" ? 1 : 0));

        for (const edge of sorted) {
            const srcInfo = cardInfoMap.get(edge.source);
            const tgtInfo = cardInfoMap.get(edge.target);
            if (!srcInfo || !tgtInfo) {
                continue;
            }

            const srcRect = srcInfo.rect;
            const tgtRect = tgtInfo.rect;
            const srcLane = srcInfo.laneRect;
            const tgtLane = tgtInfo.laneRect;

            if (srcRect.bottom <= srcLane.top || srcRect.top >= srcLane.bottom
                || tgtRect.bottom <= tgtLane.top || tgtRect.top >= tgtLane.bottom) {
                continue;
            }

            let x1, y1, x2, y2, absY1, absY2, d;
            const sameColumn = Math.abs(srcRect.left - tgtRect.left) < 40;

            if (sameColumn) {
                x1 = srcRect.left + srcRect.width / 2 - wrapRect.left;
                absY1 = srcRect.bottom;
                y1 = absY1 - wrapRect.top;
                x2 = tgtRect.left + tgtRect.width / 2 - wrapRect.left;
                absY2 = tgtRect.top;
                y2 = absY2 - wrapRect.top;
                const dy = Math.max(16, Math.abs(y2 - y1) * 0.45);
                d = `M ${x1} ${y1} C ${x1} ${y1 + dy}, ${x2} ${y2 - dy}, ${x2} ${y2}`;
            } else if (srcRect.right <= tgtRect.left + 8) {
                x1 = srcRect.right - wrapRect.left;
                absY1 = srcRect.top + srcRect.height / 2;
                y1 = absY1 - wrapRect.top;
                x2 = tgtRect.left - wrapRect.left;
                absY2 = tgtRect.top + tgtRect.height / 2;
                y2 = absY2 - wrapRect.top;
                const dx = Math.max(20, (x2 - x1) * 0.45);
                d = `M ${x1} ${y1} C ${x1 + dx} ${y1}, ${x2 - dx} ${y2}, ${x2} ${y2}`;
            } else {
                x1 = srcRect.left - wrapRect.left;
                absY1 = srcRect.top + srcRect.height / 2;
                y1 = absY1 - wrapRect.top;
                x2 = tgtRect.right - wrapRect.left;
                absY2 = tgtRect.top + tgtRect.height / 2;
                y2 = absY2 - wrapRect.top;
                const dx = Math.max(20, Math.abs(x1 - x2) * 0.45);
                d = `M ${x1} ${y1} C ${x1 - dx} ${y1}, ${x2 + dx} ${y2}, ${x2} ${y2}`;
            }

            if (absY1 < srcLane.top || absY1 > srcLane.bottom
                || absY2 < tgtLane.top || absY2 > tgtLane.bottom) {
                continue;
            }

            const classes = ["edge-path", `edge-${edge.state || "default"}`];
            if (edge.proposed) {
                classes.push("edge-proposed");
            }
            if (edge.invalid) {
                classes.push("edge-invalid");
            }

            const path = createSvgEl("path", {
                d,
                class: classes.join(" ")
            });
            renderRoot.appendChild(path);

            const dotClasses = ["edge-dot", `edge-dot-${edge.state || "default"}`];
            if (edge.proposed) {
                dotClasses.push("edge-dot-proposed");
            }
            if (edge.invalid) {
                dotClasses.push("edge-dot-invalid");
            }

            renderRoot.appendChild(createSvgEl("circle", {
                cx: x1,
                cy: y1,
                r: 2.5,
                class: dotClasses.join(" ")
            }));
            renderRoot.appendChild(createSvgEl("circle", {
                cx: x2,
                cy: y2,
                r: 2.5,
                class: dotClasses.join(" ")
            }));
        }
    }

    window.trilogusInterop = {
        loadStorage(key) {
            try {
                return window.localStorage.getItem(key);
            } catch {
                return null;
            }
        },

        saveStorage(key, value) {
            try {
                window.localStorage.setItem(key, value);
            } catch {
                // Ignore storage quota or private browsing errors.
            }
        },

        scrollToBottom(element) {
            if (!element) {
                return;
            }
            element.scrollTop = element.scrollHeight;
        },

        confirmAction(message) {
            return window.confirm(message);
        },

        async copyToClipboard(text) {
            const value = typeof text === "string" ? text : "";
            if (navigator.clipboard && typeof navigator.clipboard.writeText === "function") {
                try {
                    await navigator.clipboard.writeText(value);
                    return true;
                } catch {
                    // Fallback below.
                }
            }

            try {
                const ta = document.createElement("textarea");
                ta.value = value;
                ta.setAttribute("readonly", "");
                ta.style.position = "fixed";
                ta.style.top = "-9999px";
                document.body.appendChild(ta);
                ta.select();
                const ok = document.execCommand("copy");
                document.body.removeChild(ta);
                return Boolean(ok);
            } catch {
                return false;
            }
        },

        downloadTextFile(filename, content, mimeType) {
            const blob = new Blob([content ?? ""], {
                type: mimeType || "application/json;charset=utf-8"
            });
            const url = URL.createObjectURL(blob);
            try {
                const link = document.createElement("a");
                link.href = url;
                link.download = filename || "export.v2.json";
                document.body.appendChild(link);
                link.click();
                document.body.removeChild(link);
            } finally {
                URL.revokeObjectURL(url);
            }
        },

        registerCtrlEnterHandler(element, dotNetRef, methodName, slashKeyMethodName) {
            if (!element || !dotNetRef) {
                return;
            }

            this.unregisterCtrlEnterHandler(element);

            const listener = (e) => {
                if (e.isComposing || e.keyCode === 229) {
                    return;
                }

                if ((e.ctrlKey || e.metaKey) && e.key === "Enter") {
                    e.preventDefault();
                    dotNetRef.invokeMethodAsync(methodName);
                    return;
                }

                if (slashKeyMethodName && element.dataset.slashOpen === "true") {
                    if (e.key === "ArrowDown" || e.key === "ArrowUp" || e.key === "Tab" || e.key === "Escape"
                        || (e.key === "Enter" && !e.shiftKey && !e.ctrlKey && !e.metaKey)) {
                        e.preventDefault();
                        dotNetRef.invokeMethodAsync(slashKeyMethodName, e.key);
                    }
                }
            };

            element.addEventListener("keydown", listener);
            keydownHandlers.set(element, listener);
        },

        unregisterCtrlEnterHandler(element) {
            if (!element) {
                return;
            }

            const existing = keydownHandlers.get(element);
            if (existing) {
                element.removeEventListener("keydown", existing);
                keydownHandlers.delete(element);
            }
        },

        updateEdgeLines(wrapEl, svgEl, edges) {
            if (!wrapEl || !svgEl) {
                return;
            }

            let tracker = edgeTrackers.get(wrapEl);
            if (!tracker) {
                let rafId = 0;
                const scheduleRedraw = () => {
                    if (rafId) {
                        return;
                    }
                    rafId = window.requestAnimationFrame(() => {
                        rafId = 0;
                        const current = edgeTrackers.get(wrapEl);
                        if (current) {
                            drawEdgeLines(wrapEl, current.svgEl, current.edges);
                        }
                    });
                };

                const onScroll = () => scheduleRedraw();
                wrapEl.addEventListener("scroll", onScroll, true);

                let resizeObserver = null;
                if (typeof ResizeObserver !== "undefined") {
                    resizeObserver = new ResizeObserver(scheduleRedraw);
                    resizeObserver.observe(wrapEl);
                } else {
                    window.addEventListener("resize", scheduleRedraw);
                }

                tracker = {
                    svgEl,
                    edges: [],
                    cleanup() {
                        if (rafId) {
                            window.cancelAnimationFrame(rafId);
                        }
                        wrapEl.removeEventListener("scroll", onScroll, true);
                        if (resizeObserver) {
                            resizeObserver.disconnect();
                        } else {
                            window.removeEventListener("resize", scheduleRedraw);
                        }
                    }
                };
                edgeTrackers.set(wrapEl, tracker);
            }

            tracker.svgEl = svgEl;
            tracker.edges = Array.isArray(edges) ? edges : [];
            drawEdgeLines(wrapEl, svgEl, tracker.edges);
        },

        disposeEdgeLines(wrapEl) {
            if (!wrapEl) {
                return;
            }

            const tracker = edgeTrackers.get(wrapEl);
            if (tracker) {
                tracker.cleanup();
                edgeTrackers.delete(wrapEl);
            }
        }
    };
})();
