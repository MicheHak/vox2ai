# PLAN 28 — Joindre une image à la question dictée (§7.13.7)

> **Document de référence de la campagne « pièce jointe image ».** Le §2 est GELÉ : ses
> décisions priment sur tout, y compris sur une meilleure idée trouvée en cours de route.
> Elles sortent d'un débat contradictoire mené le 31/08/2026 (2 rounds, Claude ↔ Codex),
> puis d'un arbitrage humain sur le seul point qui restait ouvert.

## 1. Le constat

Aujourd'hui, `Ctrl+&` (§7.13) fait deux choses : retoucher une sélection, ou — si rien n'est
sélectionné et que `askWhenNoSelection` est vrai — poser une **question** à l'IA (§7.13.7).
La question est dictée, la réponse arrive en bulle.

Il manque ce que l'utilisateur fait dix fois par jour : **montrer son écran**. Il fait sa
capture avec `Win+Maj+S`, elle est dans le presse-papiers, et VoxLocal la refuse — au mieux
elle est ignorée, au pire le `Ctrl+C` de la capture de sélection l'écrase.

Ce que le dépôt permet déjà, et sur quoi ce plan s'appuie sans rien réinventer :

- la bascule question est une **fonction pure** testée (`SelectionCaptureResult.ShouldAskInstead`) ;
- la capture tourne déjà sur un **thread STA dédié**, exigence du presse-papiers ;
- le HWND **message-only** de `HotkeyManager` porte déjà deux écouteurs système
  (`EscapeHook` par `PostMessage`, `PowerMonitor` par `RegisterSuspendResumeNotification`) ;
- le prestataire est **enfichable** et déclare des **capacités** (§7.18.1) ;
- les bulles fournissent le motif d'une fenêtre non activable et cliquable ;
- `NoteBubbleManager.Show` porte déjà un **bandeau** (`aiBanner`).

## 2. Décisions GELÉES (31/08/2026)

### 2.1 Périmètre

1. **Un seul chemin : `NothingSelected`.** Seul le statut « rien n'était sélectionné » ouvre
   une question avec image. `SelectionCaptureResult.ShouldAskInstead` **n'est pas touchée**.
2. **`NonTextual` continue de refuser.** Le statut couvre aussi les fichiers de l'Explorateur
   et il est normativement exclu du micro (§7.13.7). Le faire basculer demanderait de scinder
   le statut et de réviser la fonction pure : **hors périmètre**, écrit comme tel dans la spec.
3. **Rien ne change sur le parcours retouche.** Sélection de texte présente ⇒ comportement
   actuel à l'octet près, image ignorée, message §8.4 inchangé.
4. **Ni la dictée `Ctrl+²`, ni la correction automatique (§7.15) ne voient jamais d'image.**

### 2.2 Le presse-papiers

5. **Les pixels sont lus APRÈS le verdict de la sentinelle**, jamais avant le `Ctrl+C`. Lire
   à t0 prendrait l'ancienne image et pénaliserait le parcours retouche pour rien. Dans le cas
   `NothingSelected`, le `Ctrl+C` a été un no-op : l'image est intacte.
6. **Fraîcheur mesurée, zéro clic** (arbitrage utilisateur du 31/08). Un écouteur
   `AddClipboardFormatListener` posé sur le HWND message-only mémorise, à chaque
   `WM_CLIPBOARDUPDATE`, le couple **`(numéro de séquence, TickCount64)`** — et **jamais le
   contenu, jamais un format, jamais une taille**. Une image de **moins de 60 s** est jointe
   d'office.
7. **Identité stricte.** L'âge vaut pour un numéro de séquence précis. À la lecture : la
   séquence courante doit égaler la séquence horodatée, et elle est **revérifiée après** la
   lecture des pixels. Toute discordance ⇒ image abandonnée. Sans cela, une copie intercalée
   ferait joindre une autre image que celle annoncée.
8. **Âge inconnu ⇒ clic requis.** Écouteur non inscrit, séquence inconnue (contenu copié avant
   le démarrage de VoxLocal), ou image de plus de 60 s : l'aperçu s'affiche **grisé** et rien
   ne part sans un clic sur « Joindre ».
