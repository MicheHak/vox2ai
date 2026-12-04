<?php

namespace Tests\Feature;

use App\Http\Middleware\RequireSitePassword;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Tests\TestCase;

class LandingPageTest extends TestCase
{
    public function test_first_visit_defaults_to_french(): void
    {
        $this->get('/')->assertRedirect('/fr');
    }

    public function test_both_languages_render_server_side_and_remember_the_choice(): void
    {
        $this->withoutVite();

        foreach (['fr' => 'Parlez.', 'en' => 'Speak.'] as $locale => $headline) {
            $this->get('/'.$locale)->assertOk()
                ->assertHeader('Content-Language', $locale)
                ->assertCookie('site_locale', $locale)
                ->assertSee('lang="'.$locale.'"', false)
                ->assertSee($headline)
                ->assertSee('hreflang="fr"', false)
                ->assertSee('hreflang="en"', false)
                ->assertDontSee('landing.');
        }
    }

    public function test_brand_icons_are_declared_and_published(): void
    {
        $this->withoutVite();

        $this->get('/fr')->assertOk()
            ->assertSee('favicon.ico', false)
            ->assertSee('favicon-32x32.png', false)
            ->assertSee('rel="apple-touch-icon"', false)
            ->assertSee('rel="manifest"', false)
            ->assertDontSee('favicon.svg', false);

        $manifest = json_decode((string) file_get_contents(public_path('site.webmanifest')), true);
        $this->assertSame('Vox2AI', $manifest['name']);
        foreach ($manifest['icons'] as $icon) {
            $this->assertFileExists(public_path($icon['src']));
        }
        foreach (['favicon.ico', 'favicon-16x16.png', 'favicon-48x48.png', 'apple-touch-icon.png'] as $file) {
            $this->assertFileExists(public_path($file));
        }
    }

    public function test_returning_visitors_keep_their_language_but_can_override_it(): void
    {
        $this->withoutVite();
        $this->withCookie('site_locale', 'en')->get('/')->assertRedirect('/en');
        $this->withCookie('site_locale', 'en')->get('/fr')
            ->assertHeader('Content-Language', 'fr')
            ->assertCookie('site_locale', 'fr')
            ->assertSee('Parlez.');
    }

    public function test_unsupported_languages_are_not_accepted(): void
    {
        $this->withCookie('site_locale', 'de')->get('/')->assertRedirect('/fr');
        $this->get('/de')->assertNotFound();
    }

    public function test_download_content_is_translated_with_and_without_a_release(): void
    {
        $this->withoutVite();
        config(['landing.windows_download_url' => null]);
        $this->get('/en')->assertSee('Coming soon')
            ->assertSee('href="#telechargement"', false);

        config(['landing.windows_download_url' => 'https://example.com/vox2ai.exe']);
        $this->get('/en')->assertSee('href="/download/windows"', false)
            ->assertSee('public release of the app.')
            ->assertDontSee('Coming soon');
    }

    public function test_download_route_prefers_the_automated_latest_pointer(): void
    {
        $latestUrl = 'https://downloads.example.com/latest/VoxLocal-win-Setup.exe';
        config([
            'landing.windows_latest_url' => $latestUrl,
            'landing.windows_download_url' => 'https://downloads.example.com/1.2.0/VoxLocal-win-Setup.exe',
        ]);
        Http::fake([$latestUrl => Http::response('', 200)]);

        $response = $this->get('/download/windows')->assertRedirect($latestUrl);
        $this->assertStringContainsString('no-store', (string) $response->headers->get('Cache-Control'));
        $this->get('/download/windows')->assertRedirect($latestUrl);

        Http::assertSent(fn (Request $request): bool => $request->method() === 'HEAD'
            && $request->url() === $latestUrl);
        Http::assertSentCount(1);
    }

