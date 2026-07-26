# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Le projet en une phrase

VoxLocal est une application Windows (C# 12 / .NET 8 / WPF) de dictée vocale dont la **transcription est 100 % hors ligne** — équivalent libre de Superwhisper — construite sur Parakeet TDT 0.6B v3 int8 via sherpa-onnx. La v1.0 est complète (tag `v1.0.0`) ; dernière version **publiée** : 1.1.0 (refonte visuelle Liquid Glass). En cours dans `main`, non publié : l'**aura d'énergie** (§7.11), la **refonte UI/UX de la fenêtre de paramètres** (§9.7), la **retouche IA des bulles** (§7.12) et la **retouche de la sélection au raccourci** (§7.13).

> **La formule « 100 % hors ligne » ne vaut plus telle quelle depuis le lot 17** : elle s'applique à la **transcription**, qui ne quitte jamais la machine. Deux fonctionnalités optionnelles font des requêtes réseau et elles seules : la vérification des mises à jour (§12.5) et la **retouche IA** (§7.12 pour une bulle, §7.13 pour la sélection — même service, même clé, deux points d'entrée), désactivée par défaut. Reformuler ainsi partout — SPEC §1.1 est déjà à jour, `docs/COMMERCIALISATION.md` reste à reprendre.

> **Version** : `<Version>` dans `VoxLocal.csproj` fait foi (elle était absente jusqu'en 1.1.0 — l'exe s'annonçait en 1.0.0.0 quelles que soient les versions publiées, Velopack lisant la sienne dans le paquet). À bumper de pair avec `installer/VoxLocal.iss` (`AppVersion`) et le défaut de `scripts/build-velopack.ps1` — **ces deux fichiers exigent le BOM UTF-8**, à restaurer après édition.

## État actuel (mis à jour le 26/07/2026)

Tout est **mergé dans `main`** (branche `auto-update` fusionnée en fast-forward, poussée sur `origin`). Livré : les 13 lots de la spec, le **lot 14** (serveur MCP `ask_user`, `docs/LOT14-JOURNAL.md`), le **lot 16** (post-traitement : fuzzy + hésitations + modes, `docs/LOT16-JOURNAL.md`), puis :

- **Audit de commercialisation** → `docs/COMMERCIALISATION.md` : licences = feu vert (modèle Parakeet CC-BY-4.0, VAD MIT, sherpa-onnx Apache-2.0, NuGet/.NET MIT → usage commercial OK, seule obligation = fichier d'attributions). Couvre aussi signature de code (Certum ~150 €/an), distribution (Merchant of Record : Paddle/Gumroad), clés de licence offline, juridique.
- **Installeur léger** (§3.2) : le modèle **n'est plus embarqué** (installeur ~72 Mo au lieu de 505). Il est **téléchargé au premier lancement** via `UI/ModelDownloadWindow` + `App.EnsureModelThenLoad` (réutilise `Services/ModelDownloader`, ex-« secours »).
- **Auto-update Velopack** (§12.5) : `Services/UpdateService` + hook `VelopackApp.Build().Run()` en tête de `Program.Main` + réglage `Behavior.CheckForUpdates`. Vérifie/télécharge en fond, applique à la fermeture sans redémarrage forcé.
- **Auto-update RÉEL et prouvé** (23/07/2026, soir) : flux Velopack **publié sur GitHub Releases** via `vpk upload github`. Boucle complète démontrée de bout en bout sur cette machine : 1.0.0 installée → détecte 1.0.1 → télécharge le **delta (~160 Ko)** → applique → rouvre en 1.0.1. `App.UpdateFeedUrl` = `.../releases/latest/download` (source web Velopack ; `releases.win.json` + nupkg servis à cette URL). **Publiées à ce jour : 1.0.0 → 1.0.3, puis 1.1.0 (26/07/2026).** Procédure : bumper la version (csproj + `.iss` + `build-velopack.ps1`), `.\scripts\build-velopack.ps1 -Version X.Y.Z`, puis `vpk upload github --outputDir installer\velopack-releases --repoUrl https://github.com/MicheHak/SpeachToText --token (gh auth token) --tag vX.Y.Z --releaseName "VoxLocal X.Y.Z" --merge true --publish true`. **Ne jamais vider `installer\velopack-releases\`** : c'est l'historique local dont `vpk` a besoin pour calculer les deltas.
- **Bulles de notes** (§7.9, 24/07/2026) : une dictée déclenchée sans champ de saisie focalisé ne se contente plus d'une copie presse-papiers — le texte s'affiche dans une bulle flottante persistante, glissable-déposable dans n'importe quel champ ou insérable d'un clic (« Insérer » réutilise `TextInjector`, seul chemin qui marche partout : le dépôt OLE n'est pas universel). Plusieurs dictées = plusieurs bulles empilées en bas à droite (plafond 5). `Core/FocusProbe.cs` (UI Automation) décide s'il y a un champ. **Piège vécu (25/07, corrigé en 1.0.3)** : la première règle acceptait « `TextPattern` présent ⇒ champ » — or Chromium/Electron l'exposent jusque sur des `ControlType.Group`, donc la sonde répondait *toujours* « champ » et aucune bulle n'est jamais apparue en une journée d'usage. Règle actuelle : **`ValuePattern` tranche dans les deux sens** (`IsReadOnly` faux ⇒ champ ; vrai ⇒ **pas** de champ — c'est ce qui identifie le corps d'une page web), `TextPattern` n'est plus consulté que sur `Document`/`Text` (Word, Windows Terminal). Le biais « dans le doute, on injecte » ne vaut plus que pour les **échecs** (timeout, exception). Vérifié sur Bloc-notes / VS Code / Windows Terminal (champ) et Calculatrice / page Chrome (pas de champ). Le journal donne processus + règle appliquée : s'en servir avant toute retouche. `UI/NoteBubbleWindow.xaml` + `UI/NoteBubbleManager.cs`. Désactivable (Paramètres → Badge) ⇒ retour exact au comportement v1.2.
- **Emplacement du modèle déplacé** (§3.2) : `SpeechEngine.ModelsRoot` = `%LOCALAPPDATA%\VoxLocalData\models` — **hors** de la racine que Velopack possède (`%LOCALAPPDATA%\VoxLocal`), pour survivre à install/update/**désinstall**. Migration auto une-fois via `SpeechEngine.MigrateLegacyModelIfNeeded` (appelée dans `App.EnsureModelThenLoad`).

- **Langage visuel « Liquid Glass »** (§7.10, 26/07/2026) : refonte complète de l'interface sur `docs/liquid-glass-regles.md`. Tout vit dans `UI/Glass/`. Les trois points qui comptent : (1) **le flou est réel** — les fenêtres classiques passent par DWM (`DWMWA_SYSTEMBACKDROP_TYPE` = **Acrylic**, pas Mica : Mica ne floute que le fond d'écran, donc au-dessus d'une autre fenêtre il ne rend qu'une dalle grise), tandis que le badge et les bulles, fenêtres à couches que DWM refuse de flouter, **échantillonnent eux-mêmes** le fond par GDI (`BackdropSampler`, en mémoire, jamais sur disque, jamais transmis) pendant qu'ils sont encore à opacité 0 — d'où l'absence de clignotement ; (2) `Border.CornerRadius` est **proscrit** (coins circulaires) au profit de `SquircleBorder` ; (3) l'ordre des couches du matériau est structurant — fond → anneaux de réfraction → givre : inverser les deux derniers donne un cadre sombre autour d'une carte claire, pas du verre. **Piège vécu** : une machine dont les effets de transparence Windows sont coupés ne voyait que le mode dégradé opaque (« c'est juste blanc avec des coins arrondis ») — d'où le réglage `appearance.glassEffects` (Auto / Toujours / Jamais, Paramètres → **Apparence**, onglet ex-« Badge »). **Piège WPF** : les `Freezable` d'un `ControlTemplate` sont figés, animer un `ScaleTransform` de template lève une exception → `PressEffect`.

- **Aura d'énergie** (§7.11, 26/07/2026) : seconde couche visuelle empruntée au langage « Neural Expressive » de Gemini (Google I/O 2026), **empilée** sur Liquid Glass sans s'y substituer. `UI/Glass/AuraLayer.cs` + `GlassSurface.SetAura`. La règle d'articulation est la seule qui marche : **le verre reste achromatique, seule la lumière derrière lui change** — teinter le matériau en ferait un aplat coloré et tuerait la lecture du fond réfracté. Le halo raconte l'énergie : lent à l'écoute, **respirant au rythme du RMS réel du micro** pendant la parole (même mesure que le vumètre), cycle complet et rapide pendant le décodage, impulsion verte à l'injection. **Zéro rendu au repos** (mesuré : 0 ms de CPU sur 3 s badge caché ; ~6 % d'un cœur en dictée). Trois pièges vécus, tous dans `docs/SPEC.md` §7.11.4 : (1) le bord de la fenêtre **coupe net** ce qui dépasse de la marge → halo par anneaux concentriques, jamais par blobs libres ; (2) agrandir la silhouette anneau par anneau **empoisonne le cache de `Squircle`** (partagé, vidé quand il déborde) → les anneaux viennent d'une mise à l'échelle de l'unique géométrie du verre ; (3) l'ombre portée du verre est dessinée **par-dessus** l'aura et lui mange sa saturation — aux alphas initiaux le halo ne décalait le bleu que de 12/255 sur fond blanc, indiscernable d'une ombre froide. Réglage `appearance.aura` (Paramètres → Apparence), distinct de `glassEffects` ⇒ retour exact à l'apparence 1.1.0.
  - **Passe de finition sur maquette** (26/07, HTML fourni par l'utilisateur) : le halo est une **roue CONIQUE** qui tourne, pas un dégradé radial — WPF n'ayant pas de `conic-gradient`, elle est peinte une fois en 128 × 128 (`UI/Glass/ConicWheel.cs`), mise en cache par palette, et animée par la seule `RelativeTransform` de l'`ImageBrush`. Quatre pièges de plus, tous mesurés (SPEC §7.11.4, Annexe D 42-50) : (1) **empiler des anneaux donne des cernes visibles** — c'est structurel, ce sont des marches ; il faut un vrai `BlurEffect` sur `AuraLayer` (la règle 13.3 autorise un Effect **par élément**, celui du verre est ailleurs) ; (2) **deux roues contra-rotatives de même poids se moyennent vers le gris**, la seconde doit être une sous-couche à 0,42 ; (3) **dilater largement** les silhouettes, sinon la bande visible tombe dans la queue du flou à ~0,10 d'alpha ; (4) **l'ombre portée du verre se compose par-dessus l'aura** — l'agrandir pour imiter le `0 22px 44px -16px` du CSS a coûté les deux tiers de la saturation, le `-16px` étant un *spread négatif* que `DropShadowEffect` n'a pas. Horloge de l'aura à **20 Hz** (le flou se paie, la cadence ne se voit pas), incrément de phase compensé. Coût réel, **mesuré par A/B sur le réglage** et non par comparaison repos↔écoute (que le décodage partiel domine) : **250 ms sur 6 s, ~4 % d'un cœur**, pendant la dictée seulement.
  - **Seconde passe de fidélité** (Annexe D 51-60) : la roue tournait **5,5× trop lentement** (50 s le tour au lieu de 9 s — erreur de calcul entre incrément de phase, cadence d'horloge et coefficient). Et surtout, **le matériau est désormais toujours CLAIR** quel que soit le thème système (§7.10.11, arbitrage utilisateur sur la maquette) : d'où les jetons `Glass.OnMaterial.*` et les styles `Glass.Button.Material*`, indépendants du thème — sans eux, texte clair sur carte blanche en thème sombre. Le **givre est passé de ~0,33 à 0,76-0,92** : au-dessus d'une interface dense on lisait VS Code à travers la carte, alors que le seuil 4,5:1 était tenu — il se mesure sur une luminance moyenne et ne dit rien du détail haute fréquence qui transparaît. Bulles : aura **entretenue** mais réservée à la **plus récente** (sinon cinq flous tournent en continu), actions à gauche et fermeture isolée à droite. Badge : égaliseur 4 barres à l'écoute, légende rognée **par la tête**, largeur animée. Boutons de l'app en rectangle arrondi (rayon 13).

- **Fenêtre de paramètres — refonte UI/UX** (§9.7, 26/07/2026, sur maquette fournie par l'utilisateur) : `UI/SettingsWindow.xaml` réécrite (960 × 756, cinq onglets inchangés). Ce qui compte : (1) **un vocabulaire de contrôles unifié**, déclaré entièrement dans `UI/Glass/Theme.xaml` et jamais dans la fenêtre — booléen = **interrupteur** (`Glass.Switch`), choix court = **sélecteur segmenté** (`Glass.Segment`), nombre borné = **pas-à-pas** `− n +`, élément de liste = **jeton** cliquable qui rougit au survol (`Glass.Chip`), action destructrice = `Glass.Button.Danger` ; (2) une **barre d'état** permanente (état du moteur + « tout est traité localement » + accusé « Modifications enregistrées ») — la fenêtre n'a aucun bouton « Enregistrer », donc **tout passe par `SettingsWindow.Save()`**, jamais par `_settings.Save()` directement ; (3) un **réglage de thème par application** (`appearance.theme` Auto/Clair/Sombre → `GlassEnvironment.SetTheme`), qui ne touche que les fenêtres classiques — le badge et les bulles restent clairs (§7.10.11) ; (4) un **aperçu vivant du badge** dans l'onglet Apparence, seule `GlassSurface` d'une fenêtre classique (sans échantillonnage de fond elle rend son mode dépoli, ce qui est le rendu voulu), dont l'horloge d'aura ne tourne que pendant que l'onglet est affiché. **Pièges vécus** : le curseur d'opacité descendait à 40 % alors que `BadgeWindow` borne à 60 % — un tiers de course morte ; la liste de termes techniques (≈ 60 entrées livrées) repoussait le tableau des corrections deux écrans plus bas, d'où une zone défilante bornée **qui doit relayer la molette en butée** (un `ScrollViewer` imbriqué ne fait pas remonter l'événement) ; la pastille de l'interrupteur coulisse par `ThicknessAnimation` sur `Margin` et chaque animation est **doublée d'un Setter** (état statique à l'ouverture — les `Freezable` de template restent figés, cf. `PressEffect`).

- **Retouche IA des bulles** (§7.12, lot 17, 26/07/2026) : un bouton **IA** dans une bulle de note lance une **dictée d'instruction** (« mets ça au passé », « traduis en anglais ») ; le texte de la bulle + l'instruction partent à l'API Claude ; la réponse **remplace** le texte, avec « Annuler la retouche ». `Services/AiRewriteService.cs` (SDK NuGet `Anthropic`), `Services/CredentialStore.cs`, onglet Paramètres → **IA**. Plan et audit : `docs/PLAN-LOT17-RETOUCHE-IA.md`.
  - **Pourquoi l'instruction est dictée et non tapée** : une bulle porte `WS_EX_NOACTIVATE` + `Focusable="False"` (§7.9.3) — c'est ce qui permet à « Insérer » de retrouver la cible sans rien mémoriser. Windows ne donne **jamais** le focus clavier à une telle fenêtre : un champ de saisie y est **impossible**. La dictée contourne la contrainte sans y toucher. Ne pas « améliorer » ça en ajoutant un `TextBox` dans la bulle.
  - **Confidentialité** : désactivé par défaut, invisible sans clé API, rien ne part sans clic explicite ; journal = longueurs/modèle/durée/tokens, **jamais** le texte ni la clé. Bandeau « RETOUCHÉ PAR IA » permanent sur une bulle qui est passée par le réseau.
  - **Clé API** : chiffrée DPAPI (`CurrentUser`) dans `%APPDATA%\VoxLocal\credentials.dat` — **surtout pas** dans `settings.json`, qui est en clair et qu'on demande parfois à l'utilisateur d'envoyer pour diagnostic. Un déchiffrement qui échoue (autre compte Windows, fichier restauré) = « pas de clé », jamais une exception.
  - **Réutilise `DictationBroker`** (lot 14) avec deux écarts : silence initial **12 s** au lieu de 45 (l'utilisateur vient de cliquer, il sait quoi dire — les 45 s servaient à lire la question d'un agent) et `addToHistory: false` (une consigne n'est pas une transcription).
  - **Deux corrections de test terrain (26/07, à ne pas défaire)** : (a) le réglage initial `effort: low` + **thinking désactivé** (choisi pour la latence) rendait une **compression** au lieu d'une amélioration sur les demandes qui exigent du jugement → **thinking adaptatif + `effort: medium`**, et `max_tokens` doublé à 8192 puisque le plafond couvre raisonnement **et** réponse ; (b) l'instruction « améliore mon message **tel un** senior prompt engineer » produisait un texte *commençant par* « En tant que senior prompt engineer… » — le modèle prenait la persona pour du contenu → règle explicite dans le prompt système, le rôle décrit la **manière de travailler** et ne doit jamais apparaître dans le texte.
  - **Six pièges vécus**, tous dans SPEC §7.12.5 : (1) la bulle **change de hauteur** → `LayoutChanged` obligatoire, sinon elle chevauche ses voisines (même défaut qu'au §7.9.7) ; (2) l'échantillon du fond devient périmé → rejouer `ReseatBackdrop()` ; (3) trois chemins lisaient `_text` directement → point de passage unique `SetText()` ; (4) `EnforceCap` fermait la bulle **en cours de retouche** → une bulle occupée est protégée comme une bulle détachée ; (5) **deux `Glow()` enchaînés ne s'enchaînent pas** — le second remplace le premier, donc l'impulsion de succès était invisible → retombée différée ; (6) **la barre d'actions débordait** une fois « Annuler » affiché (quatre boutons dans 376 de large, pire en « texte grand ») → `WrapPanel` + libellé court, avec un test qui mesure la géométrie après rendu.
  - **API** : `claude-sonnet-5` par défaut (Opus 5 / Haiku 4.5 au choix), `effort: low` + **thinking désactivé explicitement** (il est actif par défaut quand le champ est omis, et l'utilisateur attend devant une bulle), **sortie structurée** `{text}` plutôt qu'un prompt anti-préambule (le *prefill* d'assistant renvoie 400 sur les modèles actuels). Le texte de la bulle est passé comme **donnée délimitée**, jamais comme consigne (il sort d'un micro).

- **Retouche de la sélection au raccourci** (§7.13, lot 18, 26/07/2026) : un **second raccourci global** (défaut `Ctrl+Alt+²`, désactivé par défaut) retouche le texte **sélectionné dans n'importe quelle application** — sélectionner, presser, dire « traduis en anglais », la sélection est remplacée. Aucun MCP : transformer un texte est du travail de modèle pur. Plan : `docs/PLAN-18-RETOUCHE-SELECTION.md`. Une seule brique neuve, `Core/SelectionCapture.cs` ; `AiRewriteService`, `DictationBroker`, `TextInjector` et `FocusProbe` sont réutilisés **inchangés**.
  - **Le piège central** : `Ctrl+C` sur une sélection vide est un **no-op silencieux** — sans sentinelle on retoucherait le texte copié une heure plus tôt et on l'écraserait par-dessus la sélection supposée. D'où `GetClipboardSequenceNumber()` : pas de changement de séquence, pas de retouche.
  - **Garde structurelle** : rien n'est capturé quand la fenêtre au premier plan est une **console** (`ConsoleWindowClass`, `CASCADIA_HOSTING_WINDOW_CLASS`) — `Ctrl+C` y interrompt le processus en cours.
  - **Deux corrections trouvées à l'implémentation** (Annexe D 74-77) : (a) le plan posait **deux** gardes d'entrée incompatibles — `FocusProbe` ne garde pas l'entrée, il choisit la **remise** (champ éditable ⇒ injection, lecture seule ⇒ bulle), sinon le cas « page web » serait inatteignable ; (b) au déclenchement **les modificateurs du raccourci sont encore enfoncés**, donc un `Ctrl+C` immédiat part en `Ctrl+Alt+C` → attente de leur relâchement, comme avant le `Ctrl+V` de l'injection.
  - **`HotkeyManager` tient désormais N raccourcis identifiés** (§6.7) : `MOD_NOREPEAT`, debounce 250 ms et restauration sur conflit sont **par identifiant** — un debounce global rendrait le second raccourci muet 250 ms après le premier. Le lot 19 n'aura qu'un enregistrement de plus à faire.
  - **`BadgeWindow.ShowActivity` / `ClearActivity` / `FlashActivity`** (§7.13.5) : pendant l'appel réseau la machine à états est à `Idle` et le badge serait invisible. Ne **jamais** passer par `Error` (retour auto après 3 s + sons de fin : un appel réseau sonnerait comme une fin de dictée) ni par `Processing` (transition refusée depuis `Idle`). `FlashActivity` (Annexe D 88) est né d'un test terrain : « Aucun texte sélectionné » partait en notification de la zone de notification, **hors du regard** — trois appuis à l'aveugle, et la conclusion « le raccourci ne marche pas » alors que le journal montrait trois refus corrects. Un refus s'affiche 2,2 s sur le badge, sans points animés. Le lot 19 étoffe encore cette API (`UpdateActivity`, restauration après une dictée).

- **Actions dictées** (§7.14, lot 19, 26/07/2026) : un bouton **⚡ Agir** dans une bulle lance une dictée d'instruction (« crée un ticket pour ça »), qui **exécute réellement** l'opération dans un service tiers, sous confirmation par clic. Plan : `docs/PLAN-19-ACTIONS-MCP.md` — **dont la décision D1 est caduque**, lire son encadré de tête.
  - **Décision D1′ : l'action passe par le CLI Claude Code, pas par le connector MCP de l'API.** La voie connector a été écrite, testée sur Linear, et abandonnée : elle exige que **VoxLocal** détienne un identifiant par service, alors que Linear, Sentry, higgsfield et Gmail sont **déjà autorisés dans le compte Claude** de l'utilisateur — deux surfaces d'autorisation disjointes, un lot OAuth complet à écrire, une seconde autorisation à demander par service. `claude mcp list` les rend `✔ Connected` : la délégation réutilise une autorisation déjà accordée. Corollaire : **aucun secret tiers côté VoxLocal** (§10.5), et **les actions ne consomment pas la clé API** du §7.12.
  - **La barrière n'est PAS `--allowedTools`** — mesuré (Annexe D 89) : avec `--allowedTools ToolSearch`, `init.tools` contient toujours `Bash`, `PowerShell`, `Write`, `Edit`. L'allowlist **pré-approuve**, seul `--disallowedTools` **retire**. Et une denylist « disque » ne suffit pas (Annexe D 90) : `Artifact` publie sur le web, `CronCreate` programme, `Workflow`/`Task` délèguent. Règle : **tout est refusé sauf `ToolSearch`**, plus un **reçu vérifié à chaque appel** — l'événement `init` est relu et l'appel est **abandonné** s'il expose autre chose qu'attendu. C'est le seul contrôle qui survive à une mise à jour du CLI ou à un `permissions.allow` dans les réglages personnels de l'utilisateur.
  - **`ToolSearch` doit être autorisé**, sinon rien ne marche : les outils des connecteurs de compte sont **chargés à la demande**. Conséquence (Annexe D 91) : ils ne sont énumérables ni par `claude mcp list` ni par `init` — la liste s'obtient par un **appel de découverte** conduit par le modèle, mise en cache dans `settings.json`, rafraîchie par bouton.
  - **Deux appels, une confirmation** (§7.14.5) : appel 1 avec l'allowlist de **lecture** seule → proposition `{résumé, outil, cible}` → la bulle affiche le résumé **et le nom de l'outil** → clic → appel 2 (`--resume` de la même session) avec la lecture **plus l'unique outil confirmé**, jamais l'allowlist d'écriture entière.
  - **Pièges** : `claude` n'est pas un `.exe` (npm → `%APPDATA%\npm\claude.cmd`, donc lancement via `cmd.exe`, donc **prompt par stdin** et jamais en argument) ; `--strict-mcp-config` **supprimerait** les connecteurs du compte ; `mcp__voxlocal__*` n'est **jamais** autorisé (interblocage garanti : `ask_user` ouvrirait une bulle pendant que la bulle appelante attend) ; pas de sortie structurée garantie, d'où une analyse tolérante et un échec explicite. Répertoire de travail **fixe et vide** : `%LOCALAPPDATA%\VoxLocalData\agent`.
  - **Défaut réel corrigé au passage** : `NoteBubbleManager.EnforceCap` retombait sur `?? _bubbles[0]` et fermait donc une bulle **occupée** quand aucune n'était libre. Le plafond est cosmétique, perdre une action en cours ne l'est pas : dépassement toléré.

**Reste à faire (voir `docs/PLAN-AUTOUPDATE.md`)** : **retirer l'ancienne install Inno** — ⚠️ son uninstaller est devenu **dangereux** (`DelTree` de `%LOCALAPPDATA%\VoxLocal`, qui est maintenant la racine Velopack) : le retirer chirurgicalement, pas via son uninstaller. Repointer la clé Run « démarrer avec Windows » (pointe encore vers l'exe Inno) vers le stub Velopack. Puis migrer vérif VC++ + « démarrer avec Windows » dans l'app, et **signer** (certificat Certum).

## Règle n° 1 : la spec est normative

**`docs/SPEC.md` (v1.6) fait autorité sur toute décision technique.** Chaque choix y est arrêté et référencé dans le code par des commentaires `§x.y`. Le flux de travail établi : toute divergence découverte à l'implémentation ou au test terrain est d'abord **documentée dans la spec** (encadré « Correction v1.2 (test terrain) » avec justification), puis appliquée au code. Ne jamais corriger silencieusement. `docs/PROMPT.md` liste les pièges historiques ; l'Annexe D de la spec journalise toutes les corrections.

## Commandes

Le SDK .NET et Inno Setup sont installés **en mode utilisateur, hors PATH** sur cette machine :

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
$iscc   = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"

# Compiler (arrêter d'abord l'app : instance unique + verrou de fichiers)
Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue
& $dotnet build VoxLocal.csproj -c Release --no-restore

# Publier le single-file (sortie : bin\Release\net8.0-windows\win-x64\publish\VoxLocal.exe, ~77 Mo)
& $dotnet publish VoxLocal.csproj -c Release --no-restore

# Chaîne complète exe + installeur Inno LÉGER (~72 Mo : le modèle n'est plus embarqué,
# il se télécharge au premier lancement — §3.2). Options : -SkipInstaller, -DeployModel.
.\scripts\build.ps1

# Installeur Inno seul
& $iscc installer\VoxLocal.iss   # → installer\Output\VoxLocal-Setup-1.0.0.exe

# Packaging Velopack (auto-update, §12.5) : publie EN DOSSIER + vpk pack → installeur
# auto-updatable + flux RELEASES dans installer\velopack-releases\ (n'installe rien).
# Prérequis : dotnet tool install -g vpk --version 1.2.0
.\scripts\build-velopack.ps1 -Version 1.0.0
```

Il existe une **suite de tests** (xUnit, 90 tests) — cette page affirmait le contraire jusqu'au lot 18 :

```powershell
& $dotnet test Tests\VoxLocal.Tests.csproj
```

Elle couvre le **post-traitement** (lot 16), le **chiffrement DPAPI** (lot 17), les **réglages** de la retouche de sélection (lot 18) et des **tests de fumée d'interface** qui construisent réellement une bulle et la fenêtre de paramètres sur un thread STA — une clé de style inexistante ne se voit ni à la compilation ni au démarrage. L'un d'eux **mesure la géométrie** de la barre d'actions d'une bulle après rendu, dans son pire cas (IA + Agir + Annuler + Insérer + Copier) : c'est le seul garde-fou contre le débordement du §7.12.5. Elle **n'atteint jamais le réseau, ni le micro, ni un processus externe** : tout le reste se valide à la main.

```powershell
# Transcription d'un WAV sans micro ni UI (sortie dans un fichier texte)
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe --transcribe `
  "$env:LOCALAPPDATA\VoxLocalData\models\sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8\test_wavs\fr.wav" sortie.txt

# Journal du jour — transitions d'état, métriques, RMS micro, gain AGC ; JAMAIS de texte transcrit
Get-Content "$env:LOCALAPPDATA\VoxLocal\logs\voxlocal-$(Get-Date -Format 'yyyy-MM-dd').log"
```

Emplacements de données : modèle dans `%LOCALAPPDATA%\VoxLocalData\models\` (~650 Mo, **hors git**, **hors racine Velopack** — §3.2, pour survivre à la désinstall ; **téléchargé au 1er lancement** ; `installer/payload/models/` n'est **plus embarqué** dans l'installeur, il ne sert plus qu'au test local `build.ps1 -DeployModel`) ; réglages dans `%APPDATA%\VoxLocal\settings.json` ; historique dans `%APPDATA%\VoxLocal\history.json`.

Particularités de cette machine :
- `curl.exe` échoue en TLS sans `--ssl-no-revoke`.
- **`git push`/`fetch` échoue en OpenSSL** (« unable to get local issuer certificate ») → backend **schannel** (déjà réglé en local : `git config --local http.sslBackend schannel` ; sur un nouveau clone, réappliquer). Remote : `origin` = `github.com/MicheHak/SpeachToText`.
- **`vpk`** (Velopack CLI 1.2.0, `%USERPROFILE%\.dotnet\tools\vpk.exe`) est framework-dependent : lui exposer `DOTNET_ROOT`=`%LOCALAPPDATA%\Microsoft\dotnet` + PATH avant appel (fait par `build-velopack.ps1`), sinon « You must install .NET ».
- **`gh`** (GitHub CLI) est authentifié comme `MicheHak` (scope `repo`) — utilisable pour les releases.

## Architecture — la vue qui demande de lire plusieurs fichiers

`App.xaml.cs` est la racine de composition (pas de conteneur DI) : il crée tout et câble les événements. Le pipeline d'une dictée :

```
HotkeyManager (fenêtre message-only, WM_HOTKEY + debounce 250 ms)
  → App.ToggleDictation (mémorise GetForegroundWindow = cible d'injection)
    → TranscriptionSession.TryStart          ← ORCHESTRATEUR CENTRAL
        AudioCapture : WASAPI partagé → mono (moyenne) → 16 kHz → AGC ×15 max → anneau 60 s
        VAD Silero : blocs de 512 échantillons EXACTEMENT, segments clos sur pause 400 ms ou 30 s
        Segments clos → décodage FIFO (instance « finale ») → accumulateur
        Boucle partielle (thread BelowNormal, instance « partielle ») → aperçus gris du badge
        Fin (raccourci / silence 2 s / Échap / 55 s) → redécodage intégral si ≤ 20 s de parole
        VocabularyService (§9.6) : règles de remplacement utilisateur sur le texte final
    → TextInjector (thread STA : presse-papiers + Ctrl+V, réactivation de la cible si besoin)
    → HistoryService (toujours AVANT l'injection : le texte n'est jamais perdu)
BadgeWindow et l'icône de zone de notification ne font qu'écouter StateChanged + les événements de texte.
```

Points structurants :

- **`StateMachine` (Core/AppState.cs)** sérialise les transitions sous verrou et lève `StateChanged` dans l'ordre ; le tableau des transitions autorisées est celui du §4.3. Tout le monde s'y abonne (badge, tray, sons, hook Échap).
- **Threading** : les événements de session/capture/périphériques arrivent sur des threads audio, COM ou de travail — tout abonné UI doit marshaler via `Dispatcher.BeginInvoke`. Le VAD et l'audio de session vivent sous `_vadGate` ; les décodages finaux sont sérialisés par chaînage de tâches (jamais deux appels concurrents sur une même instance sherpa-onnx).
- **Deux instances `OfflineRecognizer`** (SpeechEngine) : finale (threads = cœurs/2, borné 8) et partielle (cœurs/4, borné 2), chargées séquentiellement, résidentes. `LowMemoryMode` supprime la partielle.
- **Confidentialité, non négociable** : l'audio n'est jamais écrit sur disque (buffer de session effacé à chaque fin), le journal ne contient jamais de texte transcrit (uniquement des longueurs et durées).
- **Provisioning du modèle (§3.2)** : `App.EnsureModelThenLoad` (déclenché par `Dispatcher.BeginInvoke` en fin d'`OnStartup`) — si `SpeechEngine.Validate()` échoue (installeur léger, 1er lancement), `UI/ModelDownloadWindow` télécharge le modèle via `Services/ModelDownloader`, puis `App.StartModelLoad` charge le moteur. Sinon, chargement direct.
- **Auto-update (§12.5)** : `Services/UpdateService` (Velopack) — vérifie/télécharge en fond une fois le moteur prêt (si `Behavior.CheckForUpdates`), applique à la fermeture via `ApplyPendingOnExit`/`WaitExitThenApplyUpdates` (pas de redémarrage forcé). Garde `IsInstalled` → **no-op** hors installation Velopack (donc inactif sur un build de dev ou un install Inno).
- **La fenêtre message-only de HotkeyManager** est aussi le réceptacle d'Échap (PostMessage depuis le hook `WH_KEYBOARD_LL`) et de `WM_POWERBROADCAST` (via `RegisterSuspendResumeNotification`). C'est le seul HWND « système » de l'app.

## Pièges vérifiés à ne pas réintroduire

Chacun a réellement cassé quelque chose pendant le développement :

- `IncludeNativeLibrariesForSelfExtract` + `EnableCompressionInSingleFile` dans le csproj — sans eux : DLL ONNX absentes / exe de 176 Mo.
- H.NotifyIcon 2.1.3 : affecter la propriété **`Icon`** (System.Drawing) — `IconSource` rejette toute image générée en mémoire (`NotImplementedException`).
- Reprise de veille : **`RegisterSuspendResumeNotification`** obligatoire — un `WM_POWERBROADCAST` nu n'atteint jamais une fenêtre message-only.
- Résolution du modèle **par motif, y compris le nom du dossier** (l'archive se décompresse en `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8`).
- Périphérique par défaut : rôle **`Console`** (celui des Paramètres son de Windows), pas `Communications`.
- Badge : `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` + `Focusable=False` partout — sinon l'injection atterrit dans le badge.
- Injection : la cible est **réactivée** (`SetForegroundWindow` après entrée synthétique) si elle a perdu le premier plan ; l'injection a **toujours** lieu même si le presse-papiers contenait du non-texte (seul le texte est restauré).
- VAD : blocs de 512 échantillons exactement (accumulateur amont), dernier bloc complété de zéros avant `Flush()`.
- Ne jamais appeler `_capture.Stop()` depuis le thread audio (interblocage WASAPI) — passer par un thread de travail, comme `FinalizeSession`.
- `File.Replace` échoue si la destination n'existe pas : `File.Move` à la première écriture.
- Hook clavier : référence forte au délégué, `CallNextHookEx` systématique, uniquement un `PostMessage` dans le callback.
- **BOM UTF-8 obligatoire** sur `scripts/*.ps1` (lus par Windows PowerShell 5.1) et `installer/*.iss` (lus par ISCC) : les outils d'édition retirent le BOM → parsing PowerShell cassé / accents mojibake. Restaurer après édition (lire en UTF-8, réécrire en UTF-8 **avec BOM** + CRLF).
- **Velopack ≠ single-file** : `build-velopack.ps1` publie **en dossier** (`-p:PublishSingleFile=false`) pour des mises à jour delta légères ; l'installeur Inno (`build.ps1`) reste en single-file. Deux chaînes de build distinctes, ne pas les mélanger.

## Corrections issues des tests terrain (comprendre avant de « simplifier »)

Trois mécanismes du pipeline ont l'air d'être de la sur-ingénierie mais corrigent des défauts observés au micro réel (journalisés en Annexe D de la spec) :

1. **AGC logiciel** (AudioCapture) : le micro de la machine de test sort ~1-3 % de l'amplitude utile ; sans gain, le VAD rate la parole et le modèle hallucine en anglais.
2. **Redécodage intégral en fin de session** (≤ 20 s de parole) : les segments décodés isolément produisent une ponctuation hachée (« Le nouveau. Repertoire. ») et perdent les mots courts aux frontières. Le texte final vient d'une passe unique sur tout l'audio ; la concaténation de segments (rembourrés 250/150 ms) ne sert qu'au-delà de 20 s.
3. **Silence à deux niveaux** : 400 ms clôt un segment (la session continue), seul `AutoStopSilenceMs` (2 s, désactivable) termine la dictée. Revenir au « 400 ms = fin » couperait la dictée à chaque respiration.

Limite connue, côté modèle et non côté code : le mélange FR/EN dans une phrase (« merge » → « marge », charabia sur les enchaînements anglais). Atténuation livrée : le **vocabulaire personnel** (§9.6, onglet Paramètres → Vocabulaire) corrige les erreurs stables. Les hotwords sherpa-onnx (vraie polarisation du décodeur) sont **bloqués** : `modified_beam_search` hallucine sur ~20 % des requêtes avec ce modèle (issue k2-fsa/sherpa-onnx n°3267) — réévaluer à chaque montée de version de sherpa-onnx.

## Travaux planifiés

- **Auto-update — Phase 2 finale** (`docs/PLAN-AUTOUPDATE.md`) : retirer Inno Setup au profit de Velopack (migrer vérif VC++ / « démarrer avec Windows » / nettoyage désinstall), décider l'emplacement du modèle vs racine Velopack `%LocalAppData%\VoxLocal`, **signer** (certificat Certum — `docs/COMMERCIALISATION.md` §2), puis **publier le flux Velopack** sur GitHub Releases (`vpk upload github`) pour que les MAJ deviennent automatiques côté utilisateurs. La Phase 3 (héberger le modèle en propre + manifeste pour MAJ du modèle à distance) est optionnelle.
- **Lot 19 — actions dictées, reste à faire** : le **canal d'activité** du badge pour les opérations longues (`UpdateActivity` + restauration après une dictée, §7.14.6) et le **raccourci d'action dicté** sans sélection (dernière étape du plan). Le reste est livré, voir ci-dessus.
- **Lot 14 (MCP `ask_user`)** : **IMPLÉMENTÉ et mergé dans `main`** (`docs/LOT14-JOURNAL.md`). `docs/PLAN-LOT14-MCP.md` reste comme référence de conception ; **ne pas le re-suivre comme si rien n'était fait** (ses six pièges — stdout sacré, silence initial 15 s → 45 s, `forceAutoStop`, stdio obligatoire, description d'outil = prompt, ACL du pipe — ont été traités).

## Conventions

- **Tout est en français** : commentaires, journaux, UI, messages de commit. Les commentaires citent la section de spec concernée (`§5.6`) plutôt que de paraphraser.
- Versions NuGet épinglées (sherpa-onnx 1.13.4 minimum impératif : les versions antérieures à 09/2025 ont un bug de décodage TDT qui avale des mots).
- L'arborescence suit le §4.1 de la spec ; ne pas créer de nouveaux fichiers hors de cette structure sans le documenter.
