(function () {
    const storageKey = "drivertime-theme";

    function normalize(value) {
        return value === "light" || value === "dark" ? value : "system";
    }

    function apply(value) {
        const theme = normalize(value);
        if (theme === "system") {
            document.documentElement.removeAttribute("data-theme");
        } else {
            document.documentElement.setAttribute("data-theme", theme);
        }

        try {
            localStorage.setItem(storageKey, theme);
        } catch {
        }

        return theme;
    }

    let initialTheme = "system";
    try {
        initialTheme = normalize(localStorage.getItem(storageKey));
    } catch {
    }

    if (initialTheme !== "system") {
        document.documentElement.setAttribute("data-theme", initialTheme);
    }

    window.driverTimeTheme = {
        get: () => initialTheme,
        set: value => {
            initialTheme = apply(value);
        }
    };
})();
