let map = null;
let dotNetReference = null;
let reconnectObserver = null;
let onlineHandler = null;
let offlineHandler = null;
let restaurantMarker = null;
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
    status.textContent = driver.status === 2 ? "Returning" : "On delivery";
    content.append(name, status);
    return content;
}

function driverIcon(signalState) {
    const color = signalState === 1 ? "#77818a" : "#087eae";
    return L.divIcon({
        className: "driver-map-icon",
        html: `<span style="background-color:${color}"></span>`,
        iconSize: [24, 24],
        iconAnchor: [12, 12]
    });
}

export function initializeMap(element, latitude, longitude, receiver) {
    disposeMap();
    dotNetReference = receiver;
    map = L.map(element, { zoomControl: true });

    // The public OpenStreetMap tile server is for light use; replace it before heavy production use.
    tileLayer = L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
        maxZoom: 19,
        attribution: "© OpenStreetMap contributors"
    });
    tileLayer.on("tileerror", () => {
        reportMapError("Map tiles could not be loaded. Check your internet connection and try again.");
    });
    tileLayer.addTo(map);

    restaurantMarker = L.marker([latitude, longitude])
        .bindPopup("Restaurant")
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
            marker = L.marker(position, { icon: driverIcon(driver.signalState) }).addTo(map);
            driverMarkers.set(driver.driverId, marker);
        } else {
            marker.setLatLng(position);
            marker.setIcon(driverIcon(driver.signalState));
        }

        marker.bindPopup(createPopupContent(driver));
    }

    const hasDestination = Number.isFinite(driver.orderLatitude) &&
        Number.isFinite(driver.orderLongitude);
    let destinationMarker = destinationMarkers.get(driver.driverId);
    if (hasDestination) {
        if (!destinationMarker) {
            destinationMarker = L.circleMarker(
                [driver.orderLatitude, driver.orderLongitude],
                { radius: 7, color: "#b45309", fillColor: "#f59e0b", fillOpacity: 0.9 });
            destinationMarkers.set(driver.driverId, destinationMarker);
        }

        destinationMarker.setLatLng([driver.orderLatitude, driver.orderLongitude]);
        const destinationPopup = document.createElement("span");
        destinationPopup.textContent = `Destination: ${driver.orderAddress}`;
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
    dotNetReference = null;
}
