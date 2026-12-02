// Browser-only helpers for the explorer: settings in local storage. Every function fails soft.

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
