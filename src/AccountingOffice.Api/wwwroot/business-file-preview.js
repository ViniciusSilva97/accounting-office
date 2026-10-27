(() => {
    const printAction = document.querySelector("[data-print-preview]");

    if (!printAction) {
        return;
    }

    printAction.addEventListener("click", () => window.print());
})();
