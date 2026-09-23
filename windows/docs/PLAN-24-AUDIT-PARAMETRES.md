# PLAN 24 — Audit de la partie Paramètres : constats et lot de correctifs

> **Statut au 31/07/2026 : AUDIT FAIT, RIEN DE CODÉ.** Document autoportant, prêt pour
> `/prepare-plan-to-harness-loop`. Toutes les décisions sont **tranchées** (§3) ; les
> vérifications qui exigent un humain sont isolées au §6 (à recopier dans `BUGS.md`).
>
> Preuves relevées le 31/07/2026 sur `main` (arbre du lot 23 en cours) :
> `dotnet test` **440/440 verts** · `dotnet build -c Release` **0 avertissement**.
> Chaque constat cite fichier:ligne — les lignes bougeront avec le lot 23, se fier
> aux noms de symboles.

---

## 1. Périmètre et verdict d'ensemble

Audité : `UI/SettingsWindow.xaml` (+ `.xaml.cs`, `.Ai.cs`, `.Actions.cs`),
`Models/Settings.cs`, `Models/SettingsBounds.cs`, `Services/SettingsService.cs`,
les 47 propriétés persistées croisées avec leurs consommateurs runtime, les tests
(`SettingsWindowSmokeTests`, `SettingsBoundsTests`), et la cohérence UI/UX avec le
reste du produit (badge, bulles, plateau des favoris §7.17).

**Verdict : sain dans l'ensemble, production ready à un bug fonctionnel près (C-1).**
Ce qui a été vérifié et n'appelle AUCUNE action — ne pas re-auditer :

- **Clé API** : aucun chemin ne l'écrit dans `settings.json` ; DPAPI + entropie,
  masquage à l'affichage, déchiffrement raté = « pas de clé » (§7.12.2 conforme).
- **Branchement** : aucune propriété exposée dans l'UI n'est orpheline, aucun contrôle
  mort ; tout réglage est soit relu à l'usage, soit poussé explicitement ; les deux
  seuls réglages à redémarrage (`FinalThreads`, `LowMemoryMode`) le disent dans l'UI.
- **Consentements** (§7.12.1, §7.15.4) : dialogues distincts, refus sans écriture ni
  journal (Annexe D 82), migration S4 correcte.
- **Sanitize** : bornes numériques toutes cohérentes avec les défauts ; invariant
  arrêt-auto > fin de segment tenu des deux côtés (UI et fichier).
- **Onglet Actions** : exclusivité lecture/écriture, refus de `mcp__voxlocal__*`,
  droits purgés sur outil disparu, `Enabled` retombe si plus aucun droit — conformes.
- **Accessibilité** : `AutomationProperties.Name` posés partout où le libellé seul ne
  suffit pas, y compris les segments d'outil (correction n° 72 appliquée).
- **UI/UX** : le §9.7 (interrupteur / segmenté / pas-à-pas / jeton / carte) est
  appliqué sans exception dans les sept onglets. La différence d'identité visuelle
  avec le plateau Ctrl+Ctrl est **voulue et spécifiée** (§7.17.3 : le plateau simule
  un bureau, sombre dans les deux thèmes, couleurs de maquette en dur) ; les deux
  partagent police, `SquircleBorder`, roue conique et règles Liquid Glass. Rien à
  « harmoniser » — harmoniser serait la faute.

## 2. Constats (avec preuve)

