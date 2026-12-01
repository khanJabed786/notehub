document.querySelectorAll(".explore-view-toggle button").forEach(button => {
    button.addEventListener("click", () => {
        const results = document.querySelector(".explore-note-results");
        if (!results) return;

        const isList = button.dataset.layout === "list";
        results.classList.toggle("list-view", isList);
        results.classList.toggle("grid-view", !isList);
        document.querySelectorAll(".explore-view-toggle button").forEach(toggle => {
            const selected = toggle === button;
            toggle.classList.toggle("active", selected);
            toggle.setAttribute("aria-pressed", selected.toString());
        });
    });
});
