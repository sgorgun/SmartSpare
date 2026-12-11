// The user's theme choice (#587, FRONTEND.md 10): "dark" or "light" in localStorage, absent while the user follows the
// system setting. Storage can be refused (private mode, a blocked site): then the choice lasts for the page only.
const key = 'smartspare.theme';

export function load() {
    try {
        return localStorage.getItem(key);
    } catch {
        return null;
    }
}

export function save(theme) {
    try {
        localStorage.setItem(key, theme);
    } catch {
        // Not stored; the toggle still works until the page is closed.
    }
}
