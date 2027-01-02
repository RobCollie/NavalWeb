const key = "navalweb.save";
let context;

export function present(pixels, width, height) {
  const canvas = document.getElementById("view");
  if (!canvas) return;
  if (!context || context.canvas !== canvas) context = canvas.getContext("2d");
  if (canvas.width !== width || canvas.height !== height) {
    canvas.width = width;
    canvas.height = height;
  }
  const copy = pixels.slice();
  context.putImageData(new ImageData(new Uint8ClampedArray(copy.buffer, copy.byteOffset, copy.byteLength), width, height), 0, 0);
}

export function windowSize() {
  return [innerWidth, innerHeight, devicePixelRatio || 1];
}

// Storage can be blocked. The game still runs, it just won't remember.
export function save(data) {
  try { localStorage.setItem(key, data); } catch { }
}

export function load() {
  try { return localStorage.getItem(key); } catch { return null; }
}

// While suggestions are open, Tab and the arrows belong to the list. Shift+Tab always leaves.
export function guardKeys() {
  document.getElementById("order")?.addEventListener("keydown", e => {
    const open = e.target.getAttribute("aria-expanded") === "true";
    if ((open && e.key === "Tab" && !e.shiftKey) || e.key === "ArrowUp" || e.key === "ArrowDown") e.preventDefault();
  });
}

// The game reads the pointer once per frame, so moving it costs no page updates.
const pointer = { state: -1, x: 0, y: 0, fromX: 0, fromY: 0, wheel: 0 };
const AWAY = -1, HOVER = 0, HELD = 1, RELEASED = 2, CANCELLED = 3;

export function watchPointer() {
  const canvas = document.getElementById("view");
  const place = e => {
    const box = canvas.getBoundingClientRect();
    pointer.x = e.clientX - box.left;
    pointer.y = e.clientY - box.top;
  };
  canvas.addEventListener("pointerdown", e => {
    if (!e.isPrimary || e.button !== 0) return;
    place(e);
    pointer.fromX = pointer.x;
    pointer.fromY = pointer.y;
    pointer.state = HELD;
    canvas.setPointerCapture(e.pointerId);
  });
  canvas.addEventListener("pointermove", e => {
    if (!e.isPrimary) return;
    place(e);
    if (pointer.state === AWAY) pointer.state = HOVER;
  });
  canvas.addEventListener("pointerup", e => {
    if (!e.isPrimary || pointer.state !== HELD) return;
    place(e);
    pointer.state = RELEASED;
  });
  canvas.addEventListener("pointercancel", () => { pointer.state = CANCELLED; });
  canvas.addEventListener("pointerleave", () => { if (pointer.state === HOVER) pointer.state = AWAY; });
  // A notch on a mouse wheel is one step. Touchpads add up to one.
  canvas.addEventListener("wheel", e => {
    e.preventDefault();
    const pixels = e.deltaMode === 0 ? e.deltaY : e.deltaY * 33;
    pointer.wheel += Math.max(-1, Math.min(1, pixels / 100));
  }, { passive: false });
  // Keep the order line focused while aiming.
  canvas.addEventListener("mousedown", e => e.preventDefault());
  addEventListener("keydown", e => { if (e.key === "Escape" && pointer.state === HELD) pointer.state = CANCELLED; });
}

export function readPointer() {
  const now = [pointer.state, pointer.x, pointer.y, pointer.fromX, pointer.fromY, Math.trunc(pointer.wheel)];
  pointer.wheel -= Math.trunc(pointer.wheel);
  if (pointer.state >= RELEASED) pointer.state = HOVER;
  return now;
}

export function setCursor(name) {
  const canvas = document.getElementById("view");
  if (canvas) canvas.style.cursor = name;
}

export function focusOrder() {
  document.getElementById("order")?.focus();
}

export function followLog() {
  // Wait for Blazor to put the new lines on the page.
  requestAnimationFrame(() => {
    const log = document.getElementById("log");
    if (log) log.scrollTop = log.scrollHeight;
  });
}
