// The panels a list row opens (edit, new, history, a confirmation; #662). They open above or below the list, often out of
// view: opening moves the focus to the panel's heading and scrolls to it, closing returns the focus to the button that
// opened it. Everything jumps without animation, so there is nothing to switch off for prefers-reduced-motion.
const returnWatchMs = 4000;
const origins = new Map();

// The control the person used last. Not document.activeElement: Safari does not focus a button on a click or a tap.
let lastControl = null;
document.addEventListener('click', (e) => { lastControl = e.target.closest?.('button, a[href]') ?? lastControl; }, true);

const visible = (box) => box.top >= 64 && box.bottom <= window.innerHeight;

export function open(key, heading) {
    if (!heading) {
        return;
    }

    origins.set(key, lastControl && { control: lastControl, id: lastControl.id, path: location.pathname });
    heading.focus({ preventScroll: true });
    if (!visible((heading.parentElement ?? heading).getBoundingClientRect())) {
        heading.scrollIntoView({ block: 'start', behavior: 'instant' });
    }
}

export function close(key) {
    const origin = origins.get(key);
    origins.delete(key);
    if (!origin) {
        return;
    }

    // After a save the list loads again and may replace the row, so the button is found by its id and followed for a
    // moment; as soon as the person focuses something else, the page leaves the focus alone.
    const until = performance.now() + returnWatchMs;
    let returned = null;
    const step = () => {
        const active = document.activeElement;
        if (location.pathname !== origin.path || (active && active !== document.body && active !== returned)) {
            return;
        }

        const control = origin.id ? document.getElementById(origin.id) : origin.control;
        if (control?.isConnected && control !== active) {
            control.focus({ preventScroll: true });
            if (!visible(control.getBoundingClientRect())) {
                control.scrollIntoView({ block: 'center', behavior: 'instant' });
            }

            returned = control;
        }

        if (performance.now() < until) {
            setTimeout(step, 100);
        }
    };
    setTimeout(step, 50);
}
