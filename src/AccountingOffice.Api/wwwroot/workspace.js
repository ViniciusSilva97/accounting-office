(() => {
    const menu = document.querySelector("#workspace-menu");
    const navigation = document.querySelector("#workspace-navigation");
    if (menu && navigation) {
        const compact = window.matchMedia("(max-width: 860px)");

        function setMenu(open) {
            navigation.hidden = compact.matches && !open;
            menu.hidden = !compact.matches;
            menu.setAttribute("aria-expanded", String(!navigation.hidden));
        }

        function syncMenu() {
            if (compact.matches && navigation.contains(document.activeElement)) {
                menu.hidden = false;
                menu.focus();
            }
            setMenu(false);
        }

        menu.addEventListener("click", () => setMenu(navigation.hidden));
        navigation.addEventListener("keydown", event => {
            if (event.key === "Escape" && compact.matches) {
                setMenu(false);
                menu.focus();
            }
        });
        compact.addEventListener("change", syncMenu);
        syncMenu();
    }

    // Keep links to existing conversations usable after moving the inbox to query-based navigation.
    const legacy = location.hash.match(/^#conversation-([\da-f-]{36})$/i);
    if (legacy && document.querySelector("[data-portal-inbox]") && !location.search) {
        const link = document.getElementById(`conversation-link-${legacy[1].toLowerCase()}`);
        if (link) location.replace(link.href);
    }
    const thread = document.querySelector(".inbox-thread");
    if (thread) thread.scrollTop = thread.scrollHeight;
})();
