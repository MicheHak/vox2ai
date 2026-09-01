# Journal de bord — campagne « pièce jointe image »

> Une entrée par tour, écrite par l'agent au moment du commit : ce qu'il a
> fait, le résultat des tests, les décisions d'interprétation prises faute de
> pouvoir poser une question. C'est ce que lit le tour suivant, qui n'a aucune
> mémoire — et qui paie CHAQUE caractère de ce fichier en contexte.
> **Une entrée = 300 caractères au plus** ; le détail complet vit dans le
> message de commit. Au-delà de 15 entrées détaillées, résumer les plus
> anciennes en une ligne chacune (le volume compte, pas le nombre de lignes).

<!-- Format : - **[T1]** description — tests : n/n verts — note éventuelle -->
- **[S1]** `docs/SPEC.md` : `#### 7.13.9` (flux en 11 étapes, décisions gelées, hors périmètre `NonTextual`/retouche/`Ctrl+²`/correction auto) insérée avant `### 7.14` — tests : 630/630 verts. Annexe D non consommée : [S2] la porte explicitement, un seul numéro sera pris.
- **[S2]** Spec : capacité `SupportsImages` (§7.18.1), frontière « ce qui sort / jamais écrit » + 3 lignes d'erreur (§13), `AttachmentPreviewWindow.xaml(.cs)` (§4.1), **Annexe D 165** (164 était le dernier pris). `CLAUDE.md` racine : confidentialité exacte, 590→630 tests — tests : 630/630 verts.
- **[G1]** `ai.attachImages` / `ai.imagesConsentGiven` / `ai.compat.imagesAttested` (défauts faux) ; borne `Sanitize` : réglage sans consentement ⇒ désarmé (aucune migration inventée) ; révocation par les accesseurs `Preset`/`Model`, champ déclaré EN DERNIER pour survivre au JSON — tests : 640/640 verts (10 neufs, 3 discriminants vérifiés).
- **[F1]** `Core/ClipboardFreshness.cs` : enum `Fraiche|Ancienne|Inconnue` + règle PURE `Evaluate` (seuil 60 s en constante, surchargeable à l'appel). Discordance de séquence, séquence jamais vue et tick qui recule ⇒ `Inconnue` ; borne stricte « moins de 60 s » — tests : 648/648 verts (8 neufs, 3 mutations vérifiées).
- **[F2]** `Add/RemoveClipboardFormatListener` + `WM_CLIPBOARDUPDATE` ; `ClipboardSequenceWatch` ne mémorise que (séquence, tick) ; `HotkeyManager.TryStart/StopClipboardWatch`, refus journalisé UNE fois. Non inscrit ⇒ Inconnue, `Disarm` oublie — tests : 653/653 (5 neufs, 3 mutations).
- **[I1]** `Core/ClipboardImage.cs` : règle PURE `Compute` — grand côté POSÉ à 1568 (jamais calculé), borne d'entrée 40 Mpx en `long` (le produit `int` déborde), pas d'agrandissement, plancher 1 px. Spec inchangée : §7.13.9 porte déjà le bornage — tests : 664/664 (11 neufs, 3 mutations).
- **[I2]** `ClipboardImageReader.Read` : séquence vérifiée AVANT (rien n'est ouvert) et APRÈS l'encodage (octets jetés) ; `Aucune` muet. Lecture STA + JPEG q80 dans `SelectionCapture` (`captureImage`, membre interne `Image`). SPEC §7.13.9 : q80 et 3 Mo précisés, sans Annexe D neuve — tests : 677/677 (13 neufs, 4 mutations).
- **[C1]** `SupportsImages` ajouté à `AiProviderCapabilities` SANS défaut (un prestataire neuf doit trancher) ; vrai en dur sur `anthropic`, `SupportsImagesFor` = préréglage vérifié (`SettingsBounds.CompatPresetSupportsImages`, OpenAI seul) OU attestation. Tests par préréglage, capacité lue à chaud — tests : 691/691 (14 neufs, 3 mutations).
- **[C2]** `BuildChatBody` : `content` en tableau (`text` puis `image_url` base64) UNIQUEMENT si image ; tableau vide = pas d'image. Non-régression octet à octet (2 littéraux), forme avec image, absence de `detail`. Câblage d'`AskAsync` laissé à [C3]/[W1] — tests : 694/694 (3 neufs, 3 mutations).
- **[C3]** `IAiProvider.AskAsync(question, imageJpeg, ct)` : 3 implémentations + façade + App à `null`. `BuildAskContent` PURE — la chaîne sans image, sinon 2 blocs (image PUIS question) ; poids au journal, jamais de pixels. SPEC §7.18.1 : signature corrigée — tests : 698/698 (4 neufs, 3 mutations).
- **[P1]** `AskWithImageSystemPrompt` (texte NEUF, jamais concaténé) + `AskSystemPromptFor` PURE, câblée dans les deux prestataires. La v2 pose l'image en DONNÉE et la voix en INSTRUCTION, règle EN PREMIER ; « informations que tu n'as pas / l'écran » retiré. Spec §7.13.9 le portait déjà : aucune Annexe D — tests : 706/706 (8 neufs, 4 mutations).
- **[R1]** `AiRewriteResult.ImageOmitted` (additif, faux) + `SelectionDelivery.Banner(kind, question, imageOmitted)` PURE : point de vérité unique des 4 bandeaux, câblée aux 2 sites d'`App`. Libellé retenu « RÉPONSE DE L'IA · IMAGE NON ENVOYÉE » (la spec ne le fixait pas). SPEC §7.13.9 + §7.18.1 corrigés AVANT le code (§7.18.1 interdisait le champ) — tests : 714/714 (8 neufs, 4 mutations).
- **[R2]** `ShouldRetryWithoutImage(code, imageJointe, dejaRepris)` PURE (400 + image + jamais repris), rejeu UNIQUE câblé aux 2 prestataires, corps jamais lu ; `ImageOmitted` propagé après lecture du JSON. Spec §7.13.9 : fonction nommée, pas d'Annexe D — tests : 724/724 (10 neufs, 3 mutations).