**C-1 — L'« Opacité du matériau » n'atteint jamais les bulles (P1, bug fonctionnel).**
La légende (`SettingsWindow.xaml:480` « S'applique au badge et aux bulles de notes »),
le doc-comment (`Settings.cs:147`) et la SPEC §9.4 promettent badge **et** bulles. Or le
seul site qui pousse la valeur est `BadgeWindow.xaml.cs:147` (+ l'aperçu). Les bulles
(`NoteBubbleWindow.xaml:41`, `GlassSurface Density="Thick"`) et le HUD de puissance
(`PowerHudWindow.xaml:43`) ne lient jamais `MaterialOpacity` : ils restent figés au
défaut 0,72 de la propriété de dépendance (`GlassSurface.cs:45`). Régler 100 % laisse
les bulles translucides. La spec étant normative, c'est le code qui se corrige.

**C-2 — `Ai.TimeoutSeconds` : réglage consommé, borné… et invisible (P2).**
Défaut 30 s, borné 5..120 (`SettingsService.cs:138`), consommé par le client SDK
(`AiRewriteService.cs:327`) — aucun contrôle dans l'onglet IA, contrairement à son
jumeau `AutoCorrectTimeoutSeconds` qui a son pas-à-pas ET son `InvalidateClient()`
(`SettingsWindow.Ai.cs:320-329`). Modifié à la main dans `settings.json`, il n'est pris
en compte qu'au redémarrage (client mis en cache) et rien ne le dit.

**C-3 — Règle §9.7 « tout passe par `SettingsWindow.Save()` » : cinq sites en écart (P2).**
Un documenté (`AiPowerController.cs:107`, SPEC l'assume), quatre non documentés :
`BadgeWindow.xaml.cs:98` (glisser du badge — légitime, la fenêtre n'existe pas),
`BadgeWindow.xaml.cs:136` (`ResetPosition` — déclenché DEPUIS la fenêtre,
`SettingsWindow.xaml.cs:588`, donc **aucun accusé « Modifications enregistrées »**),
`TranscriptionSession.cs:210` et `App.xaml.cs:345` (persistance résiliente du
périphérique §5.1.3 — légitime, hors UI). Documenter les exceptions, corriger l'accusé.

**C-4 — SPEC §9.9 non tenue : « chemin résolu et version » de Claude Code (P2).**
`AgentStatusText` (`SettingsWindow.Actions.cs:61-63`) affiche une phrase générique ;
`ClaudeCodeAgent.Executable` (chemin résolu, `ClaudeCodeAgent.cs:211`) existe et n'est
pas montré ; la version n'est collectée nulle part.

**C-5 — `Sanitize` ne normalise pas trois chaînes libres (P3).**
`Badge.TextSize`, `Appearance.Theme`, `Appearance.GlassEffects` : chaque lecteur a un
repli sûr, mais une valeur aberrante persiste indéfiniment dans `settings.json` et l'UI
affiche autre chose que le fichier — seule divergence durable fichier ↔ UI trouvée.

**C-6 — Doubles défauts initialiseur ≠ `CreateDefault()` (P3).**
`FinalThreads` : `4` (`Settings.cs:124`) vs `Clamp(ProcessorCount/2, 1, 8)`
(`Settings.cs:31`). `Hotkey` : Ctrl+² AZERTY en dur (`Settings.cs:68-70`) vs détection
de disposition (`CreateDefault`, `:73-81`). Un `settings.json` amputé du champ retombe
sur le mauvais défaut. Et `Version = 2` en initialiseur (`Settings.cs:9`) rend la
migration `if (Version < 2)` (`SettingsService.cs:127`) inatteignable sur un fichier
sans champ `version` — sans effet aujourd'hui, piège pour la migration suivante.

**C-7 — Petits écarts d'usage dans la fenêtre (P3).**
(a) `FavoritesCountText` ne se rafraîchit qu'à l'ouverture : `FavoritesService.Changed`
existe (`FavoritesService.cs:65`) mais la fenêtre ne s'y abonne pas — épingler depuis
une bulle pendant que les Paramètres sont ouverts laisse un compte périmé.
(b) `RefreshServersAsync` : une exception (délai, plantage CLI) affiche « Aucun
connecteur n'est configuré dans Claude Code » (`SettingsWindow.Actions.cs:339-341`) —
une panne se lit comme une absence.
(c) Pas-à-pas en butée : le clic écrit le fichier et affiche « Modifications
enregistrées » sans qu'aucune valeur n'ait changé — contraire à l'Annexe D 82 que
`SetToolMode` et `OnActionsEnabledChanged` respectent, et que `AiPower.TryStep` règle
par « butée : rien à dire ».
(d) Quatre pas-à-pas sans garde `_initializing` (`OnBubbleMaxStep`, `OnHistoryMaxStep`,
`OnAutoCorrectTimeoutStep`, `OnSelectionMaxStep`) — inoffensif (Click seulement),
incohérent. (e) `x:Name` morts : `RefreshDevicesButton`, `ResetPositionButton`.
(f) `Tabs.SelectedIndex == 3` en dur dans `IsPreviewVisible` (`SettingsWindow.xaml.cs:611`)
— casse en silence si un onglet est inséré avant Apparence.

**C-8 — Fenêtre 960 × 756 non redimensionnable et petits écrans (P3).**
`ResizeMode="CanMinimize"` : sur une zone de travail < 756 (portable 1366 × 768), la
barre d'état — qui porte l'accusé de réception ET la promesse « tout est traité
localement » — sort de l'écran sans recours. Les onglets défilent déjà : borner la
hauteur à la zone de travail ne coûte rien.

## 3. Décisions tranchées (ne pas rouvrir pendant la campagne)

| # | Décision |
|---|---|
| D1 | C-1 : la SPEC a raison, le code se corrige — `Badge.Opacity` est poussé vers les bulles ET le HUD de puissance (même matériau, §7.10.4). Pas de nouveau réglage. |
| D2 | C-2 : le délai de la retouche DEVIENT réglable — pas-à-pas « Abandonner la retouche au bout de » (pas de 5 s, 5..120), sous la puissance de l'IA, avec `InvalidateClient()` au changement. Amender §9.8 d'abord. |
| D3 | C-4 : montrer le **chemin résolu** dans `AgentStatusText` (ou son info-bulle) ; la **version** est retirée de la SPEC §9.9 (encadré de correction) — la collecter coûterait un processus à chaque ouverture pour une information décorative. |
| D4 | `Actions.TimeoutSeconds` / `Model` / `Effort` restent **fichier seulement** : réglages d'expert mesurés (Annexe D 99/102), les exposer inviterait à les dérégler. Le documenter en §9.9 (encadré), y compris la valeur `"fable"` acceptée par `Sanitize` sans UI. |
| D5 | `Behavior.StartWithWindows` (miroir jamais relu, H2 de l'audit 29/07) : **conservé tel quel**, déjà annoté dans le code — aucune action. |
| D6 | Bornes UI ≠ bornes fichier (opacité 60/40, sélection 5 000/200, historique 25-1000/1-10 000) : divergences **assumées**, documentées dans `SettingsBounds.cs` — aucune action. |
| D7 | Les tests de fumée continuent de lire le vrai `settings.json` (compromis documenté dans `SettingsWindowSmokeTests.cs`) — ne PAS rendre le chemin injectable dans cette campagne. |

## 4. Lots (ordre contractuel — spec d'abord à chaque fois, Annexe D : prochain n° libre)

### Lot A — L'opacité tient sa promesse (C-1, P1)
- [ ] A1 — Spec : encadré de correction au §9.4 (+ §7.10.4 si besoin) + entrée Annexe D :
      le réglage ne s'appliquait qu'au badge depuis la v1.4.
- [ ] A2 — Câbler `Badge.Opacity` sur le `GlassSurface` racine des bulles
      (`NoteBubbleWindow`) et du HUD (`PowerHudWindow`) — même clamp 0,60..1,00 que
      `BadgeWindow.ApplyAppearanceSettings`, appliqué à la création ET poussé à chaud
      (même chemin que `RefreshAppearance`). Test : une bulle construite avec
      `Opacity = 1,0` a `Root.MaterialOpacity = 1,0` ; à 0,45 → 0,60.

### Lot B — La règle du point de passage unique (C-3)
- [ ] B1 — `OnResetPositionClick` : l'accusé de réception s'affiche (la RAZ passe par la
      fenêtre quand elle existe, ou `AnnounceSaved()` après l'appel). Test si praticable.
- [ ] B2 — Spec §9.7 : encadré listant les TROIS exceptions légitimes à
      `SettingsWindow.Save()` (cran de puissance — déjà assumé ; position du badge au
      glisser ; persistance résiliente du périphérique §5.1.3) + mise à jour de la
      ligne correspondante de `CLAUDE.md` (« Pièges vérifiés »). Annexe D.

### Lot C — Le délai de la retouche existe (C-2, D2)
- [ ] C1 — Spec §9.8 : ligne du tableau + justification (jumeau du délai de correction,
      bornes 5..120, client invalidé). Annexe D.
- [ ] C2 — Pas-à-pas « Abandonner la retouche au bout de » (pas de 5 s) dans l'onglet
      IA + `InvalidateClient()` au changement + garde no-op en butée. Tests : borne
      basse/haute, invalidation appelée, no-op en butée sans écriture.

### Lot D — Un fichier qui ne peut plus diverger de l'UI (C-5, C-6)
- [ ] D1 — `Sanitize` normalise `Badge.TextSize`, `Appearance.Theme`,
      `Appearance.GlassEffects` sur leurs vocabulaires (repli : défaut). Tests.
- [ ] D2 — Défauts uniques : `FinalThreads` et `Hotkey` prennent leur valeur de
      `CreateDefault()` quel que soit le chemin (initialiseur aligné ou normalisation
      dans `Sanitize` — au choix de l'implémentation, mais UNE source). `Version`
      repasse à `1` en initialiseur, `CreateDefault()` pose `2` explicitement — la
      migration redevient atteignable. Tests : désérialiser un JSON amputé de chaque
      champ et vérifier le défaut obtenu.

### Lot E — L'onglet Actions dit vrai (C-4/D3, C-7b)
- [ ] E1 — Spec §9.9 : encadré de correction (chemin résolu affiché, version retirée)
      + encadré D4 (réglages fichier-seulement, valeur `fable`). Annexe D.
- [ ] E2 — `AgentStatusText` porte le chemin résolu (`Agent.Executable`) ; une exception
      de `RefreshServersAsync` produit « Impossible d'interroger Claude Code — voir le
      journal », distinct de la liste vide. Test sur la fonction de libellé si extraite
      pure, sinon test de fumée.

### Lot F — Poli de la fenêtre (C-7, C-8)
- [ ] F1 — `FavoritesCountText` suit `FavoritesService.Changed` (marshal Dispatcher,
      désabonnement dans `OnClosed`). Test si praticable.
- [ ] F2 — Pas-à-pas : no-op en butée (pas d'écriture, pas d'accusé) + garde
      `_initializing` sur les quatre gestionnaires nus. Test : clic en butée ⇒ aucun
      `Save`.
- [ ] F3 — `IsPreviewVisible` : remplacer l'index en dur par une référence au
      `TabItem` (x:Name) ; retirer les `x:Name` morts (`RefreshDevicesButton`,
      `ResetPositionButton`).
- [ ] F4 — Hauteur bornée : `MaxHeight` de la fenêtre calée sur
      `SystemParameters.WorkArea.Height` (les onglets défilent déjà ; la barre d'état
      reste visible). Spec : note au §9.1. Annexe D.

## 5. Critères d'acceptation de la campagne

1. Toutes les cases du §4 cochées ; `dotnet build -c Release` : 0 avertissement ;
   `dotnet test` : 100 % vert, nombre de tests **strictement supérieur** à 440.
2. Chaque divergence corrigée porte son encadré dans `docs/SPEC.md` AVANT le code
   (règle n° 1), avec entrée Annexe D au prochain numéro libre.
3. BOM UTF-8 intact sur `scripts/*.ps1` et `installer/*.iss` (aucun de ces fichiers ne
   devrait être touché).
4. Aucune régression de la règle §9.7 : les nouveaux chemins de sauvegarde passent par
   `SettingsWindow.Save()` ou figurent dans l'encadré d'exceptions de B2.

## 6. Reste humain (à recopier dans `BUGS.md` — la boucle n'y touche pas)

- **Recette visuelle au micro** après le lot A : badge + bulle + HUD à 60 %, 72 %,
  100 % d'opacité, thèmes clair et sombre, contraste élevé.
- **Petit écran réel** (1366 × 768 ou zoom 150 %) après F4 : barre d'état visible,
  onglets utilisables.
- **Clé `Run` après une vraie MAJ Velopack** : vérifier que « Démarrer avec Windows »
  (qui écrit `Environment.ProcessPath`, `SettingsWindow.xaml.cs:332`) pointe toujours
  un exe valide après un cycle de mise à jour (le chemin `current\` de Velopack est
  réputé stable — à confirmer une fois).
- L'onglet Actions avec de VRAIS connecteurs (la suite ne lance jamais le CLI) :
  découverte, droits, redécouverte après retrait d'un outil.
