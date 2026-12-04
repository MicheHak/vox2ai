# PLAN 23 — Flux de mise à jour après le passage du dépôt en privé, et protection du binaire

> **Note de publication.** Le dépôt source a depuis été rendu public sous licence
> source-available ; les mentions « privé » ci-dessous décrivent l'état à la date de
> chaque entrée. Le flux de mise à jour, lui, ne dépend plus de la visibilité du dépôt.

> **Statut au 29/07/2026 : DIAGNOSTIC FAIT, MESURÉ, RIEN DE CODÉ.** Aucune ligne modifiée, aucun dépôt créé.
> Deux décisions attendent l'utilisateur (§4). Ce document est autoportant : il ne suppose pas d'avoir lu la conversation d'origine.

> **Suite (11/09/2026) — la part CODE est livrée, le §1 reste vrai.** L'audit Astra a repris ce
> diagnostic sous le nom **AST-13** ; la campagne `campagne-astra` en a corrigé ce qui pouvait
> l'être sans réseau ni décision d'hébergement (spec §12.5, Annexe D 181, journal
> `harness/PROGRESS.md` entrée `[C1]`) : l'adresse du flux n'est plus la constante
> d'`App.xaml.cs` citée ci-dessous mais une **configuration de build**, le flux est **injectable**
> (donc éprouvable sans réseau), aucun PAT n'est embarqué, et l'échec de vérification n'est plus
> une ligne de journal — les Paramètres montrent date, issue et version prête.
> **Rien d'autre n'a bougé** : la panne décrite au §1 dure toujours, les deux décisions du §4
> attendent toujours, et la recette du §5 reste à dérouler — **augmentée d'une recette N ⇒ N+1
> avec rollback**, sans laquelle AST-13 reste « préparé », jamais « corrigé ». Le §7 ci-dessous
> n'est pas réécrit : il dit ce qui était vrai le 29/07.

> **Décision (23/09/2026) — D-A est tranchée.** Le flux et les installateurs sont hébergés
> dans le bucket public Laravel Object Storage `vox2ai_downloads` (Cloudflare R2). Le dépôt
> source n'héberge plus le flux. La publication future est préparée par `.github/workflows/windows-release.yml` :
> tag `vX.Y.Z`, tests, packaging avec historique distant, signature obligatoire, chemins
> immuables et pointeur `latest`. Les secrets restent dans l'environnement GitHub
> `windows-release`. Une prépublication non signée est tolérée uniquement par opt-in et
> tant que la CI vérifie que le site répond 401 ; l'ouverture publique exige l'intégration
> du certificat Certum. Les secrets ont depuis été fournis ; restent humains la première
> publication, la recette N ⇒ N+1 et son rollback. Jusque-là le constat n'est pas fermé.

> **État du 23/09/2026 au soir.** Les quatre secrets S3 ont été enregistrés dans
> `windows-release`, avec la valeur interne `AWS_BUCKET` fournie par Laravel Cloud plutôt
> que le nom d'affichage du bucket. Le déclenchement manuel en lecture seule est vert
> (run `35922968197`). Il ne prouve encore ni l'écriture, ni le packaging distant, ni la
> mise à jour N ⇒ N+1 : ces preuves commencent avec la première release 1.2.1.

> **État du 24/09/2026.** La première publication réelle est acquise : le tag `v1.3.4`
> a produit le run vert `35928161332`, publié les chemins immuables, `/velopack/` et
> `/latest/`, puis relu le paquet avec contrôle SHA-256. L'écriture et le packaging distant
> sont donc prouvés. La recette applicative N ⇒ N+1 et son rollback restent les deux preuves
> nécessaires avant de fermer AST-13.

> **Recette montante du 24/09/2026 : VERTE.** L'installeur public 1.4.0 a remplacé
> l'installation 1.2.0, puis la 1.4.0 a détecté la release 1.4.1 publiée par le run
> `35967750687`. La vraie fenêtre a affiché la version, les deux choix et la progression ;
> le paquet delta a été appliqué, VoxLocal a redémarré, et l'exécutable actif portait
> `1.4.1+4f323982…`. Il reste à éprouver le rollback ; lui seul maintient ce plan ouvert.

---

## 1. Le constat — l'auto-update est mort, silencieusement

