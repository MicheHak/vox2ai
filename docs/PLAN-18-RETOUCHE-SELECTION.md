# Lot 18 — Retouche de la sélection au raccourci

> Statut : **implémenté le 26/07/2026** — spec écrite (§7.13, §6.7, §9.8, Annexe D 74-77),
> code en place, 89 tests verts. **Reste la recette du §5**, qui exige un micro et de
> vraies applications : elle ne peut être déroulée que par l'utilisateur.
> Demande ajoutée en cours d'analyse du lot « Actions » (`docs/PROMPT-ACTIONS-MCP.md`) et
> placée **devant** lui : ce lot est plus petit, **n'a aucun besoin de MCP**, et réutilise
> du code déjà livré et éprouvé au §7.12.
> Le lot 19 (`docs/PLAN-19-ACTIONS-MCP.md`) le suit et reprend son API de badge.
>
> **Trois écarts entre ce plan et le code livré**, tous documentés dans la spec avant
> d'être appliqués (règle n° 1) : les deux gardes d'entrée du §3 s'excluaient
> mutuellement (Annexe D 74) ; les modificateurs encore enfoncés au déclenchement
> imposent une attente avant le `Ctrl+C` (Annexe D 75) ; la capture s'exécute hors du
> thread UI, qu'elle figerait jusqu'à une seconde (§7.13.3).

---

## 1. Ce qu'on ajoute, en une phrase

Un **second raccourci global**. On sélectionne du texte n'importe où — un e-mail dans Outlook,
un paragraphe dans Word —, on presse le raccourci, on dit « traduis en anglais » : **le texte
sélectionné est remplacé** par sa version transformée.

```
raccourci → capture de la sélection (Ctrl+C simulé) → DictationBroker (instruction dictée)
          → AiRewriteService.RewriteAsync(sélection, instruction) → TextInjector (remplace la sélection)
```

**Cette fonctionnalité n'a aucun besoin de MCP.** MCP sert à *agir dans un service tiers* ;
transformer un texte est du travail de modèle pur, l'API directe du §7.12 suffit. C'est aussi
ce qui rend le lot petit.

---

## 2. Ce qui existe déjà et ne bouge pas

| Besoin | Existant | Verdict |
|---|---|---|
| Dicter l'instruction sans injecter | `DictationBroker.DictateAsync(…, initialSilenceMs: 12_000, addToHistory: false)` | **Inchangé** — exactement les paramètres du §7.12 |
| Transformer texte + instruction | [`AiRewriteService.RewriteAsync(text, instruction, ct)`](../Services/AiRewriteService.cs) | **Inchangé.** Le prompt système traite déjà le texte comme **donnée délimitée** et non comme consigne, la sortie est structurée `{text}`, les erreurs sont déjà classées en messages français |
| Remplacer la sélection | `TextInjector.Inject(texte, cible)` | **Inchangé** — un collage sur une sélection la remplace ; le composant réactive déjà la fenêtre cible (`SetForegroundWindow`) et restaure le presse-papiers |
| Savoir s'il y a un champ éditable | [`Core/FocusProbe.cs`](../Core/FocusProbe.cs) (§7.9.2) | **Réutilisé**, pour la garde d'entrée et pour le repli en bulle |
| Choisir le raccourci | [`UI/Controls/HotkeyRecorder.cs`](../UI/Controls/HotkeyRecorder.cs) | **Réutilisé** |
| Retour visuel pendant la dictée | Badge, via la machine à états normale | **Inchangé** |

**Seule brique neuve : la capture de la sélection** (`Core/SelectionCapture.cs`).

`AiRewriteService`, `TextInjector`, `DictationBroker` et `FocusProbe` ne sont **pas modifiés**.

---

## 3. Le parcours, étape par étape

1. Raccourci → mémoriser `GetForegroundWindow()`, comme `App.ToggleDictation` le fait déjà.
2. **Garde** : si `FocusProbe` ne voit pas de champ éditable, ou si la fenêtre au premier plan est
   une console, **on ne capture pas** (piège 2).
