(() => {
    const status = document.querySelector("#office-requests-status");
    if (!status) return;

    const isFilter = event => event.detail.target?.id === "office-request-results";
    const showError = () => { status.textContent = "Não foi possível atualizar a lista. Tente selecionar o filtro novamente."; };

    document.addEventListener("htmx:beforeRequest", event => {
        if (isFilter(event)) status.textContent = "Atualizando solicitações…";
    });

    document.addEventListener("htmx:beforeSwap", event => {
        if (!isFilter(event) || !event.detail.xhr.responseURL) return;
        const destination = new URL(event.detail.xhr.responseURL);
        if (destination.origin === location.origin && destination.pathname === location.pathname) return;
        event.detail.shouldSwap = false;
        if (destination.origin === location.origin && destination.pathname.startsWith("/account/")) {
            location.assign(destination.href);
        } else {
            showError();
        }
    });

    document.addEventListener("htmx:afterSwap", event => {
        if (!isFilter(event)) return;
        status.textContent = "Solicitações atualizadas.";
        document.querySelector("#office-request-results a[aria-current='page']")?.focus({ preventScroll: true });
    });

    for (const name of ["responseError", "sendError", "timeout"]) {
        document.addEventListener("htmx:" + name, event => {
            if (isFilter(event)) showError();
        });
    }
})();
