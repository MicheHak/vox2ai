<?php

namespace App\Http\Middleware;

use Closure;
use Illuminate\Http\Request;
use Symfony\Component\HttpFoundation\Response;

class RequireSitePassword
{
    /**
     * Protect the pre-launch site with HTTP Basic authentication.
     */
    public function handle(Request $request, Closure $next): Response
    {
        $expectedPassword = (string) config('landing.site_access_password', '');

        if ($expectedPassword === '') {
            return $next($request);
        }

        $expectedUsername = (string) config('landing.site_access_username', 'vox2ai');
        $username = (string) $request->getUser();
        $password = (string) $request->getPassword();

        if (hash_equals($expectedUsername, $username) && hash_equals($expectedPassword, $password)) {
            return $next($request);
        }

        return response('Authentication required.', Response::HTTP_UNAUTHORIZED, [
            'Cache-Control' => 'no-store, private',
            'WWW-Authenticate' => 'Basic realm="Vox2AI preview", charset="UTF-8"',
        ]);
    }
}
