# PLAN — Installeur léger, modèle téléchargé au 1ᵉʳ lancement, et mises à jour automatiques

> **⚠️ STATUT AU 29/07/2026 — L'AUTO-UPDATE EST HORS SERVICE. La décision D2 ci-dessous (§3) est CADUQUE.** Le dépôt est passé **privé** le 26/07 ; le flux `.../releases/latest/download` répond **404** en anonyme, et `UpdateManager` interroge le flux sans jeton **par construction**. Tout ce qui est décrit plus bas comme « prouvé » l'a été alors que le dépôt était public : c'est exact **historiquement**, et inopérant aujourd'hui. Diagnostic complet, mesures, options d'hébergement chiffrées et recette de bascule : **[`PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md`](PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md)**. Ne pas dérouler le « Point de reprise » ci-dessous sans avoir tranché D-A de ce document.

> **Statut (23/07/2026, soir) : AUTO-UPDATE RÉEL — FAIT et PROUVÉ de bout en bout.** Flux Velopack publié sur GitHub Releases (`v1.0.0` + `v1.0.1`) ; l'app installée détecte, télécharge (delta ~160 Ko) et applique la mise à jour toute seule. Reste (non bloquant) : retirer l'ancienne install **Inno** (son uninstaller est devenu **dangereux**, voir plus bas), migrer « démarrer avec Windows » / VC++ vers Velopack, **signer**. Signature **reportée** (utilisateur unique).
> Objectif utilisateur : *« que ce soit simple, que l'utilisateur n'ait rien à faire »* — installeur léger, le modèle se télécharge tout seul, le logiciel se met à jour tout seul. **Atteint** (hors signature).

---

## Point de reprise — prochaine session (turnkey)

**Déjà fait & prouvé :** installeur léger 72 Mo + modèle au 1ᵉʳ lancement (Phase 1) ; intégration Velopack + auto-update **validé end-to-end en test local** (Phase 2). Release GitHub `v1.0.0` publiée avec l'installeur **Inno** (donc pas encore d'auto-update pour les téléchargeurs). Contexte complet : `CLAUDE.md` « État actuel » + §5 Phases ci-dessous.

**But de la reprise :** publier la version **Velopack** pour que l'auto-update fonctionne réellement (usage perso, signature reportée). **→ FAIT le 23/07/2026 (soir).**

