(() => {
    const body = document.body;
    let unlockTimer;

    const lockReader = () => {
        body.classList.add("reader-screen-locked");
        window.clearTimeout(unlockTimer);
    };

    const unlockReader = () => {
        window.clearTimeout(unlockTimer);
        unlockTimer = window.setTimeout(() => {
            if (document.visibilityState === "visible" && document.hasFocus()) {
                body.classList.remove("reader-screen-locked");
            }
        }, 150);
    };

    document.addEventListener("visibilitychange", () => {
        if (document.visibilityState === "hidden") {
            lockReader();
        } else {
            unlockReader();
        }
    });

    window.addEventListener("blur", lockReader);
    window.addEventListener("focus", unlockReader);

    document.addEventListener("keydown", event => {
        if (event.key === "PrintScreen") {
            lockReader();
            unlockTimer = window.setTimeout(unlockReader, 1200);
        }
    }, true);

    window.addEventListener("beforeprint", lockReader);
    window.addEventListener("afterprint", unlockReader);
})();
