# Prompt d'audit — lot 19 (actions dictées déléguées à Claude Code)

> À coller tel quel dans une **conversation neuve** de Claude Code, à la racine du dépôt.
> Écrit pour être lu **sans aucun contexte** de la conversation qui a produit le code.

---

Tu audites une fonctionnalité que je viens de faire écrire et qui **ne fonctionne pas**.
Je veux un diagnostic honnête, pas une réparation précipitée : commence par établir ce qui
échoue réellement, puis remonte à la cause. Tu as le droit de conclure que la conception
est mauvaise.

## Contexte minimal

**VoxLocal** est une application Windows (C# 12 / .NET 8 / WPF) de dictée vocale dont la
transcription est 100 % hors ligne. `docs/SPEC.md` est **normatif** : toute divergence se
documente dans la spec (avec sa justification) **avant** d'être appliquée au code, et se
journalise dans son Annexe D. Tout est en français : commentaires, journaux, interface,
messages de commit. Les commentaires citent la section de spec (`§7.14.4`).

Le **lot 19** ajoute des « actions dictées » : depuis une bulle de note flottante,
l'utilisateur clique **⚡ Agir**, dicte « crée un ticket pour ça », et l'opération est
réellement exécutée dans un service tiers (Linear, Sentry…) après confirmation par clic.

**Décision structurante D1′** : VoxLocal ne parle **ni** à un serveur MCP, **ni** à l'API
Claude pour agir. Il lance le **CLI Claude Code** en mode `-p` (headless), qui porte déjà
les connecteurs autorisés dans le compte Claude de l'utilisateur. VoxLocal ne détient donc
aucun identifiant de service tiers. La conception complète est en **`docs/SPEC.md`
§7.14.1 à §7.14.7** — lis-la en entier avant de juger quoi que ce soit, ainsi que
`docs/PLAN-19-ACTIONS-MCP.md` **dont l'encadré de tête dit ce qui est caduc**.

## Ce qu'il faut lire

| Fichier | Rôle |
|---|---|
| `Services/ClaudeCodeAgent.cs` | Localise le CLI, lance le processus, vérifie le « reçu », parse `stream-json`, liste les serveurs |
| `Services/ActionService.cs` | Découverte des outils, appel 1 (proposition), appel 2 (exécution), analyse JSON tolérante |
| `UI/SettingsWindow.xaml(.cs)` | Onglet **Actions** (région « ─── Actions (§7.14, §9.9, lot 19) ») |
| `UI/NoteBubbleWindow.xaml(.cs)` | Bouton **Agir**, état de confirmation, boutons Exécuter / Renoncer |
| `Models/Settings.cs` | `ActionsSettings`, `McpServerPermissions`, `McpKnownTool` |
| `Services/SettingsService.cs` | `SanitizeActions` |

Commits concernés : `cb4e55d` (implémentation), `eaf773d` (spec). Le commit `9f08846` est
une **voie abandonnée** (connector MCP de l'API) — ne t'en inspire pas.

## Faits déjà MESURÉS sur cette machine — ne les redécouvre pas, mais vérifie-les

Claude Code 2.1.218, installé par npm (`%APPDATA%\npm\claude.cmd`, donc **pas** un `.exe`).

1. **`--allowedTools` ne restreint rien.** Avec `--allowedTools ToolSearch`, `init.tools`
   contient toujours `Bash`, `PowerShell`, `Write`, `Edit`, `Read`… L'allowlist
   **pré-approuve** (pas de demande de confirmation) ; seul `--disallowedTools`
   **retire** un outil.
2. **Une denylist limitée au disque ne suffit pas** : `Artifact` publie une page web,
   `CronCreate` programme une exécution future, `Workflow`/`Task`/`SendMessage` délèguent
   à d'autres agents. Le code refuse donc **tout sauf `ToolSearch`**.
3. **Les outils des connecteurs de compte ne sont pas énumérables** : `claude mcp list`
   rend `✔ Connected` sans un seul outil, et `init` rend ces serveurs en `pending` avec
   **zéro** de leurs outils — ils sont chargés à la demande via `ToolSearch`. D'où un
   « appel de découverte » conduit par le modèle, mis en cache dans `settings.json`.
4. **Un serveur MCP *stdio*, lui, charge ses outils d'emblée.** C'est ce qui a fait
   abandonner tous les appels : les outils de `keyword-planner` restaient dans
   `init.tools` et le « reçu » les voyait comme inattendus. Corrigé en refusant nommément
   (`--disallowedTools mcp__keyword-planner`) tout serveur du relevé qui ne fournit aucun
   outil autorisé. Après correction, `init.tools` vaut exactement `["ToolSearch"]`.
5. Le prompt part par l'**entrée standard**, jamais en argument (le `.cmd` s'exécute via
   `cmd.exe`, qui réinterpréterait `&`, `|`, `^`).

## Ce qui n'a JAMAIS été exécuté — c'est probablement là que ça casse

Sois particulièrement méfiant ici. Ces chemins ont été écrits et compilés, mais **jamais
vus tourner** :

1. **`ClaudeCodeAgent.RunAsync` en entier depuis le processus .NET.** Seul
   `claude mcp list` a réellement tourné depuis C# (le journal le prouve). Le lancement
   avec `stream-json`, l'écriture du prompt sur stdin depuis .NET, la lecture des lignes,
   l'arrêt de l'arbre de processus au délai : rien de tout cela n'a été observé.
2. **`--session-id <uuid>` puis `--resume <même uuid>`** (appel 1 → appel 2). Personne n'a
   vérifié que `--resume` accepte une session créée par `--session-id`, ni ce qui se passe
   si l'appel 1 a échoué. Le code prévoit un repli « appel autonome », lui non plus jamais
   exercé.
3. **L'hypothèse de sécurité non vérifiée** : « un outil MCP visible mais absent de
   `--allowedTools` ne peut pas être appelé, car en headless une demande de permission est
   refusée (il n'existe pas de `--permission-prompt-tool` sur cette version) ». C'est le
   pilier du modèle de permissions. **Prouve-le ou démolis-le** par une expérience.
4. **L'analyse JSON tolérante** d'`ActionService` sur une vraie réponse de proposition.
5. **Le parcours complet dans la bulle** : dictée d'instruction → proposition →
   confirmation → exécution → compte rendu.
6. **Les délais.** Un appel de découverte a pris ~40 s en ligne de commande (3 tours) ;
   `Actions.TimeoutSeconds` vaut 120 par défaut et le lancement du processus coûte déjà
   1 à 3 s. Vérifie que les bornes tiennent, et que l'utilisateur voit quelque chose
   pendant ce temps.

## Ce que je te demande, dans cet ordre

1. **Établis le symptôme réel.** Lance l'application
   (`bin\Release\net8.0-windows\win-x64\VoxLocal.exe` — arrête-la avant toute
   compilation, instance unique + verrou de fichiers) et lis le journal du jour :
   `%LOCALAPPDATA%\VoxLocal\logs\voxlocal-AAAA-MM-JJ.log`. Ne théorise pas avant d'avoir
   une trace.
2. **Reproduis chaque étape en ligne de commande d'abord**, avec les arguments exacts que
   construit `RunAsync` — c'est bien plus rapide que par l'interface, et ça sépare « le
   CLI ne fait pas ce qu'on croit » de « le C# l'appelle mal ».
3. **Audite la logique**, pas seulement le bug : le modèle de permissions tient-il ? le
   reçu `init` protège-t-il vraiment ? l'assainissement des réglages laisse-t-il passer
   quelque chose ? une réponse malveillante d'un outil tiers peut-elle influencer l'appel
   suivant ?
4. **Dis ce qui est cassé, ce qui est fragile, et ce qui est mal conçu** — les trois
   catégories séparément. Si la délégation au CLI est une mauvaise idée, dis-le et
   explique pourquoi.
5. Ne corrige **rien** avant de m'avoir montré le diagnostic.

## Contraintes de la machine et du projet

- Le SDK .NET est hors PATH : `$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"`.
  Compiler : `& $dotnet build VoxLocal.csproj -c Release --no-restore`.
  Tester : `& $dotnet test Tests\VoxLocal.Tests.csproj` (90 tests, tous verts aujourd'hui).
- **Le journal ne doit JAMAIS contenir** de texte transcrit, de prompt, de résultat
  d'outil, d'argument d'outil, ni d'URL de serveur — seulement des longueurs, des durées
  et des comptages (§13). Vérifie que le code s'y tient, et tiens-t'y.
- La clé API (`%APPDATA%\VoxLocal\credentials.dat`, chiffrée DPAPI) sert la **retouche de
  texte** (§7.12, §7.13), **pas** les actions. Ne les confonds pas.
- `settings.json` (`%APPDATA%\VoxLocal\settings.json`) est en clair : **aucun secret** n'y
  entre. Ne l'écrase pas pendant que l'application tourne, elle le réécrit.
- Les connecteurs de ce poste : `claude.ai Sentry`, `claude.ai Linear`,
  `claude.ai higgsfield` (connectés) ; `claude.ai Gmail` (authentification requise) ;
  `google-ads`, `keyword-planner` (stdio, en attente d'approbation) ; `voxlocal` (notre
  PROPRE serveur MCP, du lot 14 — il ne doit **jamais** être autorisé : `ask_user`
  ouvrirait une bulle et attendrait une réponse pendant que la bulle appelante attend
  l'action, donc interblocage).
- Utilise **Linear** pour tes essais de lecture. Pour un essai d'écriture, demande-moi
  d'abord : une action exécutée n'est pas annulable.