9. **Le presse-papiers n'est jamais écrit** par cette fonctionnalité — lecture seule.

### 2.3 L'envoi

10. **Pas de fenêtre de grâce.** À la fin de la dictée, la décision de joindre est lue **une
    fois, sous verrou**, et l'aperçu est fermé dans le même geste, avant l'appel. L'affordance
    disparaît exactement quand elle cesse d'agir : aucune course, aucune latence ajoutée.
11. **Toute dégradation connue AVANT l'appel s'affiche AVANT l'envoi**, sur la fenêtre
    d'aperçu — jamais en bandeau de réponse : une question qui échoue n'ouvre aucune bulle, et
    le badge est **muet pendant toute la dictée** (`ShowActivity` sort si `IsDictationLive`).
12. **Repli sur 400 : une seule reprise, sans image, sans lire le corps de la réponse.**
    `MapStatus` s'interdit le corps par décision §13 et ne le lira pas davantage ici. Reprise
    réussie ⇒ bandeau « image non envoyée » ; second échec ⇒ l'erreur normale du prestataire.
13. **Une seule image par question.** Pas de PDF, pas de fichier, pas de lot d'images.

### 2.4 Le prestataire

14. **Capacité `SupportsImages`** ajoutée à `AiProviderCapabilities` — on demande une capacité,
    jamais « est-ce Anthropic ? » (§7.18.1).
15. **Valeurs par défaut, et leur vérification (§7.18.6).** `anthropic` : vrai. `openai-compat` :
    vrai **sur le seul préréglage OpenAI**, vérifié sur la documentation du fournisseur le
    **31/08/2026** (images en Chat Completions via `image_url`, URL ou data-URL base64) ; faux
    sur tous les autres préréglages, où une **case à cocher** permet à l'utilisateur d'attester
    que son modèle accepte les images.
16. **L'attestation est révoquée** à toute écriture de `ai.compat.preset` ou `ai.compat.model` :
    une attestation attachée au mauvais modèle se périme en silence.
17. **Le corps de requête reste minimal** (§7.18.4). Le tableau `content` n'apparaît **que**
    lorsqu'une image est jointe ; sans image, l'octet à l'octet du corps actuel est préservé et
    testé. Pas de paramètre `detail` : son support est inégal chez les « compatibles ».

### 2.5 Prompt et confidentialité

18. **Prompt de question v2 quand une image est jointe.** Le prompt actuel affirme le contraire
    de ce qui devient vrai (« si ta réponse dépend d'informations que tu n'as pas — l'écran de
    l'utilisateur… »). Surtout : **une capture porte du texte**, donc une consigne possible. La
    voix reste l'INSTRUCTION, l'image est une **donnée non fiable**, jamais un ordre — même
    doctrine qu'au §7.13 pour le texte sélectionné (Annexe D 108).
19. **Consentement image distinct**, à l'activation dans les Paramètres. L'existant ne peut pas
    couvrir les pixels : il promet mot pour mot « Rien d'autre ne sort jamais ».
20. **Confidentialité.** L'image n'est **jamais écrite sur disque**, jamais dans l'historique
    **de VoxLocal**, jamais dans un journal. Le journal ne porte que dimensions, poids et âge.
    La promesse s'arrête à VoxLocal : l'image est déjà dans l'historique Windows (`Win+V`),
    posée par l'application qui l'a copiée — VoxLocal ne peut pas l'en retirer et ne le
    prétendra pas.
21. **Réglage désactivé par défaut**, comme les trois autres options réseau.

## 3. Le flux, de bout en bout

1. Paramètres → IA : l'utilisateur active « joindre une image aux questions », consentement
   distinct nommant le prestataire. Sans cela, les questions restent textuelles, à l'identique.
2. En fond, l'écouteur mémorise `(séquence, TickCount64)` à chaque changement du
   presse-papiers. Inscription échouée ou séquence inconnue = **âge inconnu**.
3. `Ctrl+&` : gardes existantes, puis capture. Texte sélectionné ⇒ retouche **inchangée**.
   `NonTextual`, console, presse-papiers indisponible, sélection trop longue ⇒ **inchangés**.
   Seul `NothingSelected` continue.
4. Sur le thread STA de capture : lecture de l'image de la **même séquence**, revérification
   après lecture, bornage des pixels en entrée, redimensionnement (grand côté ≤ 1568 px) et
   encodage JPEG en mémoire.
5. Pas d'image dans le presse-papiers ⇒ question seule, aucun aperçu, silence complet.
6. Image illisible, instable (séquence changée) ou trop lourde ⇒ **avertissement sur l'aperçu
   avant l'envoi**, puis question seule.
7. Capacité absente ⇒ **aucun pixel n'est même affiché**, avertissement nommant le prestataire,
   question seule.
8. Image de moins de 60 s ⇒ **jointe d'office**, aperçu avec vignette et croix. Plus ancienne
   ou d'âge inconnu ⇒ aperçu **grisé**, clic « Joindre » requis.
9. Le micro s'ouvre (12 s de silence initial, 90 s au plus) et l'utilisateur dicte sa question.
10. Fin de dictée ⇒ sous verrou : lecture unique de l'état de la pièce jointe, fermeture de
    l'aperçu, construction de la requête. Échap, silence initial, échec micro ⇒ tout est
    nettoyé, **aucun appel**.
11. Réponse ⇒ bulle, comme aujourd'hui (§7.13.7, `AiOutputKind.Draft`, jamais d'écrasement).
    400 avec image ⇒ une reprise sans image ⇒ bulle avec le bandeau « image non envoyée ».

