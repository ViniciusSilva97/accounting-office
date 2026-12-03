(() => {
    const attachment = event => event.detail.target?.matches("[data-request-attachments]");
    const show = (event, message) => {
        const status = event.detail.target.querySelector("[data-attachment-progress]");
        if (status) status.textContent = message;
    };
    const showError = event => show(event, "Não foi possível confirmar a alteração. Confira os arquivos do pedido antes de tentar novamente.");

    document.addEventListener("htmx:beforeRequest", event => {
        if (attachment(event)) show(event, event.detail.elt.dataset.attachmentProgressMessage);
    });

    document.addEventListener("htmx:beforeSwap", event => {
        if (!attachment(event) || event.detail.xhr.getResponseHeader("X-Request-Attachment") === "rendered") return;
        event.detail.shouldSwap = false;
        const responseUrl = event.detail.xhr.responseURL;
        if (responseUrl) {
            const destination = new URL(responseUrl);
            if (destination.origin === location.origin && destination.pathname !== location.pathname) {
                location.assign(destination.href);
                return;
            }
        }
        showError(event);
    });

    document.addEventListener("htmx:afterSwap", event => {
        if (!attachment(event)) return;
        const results = document.getElementById(event.detail.target.id);
        results?.querySelector("[data-attachment-feedback]")?.focus({ preventScroll: true });
    });

    for (const name of ["responseError", "sendError", "timeout"]) {
        document.addEventListener("htmx:" + name, event => {
            if (attachment(event)) showError(event);
        });
    }
})();
