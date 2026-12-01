let map = null;
let dotNetReference = null;
let reconnectObserver = null;
let onlineHandler = null;
let offlineHandler = null;
let restaurantMarker = null;
let mapLabels = null;
let tileLayer = null;
let resizeObserver = null;
const driverMarkers = new Map();
const destinationMarkers = new Map();

function sendConnectionState(connected) {
    dotNetReference?.invokeMethodAsync("ConnectionStateChangedAsync", connected)
        .catch(error => console.error("Could not report map connection state.", error));
}

function reportMapError(message) {
    dotNetReference?.invokeMethodAsync("MapErrorChangedAsync", message)
        .catch(error => console.error("Could not report a live map error.", error));
}

function invalidateMapSize() {
    if (!map) {
        return;
    }

    map.invalidateSize({ pan: false });
    requestAnimationFrame(() => map?.invalidateSize({ pan: false }));
}

function reconnectModalIsVisible() {
    const modal = document.getElementById("components-reconnect-modal");
    return modal?.classList.contains("components-reconnect-show") ?? false;
}

function observeReconnectState() {
    const modal = document.getElementById("components-reconnect-modal");
    if (!modal) {
        return;
    }

    reconnectObserver = new MutationObserver(() => {
        sendConnectionState(!reconnectModalIsVisible() && navigator.onLine);
    });
    reconnectObserver.observe(modal, { attributes: true, attributeFilter: ["class"] });
}

function createPopupContent(driver) {
    const content = document.createElement("div");
    const name = document.createElement("strong");
    name.textContent = driver.driverName;
    const status = document.createElement("div");
    status.textContent = driver.status === 2 ? mapLabels.returning : mapLabels.onDelivery;
    content.append(name, status);
    return content;
}

function driverIcon(driver) {
    const noSignal = driver.signalState === 1;
    const returning = driver.status === 2;
    const tone = noSignal ? "no-signal" : returning ? "returning" : "live";
    const initials = String(driver.driverName || "?")
        .trim()
        .split(/\s+/)
        .slice(0, 2)
        .map(part => part.charAt(0))
        .join("")
        .toUpperCase();
    const label = document.createElement("span");
    label.className = "driver-marker-label";
    label.textContent = initials;
    return L.divIcon({
        className: `driver-map-icon driver-map-icon-${tone}`,
        html: label,
        iconSize: [42, 42],
        iconAnchor: [21, 21]
    });
}

function restaurantIcon() {
    return L.divIcon({
        className: "restaurant-map-icon",
        html: '<span><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 10h18l-2-7H5l-2 7Zm2 0v11h14V10M9 21v-6h6v6M3 10a3 3 0 0 0 6 0 3 3 0 0 0 6 0 3 3 0 0 0 6 0"/></svg></span>',
        iconSize: [42, 42],
        iconAnchor: [21, 21]
    });
}

function destinationIcon() {
    return L.divIcon({
        className: "destination-map-icon",
        html: '<span><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 21V4m0 1c5-4 9 4 14 0v10c-5 4-9-4-14 0"/></svg></span>',
        iconSize: [30, 30],
        iconAnchor: [15, 25]
    });
}

export function initializeMap(element, latitude, longitude, receiver, labels) {
    disposeMap();
    dotNetReference = receiver;
    mapLabels = labels;
    map = L.map(element, { zoomControl: true });

    // The public OpenStreetMap tile server is for light use; replace it before heavy production use.
    tileLayer = L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
        maxZoom: 19,
        attribution: "© OpenStreetMap contributors"
    });
    tileLayer.on("tileerror", () => {
        reportMapError(mapLabels.tileLoadError);
    });
    tileLayer.addTo(map);

    restaurantMarker = L.marker([latitude, longitude], { icon: restaurantIcon() })
        .bindPopup(mapLabels.restaurant)
        .addTo(map);
    map.setView([latitude, longitude], 14);
    invalidateMapSize();
    resizeObserver = new ResizeObserver(invalidateMapSize);
    resizeObserver.observe(element);

    onlineHandler = () => sendConnectionState(!reconnectModalIsVisible());
    offlineHandler = () => sendConnectionState(false);
    window.addEventListener("online", onlineHandler);
    window.addEventListener("offline", offlineHandler);
    observeReconnectState();
    sendConnectionState(navigator.onLine && !reconnectModalIsVisible());
}

export function updateDriver(driver) {
    if (!map) {
        return;
    }

    const hasLocation = Number.isFinite(driver.latitude) && Number.isFinite(driver.longitude);
    let marker = driverMarkers.get(driver.driverId);
    if (!hasLocation) {
        if (marker) {
            map.removeLayer(marker);
            driverMarkers.delete(driver.driverId);
        }
    } else {
        const position = [driver.latitude, driver.longitude];
        if (!marker) {
            marker = L.marker(position, { icon: driverIcon(driver) }).addTo(map);
            driverMarkers.set(driver.driverId, marker);
        } else {
            marker.setLatLng(position);
            marker.setIcon(driverIcon(driver));
        }

        marker.bindPopup(createPopupContent(driver));
    }

    const hasDestination = Number.isFinite(driver.orderLatitude) &&
        Number.isFinite(driver.orderLongitude);
    let destinationMarker = destinationMarkers.get(driver.driverId);
    if (hasDestination) {
        if (!destinationMarker) {
            destinationMarker = L.marker(
                [driver.orderLatitude, driver.orderLongitude],
                { icon: destinationIcon() });
            destinationMarkers.set(driver.driverId, destinationMarker);
        }

        destinationMarker.setLatLng([driver.orderLatitude, driver.orderLongitude]);
        const destinationPopup = document.createElement("span");
        destinationPopup.textContent = `${mapLabels.destination}: ${driver.orderAddress}`;
        destinationMarker.bindPopup(destinationPopup);
        if (!map.hasLayer(destinationMarker)) {
            destinationMarker.addTo(map);
        }
    } else if (destinationMarker) {
        map.removeLayer(destinationMarker);
        destinationMarkers.delete(driver.driverId);
    }

    invalidateMapSize();
}

export function fitInitialBounds() {
    if (!map || !restaurantMarker) {
        return;
    }

    const markers = [restaurantMarker, ...driverMarkers.values(), ...destinationMarkers.values()];
    if (markers.length > 1) {
        map.fitBounds(L.featureGroup(markers).getBounds().pad(0.15), { maxZoom: 15 });
    }
    invalidateMapSize();
}

export function focusDriver(driverId) {
    const marker = driverMarkers.get(driverId);
    if (marker && map) {
        map.panTo(marker.getLatLng());
        marker.openPopup();
    }
}

export function removeDriver(driverId) {
    const marker = driverMarkers.get(driverId);
    if (marker && map) {
        map.removeLayer(marker);
        driverMarkers.delete(driverId);
    }

    const destinationMarker = destinationMarkers.get(driverId);
    if (destinationMarker && map) {
        map.removeLayer(destinationMarker);
        destinationMarkers.delete(driverId);
    }
}

export function disposeMap() {
    reconnectObserver?.disconnect();
    reconnectObserver = null;
    resizeObserver?.disconnect();
    resizeObserver = null;
    if (onlineHandler) {
        window.removeEventListener("online", onlineHandler);
        onlineHandler = null;
    }
    if (offlineHandler) {
        window.removeEventListener("offline", offlineHandler);
        offlineHandler = null;
    }

    if (map) {
        map.remove();
        map = null;
    }

    tileLayer = null;
    driverMarkers.clear();
    destinationMarkers.clear();
    restaurantMarker = null;
    mapLabels = null;
    dotNetReference = null;
}
