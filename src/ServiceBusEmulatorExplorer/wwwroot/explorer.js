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
