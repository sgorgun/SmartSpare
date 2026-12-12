// The adaptive checks of one screen (Adaptive UI criterion, #604), run in the page by AdaptiveUiTest. Returns every
// violation found, so one run lists them all:
//   overflow  - the page scrolls sideways;
//   overlaps  - two interactive elements or text blocks that are not nested intersect;
//   small     - on a touch screen, an interactive element smaller than 44 x 44 CSS px (WCAG 2.5.5; inline links in a
//               sentence are exempt, as WCAG exempts them);
//   contrast  - text below 4.5:1 against its background (WCAG 2.1 AA 1.4.3, applied to all text sizes; text of disabled
//               controls is exempt, as WCAG exempts it).
//   seam      - on a device with two viewport segments side by side (a dual-screen device spanned, the hinge emulated by
//               AdaptiveUiTest), an interactive element or a text block that reaches into the gap between the segments.
// Only what is on the page horizontally counts: the closed drawer slides out to the left and is not on the screen.
(options) => {
  const touch = options.touch;
  const minTarget = 44;
  const result = { overflow: null, overlaps: [], small: [], contrast: [], seam: [], segments: 1 };

  const root = document.scrollingElement || document.documentElement;
  if (root.scrollWidth > root.clientWidth + 1) {
    result.overflow = `the page is ${root.scrollWidth} px wide in a ${root.clientWidth} px viewport`;
  }

  const describe = (element) => {
    const id = element.getAttribute('data-testid');
    const label = element.getAttribute('aria-label');
    const text = (element.innerText || element.value || '').trim().replace(/\s+/g, ' ').slice(0, 40);
    const classes = [...element.classList].filter((c) => c.startsWith('mud-')).slice(0, 2).join('.');
    return `<${element.tagName.toLowerCase()}${classes ? '.' + classes : ''}>`
      + (id ? ` [${id}]` : '') + (label ? ` "${label}"` : '') + (text ? ` '${text}'` : '');
  };

  const shown = (element) => {
    const style = getComputedStyle(element);
    if (style.display === 'none' || style.visibility === 'hidden') return false;
    for (let e = element; e; e = e.parentElement) {
      if (parseFloat(getComputedStyle(e).opacity) < 0.05) return false;
    }
    const r = element.getBoundingClientRect();
    return r.width >= 1 && r.height >= 1 && r.right > 0 && r.left < window.innerWidth;
  };

  const ignored = (element) => element.closest('[aria-hidden=true], .mud-popover:not(.mud-popover-open), .mud-tooltip, .mud-badge');

  // The box a user aims at: a MudBlazor input is the whole field, a checkbox or switch its button area.
  const targetOf = (element) => element.closest('.mud-input') || element.closest('.mud-button-root') || element;
  // The box a field occupies, with its label and helper text: what other content must not overlap.
  const areaOf = (element) => element.closest('.mud-input-control') || targetOf(element);

  const selector = 'a[href], button, input:not([type=hidden]), select, textarea, [role=button], [role=tab], [role=switch], '
    + '[role=checkbox], [role=menuitem], [role=option], [role=combobox]';
  const controls = [...new Set([...document.querySelectorAll(selector)]
    .filter((e) => !ignored(e))
    .map((e) => ({ element: e, target: targetOf(e), area: areaOf(e) }))
    .filter((c) => shown(c.target))
    .map((c) => c))];

  const inlineLink = (element) => {
    if (element.tagName !== 'A' || element.closest('.mud-button-root, .mud-nav-link, nav, [role=tab]')) return false;
    const parent = element.parentElement;
    return parent && (parent.innerText || '').trim().length > (element.innerText || '').trim().length + 10;
  };

  if (touch) {
    const seen = new Set();
    for (const c of controls) {
      if (seen.has(c.target) || inlineLink(c.element)) continue;
      seen.add(c.target);
      const r = c.target.getBoundingClientRect();
      if (r.width < minTarget - 0.5 || r.height < minTarget - 0.5) {
        result.small.push(`${describe(c.element)} is ${Math.round(r.width)} x ${Math.round(r.height)} px`);
      }
    }
  }

  // Text blocks: elements with their own visible text.
  const texts = [...document.querySelectorAll('body *')].filter((e) =>
    !['SCRIPT', 'STYLE', 'NOSCRIPT', 'svg', 'path'].includes(e.tagName)
    && [...e.childNodes].some((n) => n.nodeType === Node.TEXT_NODE && n.textContent.trim().length > 0)
    && !ignored(e) && shown(e));

  const boxes = [];
  const areas = new Set();
  for (const c of controls) {
    if (areas.has(c.area)) continue;
    areas.add(c.area);
    boxes.push({ element: c.area, label: describe(c.element) });
  }
  for (const t of texts) {
    if (!boxes.some((b) => b.element.contains(t))) boxes.push({ element: t, label: describe(t) });
  }
  const rects = boxes.map((b) => b.element.getBoundingClientRect());
  // The app bar and a sticky bottom action stay on the screen while the content scrolls under them, by design.
  const pinned = boxes.map((b) => !!b.element.closest('.mud-appbar, .bottom-action, .bottom-nav'));
  for (let i = 0; i < boxes.length; i++) {
    for (let j = i + 1; j < boxes.length; j++) {
      const a = boxes[i].element;
      const b = boxes[j].element;
      if (a.contains(b) || b.contains(a)) continue;
      const ra = rects[i];
      const rb = rects[j];
      const w = Math.min(ra.right, rb.right) - Math.max(ra.left, rb.left);
      const h = Math.min(ra.bottom, rb.bottom) - Math.max(ra.top, rb.top);
      if (w > 2 && h > 2 && pinned[i] === pinned[j]) {
        result.overlaps.push(`${boxes[i].label} overlaps ${boxes[j].label} by ${Math.round(w)} x ${Math.round(h)} px`);
      }
    }
  }

  // The seam: the gaps between viewport segments side by side (the Viewport Segments API; one segment everywhere else).
  const segments = (window.viewport && window.viewport.segments) || null;
  result.segments = segments ? segments.length : 1;
  if (segments && segments.length > 1) {
    const ordered = [...segments].sort((a, b) => a.x - b.x);
    for (let k = 1; k < ordered.length; k++) {
      const left = ordered[k - 1].x + ordered[k - 1].width;
      const right = ordered[k].x;
      if (right - left < 1) continue;
      for (let i = 0; i < boxes.length; i++) {
        const r = rects[i];
        if (r.right > left + 0.5 && r.left < right - 0.5) {   // at any height: scrolling moves content up and down, not sideways
          result.seam.push(`${boxes[i].label} at ${Math.round(r.left)}-${Math.round(r.right)} px reaches the hinge at ${Math.round(left)}-${Math.round(right)} px`);
        }
      }
    }
  }

  // Contrast: the text colour composited over the first opaque background below it.
  const parse = (value) => {
    const m = value.match(/rgba?\(([^)]+)\)/);
    if (!m) return null;
    const p = m[1].split(/[\s,/]+/).filter(Boolean).map(Number);
    return { r: p[0], g: p[1], b: p[2], a: p.length > 3 ? p[3] : 1 };
  };
  const over = (top, bottom) => ({
    r: top.r * top.a + bottom.r * (1 - top.a),
    g: top.g * top.a + bottom.g * (1 - top.a),
    b: top.b * top.a + bottom.b * (1 - top.a),
    a: 1,
  });
  const luminance = (c) => {
    const channel = (v) => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4; };
    return 0.2126 * channel(c.r) + 0.7152 * channel(c.g) + 0.0722 * channel(c.b);
  };
  const backgroundOf = (element) => {
    const layers = [];
    for (let e = element; e; e = e.parentElement) {
      const style = getComputedStyle(e);
      if (style.backgroundImage && style.backgroundImage !== 'none') return null;
      const c = parse(style.backgroundColor);
      if (c && c.a > 0) {
        layers.push(c);
        if (c.a >= 1) break;
      }
    }
    let colour = { r: 255, g: 255, b: 255, a: 1 };
    for (let k = layers.length - 1; k >= 0; k--) colour = over(layers[k], colour);
    return colour;
  };
  const seenText = new Set();
  for (const t of texts) {
    if (t.closest('[disabled], .mud-disabled, [aria-disabled=true], .mud-input-disabled')) continue;
    const background = backgroundOf(t);
    const colour = parse(getComputedStyle(t).color);
    if (!background || !colour) continue;
    let opacity = 1;
    for (let e = t; e; e = e.parentElement) opacity *= parseFloat(getComputedStyle(e).opacity);
    const text = over({ ...colour, a: colour.a * opacity }, background);
    const l1 = luminance(text);
    const l2 = luminance(background);
    const ratio = (Math.max(l1, l2) + 0.05) / (Math.min(l1, l2) + 0.05);
    if (ratio < 4.5) {
      const key = `${describe(t)} ${ratio.toFixed(2)}`;
      if (seenText.has(key)) continue;
      seenText.add(key);
      const hex = (c) => '#' + [c.r, c.g, c.b].map((v) => Math.round(v).toString(16).padStart(2, '0')).join('');
      result.contrast.push(`${describe(t)} ${hex(text)} on ${hex(background)} is ${ratio.toFixed(2)}:1`);
    }
  }
  return result;
}
