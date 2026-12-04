# Landing page Vox2AI

Site public de **Vox2AI** réalisé avec **Laravel 13 / Blade, Tailwind CSS 4,
Alpine.js, Motion et Vite**. L'application s'appelait auparavant VoxLocal :
ce nom subsiste dans le projet .NET (`VoxLocal.csproj`, `VoxLocal.exe`) et
dans les noms des installateurs publiés.

## Démarrage local

Environnement vérifié : PHP 8.5, Composer 2 et Node.js 24. Les dépendances
verrouillées nécessitent PHP 8.4.1 minimum et Node.js 22.12+ ou 24.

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
- `public/images/voice-wave.webp` : conversion optimisée du visuel sans texte
  de la maquette.
- `public/videos/voice-wave-1080p.mp4` : boucle fournie de 7,04 s, H.264,
  1920 × 1080, 24 images/s, sans audio, environ 3,1 Mo. Version 1080p retenue
  pour sa netteté et son poids (la source 4K pèse environ 16,9 Mo). Remuxage
  `faststart` sans réencodage pour préserver la qualité et démarrer rapidement.
- `public/favicon.ico`, `favicon-*.png`, `apple-touch-icon.png`, `android-chrome-*.png`
  et `site.webmanifest` : icônes de marque Vox2AI, copiées sans retouche du dossier
  `web/` du pack d'icônes du 23/09/2026 (celle de l'app Windows vient du même pack).
  L'image de partage `og:image` reste le visuel large `voice-wave.webp`.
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

`WINDOWS_DOWNLOAD_URL` peut remplacer l'URL publique HTTPS de repli du programme
d'installation ; absente ou vide, elle conserve le candidat 1.2.0 connu. Le bouton passe par `/download/windows` : cette route choisit
d'abord le pointeur public `latest` alimenté par la release Windows automatisée,
puis revient à l'URL de repli si `latest` n'existe pas encore. En l'absence de
repli, les boutons conduisent à une section annonçant la préparation du
téléchargement. Après changement d'une configuration mise en cache, exécuter
`php artisan config:clear`.

## Vérification

```powershell
npm run build
php artisan test
composer validate --no-check-publish
php artisan view:cache
```

Les tests HTTP vérifient les deux langues, la préférence mémorisée, les URLs
non prises en charge, les deux états du téléchargement, les en-têtes de sécurité
et la limitation du mot de passe de prépublication, sans dépendre du build Vite.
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

### Laravel Cloud et vox2ai.com

Hébergement retenu : Laravel Cloud. Domaine prévu : `vox2ai.com`.
Ces réglages préparent la mise en ligne ; ils ne signifient pas que le site
ou le téléchargement sont déjà publiés.

Importer ce dépôt, branche `main`, et sélectionner `landing-page` comme racine
de l'application (support monorepo de Cloud).
Utiliser PHP 8.5 et Node.js 24 ; la racine web est `public/`.
La landing actuelle ne nécessite ni base de données ni worker.

Commandes de **build**, exécutées depuis cette racine :

```sh
composer install --no-dev --prefer-dist --no-interaction --optimize-autoloader
npm ci
npm run build
php artisan optimize
```

Laisser les commandes de **deploy** vides pour cette landing : aucune migration
n'est nécessaire. Les caches de configuration et de vues se construisent
pendant le build, pas dans une commande de deploy.

Variables de production à configurer dans Cloud :

```dotenv
APP_NAME=Vox2AI
APP_ENV=production
APP_DEBUG=false
APP_URL=https://vox2ai.com
APP_LOCALE=fr
APP_FALLBACK_LOCALE=fr
LOG_CHANNEL=stderr
LOG_LEVEL=warning
SESSION_DRIVER=cookie
SESSION_SECURE_COOKIE=true
CACHE_STORE=file
QUEUE_CONNECTION=sync
WINDOWS_DOWNLOAD_URL=https://fls-a2d13828-6ca1-4a27-88cb-52fcc1d9ad8b.laravel.cloud/1.2.0/VoxLocal-win-Setup.exe
SITE_ACCESS_USERNAME=vox2ai
SITE_ACCESS_PASSWORD=
```

Conserver une `APP_KEY` de production dédiée dans les secrets de Cloud, stable
entre les déploiements ; ne pas réutiliser ni committer la clé locale.
Les sessions cookie évitent de dépendre du disque d'une instance. Le cache
fichier, local à chaque instance et sans conséquence s'il est perdu, garde une
minute la vérification du pointeur `latest` et compte les échecs du mot de passe
de prépublication ; avec `array`, ces deux mécanismes repartiraient de zéro à
chaque requête. Revoir ces choix lors de l'ajout des comptes et de la facturation.

