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

    const player = document.querySelector(".controller.xbox.active:not(.white)");
    if (!player) return;

    let releaseTimer;
    function show(code) {
        const pressed = Object.hasOwn(names, code) ? names[code] : "";
        for (const button of player.querySelectorAll(".extra-control")) {
            button.classList.toggle("pressed", button.dataset.name === pressed);
        }
    }

    function connect() {
        const socket = new WebSocket("ws://127.0.0.1:57321/flydigi-buttons");
        socket.addEventListener("message", event => {
            clearTimeout(releaseTimer);
            show(event.data);
            releaseTimer = setTimeout(() => show(""), 1000);
        });
        socket.addEventListener("close", () => {
            clearTimeout(releaseTimer);
            show("");
            setTimeout(connect, 1500);
        });
        socket.addEventListener("error", () => socket.close());
    }

    connect();
})();
