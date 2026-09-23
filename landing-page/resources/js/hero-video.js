export function initHeroVideo() {
    const video = document.querySelector('.hero-video');
    const toggle = document.querySelector('.hero-motion-toggle');
    if (!video || !toggle) return;

    const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const connection = navigator.connection;
    let inView = false;
    let userPaused = false;
    let failed = false;

    const restricted = () => reducedMotion.matches || connection?.saveData
        || ['slow-2g', '2g'].includes(connection?.effectiveType);
    const shouldPlay = () => !restricted() && !failed && inView
        && !document.hidden && !userPaused;

    function updateControl() {
        toggle.hidden = Boolean(restricted() || failed);
        toggle.dataset.paused = String(video.paused);
        const label = video.paused ? toggle.dataset.playLabel : toggle.dataset.pauseLabel;
        toggle.setAttribute('aria-label', label);
        toggle.title = label;
    }

    function syncPlayback() {
        if (restricted() || failed) {
            video.pause();
            video.classList.remove('is-ready');
            // No media request for reduced motion, data saving or slow connections.
            if (video.hasAttribute('src')) {
                video.removeAttribute('src');
                video.load();
            }
        } else if (shouldPlay()) {
            if (!video.hasAttribute('src')) video.src = video.dataset.src;
            if (video.paused) {
                video.play().catch((error) => {
                    // A scroll or tab change may have interrupted a pending play().
                    if (error.name !== 'AbortError' && shouldPlay()) {
                        userPaused = true;
                        updateControl();
                    }
                });
            }
        } else {
            video.pause();
        }
        updateControl();
    }

    video.muted = true;
    video.addEventListener('playing', () => {
        if (!shouldPlay()) {
            syncPlayback();
            return;
        }
        // Reveal only after playback begins; keep the matching still underneath.
        video.classList.add('is-ready');
        updateControl();
    });
    video.addEventListener('pause', updateControl);
    video.addEventListener('error', () => {
        failed = true;
        syncPlayback();
    });
    toggle.addEventListener('click', () => {
        userPaused = !video.paused;
        syncPlayback();
    });

    new IntersectionObserver(([entry]) => {
        inView = entry.isIntersecting;
        syncPlayback();
    }, { threshold: 0 }).observe(video.closest('.hero'));

    document.addEventListener('visibilitychange', syncPlayback);
    reducedMotion.addEventListener('change', syncPlayback);
    connection?.addEventListener('change', syncPlayback);
    // Restore the correct state when returning from the browser's back/forward cache.
    window.addEventListener('pageshow', syncPlayback);
    updateControl();
}
