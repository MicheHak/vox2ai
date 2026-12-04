<?php

namespace App\Http\Middleware;

use Closure;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\RateLimiter;
use Symfony\Component\HttpFoundation\Response;

class RequireSitePassword
{
    public const MAX_FAILED_ATTEMPTS_PER_MINUTE = 30;

    /**
     * Protect the pre-launch site with HTTP Basic authentication.
     */
    public function handle(Request $request, Closure $next): Response
    {
        $expectedPassword = (string) config('landing.site_access_password', '');

        if ($expectedPassword === '') {
            return $next($request);
        }

        // Only failed attempts count, so a visitor who knows the password is never slowed down.
        $throttleKey = 'site-password:'.$request->ip();

        // rescue(): a broken cache store disables the throttle (and is reported), never the site.
        if (rescue(fn () => RateLimiter::tooManyAttempts($throttleKey, self::MAX_FAILED_ATTEMPTS_PER_MINUTE), false)) {
            return response('Too many attempts.', Response::HTTP_TOO_MANY_REQUESTS, [
                'Cache-Control' => 'no-store, private',
                'Retry-After' => (string) rescue(fn () => RateLimiter::availableIn($throttleKey), 60),
            ]);
        }

        $expectedUsername = (string) config('landing.site_access_username', 'vox2ai');
        $username = (string) $request->getUser();
        $password = (string) $request->getPassword();

        if (hash_equals($expectedUsername, $username) && hash_equals($expectedPassword, $password)) {
            return $next($request);
        }

        // A request without credentials is a browser's first visit, not a guess.
        if ($request->getUser() !== null) {
            rescue(fn () => RateLimiter::hit($throttleKey));
        }

        return response('Authentication required.', Response::HTTP_UNAUTHORIZED, [
            'Cache-Control' => 'no-store, private',
            'WWW-Authenticate' => 'Basic realm="Vox2AI preview", charset="UTF-8"',
        ]);
    }
}
