<a href="{{ config('landing.windows_download_url') ? route('download.windows', absolute: false) : '#telechargement' }}" {{ $attributes->class(['download-button']) }}>
    <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M2 4.5 11 3.3v8.1H2V4.5Zm10.2-1.4L22 1.7v9.7h-9.8V3.1ZM2 12.6h9v8.1l-9-1.2v-6.9Zm10.2 0H22v9.7l-9.8-1.4v-8.3Z"/></svg>
    <span>{{ __('landing.download.button') }}</span>
</a>