Le dépôt `MicheHak/SpeachToText` est passé **public → privé** le 26/07/2026. Aucune ligne de code n'a changé, et pourtant l'auto-update du §12.5 ne fonctionne plus pour aucune install déployée.

**Cause.** [`App.xaml.cs:46`](../App.xaml.cs#L46) déclare le flux :

```csharp
private const string UpdateFeedUrl = "https://github.com/MicheHak/SpeachToText/releases/latest/download";
```

`new UpdateManager(string)` ([`Services/UpdateService.cs:36`](../Services/UpdateService.cs#L36)) émet une requête HTTP **anonyme** — et c'est structurel, pas un oubli : le flux doit être lisible par des machines qui n'ont aucune identité GitHub.

**Mesuré le 29/07/2026, en anonyme :**

| Requête | Résultat |
|---|---|
| `GET .../releases/latest/download/releases.win.json` | **404** |
| `GET api.github.com/repos/MicheHak/SpeachToText/releases/latest` | **404** `"Not Found"` |
| `gh repo view --json visibility` | `PRIVATE` |

**La panne est invisible.** [`UpdateService.cs:56-60`](../Services/UpdateService.cs#L56-L60) avale l'exception (§13 — « une MAJ ne bloque jamais l'app ») et ne laisse qu'un `Mises à jour indisponibles : …` dans le journal. Le fail-open est correct et c'est **encore lui** qui rend la panne muette — même mécanique qu'à l'Annexe D 113, où onze appels en 400 n'avaient produit aucun signal.

## 2. Ce qui n'est PAS touché (vérifié, ne pas re-diagnostiquer)

| Élément | Pourquoi ça marche encore |
|---|---|
| **Téléchargement du modèle au 1ᵉʳ lancement** | [`Services/ModelDownloader.cs:16`](../Services/ModelDownloader.cs#L16) tape `github.com/k2-fsa/sherpa-onnx/...`, dépôt **tiers public**. Intact. |
| **`git push` / `fetch`** | authentifié. Aucun changement. |
| **`vpk upload github`** | jeton via `gh auth token` (scope `repo`). On peut toujours publier — dans un flux que personne ne peut lire. |
| **Le serveur MCP, les actions du lot 19** | sans rapport (autorisations du compte Claude, §7.14). |

## 3. Le piège de migration — à ne pas rater

**Une install existante ne peut jamais apprendre une nouvelle URL de flux**, puisqu'elle ne peut plus rien télécharger. Changer d'hébergement exige donc, en toute rigueur :

1. repasser le dépôt **public**,
2. publier une version portant la **nouvelle** URL,
3. laisser les clients la récupérer,
4. re-privatiser.

**Sans effet ici** : l'utilisateur a confirmé le 29/07 être **le seul installé**. La migration se règle par une réinstallation manuelle.

---

## 4. Les deux décisions en attente

### D-A — Où héberger le flux ? *(la décision D2 de [`PLAN-AUTOUPDATE.md`](PLAN-AUTOUPDATE.md#L64) est caduque : elle disait « GitHub Releases » en supposant le dépôt lisible)*

`vpk upload` sait viser cinq cibles (vérifié sur vpk 1.2.0) : `github`, `gitea`, `s3`, `az`, `local`.

| Option | Coût | Effort | Remarque |
|---|---|---|---|
| **(a) Dépôt GitHub public dédié** `MicheHak/VoxLocal-releases` | 0 € | ~10 min | **Recommandé.** C'est le schéma standard du closed-source : Obsidian distribue ainsi (`obsidianmd/obsidian-releases`, dépôt public sans une ligne de code). |
| **(b) Cloudflare R2** (`vpk upload s3`) | ~0 € (egress gratuit) | ~30 min | Aucune présence publique sur GitHub, flux indépendant, permet un `updates.voxlocal.app`. **À prendre le jour où tu vends.** |
| **(c) Azure Blob** (`vpk upload az`) | à l'usage | ~30 min | Équivalent à (b). |
| **(d) Ne rien faire** | — | 0 | L'auto-update reste mort et muet. |

**Pourquoi (a) n'expose pas le code — le mécanisme, pas la promesse.** `vpk upload github --help` n'offre que `--outputDir`, `--repoUrl`, `--token`, `--publish`, `--tag`, `--releaseName`, `--targetCommitish`. **Aucune option n'envoie de source** : l'outil appelle l'API GitHub, crée une *release* et y attache des fichiers. Il ne fait **jamais** de `git push`. Conséquences :

- l'arbre git du dépôt de flux reste **vide** (un README) ;
- les fichiers publiés sont des **assets de release**, canal distinct du code ;
- un **fork** GitHub ne copie **ni les releases ni leurs assets** — qui forke récupère le README, rien d'autre ;
- « public » = lecture pour le monde, **écriture pour le propriétaire seul**.

**Le seul chemin de fuite est humain** : un `git push` lancé vers le mauvais dépôt. Parade structurelle — **ne jamais ajouter le dépôt de flux comme remote du clone de travail** ; il n'a même pas besoin d'être cloné. `origin` reste `SpeachToText` (privé), `vpk` parle à l'autre dépôt en HTTPS avec le jeton.

> **Point commercial à trancher consciemment** : « téléchargeable publiquement » ≠ « gratuit ». Le verrou d'un logiciel payant est la **clé de licence dans l'app** (cf. notes de commercialisation hors dépôt, `Standard.Licensing`), pas la difficulté de télécharger l'installeur — modèle d'Obsidian, Sublime Text, WinRAR. Le seul cas qui imposerait (b) avec URLs signées, c'est vouloir réserver **l'installeur lui-même** aux acheteurs ; le flux de MAJ, lui, doit rester joignable par les clients installés de toute façon.

### D-B — Retirer le PDB du paquet ? (indépendant de D-A)

**Constat mesuré le 29/07** : `bin\Release\net8.0-windows\win-x64\velopack-publish\` contient

```
VoxLocal.dll   544 768 octets
VoxLocal.pdb    90 644 octets   ← empaqueté par vpk pack, livré à CHAQUE utilisateur depuis la 1.0.0
```

[`scripts/build-velopack.ps1:60-61`](../scripts/build-velopack.ps1#L60-L61) publie sans `DebugType` explicite. Or les symboles portables rendent à un décompilateur les **noms des variables locales** et la correspondance fichier/ligne. Sans eux, le code décompilé retombe sur `num`, `str2`, `flag`.

- **Gain** : le plus gros écart de lisibilité disponible, pour une ligne de build et **zéro risque de régression**.
- **Contrepartie honnête** : sans PDB à l'exécution, les traces d'exception perdent fichier et ligne (les **noms de méthodes subsistent**). L'app journalise ses exceptions (§13) — arbitrage à poser, pas à escamoter.

---

## 5. Recette de bascule (option (a), ~15 min) — turnkey

Pré-requis : `gh` authentifié comme `MicheHak` (déjà le cas).

1. `gh repo create MicheHak/VoxLocal-releases --public --description "Binaires et flux de mise à jour de VoxLocal (aucun code source)"`
   puis désactiver Issues / Wiki / Projects. **Ne pas** poser de *ruleset* sur les tags : `vpk` crée un tag par release.
2. **Ne pas cloner** ce dépôt, et surtout ne pas l'ajouter en remote du dossier de travail.
3. [`App.xaml.cs:46`](../App.xaml.cs#L46) → `https://github.com/MicheHak/VoxLocal-releases/releases/latest/download`
4. Mettre à jour la procédure de release dans [`CLAUDE.md`](../CLAUDE.md) (le `--repoUrl` y est écrit avec l'ancien dépôt) et le §12.5 de [`SPEC.md`](SPEC.md).
5. `.\scripts\build-velopack.ps1 -Version 1.2.0` — la version du `.csproj` est **déjà** à 1.2.0, non publiée.
   ⚠️ **Ne jamais vider `installer\velopack-releases\`** : c'est l'historique local dont `vpk` a besoin pour les deltas. Il est indépendant du dépôt visé, donc changer de dépôt ne coûte rien.
6. `vpk upload github --outputDir installer\velopack-releases --repoUrl https://github.com/MicheHak/VoxLocal-releases --token (gh auth token) --tag v1.2.0 --releaseName "VoxLocal 1.2.0" --merge true --publish true`
7. **Vérifier en anonyme** : `curl.exe -sS -o NUL -w "%{http_code}" -L --ssl-no-revoke https://github.com/MicheHak/VoxLocal-releases/releases/latest/download/releases.win.json` → attendre **200**.
8. Désinstaller / réinstaller depuis le nouveau `VoxLocal-win-Setup.exe`, puis confirmer dans le journal du jour : `Mises à jour : aucune nouvelle version disponible.` (⇒ `IsInstalled` vrai **et** flux joignable).
9. Annexe D : compléter l'entrée 141 avec le résultat réel.

---

## 6. Obfuscation — évaluée, chiffrée, NON retenue pour l'instant

Question posée le 29/07 : « c'est compliqué de faire de l'obfuscation ? » Réponse mesurée sur ce code précis.

**Ce qui est favorable** — l'app est en code-behind, pas en MVVM : **30 occurrences de `{Binding}` seulement**, dans 2 fichiers (`SettingsWindow.xaml`, `Glass/Theme.xaml`). Les chemins de propriétés en chaîne sont le grand casseur d'obfuscation WPF ; il y en a peu.

**Ce qui coince** (13 002 lignes C# hors `Tests`, 2 334 de XAML sur 5 fichiers) :

- `UI/Glass/Theme.xaml` référence les contrôles **par nom de type CLR** via `xmlns:clr-namespace` (`SquircleBorder`, `GlassSurface`, `AuraLayer`, `LevelMeter`, `PressEffect`). Renommer un type ou un namespace ⇒ le BAML ne résout plus, **à l'exécution**.
- Les propriétés attachées (`GlassSurface.SetAura`) se résolvent par le nom des accesseurs `Get*`/`Set*` **et** la chaîne passée à `RegisterAttached`. Intouchables.
- `Models/Settings` est sérialisé en JSON **par nom de propriété** : renommer rend illisible le `settings.json` de tous les utilisateurs.
- **73 occurrences** de `nameof` / `typeof` / `GetType` / `FindResource` sur **23 fichiers**, à auditer une par une.

⇒ Liste d'exclusion : tout `UI/**`, `Models/Settings`, le point d'entrée. Reste obfuscable : `Core/**` et `Services/**` — environ la moitié du code, et c'est la moitié qui a de la valeur (chaîne audio, AGC, portes VAD, redécodage intégral, règles de `FocusProbe`, post-traitement).

**Le coût réel n'est pas le montage, c'est la validation.** Montage : 1 à 2 h (Obfuscar, gratuit, une config XML + une étape dans `build-velopack.ps1` entre `publish` et `vpk pack`). Mais **tout ce qui casse casse à l'exécution, en silence, et uniquement sur le build obfusqué** : les 269 tests compilent contre l'assembly nue et ne verront jamais rien. Il faudrait donc une recette manuelle complète **à chaque release** — chaque fenêtre, chaque onglet, dictée, bulles, retouche IA, rechargement des réglages. Taxe permanente, pas coût unique.

**Gain modeste** : `de4dot` défait le renommage des obfuscateurs gratuits en une commande. On achète des heures à quelqu'un de motivé, pas de la sécurité.

**Verdict** : à traiter comme un lot à part, quand la vente approchera. Ordre de ce qui protège réellement un logiciel payant : **EULA** (le seul avec des dents) → **signature de code** (Certum, déjà prévu dans les notes de commercialisation hors dépôt) → **clé de licence** → obfuscation, loin derrière.

---

## 7. Reste à faire — ordre recommandé

| # | Action | Effort | Bloquant ? |
|---|---|---|---|
| 1 | **D-B** : retirer `VoxLocal.pdb` du paquet | 1 ligne | non — mais gain immédiat, risque nul |
| 2 | **D-A** : trancher l'hébergement, puis dérouler le §5 | ~15 min | **oui** — l'auto-update est mort tant que ce n'est pas fait |
| 3 | Annexe D 141/142 : compléter avec le résultat réel | 5 min | non |
| 4 | Obfuscation | lot à part | non — reporté (§6) |

**Rappel des chantiers voisins, inchangés** ([`PLAN-AUTOUPDATE.md`](PLAN-AUTOUPDATE.md)) : migrer « démarrer avec Windows » + vérif VC++ dans l'app, **signer** (Certum), Phase 3 (héberger le modèle) optionnelle.
