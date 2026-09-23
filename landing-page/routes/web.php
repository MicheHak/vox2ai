<?php

use App\Http\Controllers\LandingPageController;
use Illuminate\Support\Facades\Route;

Route::get('/', [LandingPageController::class, 'redirect'])->name('home');
Route::get('/download/windows', [LandingPageController::class, 'downloadWindows'])
    ->name('download.windows');
Route::get('/{locale}', [LandingPageController::class, 'show'])
    ->whereIn('locale', ['fr', 'en'])
    ->name('landing.home');
