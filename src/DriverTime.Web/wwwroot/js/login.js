document.addEventListener("click", event => {
    const toggle = event.target.closest("[data-password-toggle]");
    if (!toggle) {
        return;
    }

    const input = document.getElementById(toggle.getAttribute("aria-controls"));
    if (!input) {
        return;
    }

    const showing = input.type === "password";
    input.type = showing ? "text" : "password";
    toggle.setAttribute("aria-pressed", String(showing));
    toggle.textContent = showing
        ? toggle.dataset.hideLabel
        : toggle.dataset.showLabel;
});

document.addEventListener("submit", event => {
    const form = event.target.closest(".login-form");
    if (!form) {
        return;
    }

    const button = form.querySelector("[data-login-submit]");
    if (button) {
        button.disabled = true;
        button.textContent = button.dataset.loadingText;
        button.setAttribute("aria-busy", "true");
    }
});
