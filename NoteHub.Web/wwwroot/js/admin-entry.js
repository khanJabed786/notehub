const adminEntry = document.querySelector(".admin-entry-trigger");

if (adminEntry) {
    let clickCount = 0;
    let lastClickAt = 0;
    const resetAfterMs = 2500;

    adminEntry.addEventListener("click", event => {
        event.preventDefault();

        const now = Date.now();
        if (now - lastClickAt > resetAfterMs) {
            clickCount = 0;
        }

        lastClickAt = now;
        clickCount += 1;

        if (clickCount === 10) {
            window.location.assign("/Admin/Login");
        }
    });
}