Pendant la prépublication, renseigner `SITE_ACCESS_PASSWORD` avec une valeur
secrète dans les variables de l'environnement Cloud. Le navigateur demandera
alors l'identifiant `SITE_ACCESS_USERNAME` (par défaut `vox2ai`) et ce mot de
passe avant d'afficher les pages. Après 30 échecs en une minute depuis la même
adresse IP, le site répond 429 jusqu'à la fin de la minute, même avec le bon mot
de passe. Ne jamais committer le mot de passe. La route
de santé `/up` reste publique pour Laravel Cloud. Pour ouvrir le site au public,
vider `SITE_ACCESS_PASSWORD` puis redéployer.

Vérifier d'abord `/up`, `/fr`, `/en` et les assets sur l'adresse de préproduction
fournie par Cloud. Ajouter ensuite `vox2ai.com` dans les domaines de
l'environnement et recopier **les valeurs DNS indiquées par Cloud** chez le
gestionnaire du domaine. Ajouter `www.vox2ai.com` avec redirection vers le
domaine principal si souhaité. Attendre la validation DNS et HTTPS, puis
contrôler les langues, le fond vidéo et le téléchargement sur le domaine réel.

### Distribution Windows

Contrat entre produits : le produit Windows possède les binaires, leur version,
la validation de l'installation et le flux de mise à jour. La landing ne compile
pas Windows et ne copie aucun fichier depuis `windows/bin/`. Sa route
`/download/windows` préfère l'URL publique stable
`…/latest/VoxLocal-win-Setup.exe` et conserve `WINDOWS_DOWNLOAD_URL` comme repli
tant que la première release automatisée n'a pas créé ce pointeur.

Le bucket public Laravel Object Storage `vox2ai_downloads` porte les fichiers
distribuables. `.github/workflows/windows-release.yml`, déclenché par un tag
`vX.Y.Z`, publie un installateur versionné immuable, le flux `/velopack/`, puis
le pointeur `/latest/VoxLocal-win-Setup.exe`. Le workflow refuse une version qui
ne correspond pas au projet et des secrets manquants. Pendant la prépublication,
un build non signé n'est permis que par opt-in et si la CI constate elle-même le
mot de passe du site (réponse 401) ; toute diffusion publique exige une signature
Authenticode valide. Une nouvelle version Windows ne nécessite donc aucun
changement ni redéploiement de la landing.

État du 23/09/2026 : l'environnement GitHub `windows-release` contient les quatre
secrets S3, et son diagnostic manuel a lu le bucket avec succès (run
`35922968197`). Les valeurs restent exclusivement dans les secrets GitHub ; en
particulier, `DOWNLOADS_AWS_BUCKET` reçoit l'identifiant interne `AWS_BUCKET`,
pas le nom visible `vox2ai_downloads`.

Le visiteur vient sur `vox2ai.com`, clique sur « Télécharger pour Windows »,
puis la route du site le redirige vers le fichier public courant. Aucun compte
GitHub n'est nécessaire : les binaires sont servis par le bucket, pas par les
releases du dépôt source.

Ne pas stocker l'installateur manuellement sur le disque d'une instance Cloud.
Un lien direct vers le bucket ne nécessite pas d'ajouter le SDK S3 au site.
Ne rendre publics que les fichiers destinés à la distribution : un bucket
public ne doit contenir aucun secret ni artefact interne.

Le téléchargement initial et les mises à jour automatiques sont deux circuits
distincts. Le candidat 1.2.0 est disponible dans le bucket public pour la
prépublication protégée par mot de passe. Son SHA-256 est
`7520DD9FBF881569DA7C0111A1B72D5E19820080784DCEF96FFAE6E3D289A2C0`.
Il n'est pas signé numériquement : la recette réelle de l'installateur, la
signature et le flux de mise à jour restent à traiter avant l'ouverture au
public, selon `windows/docs/SPEC.md`, section 12, et `windows/docs/TODO.md`.

Références : [monorepos](https://laravel.com/cloud/docs/monorepos),
[build et variables](https://laravel.com/cloud/docs/environments),
[domaines](https://laravel.com/cloud/docs/domains),
[stockage objet](https://laravel.com/cloud/docs/resources/object-storage).
