# Landing page VoxLocal

Site public réalisé avec **Laravel 13 / Blade, Tailwind CSS 4, Alpine.js,
Motion et Vite**. Le nom affiché « Vox2AI » reprend la maquette fournie ;
le nom du monorepo reste VoxLocal.

## Démarrage local

Environnement vérifié : PHP 8.5, Composer 2 et Node.js 24. Les dépendances
verrouillées nécessitent PHP 8.4 minimum et Node.js 22.12+ ou 24.

Depuis `landing-page/`, pour une première installation :

```powershell
composer install
Copy-Item .env.example .env
php artisan key:generate
npm ci
npm run build
php artisan serve --host=127.0.0.1 --port=8000
```

Ouvrir http://127.0.0.1:8000. Ne pas écraser un `.env` déjà configuré.
Pour développer avec rechargement automatique après l'installation :

```powershell
composer run dev
```

Cette commande lance uniquement Laravel et Vite, y compris sous Windows.
La landing page utilise les sessions et le cache fichier : aucune base de
données, aucun worker ni service externe n'est requis à ce stade.

## Intégration

- `resources/views/home.blade.php` : page, métadonnées et sections.
- `resources/views/components/` : marque et lien de téléchargement réutilisables.
- `resources/css/app.css` : composition desktop, tablette et mobile.
- `resources/js/app.js` : menu Alpine et apparitions Motion, désactivées si
  l'utilisateur préfère réduire les animations.
- `resources/js/hero-video.js` : lecture du fond animé et bouton pause / lecture.
- `public/images/voice-wave.webp` : conversion optimisée du PNG sans texte fourni
  à la racine de ce dossier. Les PNG originaux restent les références.
- `public/videos/voice-wave-1080p.mp4` : boucle fournie de 7,04 s, H.264,
  1920 × 1080, 24 images/s, sans audio, environ 3,1 Mo. Version 1080p retenue
  pour sa netteté et son poids (la source 4K pèse environ 16,9 Mo). Remuxage
  `faststart` sans réencodage pour préserver la qualité et démarrer rapidement.
- `public/images/voice-wave-poster.webp` : première image de la vidéo, environ
  60 Ko, pour un passage doux du fond fixe à la vidéo.

La première section reproduit la maquette. Les sections suivantes constituent
une proposition de contenu pour rendre les ancres du menu utilisables ; leur
texte est à valider avant publication. Aucun avis client ni tarif n'est inventé.
Le fond vidéo démarre automatiquement en boucle, en silence et dans la page.
Une transition douce révèle la vidéo une fois sa lecture commencée. Le bouton
pause / lecture, traduit en FR / EN, permet de figer l'animation. La lecture
se suspend lorsque le premier écran n'est plus visible ou lorsque l'onglet est
masqué. Une pause demandée par l'utilisateur est conservée tant que la page
reste ouverte, même après un défilement hors écran.

Sans JavaScript, en cas d'échec de lecture, avec la réduction des animations,
l'économie de données ou une connexion signalée 2G, l'image fixe reste visible.
Aucun MP4 n'est demandé initialement dans ces trois derniers modes : son URL
n'est attachée à la vidéo que lorsque la lecture est autorisée. Si le navigateur
bloque la lecture automatique, le bouton permet de la lancer manuellement.
Le texte est du HTML ; la police Inter est hébergée localement. La FAQ utilise
`details` / `summary` et reste utilisable sans JavaScript.

### Langues

Les versions `/fr` et `/en` sont rendues côté serveur. Le sélecteur FR / EN de
l'en-tête reste visible sur mobile et fonctionne sans JavaScript. Les textes,
libellés accessibles et métadonnées sont regroupés dans `lang/fr/landing.php`
et `lang/en/landing.php`. Les ancres de section sont communes aux deux versions.

La racine `/` redirige vers le français lors de la première visite, puis vers
la dernière langue consultée, mémorisée un an dans le cookie `site_locale`.
Une URL explicite prime toujours sur ce choix. Les autres langues renvoient 404.
Chaque version possède sa canonical, ses liens `hreflang`, son attribut HTML
`lang` et ses métadonnées Open Graph traduites.

Renseigner `WINDOWS_DOWNLOAD_URL` dans `.env` avec l'URL publique HTTPS du
programme d'installation. En son absence, les boutons conduisent à une section
annonçant la préparation du téléchargement. Après changement d'une configuration
mise en cache, exécuter `php artisan config:clear`.

## Vérification

```powershell
npm run build
php artisan test
composer validate --no-check-publish
php artisan view:cache
```

Les tests HTTP vérifient les deux langues, la préférence mémorisée, les URLs
non prises en charge et les deux états du téléchargement, sans dépendre du build Vite.
Contrôle navigateur initial effectué sous Edge : largeurs 320, 390, 768, 1024,
1440 et 1672 pixels, menu mobile / Échap, ancres, FAQ, contenu sans JavaScript
et préférence de mouvement réduit.
Les deux langues ont également été vérifiées sur ces six largeurs, avec le
sélecteur, sa mémorisation, le rechargement et le changement sans JavaScript.
Le fond animé a été vérifié sous Edge : démarrage silencieux, boucle, pause /
reprise, suspension hors écran, cadrage desktop et mobile, ainsi que les replis
sans JavaScript, en mouvement réduit, en économie de données, en 2G, sur erreur
de chargement et en cas de blocage de la lecture automatique.

## Périmètre et déploiement

Les comptes, abonnements, factures et licences seront ajoutés ultérieurement.
Le site est indépendant des applications Windows et iOS ; aucun couplage à leurs
sources ou à leurs builds n'est introduit.

L'hébergement et le déploiement restent à choisir. En production, servir
uniquement `public/`, construire les assets avec `npm ci` puis `npm run build`,
configurer `APP_URL`, `APP_ENV=production`, `APP_DEBUG=false` et une clé dédiée.
