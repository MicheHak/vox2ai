# Journal de bord — campagne « multi-prestataires »

> Une entrée par tour, écrite par l'agent au moment du commit : ce qu'il a
> fait, le résultat des tests, les décisions d'interprétation prises faute de
> pouvoir poser une question. C'est ce que lit le tour suivant, qui n'a aucune
> mémoire — et qui paie CHAQUE caractère de ce fichier en contexte.
> **Une entrée = 300 caractères au plus** ; le détail complet vit dans le
> message de commit. Au-delà de 15 entrées détaillées, résumer les plus
> anciennes en une ligne chacune (le volume compte, pas le nombre de lignes).

<!-- Format : - **[S1]** description — tests : n/n verts — note éventuelle -->

- **[S1]** `docs/SPEC.md` : section **§7.18** « Prestataire d'IA enfichable » (numéro retenu, à citer par les tâches suivantes) + amendements §4.1 (3 fichiers) et §10.4 (clés par prestataire). **Annexe D 162** consommée. Tour de doc : 459/459 verts, inchangés.
- **[S2]** Encadrés « Correction (plan 27) » aux §7.12, §7.13, §7.15, §7.16 et §9.8 (onglet IA) + **Annexe D 163**. Lecture retenue faute de question possible : changer de prestataire dans les Paramètres ne redemande **aucun** consentement (§2.1.9 muet). Tour de doc : 459/459 verts, inchangés.
- **[P1]** `IAiProvider` + `AiProviderCapabilities` (§7.18.1) ; `ai.provider` (défaut `anthropic`, borné par Sanitize) ; `AiRewriteService` route vers le prestataire enregistré, sinon chemin Anthropic inchangé. Tests : 474/474 verts (+15). Pas d'Annexe D (spec déjà posée en [S1]).
- **[P2]** Tout le SDK Anthropic déplacé dans `AnthropicApiProvider` (§7.18.3) ; la façade ne route plus que vers le registre, où `anthropic` est posé d'office (c'est lui, le repli). Prompts, schémas et fonctions pures restés sur la façade, en `internal`. Tests : 476/476 (+2). Pas d'Annexe D.
- **[P3]** `CredentialStore` par prestataire (§7.18.7) : `HasKey/Load/Save/Clear(providerId)` ; `anthropic` et les formes sans identifiant ⇒ `credentials.dat` + entropie d'origine, sinon `credentials-{id}.dat` + `VoxLocal.{id}.ApiKey.v1` ; identifiant borné `[a-z0-9-]{1,32}`. `HasKey` devient une méthode (cf. DECISIONS). Tests : 485/485 (+9).
- **[O1]** `OpenAiCompatProvider` — fonctions PURES seules (§7.18.4) : `BuildEndpoint` (barre finale normalisée), `BuildChatBody` (system+user, `max_tokens`, ni `response_format` ni `temperature`), `WithJsonInstruction`, `ExtractJsonObject` (motif `ActionService.TryReadJson`). Tests : 503/503 (+18). Pas d'Annexe D.
- **[O2]** `TryReadChatOutput` (contenu + `finish_reason`, raison lue même sur échec), `MapStatus` (401/403 `NoKey` — deux messages distincts, 429, 404, 5xx, défaut large) et `MapFinishReason` (`length` ⇒ `Failed`). Le mapping ne reçoit QUE le code : le corps ne peut pas fuiter (§13). Tests : 535/535 (+32). Pas d'Annexe D.
- **[O3]** `OpenAiCompatProvider : IAiProvider` — quatre appels sur `HttpClient` nu (handler injectable, `Timeout` infini + `CancelAfter` par appel), `Bearer` seulement si clé, lecture `TryReadChatOutput`→`ExtractJsonObject`→`TryReadOutput`. `AiSettings.Compat` posé ici (sinon rien à poster) — cf. DECISIONS. Tests : 545/545 (+10).
- **[O4]** `Compat.Preset` (défaut `custom`), table des 5 préréglages dans `SettingsBounds`, `SanitizeCompat` (préréglage inconnu ⇒ custom, connu ⇒ base URL forcée, sinon http(s) absolue ou vide, modèles trim ≤ 100), `IsUsable` pure, prestataire enregistré dans `App.xaml.cs`. Tests : 576/576 (+31).
- **[O5]** `ShouldAutoCorrect(settings, providerUsable, …)` — la disponibilité du prestataire remplace `hasKey` ; `TranscriptionSession` passe `IsAvailable` ; `ModelForCorrection(CompatProviderSettings)` pure (repli `FastModel`→`Model`). Tests : 578/578 (+2). Pas d'Annexe D (§7.15 déjà amendé en [S2], D 163).
- **[U1]** Onglet IA : sélecteur « Prestataire » en tête, panneau compatible (préréglage → base URL lecture seule hors « Personnalisé », modèle, modèle rapide), clé et « Tester » routés par prestataire, échelle de puissance MASQUÉE hors Anthropic. Tests : 579/579 (+1, fumée STA). Pas d'Annexe D (§9.8 fait en [S2]).
- **[U2]** Libellés §7.12/§7.15 en fonctions PURES (`TexteConsentementRetouche`/`Correction`, `LegendeRetouche`) nommant le prestataire ; `AiPowerController.WheelApplies(Settings, IAiProvider?)` et `IsAvailable` exigent `SupportsPowerScale` (hook, badge et bulle d'un coup) ; `AiRewriteService.CurrentProvider`. Tests : 583/583 (+4).
- **[F1]** `SelfTestGuard.IsSupported` (pure, §7.18.8) consultée par les deux auto-tests AVANT la clé : hors `anthropic`, rapport d'une ligne + code 2, zéro réseau. `CLAUDE.md` : façade/3 fichiers, « aucun identifiant tiers en dur », clés par prestataire, molette Anthropic, 590 tests. Tests : 590/590 (+7).
