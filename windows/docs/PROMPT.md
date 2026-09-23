# Prompt de démarrage

> Copie le bloc ci-dessous et envoie-le à Claude, avec `SPEC.md` joint au message.

---

Je veux implémenter **VoxLocal**, une application Windows de dictée vocale locale. La spécification technique complète est en pièce jointe (`SPEC.md`). Elle est normative : chaque décision technique y est arrêtée. Suis-la à la lettre plutôt que de proposer tes propres choix d'architecture.

**Contexte rapide** : C# / .NET 8 / WPF, moteur ASR Parakeet TDT v3 via sherpa-onnx, 100 % hors ligne, raccourci clavier global, badge flottant, injection du texte dans l'application active.

## Ce que j'attends

Le code source complet et compilable de l'application, en suivant l'arborescence de la section §4.1 de la spec.

## Contraintes non négociables

Ces points sont les pièges identifiés lors de l'audit de la spec. Chacun casse l'application s'il est manqué :

1. `IncludeNativeLibrariesForSelfExtract` dans le csproj — sans lui les DLL ONNX ne sont pas extraites du single-file
2. `EnumDisplayMonitors` par P/Invoke, **jamais** `System.Windows.Forms.Screen` — le projet est WPF pur
3. Validation de `tokens.txt` au même titre que les `.onnx`, par résolution de motif et non par nom codé en dur (§3.5)
4. `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` sur le badge, `Focusable="False"` partout, `ShowActivated="False"` (§7.2)
5. `MOD_NOREPEAT` sur le raccourci **et** debounce de 250 ms (§6.2, §6.3)
6. Deux instances distinctes de `OfflineRecognizer` avec des `NumThreads` différents (§5.5.3, §5.7)
7. Silero alimenté par blocs de **exactement** 512 échantillons (§5.4)
8. Conversion mono par **moyenne** des canaux, pas le canal gauche seul (§5.2)
9. Référence forte conservée au délégué du hook clavier, sinon le GC le collecte (§6.6)
10. Segments multiples accumulés puis injectés **en une seule fois** (§5.6)
11. Reprise après veille via `RegisterSuspendResumeNotification` sur la fenêtre message-only — un `WM_POWERBROADCAST` nu n'atteint jamais une fenêtre `HWND_MESSAGE` (§5.1.8)
12. Le **dossier** du modèle est résolu par motif lui aussi — l'archive se décompresse sous un autre nom que celui du §3.2 (§3.5)
13. Silence à deux niveaux : 400 ms clôt un segment (la session continue), seuls `AutoStopSilenceMs`, le raccourci ou `Échap` terminent la session (§4.4)

## Méthode de travail

Procède par étapes dans l'ordre de la section §16.1 de la spec. Ne génère pas tout d'un bloc : traite un groupe d'étapes, montre-moi le code, attends ma validation avant de continuer.

Commence par les **étapes 1 à 3** :
- Socle : projet, csproj, manifeste, icône de zone de notification, paramètres JSON avec écriture atomique, machine à états, journalisation
- Périphériques audio : énumération, résolution résiliente à deux champs, `IMMNotificationClient`
- Capture : WASAPI mode partagé, conversion mono, rééchantillonnage 16 kHz, anneau circulaire, calcul RMS

À la fin de ce premier lot, je dois pouvoir compiler et lancer l'application : elle affiche son icône dans la zone de notification, liste mes micros, et un mode debug me montre le niveau audio en direct. Pas encore de transcription.

## Format des réponses

- Un fichier complet par bloc de code, avec son chemin en commentaire d'en-tête
- Pas de `// ... reste du code` ni d'ellipse : les fichiers doivent être complets et compilables
- Signale explicitement toute divergence par rapport à la spec, avec sa justification
- Si un point de la spec te paraît erroné, dis-le avant d'implémenter plutôt que de corriger silencieusement

Confirme-moi d'abord que tu as bien lu la spec et indique-moi les points qui te semblent ambigus ou problématiques, avant d'écrire la moindre ligne de code.

---

## Prompts pour les lots suivants

Une fois le lot 1 validé, enchaîne avec ces prompts. Un lot à la fois.

### Lot 2 — Moteur et VAD (étapes 4-5)

> Passons au lot 2 : moteur ASR et détection de parole.
>
> - Résolution des chemins du modèle par motif (§3.5), avec message d'erreur nommant précisément les fichiers manquants
> - Chargement séquentiel des deux instances `OfflineRecognizer` avec `NumThreads` différenciés (§5.7)
> - Silero VAD alimenté par blocs de exactement 512 échantillons (§5.4)
> - Décodage final d'un segment
>
> Critère de validation : je parle dans le micro, le texte transcrit s'affiche dans la console. Pas encore de raccourci ni de badge.

### Lot 3 — Raccourci et injection (étapes 6-7)

> Lot 3 : raccourci global et injection de texte.
>
> - `RegisterHotKey` sur fenêtre message-only, avec `MOD_NOREPEAT` et debounce 250 ms (§6.2, §6.3)
> - Détection des conflits avec restauration du raccourci précédent (§6.4)
> - Injection presse-papiers + Ctrl+V avec les délais 40/120 ms (§8.2)
> - Accès résilient au presse-papiers, 5 réessais (§8.3)
> - Mémorisation et validation de la fenêtre cible (§8.6)
>
> Critère de validation : Ctrl+² dans le Bloc-notes, je parle, je réappuie, le texte s'écrit. L'application est utilisable à ce stade.

### Lot 4 — Badge flottant (étape 8)

> Lot 4 : le badge flottant.
>
> - `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW`, `Focusable="False"`, `ShowActivated="False"` (§7.2)
> - Déplacement par `DragMove()` avec try/catch, position persistée (§7.3)
> - Validation multi-écrans par `EnumDisplayMonitors`, jamais WinForms (§7.4)
> - États visuels et vumètre 15 Hz en priorité `Background` (§7.5)
>
> Critère de validation : le badge apparaît, se déplace, retrouve sa position au redémarrage, et l'injection continue d'atteindre la bonne fenêtre.

### Lot 5 — Pseudo-streaming (étapes 9-10)

> Lot 5 : affichage progressif et segments multiples.
>
> - Boucle partielle avec garde-fous de durée : 400 ms, puis 1000 ms après 12 s, désactivée après 25 s (§5.5.1)
> - Non-réentrance par `Interlocked.CompareExchange`, thread en `BelowNormal`
> - Accumulateur de segments — clos par pause de 400 ms ou par 30 s de parole — concaténation, injection unique (§5.6)
> - Arrêt automatique après `AutoStopSilenceMs` de silence continu, désactivable (§4.4)
> - Transition visuelle gris → blanc sur 150 ms
>
> Critère de validation : le texte s'affiche en gris pendant que je parle et se corrige. Une dictée de 45 secondes produit une seule injection et ne sature pas le CPU.

### Lot 6 — Paramètres et robustesse (étapes 11-12)

> Lot 6 : interface de paramètres et robustesse.
>
> - Fenêtre de paramètres complète, 4 onglets (§9)
> - `HotkeyRecorder` avec résolution `Key.System` et rejet des modificateurs seuls (§6.5)
> - Hook `WH_KEYBOARD_LL` pour Échap, avec référence forte au délégué (§6.6)
> - Reprise après veille via `RegisterSuspendResumeNotification` (§5.1.8)
> - Gestionnaires d'exception globaux
>
> Critère de validation : les 27 critères d'acceptation de la section §15 passent.
