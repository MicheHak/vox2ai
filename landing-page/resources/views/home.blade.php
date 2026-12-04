<!DOCTYPE html>
<html lang="{{ app()->getLocale() }}">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <meta name="theme-color" content="#050b12">
    <title>{{ __('landing.meta.title') }}</title>
    <meta name="description" content="{{ __('landing.meta.description') }}">
    <meta property="og:title" content="{{ __('landing.meta.title') }}">
    <meta property="og:description" content="{{ __('landing.meta.social_description') }}">
    <meta property="og:type" content="website">
    <meta property="og:url" content="{{ route('landing.home', ['locale' => app()->getLocale()]) }}">
    <meta property="og:locale:alternate" content="{{ app()->getLocale() === 'fr' ? 'en_US' : 'fr_FR' }}">
    <link rel="canonical" href="{{ route('landing.home', ['locale' => app()->getLocale()]) }}">
    @foreach (['fr', 'en'] as $locale)
        <link rel="alternate" hreflang="{{ $locale }}" href="{{ route('landing.home', ['locale' => $locale]) }}">
    @endforeach
    <link rel="alternate" hreflang="x-default" href="{{ route('landing.home', ['locale' => 'fr']) }}">
    <meta property="og:locale" content="{{ __('landing.meta.locale') }}">
    <meta property="og:image" content="{{ asset('images/voice-wave.webp') }}">
    <link rel="icon" href="{{ asset('favicon.ico') }}" sizes="16x16 32x32 48x48">
    @foreach ([16, 32, 48] as $size)
        <link rel="icon" type="image/png" sizes="{{ $size }}x{{ $size }}" href="{{ asset("favicon-{$size}x{$size}.png") }}">
    @endforeach
    <link rel="apple-touch-icon" sizes="180x180" href="{{ asset('apple-touch-icon.png') }}">
    <link rel="manifest" href="{{ asset('site.webmanifest') }}">
    <link rel="preload" as="image" href="{{ asset('images/voice-wave-poster.webp') }}">
    @vite(['resources/css/app.css', 'resources/js/app.js'])