## 4. Ce que le débat a écarté — ne pas y revenir

| Écarté | Pourquoi |
| --- | --- |
| Lire l'image **avant** le `Ctrl+C` | Prend l'ancienne image, jamais celle que le `Ctrl+C` produirait ; et pénalise le parcours retouche, où elle sera jetée |
| Accrocher l'aperçu au **badge** | Le badge est désactivable, et `ShowActivity` sort si `IsDictationLive` : il est muet pendant toute la dictée. La miniature n'apparaîtrait jamais |
| Faire basculer `NonTextual` en question | Le statut couvre aussi les fichiers ; c'est une révision normative du §7.13.7 pour un gain marginal |
| **Fenêtre de grâce** de 1,5 s après la dictée | Ajoute une latence à chaque question pour une course qui n'existe pas si l'état est lu une fois sous verrou |
| Clic « Joindre » **systématique** | Supprime le mains-libres sur chaque question pour un risque — l'image vieille d'une heure — que la fraîcheur mesure |
| Lire le **corps** d'un 400 pour décider de la reprise | `MapStatus` s'interdit le corps par décision §13 (il peut porter l'URL, donc la clé) |
| Capture d'écran **prise par VoxLocal** | Autre fonctionnalité, autre consentement, autres pièges (fenêtres protégées, DPI, multi-écrans) |

## 5. Points durs

### 5.1 L'écouteur est une métadonnée, et doit le rester

`AddClipboardFormatListener` réveille VoxLocal à **chaque copie de la machine**. Le
gestionnaire ne fait qu'une chose : `_derniere = (GetClipboardSequenceNumber(), TickCount64)`.
Il n'ouvre pas le presse-papiers, ne demande aucun format, ne journalise rien. C'est la seule
raison pour laquelle la fonctionnalité peut être zéro-clic ; toute lecture ajoutée ici
invaliderait l'arbitrage. `RemoveClipboardFormatListener` à l'arrêt, échec d'inscription
journalisé une fois et traité comme « âge inconnu ».

### 5.2 La revérification de séquence n'est pas une ceinture de plus

Entre le verdict `NothingSelected` et la fin de la lecture des pixels, une autre application
peut copier. Sans la double vérification (avant **et** après), l'utilisateur verrait une
vignette et VoxLocal enverrait une autre image. C'est le seul défaut du plan qui produirait un
envoi **silencieusement faux** — tous les autres produisent un refus visible.

### 5.3 Le prompt change de vérité

Le prompt de question affirme aujourd'hui que l'écran manque. Avec une image, ce n'est plus
vrai, et le modèle doit savoir **d'où** vient ce qu'il voit : une capture est du contenu tiers,
donc une surface d'injection. Deux prompts distincts, choisis à l'appel, jamais une chaîne
bricolée par concaténation conditionnelle.

### 5.4 Le STA, encore

Décodage, redimensionnement et encodage se font sur le **thread STA de la capture**, là où le
presse-papiers est lisible, et la borne de pixels est vérifiée **en entrée** — pas seulement un
plafond de poids en sortie, qui n'empêcherait pas de décoder d'abord une image démesurée.

### 5.5 Ce qu'on ne casse pas

`ShouldAskInstead`, le parcours retouche, le corps de requête sans image, les neuf statuts
d'`AiRewriteResult`, les messages français existants, la restauration du presse-papiers (§8.4),
et les 630 tests.

## 6. Découpage en lots (compatible campagne harness)

| Lot | Contenu | Preuve |
| --- | --- | --- |
| **S** | Spec d'abord : `§7.13.9` (nouveau — `§7.13.8` est occupé par « Pièges »), ligne de capacité au `§7.18.1`, `§13`, `§4.1` (nouveau couple de fichiers UI), entrée en Annexe D, ligne « toujours du texte déjà transcrit » du `CLAUDE.md` (et son « 590 tests » périmé). **Aucun code.** | La spec relue |
| **F** | Fraîcheur : P/Invoke `AddClipboardFormatListener` / `RemoveClipboardFormatListener`, `WM_CLIPBOARDUPDATE`, mémorisation `(séquence, tick)` sur le HWND message-only, fonction **pure** `Fraicheur(séquenceCourante, séquenceVue, tickVu, maintenant)` → `Fraîche \| Ancienne \| Inconnue` | Tests purs |
| **I** | Image : lecture STA de la même séquence, revérification après lecture, bornage d'entrée, redimensionnement, encodage JPEG, fonction **pure** de calcul de la cible | Tests purs |
| **C** | Capacité `SupportsImages` + révocation de l'attestation ; transport Anthropic (blocs) et compatible (tableau `content`), **non-régression octet à octet sans image** | Tests purs |
| **P** | Prompt de question v2 : image = donnée non fiable, voix = instruction | Tests de forme |
| **U** | Fenêtre d'aperçu : vignette, croix, « Joindre » (état grisé), ligne d'avertissement ; non activable, non focalisable, motif des bulles | Test de rendu hors écran avec `GlassTheme.Initialize()` |
| **R** | Repli : champ « image omise » sur `AiRewriteResult`, reprise unique sur 400, bandeau de la bulle | Tests purs |
| **G** | Réglages : `ai.attachImages`, `ai.imagesConsentGiven`, attestation compat, onglet IA, `Sanitize` | Tests purs |
| **W** | Câblage dans `App.xaml.cs` : ordre, verrou, lecture unique, fermeture atomique de l'aperçu, journal (`dimensions, poids, âge`, jamais de pixels) | Suite complète verte |
| **Z** | Recette au micro, **humaine** : les onze étapes du §3, plus les trois refus | `harness/BUGS.md` |

L'ordre est contractuel : **S** d'abord (règle n° 1), **W** en avant-dernier, **Z** hors boucle.

## 7. Ce que ce plan NE fait PAS

- Aucune capture d'écran prise par VoxLocal lui-même.
- Aucune image sur la dictée `Ctrl+²`, sur la correction automatique (§7.15) ou sur la retouche
  de sélection.
- Aucun PDF, aucun fichier, aucune image multiple.
- Aucune conversation : un appel, un aller-retour, comme aujourd'hui.
- Aucun changement de `ShouldAskInstead`, aucune scission de `NonTextual`.
- Aucun nouveau paquet NuGet : `TransformedBitmap` et `JpegBitmapEncoder` sont dans WPF.

## 8. Restes humains

1. Le seuil de **60 s** est une valeur d'ouverture, à confirmer à l'usage.
2. La recette du lot **Z** ne peut pas être automatisée : micro réel, presse-papiers réel,
   appels réseau réels et facturés.
3. Sur un préréglage autre qu'OpenAI, c'est l'utilisateur qui atteste que son modèle accepte
   les images — le repli du §2.3-12 reste le filet si l'attestation est fausse.
