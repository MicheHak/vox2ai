# Prompt — Implémenter le lot 20 (correction IA automatique des dictées)

> À lancer dans une conversation neuve. Rédigé le 27/07/2026, à l'issue de la
> conversation qui a produit le plan.

## Mission

Implémente le **lot 20** en suivant `docs/PLAN-20-CORRECTION-IA-DICTEE.md`, qui est
**normatif pour ce lot**. Lis-le en
entier avant la première ligne de code, ainsi que les sections de `docs/SPEC.md` qu'il
cite (§7.12 retouche IA, §9.6 vocabulaire, lot 16 post-traitement, §10.3 journal).

L'ordre d'implémentation est le §7 du plan :

1. Réglages (`AiSettings` : `AutoCorrect`, `AutoCorrectModel`, `AutoCorrectTimeoutSeconds`)
   + bornes `Sanitize` + tests de bornes.
2. `AiRewriteService.CorrectAsync` + prompt correcteur + assemblage des termes du
   vocabulaire (plafonné, délimité) + tests d'assemblage.
3. Attache à `TranscriptionSession` + garde de déclenchement + fail-open + tests.
4. Onglet Paramètres → IA : interrupteur, sélecteur de modèle dédié, consentement à
   l'activation (jamais en pleine dictée).
5. SPEC : nouveau §7.15, reformulation §1.1 (troisième fonctionnalité réseau),
   entrées Annexe D ; encart de tête de `CLAUDE.md`.
6. La recette terrain (§8 du plan) est **pour l'utilisateur** : à la fin, relance
   l'app et donne-lui la liste des 7 vérifications à dérouler au micro.

## Règles non négociables (déjà dans CLAUDE.md, rappelées parce qu'elles ont déjà mordu)

- **Règle n° 1** : tout écart entre le plan et ce que l'implémentation révèle est
  d'abord documenté dans la SPEC (Annexe D), puis appliqué. Jamais de correction
  silencieuse.
- **Jamais de texte transcrit dans le journal** (§10.3) : le rapport de correction ne
  contient que longueurs, durée, statut, modèle. Le prompt assemblé non plus (il
  contient les termes du vocabulaire de l'utilisateur).
- Les tests **n'atteignent jamais le réseau** : `CorrectAsync` ne se teste pas de bout
  en bout — on teste les fonctions pures (garde de déclenchement, assemblage du
  prompt, bornes) comme `ClaudeCodeAgent.BuildInvocation` l'a montré au lot 19.
- `RewriteAsync` et son prompt **ne bougent pas** : `CorrectAsync` est additif.
- La garde `_addToHistory` (piège 5 du plan) : les dictées d'instruction du
  `DictationBroker` ne passent JAMAIS par la correction.
- UI : vocabulaire de contrôles de `UI/Glass/Theme.xaml` uniquement (`Glass.Switch`,
  etc.), enregistrement via `SettingsWindow.Save()` exclusivement (§9.7).
- Tout en français : commentaires (citant les §), journaux, UI, messages de commit
  (`lot 20 : …`, format des commits récents).

## Environnement (particularités machine)

- Compiler : arrêter l'app d'abord (`Stop-Process -Name VoxLocal -Force`), puis
  `& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" build VoxLocal.csproj -c Release --no-restore`.
- Tests : `& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test Tests\VoxLocal.Tests.csproj`
  — **106 verts** au départ, ils doivent le rester, plus les nouveaux.
- ⚠️ `Stop-Process -Name VoxLocal` tue AUSSI les ponts MCP `--mcp-stdio` des sessions
  Claude Code ouvertes (lot 14) — c'est sans gravité, ils se relancent, mais ne pas
  s'étonner de voir plusieurs processus VoxLocal : un seul est l'app, le mutex
  fonctionne.
- À la fin, **relancer l'app** :
  `Start-Process "C:\Users\miche\Desktop\SpeachToText\bin\Release\net8.0-windows\win-x64\VoxLocal.exe"`.

## Déjà fait, à ne PAS refaire

- Le plan (`docs/PLAN-20-CORRECTION-IA-DICTEE.md`) est écrit et validé par l'utilisateur.
- Les règles de vocabulaire `cloud → Claude`, `l'inera/l'inéra/linera → Linear` sont
  **déjà dans le `settings.json` de l'utilisateur** (avec sauvegarde `.bak`). Ne pas
  ajouter « Claude »/« Linear » à la liste fuzzy des termes techniques : « chaude » est
  à distance 1 de « claude », « linéaire » à distance 2 de « linear » — le fuzzy
  abîmerait des mots français corrects.

## Définition de « fini »

Build Release propre, suite de tests verte (anciens + nouveaux), SPEC et CLAUDE.md à
jour, commits par étapes cohérentes, app relancée, et un message final à l'utilisateur
avec la recette terrain du §8 du plan à dérouler au micro.