</head>
<body>
    <a class="skip-link" href="#contenu">{{ __('landing.a11y.skip') }}</a>
    <header class="site-header" x-data="navigation" @keydown.escape.window="close(true)" @resize.window="if (window.innerWidth >= 1024) close()">
        <x-brand />
        <nav class="desktop-nav" aria-label="{{ __('landing.a11y.navigation') }}">
            <a href="#fonctionnalites">{{ __('landing.nav.features') }}</a>
            <a href="#cas-usage">{{ __('landing.nav.uses') }}</a>
            <a href="#temoignages">{{ __('landing.nav.testimonials') }}</a>
            <a href="#faq">{{ __('landing.nav.faq') }}</a>
        </nav>
        <div class="header-actions">
            <x-download-button class="header-download" />
            <x-language-switcher />
            <button class="menu-toggle" type="button" x-cloak :aria-expanded="open" aria-controls="mobile-navigation" @click="open = !open" x-ref="toggle" :aria-label="open ? $el.dataset.closeLabel : $el.dataset.openLabel" data-close-label="{{ __('landing.a11y.close_menu') }}" data-open-label="{{ __('landing.a11y.open_menu') }}">
                <span :class="{ 'is-open': open }"></span><span :class="{ 'is-open': open }"></span>
            </button>
        </div>
        <nav id="mobile-navigation" class="mobile-nav" aria-label="{{ __('landing.a11y.mobile_navigation') }}" x-show="open" x-cloak x-transition.opacity @click.outside="close()" @click="if ($event.target.closest('a')) close()" @focusout="if (!$el.contains($event.relatedTarget) && $event.relatedTarget !== $refs.toggle) close()">
            <a href="#fonctionnalites">{{ __('landing.nav.features') }} <span>01</span></a>
            <a href="#cas-usage">{{ __('landing.nav.uses') }} <span>02</span></a>
            <a href="#temoignages">{{ __('landing.nav.testimonials') }} <span>03</span></a>
            <a href="#faq">{{ __('landing.nav.faq') }} <span>04</span></a>
            <x-download-button />
        </nav>
    </header>
    <main>
        <div class="hero" id="accueil">
            <img class="hero-image" src="{{ asset('images/voice-wave-poster.webp') }}" alt="" width="1920" height="1080" fetchpriority="high">
            <video id="hero-background" class="hero-video" data-src="{{ asset('videos/voice-wave-1080p.mp4') }}" muted loop playsinline preload="none" disablepictureinpicture disableremoteplayback aria-hidden="true" tabindex="-1"></video>
            <div class="hero-shade" aria-hidden="true"></div>
            <div id="contenu" class="hero-copy" tabindex="-1">
                <h1 data-hero-reveal><span class="hero-lead">{{ __('landing.hero.lead') }}</span><span class="hero-promise">{{ __('landing.hero.promise') }}</span></h1>
                <p data-hero-reveal>{{ __('landing.hero.description') }}<br class="hidden sm:block"> {{ __('landing.hero.tagline') }}</p>
                <x-download-button class="hero-mobile-download" />
            </div>
            <div class="hero-bottom">
                <p class="hero-steps">{{ __('landing.hero.voice') }} <span>→</span> {{ __('landing.hero.ideas') }} <span>→</span> {{ __('landing.hero.results') }}</p>
                <a class="discover" href="#fonctionnalites"><span>{{ __('landing.hero.discover') }}</span><svg width="28" height="16" viewBox="0 0 28 16" fill="none" aria-hidden="true"><path d="m2 2 12 12L26 2" stroke="currentColor"/></svg></a>
                <p class="hero-signature">{{ __('landing.hero.signature_first') }}<br>{{ __('landing.hero.signature_second') }}<span></span></p>
            </div>
            <button class="hero-motion-toggle" type="button" hidden aria-controls="hero-background" aria-label="{{ __('landing.hero.pause_animation') }}" data-pause-label="{{ __('landing.hero.pause_animation') }}" data-play-label="{{ __('landing.hero.play_animation') }}">
                <svg class="pause-icon" width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true"><rect x="4" y="3" width="2" height="10" rx="1"/><rect x="10" y="3" width="2" height="10" rx="1"/></svg>
                <svg class="play-icon" width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true"><path d="M5 2.8a.7.7 0 0 1 1.05-.6l7 5.2a.7.7 0 0 1 0 1.2l-7 5.2A.7.7 0 0 1 5 13.2Z"/></svg>
            </button>
        </div>
        <div class="page-content">
            <section id="fonctionnalites" class="section-shell" aria-labelledby="features-title">
                <div class="section-heading" data-reveal><p class="eyebrow">{{ __('landing.features.eyebrow') }}</p><h2 id="features-title">{{ __('landing.features.title') }}<br><span>{{ __('landing.features.subtitle') }}</span></h2><p>{{ __('landing.features.intro') }}</p></div>
                <div class="grid gap-5 md:grid-cols-3">
                    @foreach (__('landing.features.items') as $item)
                    <article class="feature-card" data-reveal>
                        <span class="card-number">{{ str_pad($loop->iteration, 2, '0', STR_PAD_LEFT) }}</span>
                        <div class="mini-wave" aria-hidden="true">@foreach ([12, 23, 16, 34, 24, 42, 30, 50, 32, 40, 22, 31, 17, 24, 12] as $height)<i style="--bar: {{ $height }}px"></i>@endforeach</div>
                        <h3>{{ $item['title'] }}</h3><p class="card-subtitle">{{ $item['subtitle'] }}</p><p>{{ $item['description'] }}</p>
                    </article>
                    @endforeach
                </div>
            </section>
            <section id="cas-usage" class="section-shell usage-section" aria-labelledby="usage-title">
                <div data-reveal><p class="eyebrow">{{ __('landing.uses.eyebrow') }}</p><h2 id="usage-title">{{ __('landing.uses.title') }}<br><span>{{ __('landing.uses.subtitle') }}</span></h2><p class="section-intro">{{ __('landing.uses.intro') }}</p></div>
                <div class="use-cases" data-reveal>
                    @foreach (__('landing.uses.items') as $item)
                    <article><span>{{ str_pad($loop->iteration, 2, '0', STR_PAD_LEFT) }}</span><div><h3>{{ $item['title'] }}</h3><p>{{ $item['description'] }}</p></div><span aria-hidden="true">↗</span></article>
                    @endforeach
                </div>
            </section>
            <section id="temoignages" class="section-shell community-section" aria-labelledby="community-title" data-reveal>
                <p class="eyebrow">{{ __('landing.community.eyebrow') }}</p><h2 id="community-title">{{ __('landing.community.title') }}</h2><p>{{ __('landing.community.description') }}</p><span class="community-line" aria-hidden="true"></span>
            </section>
            <section id="faq" class="section-shell faq-section" aria-labelledby="faq-title">
                <div data-reveal><p class="eyebrow">{{ __('landing.faq.eyebrow') }}</p><h2 id="faq-title">{{ __('landing.faq.title') }}<br><span>{{ __('landing.faq.subtitle') }}</span></h2></div>
                <div class="faq-list" data-reveal>
                    @foreach (__('landing.faq.items') as $key => $item)
                    <details class="faq-item"><summary>{{ $item['question'] }}<span aria-hidden="true"></span></summary><p>{{ $key === 'download' && config('landing.windows_download_url') ? $item['available'] : $item['answer'] }}</p></details>
                    @endforeach
                </div>
            </section>
            <section id="telechargement" class="section-shell download-section" aria-labelledby="download-title" data-reveal>
                <p class="eyebrow">{{ __('landing.download.eyebrow') }}</p><h2 id="download-title">{{ __('landing.download.title') }}<br><span>{{ __('landing.download.subtitle') }}</span></h2>
                @if (config('landing.windows_download_url'))
                    <x-download-button />
                @else
                    <p>{{ __('landing.download.pending') }}</p><span class="availability"><span aria-hidden="true"></span> {{ __('landing.download.status') }}</span>
                @endif
            </section>
        </div>
    </main>
    <footer class="site-footer"><x-brand /><p>{{ __('landing.footer') }}</p><span>© {{ date('Y') }} Vox2AI</span></footer>
</body>
</html>