3. **Capturer sur un thread STA** : noter `GetClipboardSequenceNumber()`, sauvegarder le
   presse-papiers, envoyer `Ctrl+C` par `SendInput`, attendre que la séquence change
   (sondage 50 ms, plafond ~600 ms).
4. Séquence inchangée ⇒ **rien n'était sélectionné** : on s'arrête, notification, le
   presse-papiers n'a pas bougé.
5. Lire le texte, **restaurer le presse-papiers immédiatement**.
6. `DictationBroker.DictateAsync(reason: "instruction de retouche de sélection", 90 s,
   initialSilenceMs: 12_000, addToHistory: false)`.
7. `AiRewriteService.RewriteAsync(sélection, instruction, ct)`. **Pendant l'appel (3-8 s), la
   machine à états est à `Idle` et le badge serait invisible** : ce lot introduit l'API minimale
   `BadgeWindow.ShowActivity(libellé, cléCouleur)` / `ClearActivity()` pour afficher
   « Retouche… ». Le lot 19 la reprend et l'étoffe (`UpdateActivity`, restauration de l'activité
   après une dictée).
8. Succès **et cible encore au premier plan** ⇒ `TextInjector.Inject(résultat, cible)`. Cible
   plus au premier plan ⇒ le résultat part en **bulle** (piège 8). Échec ⇒ **rien n'est
   remplacé**, message d'erreur (les messages français existent déjà).
9. Si `FocusProbe` a répondu « lecture seule » (une page web), **on ne remplace pas** : le
   résultat part dans une **bulle de note** (§7.9), qui sait déjà l'insérer ailleurs ou le copier.

---

## 4. Pièges — dont deux qui peuvent faire des dégâts

1. **Un `Ctrl+C` sans sélection ne vide pas le presse-papiers.**
   *Symptôme :* on traduit le texte copié une heure plus tôt et on l'écrase par-dessus la
   sélection. *Cause :* `Ctrl+C` sur une sélection vide est un no-op silencieux, le presse-papiers
   garde son contenu précédent. *Règle :* `GetClipboardSequenceNumber()` comme sentinelle — **pas
   de changement de séquence, pas de retouche**. C'est le piège central de ce lot.
2. **Dans un terminal, `Ctrl+C` interrompt le processus en cours.**
   *Symptôme :* le raccourci tue un build ou un serveur qui tournait. *Cause :* on synthétise une
   frappe réelle, pas une commande de copie. *Règle :* refuser la capture quand la fenêtre au
   premier plan est une console (`ConsoleWindowClass`, `CASCADIA_HOSTING_WINDOW_CLASS`) — la garde
   est **structurelle, pas optionnelle**.
3. **`Ctrl+1`, ou tout raccourci d'application courant, est confisqué système-wide** par
   `RegisterHotKey`. *Règle :* défaut `Ctrl+Alt+²`, modifiable par `HotkeyRecorder`, et refus des
   combinaisons à un seul modificateur usuel.
4. **`HotkeyManager` ne gère qu'un raccourci.** *Règle :* passer à N raccourcis identifiés, en
   gardant `MOD_NOREPEAT` **et** le debounce 250 ms sur chacun (§6.2, §6.3).
5. **Le presse-papiers peut être tenu par une autre application.** *Règle :* réutiliser la
   doctrine de reprise de `TextInjector`, ne pas en écrire une seconde.
6. **Un e-mail entier fait quelques milliers de caractères.** *Règle :* borner la sélection
   (proposition : 20 000 caractères), **prévenir au-delà plutôt que tronquer silencieusement**.
7. **La sélection part sur le réseau.** *Règle :* même frontière qu'au §7.12 — désactivé par
   défaut, invisible sans clé API, aucun envoi sans le geste explicite du raccourci, et le journal
   ne porte que des longueurs.
8. **La sélection peut changer pendant l'appel.** *Symptôme :* l'utilisateur a cliqué ailleurs
   pendant les 3-8 s ; `TextInjector` réactive la cible (c'est son comportement voulu pour la
   dictée) et le collage écrase ce qui est **maintenant** sélectionné. *Règle :* au retour de
   l'appel, si la fenêtre au premier plan n'est plus la cible mémorisée, **ne pas coller** —
   livrer le résultat en bulle. Le risque résiduel — une resélection dans la **même** fenêtre
   pendant l'appel — est accepté et documenté : l'appel est court et l'utilisateur vient de donner
   l'ordre. Le texte n'est jamais perdu, même doctrine qu'`HistoryService` avant injection.