    public function test_a_broken_cache_store_never_takes_the_site_down(): void
    {
        $this->withoutVite();
        $latestUrl = 'https://downloads.example.com/latest/VoxLocal-win-Setup.exe';
        config([
            // No cache table in the in-memory test database: every cache call throws.
            'cache.default' => 'database',
            'landing.site_access_username' => 'vox2ai',
            'landing.site_access_password' => 'temporary-secret',
            'landing.windows_latest_url' => $latestUrl,
        ]);
        Http::fake([$latestUrl => Http::response('', 200)]);

        $this->get('/fr')->assertUnauthorized();
        $this->withBasicAuth('vox2ai', 'wrong-password')->get('/fr')->assertUnauthorized();
        $this->withBasicAuth('vox2ai', 'temporary-secret')->get('/fr')->assertOk();
        $this->get('/download/windows')->assertRedirect($latestUrl);
    }

    public function test_download_route_uses_the_known_good_version_until_latest_exists(): void
    {
        $latestUrl = 'https://downloads.example.com/latest/VoxLocal-win-Setup.exe';
        $fallbackUrl = 'https://downloads.example.com/1.2.0/VoxLocal-win-Setup.exe';
        config([
            'landing.windows_latest_url' => $latestUrl,
            'landing.windows_download_url' => $fallbackUrl,
        ]);
        Http::fake([$latestUrl => Http::response('', 404)]);

        $response = $this->get('/download/windows')->assertRedirect($fallbackUrl);
        $this->assertStringContainsString('no-store', (string) $response->headers->get('Cache-Control'));
    }

    public function test_site_password_protects_pages_when_configured(): void
    {
        $this->withoutVite();
        config([
            'landing.site_access_username' => 'vox2ai',
            'landing.site_access_password' => 'temporary-secret',
        ]);

        $this->get('/fr')
            ->assertUnauthorized()
            ->assertHeader('Cache-Control', 'no-store, private')
            ->assertHeader('WWW-Authenticate', 'Basic realm="Vox2AI preview", charset="UTF-8"');

        $this->withBasicAuth('vox2ai', 'wrong-password')
            ->get('/fr')
            ->assertUnauthorized();

        $this->withBasicAuth('vox2ai', 'temporary-secret')
            ->get('/fr')
            ->assertOk()
            ->assertSee('Parlez.');
    }

    public function test_health_check_stays_available_when_site_is_protected(): void
    {
        config(['landing.site_access_password' => 'temporary-secret']);

        $this->get('/up')->assertOk();
    }

    public function test_site_password_is_throttled_after_repeated_failures(): void
    {
        $this->withoutVite();
        config([
            'landing.site_access_username' => 'vox2ai',
            'landing.site_access_password' => 'temporary-secret',
        ]);

        // A browser's first request carries no credentials: it must not use up the quota.
        for ($visit = 0; $visit < 5; $visit++) {
            $this->get('/fr')->assertUnauthorized();
        }

        for ($attempt = 0; $attempt < RequireSitePassword::MAX_FAILED_ATTEMPTS_PER_MINUTE; $attempt++) {
            $this->withBasicAuth('vox2ai', 'wrong-password')->get('/fr')->assertUnauthorized();
        }

        $this->withBasicAuth('vox2ai', 'wrong-password')->get('/fr')
            ->assertTooManyRequests()
            ->assertHeader('Retry-After');
        $this->withBasicAuth('vox2ai', 'temporary-secret')->get('/fr')->assertTooManyRequests();
        $this->get('/up')->assertOk();
    }

    public function test_web_responses_carry_security_headers(): void
    {
        $this->withoutVite();

        $this->get('/fr')->assertOk()
            ->assertHeader('X-Content-Type-Options', 'nosniff')
            ->assertHeader('Referrer-Policy', 'strict-origin-when-cross-origin')
            ->assertHeader('X-Frame-Options', 'DENY')
            ->assertHeaderMissing('Strict-Transport-Security');

        $this->get('https://localhost/fr')->assertOk()
            ->assertHeader('Strict-Transport-Security', 'max-age=31536000');

        $this->get('/no-such-page')->assertNotFound()
            ->assertHeader('X-Content-Type-Options', 'nosniff');

        config(['landing.site_access_password' => 'temporary-secret']);
        $this->get('/fr')->assertUnauthorized()
            ->assertHeader('X-Frame-Options', 'DENY');
    }
}