1. ✅ **Installeur Velopack construit** : `.\scripts\build-velopack.ps1 -Version 1.0.0` (packId `VoxLocal` ; sortie `installer\velopack-releases\`). *(Note : `vpk pack` refuse si une release ≥ version traîne déjà dans le dossier de sortie — vider `installer\velopack-releases\` d'abord.)*
2. ✅ **Emplacement du modèle réglé** — **décision : déplacé hors de la racine Velopack.** `SpeechEngine.ModelsRoot` = `%LOCALAPPDATA%\VoxLocalData\models` (dossier voisin). Motif : packId `VoxLocal` ⇒ Velopack possède **tout** `%LOCALAPPDATA%\VoxLocal` (la désinstall efface la racine entière) ; l'y laisser exposait le modèle. `SpeechEngine.MigrateLegacyModelIfNeeded` (appelée dans `App.EnsureModelThenLoad`) déplace une fois un modèle laissé à l'ancien emplacement (renommage instantané, zéro retéléchargement). **Testé** : install / update / relance ne touchent pas les 641 Mo.
3. ✅ **Flux Velopack publié** sur `v1.0.0` : `vpk upload github --tag v1.0.0 --merge true --publish true` (repo `MicheHak/SpeachToText`, token via `gh auth token`). `releases.win.json` + nupkg joignables à `.../releases/latest/download/` (vérifié via `curl`).
4. ✅ **Réinstallé** avec `VoxLocal-win-Setup.exe` ; journal « aucune nouvelle version disponible » (⇒ `IsInstalled` vrai + flux joignable). *(Piège rencontré : un résidu du test local dans `%LOCALAPPDATA%\VoxLocal` fait afficher « déjà installé » au Setup → écarter le dossier avant de relancer.)*
5. ✅ **Test réel prouvé** : `build-velopack.ps1`/`vpk pack -Version 1.0.1` + `vpk upload github --tag v1.0.1 --publish true` → l'app 1.0.0 détecte 1.0.1, télécharge le **delta (~160 Ko)** et l'applique (`current\sq.version` passe à 1.0.1). Delta = 1 fichier modifié sur 480.
6. ✅ **1.1.0 publiée (26/07/2026)** : refonte visuelle Liquid Glass (§7.10). `build-velopack.ps1 -Version 1.1.0` puis `vpk upload github --tag v1.1.0 --releaseName "VoxLocal 1.1.0" --merge true --publish true`. Delta 1.0.3 → 1.1.0 = **5 fichiers modifiés sur 480, 218 Ko**. Flux vérifié : `releases.win.json` annonce 1.1.0 à `.../releases/latest/download/` (HTTP 200).
7. **Plus tard (non bloquant)** : retirer l'ancienne install **Inno** (voir avertissement ci-dessous), migrer « démarrer avec Windows » + vérif VC++ vers Velopack, **signer**.

**⚠️ Danger — uninstaller Inno :** l'ancien `installer/VoxLocal.iss` fait à la désinstallation un `DelTree(%LOCALAPPDATA%\VoxLocal)` (via un `MsgBox` « supprimer le modèle ? »). Or `%LOCALAPPDATA%\VoxLocal` est **désormais la racine de l'install Velopack**. **Ne PAS lancer l'uninstaller Inno tel quel** (un clic « Oui » effacerait l'install Velopack). Retirer Inno **chirurgicalement** (dossier `%LOCALAPPDATA%\Programs\VoxLocal` + clé Uninstall `{…}_is1` + clé Run) ou corriger d'abord le `.iss`. **La clé « démarrer avec Windows » (HKCU\…\Run\VoxLocal) pointe encore vers l'exe Inno** → à repointer vers le stub Velopack `%LOCALAPPDATA%\VoxLocal\VoxLocal.exe` (sinon le boot lance l'ancienne app).

**Pièges vécus :** ne PAS lancer le Setup Velopack via `Start-Process -Wait` (bloque) — lancer sans `-Wait` puis sonder ; l'install réussit quand même. L'auto-update ne s'applique qu'à une **sortie propre** (`App.ExitApplication`, menu tray « Quitter »), pas à un `Stop-Process` ; pour appliquer hors UI (testé) : `%LocalAppData%\VoxLocal\Update.exe apply --norestart --silent -p <nupkg>` (asynchrone « NoWait » : sonder `current\sq.version` ensuite).

---

## 1. Ce qu'on veut obtenir

1. **Installeur léger** (~77 Mo au lieu de 505 Mo) : il ne contient plus le modèle.
2. **Modèle téléchargé automatiquement** au premier lancement (barre de progression), puis résident.
3. **Mises à jour du logiciel automatiques et silencieuses** : l'utilisateur ne fait rien ; à la prochaine ouverture, l'app est à jour.
4. *(Optionnel, plus tard)* Pouvoir **mettre à jour le modèle à distance** sans republier l'app.

---

## 2. État actuel (vérifié dans le code)

> **Note (23/07/2026, soir) :** cette table est l'instantané **d'avant** les travaux d'auto-update. Pour l'état à jour, voir le « Point de reprise » en tête. Ce qui a changé depuis : le dossier du modèle (déplacé, ligne ci-dessous) ; le build/packaging (Velopack, plus `vpk`, cf. `scripts/build-velopack.ps1`). Les lignes Inno (VC++, « démarrer avec Windows », nettoyage désinstall) restent exactes tant que ces comportements n'ont pas été migrés dans l'app.

| Élément | Où | Comportement aujourd'hui |
|---|---|---|
| Dossier du modèle | [`Core/SpeechEngine.cs`](../Core/SpeechEngine.cs) `ModelsRoot` | `%LOCALAPPDATA%\VoxLocalData\models` (déplacé hors racine Velopack le 23/07 ; migration auto `MigrateLegacyModelIfNeeded`) |
| Validation du modèle | [`Core/SpeechEngine.cs:82`](../Core/SpeechEngine.cs#L82) | `Validate()` → liste les fichiers manquants |
| Chargement au démarrage | [`App.xaml.cs:154`](../App.xaml.cs#L154) | charge le modèle sur un thread de fond |
| Modèle absent au démarrage | [`App.xaml.cs:176-181`](../App.xaml.cs#L176-L181) | → état **Erreur** + notification « Modèle introuvable » (**ne télécharge pas**) |
| Téléchargeur (déjà écrit !) | [`Services/ModelDownloader.cs:33`](../Services/ModelDownloader.cs#L33) | `DownloadAndInstallAsync` : télécharge (k2-fsa GitHub), décompresse, valide, avec progression |
| Modèle embarqué dans l'installeur | [`installer/VoxLocal.iss:41-42`](../installer/VoxLocal.iss#L41-L42) | copie `payload\models\*` → `%LOCALAPPDATA%` (cause des 505 Mo) |
| Vérif. Visual C++ Redist | [`installer/VoxLocal.iss:63-94`](../installer/VoxLocal.iss#L63-L94) | l'installeur vérifie/propose le VC++ x64 |
| « Démarrer avec Windows » | [`installer/VoxLocal.iss:35`](../installer/VoxLocal.iss#L35), [`:50-53`](../installer/VoxLocal.iss#L50-L53) | case à cocher → clé de registre `Run` |
| Nettoyage à la désinstallation | [`installer/VoxLocal.iss:98-115`](../installer/VoxLocal.iss#L98-L115) | propose de supprimer le modèle |
| Build | [`scripts/build.ps1:80`](../scripts/build.ps1#L80), [`:147`](../scripts/build.ps1#L147) | `dotnet publish` single-file + `ISCC` |
| Config single-file | [`VoxLocal.csproj:13-16`](../VoxLocal.csproj#L13-L16) | `PublishSingleFile` + extraction des libs natives |

**Conclusion :** le point 2 (télécharger le modèle) est à ~80 % déjà là. Le gros du travail neuf, c'est l'auto-update (point 3), qui implique de **remplacer Inno Setup par Velopack**.

---

## 3. Décisions à prendre (⚠️ votre avis nécessaire avant la Phase 2)

| # | Décision | Options | Ma recommandation |
|---|---|---|---|
| **D1** | Outil d'installation & de mise à jour | Velopack (remplace Inno Setup) / rester sur Inno (pas d'auto-update) | **Velopack.** C'est le seul moyen d'avoir l'auto-update silencieux voulu. |
| **D2** | ~~Où publier les mises à jour du logiciel (le « flux »)~~ **CADUQUE — voir [`PLAN-23`](PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md) D-A** | **GitHub Releases** (gratuit) / serveur perso / S3 / R2 | ~~**GitHub Releases.**~~ La recommandation disait « public **ou privé** » : **c'est faux**, et ça a mis l'auto-update à terre le 26/07. Un flux Velopack est lu **sans authentification** ⇒ le dépôt qui l'héberge doit être **public**. Arbitrage rouvert : dépôt public dédié aux binaires / Cloudflare R2 / Azure Blob. |
| **D3** | Où héberger le **modèle** (Phase 3 seulement) | Rester sur k2-fsa GitHub / Hugging Face / Cloudflare R2 | Phases 1-2 : on **reste sur k2-fsa** (déjà codé, zéro coût). Phase 3 : **Hugging Face** si vous voulez le contrôle + les MAJ de modèle à distance. |

> Tant que D1/D2 ne sont pas tranchées, on peut déjà faire la **Phase 1** (elle ne dépend d'aucune des trois).

---

## 4. Architecture cible

```
Installeur Velopack (~77 Mo, code seul)
   └─ installe l'app dans %LocalAppData%\VoxLocal (par utilisateur, sans admin)

1er lancement
   └─ SpeechEngine.Validate() échoue (modèle absent)
        └─ écran « Téléchargement du modèle vocal… » (barre de progression)
             └─ ModelDownloader.DownloadAndInstallAsync()  ← déjà écrit
                  └─ modèle dans %LOCALAPPDATA%\VoxLocal\models → app prête

À chaque démarrage (silencieux, en fond)
   └─ Velopack : « une version plus récente existe ? »
        └─ si oui : télécharge le delta (quelques Mo) → appliqué au prochain lancement

(Optionnel Phase 3) au démarrage
   └─ lit model-manifest.json sur VOTRE hébergement
        └─ si nouveau modèle : télécharge + vérifie sha256 + remplace
```

**Séparation nette : le code se met à jour via Velopack ; le modèle est géré par l'app.** Le modèle (650 Mo) n'est donc **jamais** repackagé ni red(téléchargé) lors des mises à jour de code.

---

## 5. Phases (du plus simple au plus complet)

### Phase 0 — Documenter dans la spec (obligatoire, spec-first)
- Ajouter une section à [`docs/SPEC.md`](SPEC.md) décrivant : installeur léger, provisioning du modèle au 1ᵉʳ lancement, stratégie d'auto-update Velopack.
- Ajouter une entrée dans **l'Annexe D** (journal des corrections) expliquant le passage « modèle embarqué → modèle téléchargé » et « Inno Setup → Velopack ».
- Mettre à jour [`BUILD.md`](../BUILD.md) (le modèle n'est plus un prérequis du build de l'installeur).

### Phase 1 — Modèle téléchargé au 1ᵉʳ lancement + installeur allégé
*(Ne dépend d'aucune décision. Livre déjà « installeur léger + modèle auto ».)*

1. **Câbler le téléchargement au démarrage.** Dans [`App.xaml.cs`](../App.xaml.cs) autour de [`:154`](../App.xaml.cs#L154) : si `SpeechEngine.Validate()` échoue, **au lieu** de passer en Erreur ([`:176-181`](../App.xaml.cs#L176-L181)), lancer un flux « premier lancement » qui appelle `ModelDownloader.DownloadAndInstallAsync` avec une fenêtre de progression, puis recharge le moteur.
2. **UI de premier lancement.** Une petite fenêtre « Téléchargement du modèle vocal (~460 Mo, une seule fois)… » avec la barre de progression déjà fournie par le downloader (`IProgress<double>`).
3. **Robustesse** (car ça devient le chemin principal, plus un plan B) : gestion de la coupure réseau, **reprise/réessai**, message clair si hors ligne au 1ᵉʳ lancement. À renforcer dans [`Services/ModelDownloader.cs`](../Services/ModelDownloader.cs).
4. **Alléger l'installeur.** Supprimer la ligne modèle de [`installer/VoxLocal.iss:41-42`](../installer/VoxLocal.iss#L41-L42). L'installeur tombe à ~77 Mo. *(Étape jetée en Phase 2 quand Velopack remplace Inno — mais triviale, une ligne.)*
5. **Recette manuelle** : sur une machine/VM sans `%LOCALAPPDATA%\VoxLocal\models`, lancer l'exe → le modèle se télécharge → dictée fonctionne.

### Phase 2 — Auto-update du logiciel (Velopack) — *décisions D1 + D2 requises*

1. **Ajouter le paquet** `Velopack` (NuGet) au projet.
2. **Code de démarrage** (~15-20 lignes, tout début de `Program.Main`) : `VelopackApp.Build().Run();` puis un `UpdateManager` qui, en tâche de fond, vérifie le flux, télécharge et applique au prochain redémarrage. Ajouter une case **« Vérifier les mises à jour automatiquement »** dans les Paramètres (activée par défaut, désactivable — pour préserver la promesse « hors ligne »).
3. **Adapter le publish.** Pour que les mises à jour *delta* soient réellement légères, **désactiver `PublishSingleFile`** ([`VoxLocal.csproj:13-16`](../VoxLocal.csproj#L13-L16)) et publier en **dossier** (Velopack diffe fichier par fichier ; un seul gros .exe compressé changerait presque entièrement à chaque version → deltas inutiles). Les libs natives ONNX vivent alors simplement dans le dossier (plus besoin de l'auto-extraction single-file).
4. **Remplacer Inno Setup par `vpk pack`** dans [`scripts/build.ps1`](../scripts/build.ps1) : Velopack produit le `Setup.exe` **et** le flux de mise à jour à publier sur GitHub Releases.
5. **Migrer les 3 comportements que gérait Inno Setup :**
   - **VC++ Redist** ([`.iss:63-94`](../installer/VoxLocal.iss#L63-L94)) : soit vérifier/installer au 1ᵉʳ lancement de l'app, soit s'assurer que les libs ONNX embarquées n'en dépendent pas. **À valider par test.**
   - **« Démarrer avec Windows »** ([`.iss:50-53`](../installer/VoxLocal.iss#L50-L53)) : déplacer dans l'app (un réglage qui écrit/retire la clé de registre `Run` — cf. SPEC §943).
   - **Nettoyage du modèle à la désinstallation** ([`.iss:98-115`](../installer/VoxLocal.iss#L98-L115)) : via un hook de désinstallation Velopack, ou laisser le modèle (l'utilisateur peut le supprimer manuellement).
6. **Signer** le `Setup.exe` et les paquets de mise à jour (certificat du §2 de [`COMMERCIALISATION.md`](COMMERCIALISATION.md)). Velopack vérifie l'intégrité avant d'appliquer une MAJ → protège d'une fausse mise à jour.
7. **Recette manuelle** : installer la v1.0 ; publier une v1.1 sur le flux ; ouvrir l'app deux fois ; vérifier qu'elle passe en 1.1 toute seule, sans retélécharger le modèle.

### Phase 3 — (Optionnel) Héberger le modèle + MAJ du modèle à distance — *décision D3 requise*

1. **Héberger** l'archive du modèle chez vous (Hugging Face recommandé — gratuit, prévu pour ça, compatible CC-BY).
2. **Manifeste** `model-manifest.json` : `{ "version": "3.1", "url": "...", "sha256": "..." }`.
3. **Code** : au démarrage, comparer la version installée au manifeste ; si plus récent → télécharger, **vérifier le sha256**, remplacer. Réutilise le pipeline de [`Services/ModelDownloader.cs`](../Services/ModelDownloader.cs).
4. **Licence** : comme vous redistribuez le modèle, joindre l'attribution CC-BY à côté du fichier hébergé (voir §1.5 de [`COMMERCIALISATION.md`](COMMERCIALISATION.md)).

---

## 6. Pièges & risques identifiés (à ne pas découvrir en cours de route)

- **Single-file vs deltas** : garder `PublishSingleFile` tuerait l'intérêt des mises à jour delta (voir Phase 2.3). C'est le point technique le plus important.
- **Dépendance k2-fsa GitHub** (Phases 1-2) : si k2-fsa déplace/supprime la release, le 1ᵉʳ lancement casse. La Phase 3 (auto-hébergement) supprime ce risque.
- **1ᵉʳ lancement hors ligne** : sans réseau, pas de modèle. Prévoir un message clair + réessai (Phase 1.3).
- **VC++ Redist** : dépendance réelle des libs ONNX aujourd'hui couverte par Inno ; à re-couvrir avec Velopack (Phase 2.5) — **à confirmer par test**.
- **Emplacement d'installation** : Velopack installe par-utilisateur dans `%LocalAppData%` (pas `Program Files`). Cohérent avec l'actuel `PrivilegesRequired=lowest`, mais c'est un changement de convention à noter.
- **Confidentialité** : l'auto-update et le téléchargement du modèle sont des connexions réseau. **Aucune donnée utilisateur n'est envoyée**, mais formuler la promesse en « votre voix ne quitte jamais votre PC » et rendre la vérification de MAJ désactivable.
- **Pas de tests automatisés** : toute la validation est manuelle (build + install réels). Prévoir une VM propre pour tester les 1ᵉʳˢ lancements et les mises à jour.

---

## 7. Ordre d'exécution recommandé

1. **Phase 0** (spec) — rapide, obligatoire.
2. **Phase 1** (modèle au 1ᵉʳ lancement) — sans décision, gros gain immédiat (installeur léger).
3. **Décider D1 + D2**, puis **Phase 2** (Velopack, auto-update).
4. **Phase 3** plus tard, si/quand vous voulez maîtriser le modèle à distance (décision D3).

*Fin du plan. Rien n'a été codé, aucun outil acheté. Ce document est un plan d'exécution à valider.*
