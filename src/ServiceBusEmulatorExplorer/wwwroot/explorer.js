// Browser-only helpers for the explorer: settings in local storage and the clipboard. Every function fails soft.

const prefix = "explorer.";

export function read(name) {
    try {
        return localStorage.getItem(prefix + name);
    } catch {
        return null;
    }
}

export function write(name, value) {
    try {
        localStorage.setItem(prefix + name, value);
        return true;
    } catch {
        return false;
    }
}

// The browser's IANA zone name and its offset from UTC right now, in minutes east of UTC.
export function timeZone() {
    let name = null;
    try {
        name = Intl.DateTimeFormat().resolvedOptions().timeZone ?? null;
    } catch {
    }
    return {name, offsetMinutes: -new Date().getTimezoneOffset()};
}

// Puts text on the clipboard; false when the browser refuses (it needs localhost or HTTPS).
export async function copyText(text) {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        return false;
    }
}

function remInPixels() {
    return parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
}

// The window's width in rem.
export function viewportRem() {
    try {
        return window.innerWidth / remInPixels();
    } catch {
        return null;
    }
}

// An open Fluent dropdown list is a popover placed beside its field; when the layout moves it would stay behind.
function closeOpenDropdowns() {
    for (const listbox of document.querySelectorAll("fluent-dropdown fluent-listbox")) {
        if (listbox.matches(":popover-open")) {
            listbox.hidePopover();
        }
    }
}

let closingDropdownsOnResize = false;

export function closeDropdownsOnResize() {
    try {
        if (!closingDropdownsOnResize) {
            window.addEventListener("resize", closeOpenDropdowns);
            closingDropdownsOnResize = true;
        }
        return true;
    } catch {
        return false;
    }
}

// Keys whose own action in the browser must be stopped, which a component cannot do for one key only.
function handleKey(event) {
    const target = event.target;
    if (!(target instanceof HTMLElement) || event.ctrlKey || event.altKey || event.metaKey) {
        return;
    }

    // The grid opens a focused message row on Enter by itself. Space does the same, as a click on the focused cell,
    // and does not scroll the page. A checkbox in the row keeps its own Space. A held key opens the row once.
    if (event.key === " " && target.tagName !== "INPUT" && target.closest(".message-row")) {
        event.preventDefault();
        if (!event.repeat) {
            target.click();
        }

        return;
    }

    // On the tabs of the message panel the arrow keys, Home and End choose a tab and do not scroll the page.
    const tabList = target.matches("[role=tab]") ? target.closest(".detail-tabs") : null;
    if (tabList) {
        const tabs = [...tabList.querySelectorAll("[role=tab]")];
        const at = tabs.indexOf(target);
        const chosen = {
            ArrowRight: (at + 1) % tabs.length,
            ArrowLeft: (at - 1 + tabs.length) % tabs.length,
            Home: 0,
            End: tabs.length - 1
        }[event.key];
        if (chosen !== undefined) {
            event.preventDefault();
            tabs[chosen].focus();
            tabs[chosen].click();
        }
    }
}

let listeningForKeys = false;

export function listenForKeys() {
    try {
        if (!listeningForKeys) {
            document.addEventListener("keydown", handleKey);
            listeningForKeys = true;
        }
        return true;
    } catch {
        return false;
    }
}

// Dragging the handle moves the left edge of its panel, which sits on the right of the window. The stylesheet keeps
// the width inside its limits while dragging; the final width, in rem, goes to the component's ResizedAsync.
export function trackResize(handle, component) {
    try {
        const panel = handle.parentElement;
        handle.addEventListener("pointerdown", down => {
            if (down.button !== 0) {
                return;
            }
            down.preventDefault();
            closeOpenDropdowns();
            handle.setPointerCapture(down.pointerId);
            panel.classList.add("resizing");
            const move = event => {
                panel.style.setProperty("--send-panel-width", `${window.innerWidth - event.clientX}px`);
            };
            const up = () => {
                handle.removeEventListener("pointermove", move);
                handle.removeEventListener("pointerup", up);
                handle.removeEventListener("pointercancel", up);
                panel.classList.remove("resizing");
                const rem = panel.getBoundingClientRect().width / remInPixels();
                component.invokeMethodAsync("ResizedAsync", rem).catch(() => {
                });
            };
            handle.addEventListener("pointermove", move);
            handle.addEventListener("pointerup", up);
            handle.addEventListener("pointercancel", up);
        });
        return true;
    } catch {
        return false;
    }
}
