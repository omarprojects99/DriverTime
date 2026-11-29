let watchId = null;
let dotNetReference = null;
let lastSentAt = 0;
let lastErrorCode = null;
let disconnectObserver = null;

const minimumSendIntervalMs = 10_000;

function stopLifecycleObservers() {
    window.removeEventListener("pagehide", stopWatch);
    window.removeEventListener("beforeunload", stopWatch);
    disconnectObserver?.disconnect();
    disconnectObserver = null;
}

function reportError(code) {
    if (dotNetReference) {
        dotNetReference.invokeMethodAsync("ReceiveErrorAsync", code).catch(() => stopWatch());
    }
}

function handleCircuitDisconnect() {
    stopWatch();
}

function isReconnectVisible(element) {
    return element instanceof Element &&
        element.id === "components-reconnect-modal" &&
        element.classList.contains("components-reconnect-show");
}

function observeCircuitState() {
    if (isReconnectVisible(document.getElementById("components-reconnect-modal"))) {
        handleCircuitDisconnect();
        return false;
    }

    disconnectObserver = new MutationObserver(records => {
        if (records.some(record =>
            isReconnectVisible(record.target) ||
            Array.from(record.addedNodes).some(node =>
                isReconnectVisible(node) ||
                (node instanceof Element &&
                    isReconnectVisible(node.querySelector("#components-reconnect-modal")))))) {
            handleCircuitDisconnect();
        }
    });

    disconnectObserver.observe(document.documentElement, {
        attributes: true,
        attributeFilter: ["class"],
        childList: true,
        subtree: true
    });
    return true;
}

export function startWatch(receiver) {
    stopWatch();
    dotNetReference = receiver;

    if (!navigator.geolocation) {
        reportError("unsupported");
        return false;
    }

    window.addEventListener("pagehide", stopWatch);
    window.addEventListener("beforeunload", stopWatch);
    if (!observeCircuitState()) {
        reportError("circuitDisconnected");
        return false;
    }

    try {
        watchId = navigator.geolocation.watchPosition(
            position => {
                const now = Date.now();
                if (now - lastSentAt < minimumSendIntervalMs) {
                    return;
                }

                lastSentAt = now;
                lastErrorCode = null;
                receiver.invokeMethodAsync(
                    "ReceivePositionAsync",
                    position.coords.latitude,
                    position.coords.longitude,
                    position.timestamp).catch(() => stopWatch());
            },
            error => {
                const code = error.code === 1
                    ? "permissionDenied"
                    : error.code === 3
                        ? "timeout"
                        : "positionUnavailable";
                if (code !== lastErrorCode) {
                    lastErrorCode = code;
                    reportError(code);
                }
                if (error.code === 1) {
                    stopWatch();
                }
            },
            {
                enableHighAccuracy: true,
                maximumAge: 0,
                timeout: 15_000
            });
        return true;
    } catch {
        reportError("positionUnavailable");
        return false;
    }
}

export function stopAndSubmit(form) {
    stopWatch();
    form.submit();
}

export function stopWatch() {
    if (watchId !== null && navigator.geolocation) {
        navigator.geolocation.clearWatch(watchId);
    }

    watchId = null;
    dotNetReference = null;
    lastSentAt = 0;
    lastErrorCode = null;
    stopLifecycleObservers();
}
