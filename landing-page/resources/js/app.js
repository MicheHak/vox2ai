import Alpine from 'alpinejs';
import { animate, inView, stagger } from 'motion';
import { initHeroVideo } from './hero-video';

Alpine.data('navigation', () => ({
    open: false,
    close(restoreFocus = false) {
        if (!this.open) return;
        this.open = false;
        if (restoreFocus) this.$refs.toggle.focus();
    },
}));

Alpine.start();
initHeroVideo();

// Content stays visible without JavaScript. Respect the user's motion preference.
if (!window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
    animate('[data-hero-reveal]', { opacity: [0, 1], y: [18, 0] }, {
        duration: 1.1,
        delay: stagger(0.16, { startDelay: 0.1 }),
        ease: [0.22, 1, 0.36, 1],
    });
    inView('[data-reveal]', (element) => {
        animate(element, { opacity: [0.25, 1], y: [24, 0] }, {
            duration: 0.75,
            ease: [0.22, 1, 0.36, 1],
        });
    }, { margin: '0px 0px -40px 0px' });
}
