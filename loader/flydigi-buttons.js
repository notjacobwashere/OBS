(() => {
    "use strict";

    const names = {
        "V:10": "button-extra-c",
        "V:11": "button-extra-z",
        "V:16": "button-extra-shoulder-left",
        "V:17": "button-extra-shoulder-right",
        "V:12": "button-extra-paddle-right",
        "V:13": "button-extra-paddle-left"
    };
    const directions = { left: "-100vw 0", right: "100vw 0", up: "0 -100vh", down: "0 100vh" };
    const defaults = { enabled: false, idleMs: 3000, direction: "right", slideMs: 280 };
    let settings = defaults;
    let link, socket, customButton = "", releaseTimer, idleTimer;
    let player, hidden = false, previousButtons = [], previousAxes = [], lastActivity;
    let nextHeldReport = 0;

    function selectedPlayer() {
        return document.querySelector(".controller.active");
    }

    function showExtra(code) {
        customButton = Object.hasOwn(names, code) ? names[code] : "";
        const xbox = document.querySelector(".controller.xbox.active:not(.white)");
        for (const button of xbox?.querySelectorAll(".extra-control") ?? []) {
            button.classList.toggle("pressed", button.dataset.name === customButton);
        }
    }

    function slide(value) {
        hidden = value;
        if (!player) return;
        // The viewer uses transform for centering and scaling its controller skin.
        player.style.transition = `translate ${settings.slideMs}ms ease-in-out`;
        player.style.translate = hidden ? directions[settings.direction] : "0 0";
    }

    function sampleController() {
        const selected = selectedPlayer();
        if (selected !== player) {
            if (player) player.style.removeProperty("translate");
            player = selected;
            previousButtons = [];
            previousAxes = [];
            if (hidden) slide(true);
        }
        const slot = player ? Number(player.id.slice("gamepad-".length)) : -1;
        const pad = gamepadSupport.gamepads[slot];
        const buttons = pad ? Array.from(pad.buttons, button => button.pressed || button.value > 0.18) : [];
        const axes = pad ? Array.from(pad.axes, axis => Math.abs(axis) >= 0.24 ? axis : 0) : [];
        const axisMoved = axes.some((axis, i) => axis !== 0 &&
            (Math.abs(axis - (previousAxes[i] ?? 0)) >= 0.16));
        const active = buttons.some(Boolean) || axes.some(Boolean) || Boolean(customButton);
        const action = buttons.some((pressed, i) => pressed && !previousButtons[i]) || axisMoved;
        previousButtons = buttons;
        previousAxes = axes.map((axis, i) => axisMoved || axis === 0 ? axis : previousAxes[i] ?? 0);
        const now = performance.now();
        const keepController = active && link?.connected && link.active === "controller" && now >= nextHeldReport;
        if ((action || keepController) && socket?.readyState === WebSocket.OPEN) {
            socket.send("activity");
            nextHeldReport = now + 100;
        }
        return active;
    }

    function tick() {
        let active = sampleController();
        if (link?.connected && link.active === "desktop") {
            clearTimeout(idleTimer);
            idleTimer = undefined;
            if (!hidden) slide(true);
        } else {
            if (link?.connected && link.active === "controller" && link.activity !== lastActivity) {
                lastActivity = link.activity;
                active = true;
            }
            if (active || !settings.enabled) {
                clearTimeout(idleTimer);
                idleTimer = undefined;
                if (hidden) slide(false);
            } else if (!hidden && idleTimer === undefined) {
                idleTimer = setTimeout(() => {
                    idleTimer = undefined;
                    slide(true);
                }, settings.idleMs);
            }
        }
        requestAnimationFrame(tick);
    }

    function applySettings(next) {
        const updated = {
            enabled: next.enabled === true,
            idleMs: Math.max(0, Math.min(3600000, next.idleMs ?? defaults.idleMs)),
            direction: Object.hasOwn(directions, next.direction) ? next.direction : defaults.direction,
            slideMs: Math.max(0, Math.min(10000, next.slideMs ?? defaults.slideMs))
        };
        if (JSON.stringify(updated) === JSON.stringify(settings)) return;
        settings = updated;
        clearTimeout(idleTimer);
        idleTimer = undefined;
        if (hidden) slide(true);
    }

    function connect() {
        socket = new WebSocket("ws://127.0.0.1:57321/flydigi-overlay");
        socket.addEventListener("message", event => {
            const frame = JSON.parse(event.data);
            applySettings(frame.autoHide);
            if (link?.connected && !frame.link.connected && hidden) slide(false);
            link = frame.link;
            clearTimeout(releaseTimer);
            showExtra(frame.button);
            releaseTimer = setTimeout(() => showExtra(""), 1000);
        });
        socket.addEventListener("close", () => {
            clearTimeout(releaseTimer);
            showExtra("");
            if (link?.connected && hidden) slide(false);
            link = undefined;
            setTimeout(connect, 1500);
        });
        socket.addEventListener("error", () => socket.close());
    }

    connect();
    requestAnimationFrame(tick);
})();
