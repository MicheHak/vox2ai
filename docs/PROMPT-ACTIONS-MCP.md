# Prompt de lancement — audit + plan du lot « Actions » (VoxLocal client MCP)

> À coller dans une **session neuve** de Claude Code, à la racine du dépôt. De préférence en **mode plan**.
> Numéro de lot à arrêter (le 17 est le dernier livré) — le plan doit le proposer.

---

Tu vas préparer un **audit puis un plan d'implémentation**. **N'écris aucun code de production dans cette session.**

## 1. Contexte

VoxLocal (C# 12 / .NET 8 / WPF) est une app Windows de dictée vocale dont la transcription est 100 % locale. Lis `CLAUDE.md` puis `docs/SPEC.md` — **la spec est normative**, chaque choix y est arrêté et référencé dans le code par des commentaires `§x.y`.

L'objectif du lot : **VoxLocal exécute des actions dictées dans des services tiers via MCP** (« crée un ticket Linear pour ça », « réponds à cet email »). Aujourd'hui le texte dicté est injecté, mis en bulle, ou retouché par l'API Claude (§7.12) — il ne déclenche jamais d'action.

**Point à ne pas confondre, il conditionne tout le lot :** le MCP livré au lot 14 (`Services/McpStdioBridge.cs`, `Services/McpPipeServer.cs`) fait de VoxLocal un **serveur** — il expose `ask_user`, et c'est un agent externe (Claude Code) qui est le client. Le lot à planifier a besoin du **rôle inverse** : VoxLocal client, plus une boucle d'agent. Ce n'est pas une extension du lot 14.

## 2. Audit — à faire avant toute proposition

Lis le code avant de conclure, et **ne prends rien de ce prompt pour acquis** : si une affirmation ci-dessous est fausse dans le code, dis-le, c'est le résultat le plus utile de l'audit.

Fichiers à lire au minimum : `App.xaml.cs` (racine de composition), `Core/AppState.cs` (machine à états, §4.3), `Services/AiRewriteService.cs` (seul chemin réseau existant), `Services/CredentialStore.cs`, `Core/DictationBroker.cs`, `Services/McpStdioBridge.cs`, `UI/NoteBubbleWindow.xaml.cs` + `UI/NoteBubbleManager.cs`, `UI/BadgeWindow.xaml.cs`, `Core/TextInjector.cs`, `Core/EscapeHook.cs`, `Services/Logger.cs`, `Services/SettingsService.cs`, `UI/SettingsWindow.xaml.cs`. Côté docs : SPEC §4.3, §7.9, §7.12, §9.7, §12, `docs/LOT14-JOURNAL.md`, `docs/PLAN-LOT17-RETOUCHE-IA.md`, `docs/PROMPT.md`.

L'audit doit répondre à ces questions, chacune avec le fichier et la ligne à l'appui :

1. **Réutilisable du lot 14 ?** `McpStdioBridge` fait déjà le cadrage JSON-RPC sur stdio (`initialize` / `tools/list` / `tools/call`, annulation). Qu'est-ce qui se réutilise pour un rôle de client, et qu'est-ce qui est à écrire ?
2. **Connector distant ou client local ?** L'API Claude a un **MCP connector** (les serveurs sont déclarés dans la requête et Anthropic établit la connexion côté serveur) — ça évite d'écrire un client, mais ne couvre que les serveurs **distants en HTTP**, pas les serveurs locaux en stdio. **Vérifie la forme exacte de la requête, le beta header, les types du SDK C# et la disponibilité** en chargeant la compétence `claude-api` — n'écris pas de nom de type que le compilateur n'a pas confirmé ou que la doc ne montre pas. Tranche entre les deux voies, avec l'argument qui décide.
3. **Autorisation.** Les serveurs MCP hébergés demandent un **jeton OAuth**, pas la clé d'API native du service. Comment mener un flux OAuth depuis une app WPF sans serveur, et où ranger les jetons ? `CredentialStore` chiffre **une** clé en DPAPI dans `credentials.dat` — que faut-il pour en faire un magasin multi-entrées avec rafraîchissement, sans jamais rien mettre dans `settings.json` (qui est en clair) ?
4. **Machine à états.** Le tableau des transitions autorisées du §4.3 est fermé et tout le monde s'y abonne. Une action longue (10-40 s) tient-elle dedans, ou faut-il un canal parallèle qui ne perturbe pas la dictée ? **Une dictée doit rester possible pendant qu'une action tourne** — vérifie que c'est vrai de ta proposition.
5. **Confirmation.** Une bulle porte `WS_EX_NOACTIVATE` + `Focusable="False"` (§7.9.3) et ne peut pas prendre le focus clavier. Où et comment se confirme une action ? La confirmation peut-elle être dictée (réutilisation de `DictationBroker`) et que se passe-t-il si l'utilisateur ne répond pas ?
6. **Annulation.** Le hook Échap existe (`Core/EscapeHook.cs`, `PostMessage` vers la fenêtre message-only). Une boucle d'agent en cours est-elle annulable, et qu'advient-il d'un outil déjà exécuté ?
7. **Journalisation.** Le journal ne contient **jamais** de texte transcrit. Que contient-il pour une action (serveur, nom d'outil, durée, décision, tokens — pas de contenu) ? Qu'est-ce qui est nécessaire pour diagnostiquer sans trahir la règle ?
8. **Modes d'échec réseau.** Jeton expiré, serveur injoignable, 429, `stop_reason: "refusal"`, `pause_turn`. Chacun doit avoir un comportement décidé, pas une exception qui remonte.
9. **Dégradation.** Tout le lot est réseau. Coupé, désactivé, ou sans jeton : le retour au comportement actuel doit être **exact**, comme `appearance.aura` et le réglage IA du §7.12.

## 3. Contraintes non négociables

- **L'injection de prompt devient une exécution.** Le contenu qu'un outil rend (un email, un ticket) peut porter une consigne. Le plan doit dire précisément comment : allowlist d'outils, **lecture par défaut**, **confirmation humaine obligatoire avant toute écriture**, aucun enchaînement automatique d'écritures, résultats d'outils passés comme **données délimitées** (même règle qu'au §7.12 pour le texte de bulle). Si une partie du design repose sur « le modèle ne fera pas ça », c'est un défaut à signaler, pas une hypothèse.
- **Désactivé par défaut**, invisible sans configuration, rien ne part sans un geste explicite.
- **La transcription reste locale.** La formule « 100 % hors ligne » ne vaut que pour elle ; le plan doit dire quoi reformuler dans la doc.
- **Périmètre serré, volontairement** : **un** service, en lecture d'abord, **une** action d'écriture derrière confirmation. Le plan doit lister explicitement ce qui est **hors périmètre** de ce lot.
- **Pas de suite de tests automatisés** dans ce projet : les critères d'acceptation doivent être des vérifications manuelles reproductibles.

## 4. Livrable

Un seul fichier, `docs/PLAN-<LOT>-ACTIONS-MCP.md`, en **français**, calqué sur `docs/PLAN-LOT17-RETOUCHE-IA.md` :

1. **Questions ouvertes bloquantes** en tête — ce sur quoi tu as besoin d'un arbitrage de ma part avant de figer quoi que ce soit. Ne devine pas, demande.
2. **Résultat de l'audit** : ce qui existe, ce qui est réutilisable, ce qui manque, et les affirmations de ce prompt que le code contredit.
3. **Décisions d'architecture** avec l'alternative écartée et pourquoi (connector vs client local, magasin de jetons, canal d'état, surface de confirmation).
4. **Découpage en étapes** livrables et testables séparément, la première étant la plus petite chose utilisable de bout en bout.
5. **Fichiers touchés ou créés**, en respectant l'arborescence du §4.1 — tout nouveau fichier hors structure doit être justifié.
6. **Sections de spec à écrire** : numéros proposés (§7.12 est pris ; §7.13 et une section réglages sont les candidats), et ce que chacune doit arrêter.
7. **Pièges anticipés**, dans le style de la spec : un piège = un symptôme observable + la cause + la règle qui l'évite.
8. **Critères d'acceptation** vérifiables à la main, y compris les chemins d'échec du point 2.8 et le retour exact au comportement actuel quand le lot est désactivé.
9. **Coût et latence** : ordre de grandeur par action, et ce qu'on mesure pour le confirmer.

Quand le plan est prêt, présente-le-moi et **attends mon accord** avant d'écrire une ligne de code ou de toucher à `docs/SPEC.md`.
