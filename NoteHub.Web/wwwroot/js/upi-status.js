(() => {
    const section = document.querySelector("[data-status-url]");
    const message = document.getElementById("upi-status-message");
    const copyButton = document.getElementById("copy-upi-tracking-link");
    if (!section || !message) return;

    const statusUrl = section.dataset.statusUrl;
    const downloadUrl = section.dataset.downloadUrl;
    copyButton?.addEventListener("click", async () => {
        try {
            await navigator.clipboard.writeText(new URL(copyButton.dataset.url, location.origin).href);
            copyButton.textContent = "Tracking link copied";
        } catch {
            copyButton.textContent = "Copy failed — use the link shown above";
        }
    });
    let attempts = 0;
    const maxAttempts = 180;

    const checkStatus = async () => {
        attempts += 1;
        try {
            const response = await fetch(statusUrl, {
                cache: "no-store",
                credentials: "same-origin",
                headers: { Accept: "application/json" }
            });
            if (!response.ok) throw new Error(`Status check failed with HTTP ${response.status}`);
            const status = await response.json();
            if (status.paid) {
                message.textContent = "Payment approved. Opening your download...";
                window.location.assign(downloadUrl);
                return;
            }
            if (status.rejected) {
                message.textContent = "This payment was not approved. Contact NoteHub support if you believe this is incorrect.";
                return;
            }
        } catch {
            message.textContent = "Automatic checking is temporarily unavailable. Use the button above to check again.";
        }

        if (attempts < maxAttempts) {
            window.setTimeout(checkStatus, 10000);
        } else {
            message.textContent = "Still awaiting approval. Use the button above to check again later.";
        }
    };

    window.setTimeout(checkStatus, 10000);
})();
