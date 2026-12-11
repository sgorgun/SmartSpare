// Device detection (#604, FRONTEND.md 11): what the browser reports about the screen, read with matchMedia and
// devicePixelRatio, and sent to DeviceService whenever it changes (a turn, a resize, a move to another screen). The
// service decides the form factor and writes it back onto <html> as data attributes (mark), which app.css uses.
let stopListening = null;

function read() {
    return {
        width: window.innerWidth,
        height: window.innerHeight,
        pixelRatio: window.devicePixelRatio || 1,
        portrait: window.matchMedia('(orientation: portrait)').matches,
        coarse: window.matchMedia('(pointer: coarse)').matches,
    };
}

export function start(service) {
    stop();
    let timer = 0;
    const notify = () => {
        clearTimeout(timer);
        timer = setTimeout(() => service.invokeMethodAsync('OnDeviceChanged', read()), 100);
    };
    const queries = ['(orientation: portrait)', '(pointer: coarse)', `(resolution: ${window.devicePixelRatio || 1}dppx)`]
        .map((q) => window.matchMedia(q));
    queries.forEach((q) => q.addEventListener('change', notify));
    window.addEventListener('resize', notify);
    stopListening = () => {
        clearTimeout(timer);
        queries.forEach((q) => q.removeEventListener('change', notify));
        window.removeEventListener('resize', notify);
    };
    return read();
}

export function stop() {
    if (stopListening) {
        stopListening();
        stopListening = null;
    }
}

export function mark(attributes) {
    for (const [name, value] of Object.entries(attributes)) {
        document.documentElement.dataset[name] = value;
    }
}
