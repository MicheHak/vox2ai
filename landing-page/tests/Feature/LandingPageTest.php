<?php

namespace Tests\Feature;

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
        $this->get('/en')->assertSee('href="https://example.com/vox2ai.exe"', false)
            ->assertSee('public release of the app.')
            ->assertDontSee('Coming soon');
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
}
