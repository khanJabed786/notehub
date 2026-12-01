document.querySelectorAll("form[data-delete-confirm]").forEach((form) => {
    form.addEventListener("submit", (event) => {
        const message = form.getAttribute("data-delete-confirm") || "Delete this note permanently?";
        if (!window.confirm(message)) {
            event.preventDefault();
        }
    });
});
