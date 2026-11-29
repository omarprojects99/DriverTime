document.addEventListener("keydown", event => {
    if (event.target.id !== "order-address" ||
        !document.querySelector("#address-suggestions [role='option']")) {
        return;
    }

    if (event.key === "ArrowDown" || event.key === "ArrowUp" || event.key === "Enter") {
        event.preventDefault();
    }
});
