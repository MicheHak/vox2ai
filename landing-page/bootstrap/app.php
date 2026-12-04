<?php

use App\Http\Middleware\AddSecurityHeaders;
use App\Http\Middleware\RequireSitePassword;
use Illuminate\Foundation\Application;
use Illuminate\Foundation\Configuration\Exceptions;
use Illuminate\Foundation\Configuration\Middleware;

return Application::configure(basePath: dirname(__DIR__))
    ->withRouting(
        web: __DIR__.'/../routes/web.php',
        commands: __DIR__.'/../routes/console.php',
        health: '/up',
    )
    ->withMiddleware(function (Middleware $middleware): void {
        // Global, so 404s and the /up health check carry the headers too.
        $middleware->append(AddSecurityHeaders::class);
        $middleware->web(append: [
            RequireSitePassword::class,
        ]);
    })
    ->withExceptions(function (Exceptions $exceptions): void {
        //
    })->create();
