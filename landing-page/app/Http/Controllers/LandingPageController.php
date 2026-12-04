<?php

namespace App\Http\Controllers;

use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Http\Response;
use Illuminate\Support\Facades\Cache;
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

        $probe = function () use ($latestUrl): bool {
            try {
                return Http::connectTimeout(2)->timeout(3)->head($latestUrl)->successful();
            } catch (Throwable) {
                // The known-good version below keeps the button usable during an outage.
                return false;
            }
        };

        // One HEAD request per minute at most, instead of one per click; a broken cache store
        // falls back to an uncached probe (and is reported) instead of breaking the button.
        $latestExists = is_string($latestUrl) && $latestUrl !== ''
            && rescue(fn () => Cache::remember('download.windows.latest_exists:'.$latestUrl, 60, $probe), $probe);

        if ($latestExists) {
            return redirect()->away($latestUrl)
                ->header('Cache-Control', 'no-store, max-age=0');
        }

        $fallbackUrl = config('landing.windows_download_url');
        abort_unless(is_string($fallbackUrl) && $fallbackUrl !== '', 404);

        return redirect()->away($fallbackUrl)
            ->header('Cache-Control', 'no-store, max-age=0');
    }
}
