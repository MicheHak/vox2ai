<?php

namespace App\Http\Controllers;

use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Http\Response;
use Illuminate\Support\Facades\Http;
use Throwable;

class LandingPageController extends Controller
{
    public function redirect(Request $request): RedirectResponse
    {
        $locale = $request->cookie('site_locale', 'fr');

        return redirect()->route('landing.home', [
            'locale' => in_array($locale, ['fr', 'en'], true) ? $locale : 'fr',
        ]);
    }

    public function show(string $locale): Response
    {
        app()->setLocale($locale);

        return response()->view('home')
            ->header('Content-Language', $locale)
            ->cookie('site_locale', $locale, 60 * 24 * 365);
    }

    public function downloadWindows(): RedirectResponse
    {
        $latestUrl = config('landing.windows_latest_url');

        if (is_string($latestUrl) && $latestUrl !== '') {
            try {
                if (Http::connectTimeout(2)->timeout(3)->head($latestUrl)->successful()) {
                    return redirect()->away($latestUrl)
                        ->header('Cache-Control', 'no-store, max-age=0');
                }
            } catch (Throwable) {
                // The known-good version below keeps the button usable during an outage.
            }
        }

        $fallbackUrl = config('landing.windows_download_url');
        abort_unless(is_string($fallbackUrl) && $fallbackUrl !== '', 404);

        return redirect()->away($fallbackUrl)
            ->header('Cache-Control', 'no-store, max-age=0');
    }
}
