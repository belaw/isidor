// Draw every CSS pixel as a whole number of screen pixels so bevels and pixel art stay crisp:
// 2x2 on 150-249% displays, 1x1 on standard ones. Re-applied when the window moves to a screen
// with another scale or the browser zoom changes.
function applyPixelScale() {
    const ratio = window.devicePixelRatio || 1;
    document.documentElement.style.zoom = String(Math.max(1, Math.round(ratio)) / ratio);
}

(function watchPixelRatio() {
    applyPixelScale();
    matchMedia(`(resolution: ${window.devicePixelRatio}dppx)`)
        .addEventListener("change", watchPixelRatio, { once: true });
})();

// Avatars of renamed or deleted accounts stop working; show an empty frame instead of a broken image.
// Error events don't bubble, so listen while they travel down instead.
document.addEventListener("error", event => {
    if (event.target instanceof HTMLImageElement && event.target.closest(".avatar")) {
        event.target.style.visibility = "hidden";
    }
}, true);