---

## 5. Critères d'acceptation

Vérifications manuelles, reproductibles.

1. Sélectionner un paragraphe dans le Bloc-notes, raccourci, « mets ça au passé » → le paragraphe
   est remplacé.
2. Même chose dans **Outlook** et dans **Word**.
3. **Rien de sélectionné** → notification « aucun texte sélectionné », le presse-papiers est
   intact, rien n'est collé.
4. **Windows Terminal au premier plan** avec un processus en cours → le raccourci **ne fait
   rien**, le processus survit.
5. Sélection dans une page web (lecture seule) → le résultat arrive **en bulle**, la page n'est
   pas modifiée.
6. Réseau coupé → message d'erreur, **le texte d'origine est intact**.
7. Échap pendant la dictée d'instruction → rien n'est remplacé.
8. Fonctionnalité désactivée (défaut) → le second raccourci n'est **pas enregistré**, comportement
   identique à la 1.2.0.
9. `PreserveClipboard` respecté aux deux bouts : après une retouche, le presse-papiers contient ce
   qu'il contenait avant.
10. Pendant l'appel réseau, cliquer dans une autre application → **rien n'est collé**, le résultat
    arrive en bulle.

---

## 6. Fichiers touchés ou créés

| Fichier | Rôle |
|---|---|
| `Core/SelectionCapture.cs` *(nouveau)* | Thread STA, sentinelle de séquence du presse-papiers, garde console, restauration. Seule brique neuve du lot. |
| [`Core/HotkeyManager.cs`](../Core/HotkeyManager.cs) | N raccourcis identifiés ; `MOD_NOREPEAT` + debounce 250 ms conservés **sur chacun**. |
| [`App.xaml.cs`](../App.xaml.cs) | Câblage du parcours §3. |
| [`Models/Settings.cs`](../Models/Settings.cs) | `SelectionRewriteSettings` : `Enabled = false` par défaut, raccourci par défaut `Ctrl+Alt+²`, plafond 20 000 caractères. Une classe par section, comme le veut le motif du fichier ; assainie dans `Sanitize`. |
| [`UI/SettingsWindow.xaml(.cs)`](../UI/SettingsWindow.xaml) | Interrupteur + `HotkeyRecorder`, dans l'onglet **IA** existant — **pas de nouvel onglet**. Tout passe par `SettingsWindow.Save()` (§9.7). |
| [`UI/BadgeWindow.xaml.cs`](../UI/BadgeWindow.xaml.cs) | API minimale `ShowActivity` / `ClearActivity`. |
| [`docs/SPEC.md`](SPEC.md) | **§7.13** (parcours, gardes, pièges 1-8) et **§6** étendu (second raccourci global). |

---

## 7. Sections de spec à écrire (règle n° 1 : la spec est normative)

| Section | Ce qu'elle arrête |
|---|---|
| **§7.13** *(nouveau)* | Le parcours complet, les deux gardes d'entrée (champ éditable, console), la sentinelle de séquence, le repli en bulle, la règle « cible perdue ⇒ pas de collage », les huit pièges. |
| **§6** *(étendu)* | Passage à N raccourcis globaux : identification, `MOD_NOREPEAT` et debounce 250 ms par raccourci, défaut `Ctrl+Alt+²`, refus des combinaisons à un seul modificateur. |
| **Annexe D** | Journal des corrections issues du test terrain, à la suite du dernier numéro sûr. |

---

## 8. Coût et latence

Une retouche = **un** appel `RewriteAsync`, soit le coût déjà mesuré au §7.12 : quelques
centièmes d'euro, 3-8 s après la fin de la dictée d'instruction. **Aucun surcoût** par rapport à
la retouche de bulle existante.

---

## 9. Questions ouvertes

**Aucune.** Toutes les décisions de ce lot sont dérivées de mécanismes déjà arbitrés au §7.12 et
au §7.9.
