<?php

return [
    // The environment variable can replace the current published installer.
    'windows_download_url' => env(
        'WINDOWS_DOWNLOAD_URL',
        'https://fls-a2d13828-6ca1-4a27-88cb-52fcc1d9ad8b.laravel.cloud/1.2.0/VoxLocal-win-Setup.exe',
    ),

    // Temporary HTTP Basic authentication for the pre-launch site.
    'site_access_username' => env('SITE_ACCESS_USERNAME', 'vox2ai'),
    'site_access_password' => env('SITE_ACCESS_PASSWORD'),
];
