const key = "navalweb.save";
let context;

export function present(pixels, width, height) {
  const canvas = document.getElementById("view");
  if (!canvas) return;
  if (!context || context.canvas !== canvas) context = canvas.getContext("2d");
  const copy = pixels.slice();
  context.putImageData(new ImageData(new Uint8ClampedArray(copy.buffer, copy.byteOffset, copy.byteLength), width, height), 0, 0);
}

// Storage can be blocked. The game still runs, it just won't remember.
export function save(data) {
  try { localStorage.setItem(key, data); } catch { }
}

export function load() {
  try { return localStorage.getItem(key); } catch { return null; }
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
