<?php

namespace App\Http\Controllers;

use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Http\Response;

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
}
