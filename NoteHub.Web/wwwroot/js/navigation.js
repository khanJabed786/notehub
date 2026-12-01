const menuButton = document.querySelector(".menu-button");
const navigationLinks = document.querySelector("#primary-navigation-links");
const profileButton = document.querySelector(".nav-profile");
const profileMenu = document.querySelector("#visitor-profile-menu");

function setExpanded(button, expanded) {
    button?.setAttribute("aria-expanded", expanded.toString());
}

menuButton?.addEventListener("click", () => {
    const expanded = menuButton.getAttribute("aria-expanded") !== "true";
    navigationLinks?.classList.toggle("open", expanded);
    setExpanded(menuButton, expanded);
});

profileButton?.addEventListener("click", () => {
    const expanded = profileButton.getAttribute("aria-expanded") !== "true";
    if (profileMenu) {
        profileMenu.hidden = !expanded;
    }
    setExpanded(profileButton, expanded);
});

document.addEventListener("click", event => {
    const target = event.target;
    if (!(target instanceof Element)) {
        return;
    }

    if (navigationLinks?.classList.contains("open") &&
        !target.closest(".nav-links") &&
        !target.closest(".menu-button")) {
        navigationLinks.classList.remove("open");
        setExpanded(menuButton, false);
    }

    if (profileMenu && !profileMenu.hidden &&
        !target.closest(".nav-profile-container")) {
        profileMenu.hidden = true;
        setExpanded(profileButton, false);
    }
});

document.addEventListener("keydown", event => {
    if (event.key !== "Escape") {
        return;
    }

    navigationLinks?.classList.remove("open");
    profileMenu?.setAttribute("hidden", "");
    setExpanded(menuButton, false);
    setExpanded(profileButton, false);
});
