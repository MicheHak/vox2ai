<nav class="language-switcher" aria-label="{{ __('landing.a11y.language') }}">
    @foreach (['fr' => 'Français', 'en' => 'English'] as $locale => $label)
        <a href="{{ route('landing.home', ['locale' => $locale]) }}" lang="{{ $locale }}" hreflang="{{ $locale }}" aria-label="{{ $label }}" title="{{ $label }}" @if (app()->getLocale() === $locale) aria-current="page" @endif>{{ strtoupper($locale) }}</a>
    @endforeach
</nav>
