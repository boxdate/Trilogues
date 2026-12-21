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

        const cardRects = new Map();
        const cards = wrapEl.querySelectorAll("[data-node-id]");
        for (const card of cards) {
            const id = card.getAttribute("data-node-id");
            if (id) {
                cardRects.set(id, card.getBoundingClientRect());
            }
        }

        // Draw dimmed/default edges first, active edges last so active lines sit on top.
        const sorted = [...edges].sort((a, b) => (a.state === "active" ? 1 : 0) - (b.state === "active" ? 1 : 0));

        for (const edge of sorted) {
            const srcRect = cardRects.get(edge.source);
            const tgtRect = cardRects.get(edge.target);
            if (!srcRect || !tgtRect) {
                continue;
            }

            let x1, y1, x2, y2, d;
            const sameColumn = Math.abs(srcRect.left - tgtRect.left) < 40;

            if (sameColumn) {
                x1 = srcRect.left + srcRect.width / 2 - wrapRect.left;
                y1 = srcRect.bottom - wrapRect.top;
                x2 = tgtRect.left + tgtRect.width / 2 - wrapRect.left;
                y2 = tgtRect.top - wrapRect.top;
                const dy = Math.max(16, Math.abs(y2 - y1) * 0.45);
                d = `M ${x1} ${y1} C ${x1} ${y1 + dy}, ${x2} ${y2 - dy}, ${x2} ${y2}`;
            } else if (srcRect.right <= tgtRect.left + 8) {
                x1 = srcRect.right - wrapRect.left;
                y1 = srcRect.top + srcRect.height / 2 - wrapRect.top;
                x2 = tgtRect.left - wrapRect.left;
                y2 = tgtRect.top + tgtRect.height / 2 - wrapRect.top;
                const dx = Math.max(20, (x2 - x1) * 0.45);
                d = `M ${x1} ${y1} C ${x1 + dx} ${y1}, ${x2 - dx} ${y2}, ${x2} ${y2}`;
            } else {
                x1 = srcRect.left - wrapRect.left;
                y1 = srcRect.top + srcRect.height / 2 - wrapRect.top;
                x2 = tgtRect.right - wrapRect.left;
                y2 = tgtRect.top + tgtRect.height / 2 - wrapRect.top;
                const dx = Math.max(20, Math.abs(x1 - x2) * 0.45);
                d = `M ${x1} ${y1} C ${x1 - dx} ${y1}, ${x2 + dx} ${y2}, ${x2} ${y2}`;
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
            svgEl.appendChild(path);

            const dotClasses = ["edge-dot", `edge-dot-${edge.state || "default"}`];
            if (edge.proposed) {
                dotClasses.push("edge-dot-proposed");
            }
            if (edge.invalid) {
                dotClasses.push("edge-dot-invalid");
            }

            svgEl.appendChild(createSvgEl("circle", {
                cx: x1,
                cy: y1,
                r: 2.5,
                class: dotClasses.join(" ")
            }));
            svgEl.appendChild(createSvgEl("circle", {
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

        registerCtrlEnterHandler(element, dotNetRef, methodName) {
            if (!element || !dotNetRef) {
                return;
            }

            this.unregisterCtrlEnterHandler(element);

            const listener = (e) => {
                if (!e.isComposing && e.keyCode !== 229 && (e.ctrlKey || e.metaKey) && e.key === "Enter") {
                    e.preventDefault();
                    dotNetRef.invokeMethodAsync(methodName);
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
