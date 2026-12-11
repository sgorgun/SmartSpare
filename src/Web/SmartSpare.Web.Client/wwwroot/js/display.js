// The user's text scale (#604, FRONTEND.md 11): "small", "normal" or "large" in localStorage, applied as the root
// font size through html[data-text-scale] (app.css). Every size of the layout is in rem, so it scales with it. Storage
// can be refused (private mode, a blocked site): then the choice lasts for the page only.
const key = 'smartspare.textScale';

export function load() {
    try {
        return localStorage.getItem(key);
    } catch {
        return null;
    }
}

export function apply(scale) {
    if (scale === 'normal' || !scale) {
        delete document.documentElement.dataset.textScale;
    } else {
        document.documentElement.dataset.textScale = scale;
    }
}

export function save(scale) {
    apply(scale);
    try {
        localStorage.setItem(key, scale);
    } catch {
        // Not stored; the setting still holds until the page is closed.
    }
}
