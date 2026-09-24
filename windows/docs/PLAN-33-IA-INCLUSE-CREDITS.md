# PLAN 33 — L'IA incluse : compte Vox2AI, abonnement en crédits, routeur serveur

> **Statut : version 2, relue par Codex (fil `/join`, tours 3 à 5 du 24/09/2026). Au
> tour 5, Codex ne retenait plus qu'un seul point bloquant (le coût des délais dépassés) et
> deux corrections de rédaction : tous trois sont intégrés (§3.3, §3.4, §3.6, §5.4). GELÉ le
> 24/09/2026.** Les décisions produit du §2 sont prises par
> l'utilisateur et ne se rediscutent pas. La v1 du plan a reçu un NO-GO « non codable sans
> décision supplémentaire » : ce qui y manquait (livraison, arrondis, calendrier, statuts,
> repli, voix, protocole d'appareil) est tranché ici, avec une consigne constante de
> l'utilisateur : **simplifier au maximum**.
>
> Aucun code écrit. Aucun système de paiement : **les crédits sont de l'« argent
> imaginaire »** tant que le lot P1 n'est pas ouvert. Mais **les coûts fournisseurs, eux,
> sont réels dès le premier appel** : aucun appel réel avant les protections minimales (§9).
>
> Plan **transversal** : première dépendance entre `windows/` et `landing-page/`. Le
> `CLAUDE.md` racine exige de documenter d'abord le contrat partagé et son propriétaire : lot
> C0. Base : commit `5f17a7c`, produit `1.4.2`. Annexe D réservée : **195** (194 : plan 32).

## 1. Le constat

Aujourd'hui, chaque fonction IA exige que l'utilisateur colle **sa propre clé** d'un
prestataire (§7.18.7, écran ⑤ du §17). Pour le public visé, non technique depuis le 28/08
(encadré de tête de `PLAN-26`), c'est rédhibitoire. Et le produit ne gagne rien sur l'IA
qu'il fait consommer.

La décision : **Vox2AI fournit l'IA elle-même**, avec ses propres clés, sur son serveur, et
la vend par abonnement, comme Claude ou Codex.

## 2. Décisions de l'utilisateur (24/09/2026) — GELÉES

**D1. La dictée locale reste gratuite, sans compte, sans réseau.** Une panne du serveur
Vox2AI ne l'affecte jamais.

**D2. Toute l'IA passe par Vox2AI** : correction (§7.15), retouche et question (§7.12,
§7.13), voix (§7.20), tuteur (plan 32), puis Jev.

**D3. Les clés personnelles sont retirées**, sans option (migration au §5.5).

**D4. Abonnement mensuel.** Chaque palier donne une **enveloppe mensuelle**, dépensée
librement. Il y aura **plusieurs paliers**, non chiffrés pour l'instant. **Pas de report**
d'un mois sur l'autre, comme chez Claude. **20 € offerts à l'inscription** pendant le
développement.

**D5. Prix = coût du prestataire × un coefficient serveur**, calculé **après** la réponse. La dernière
demande peut dépasser l'enveloppe : ce n'est pas grave, **il faut simplifier au maximum**.

**D6. L'utilisateur voit une barre de progression**, pas le prix d'une demande ni le
modèle.

**D7. Des crédits épuisés ne sont pas une erreur** : l'application le dit simplement.

**D8. Le compte se crée seulement quand l'utilisateur active l'IA**, par une modale qui
présente les conditions à accepter.

**D9. La molette de puissance devient un niveau de qualité** (§7.16). La correction
automatique reste hors molette.

**D10. Routeur maison dans Laravel, dans le même projet que le site.** 9router, examiné le
24/09/2026, est écarté : outil local pour un développeur seul, sans comptes ni quotas, et
fondé sur la réutilisation d'abonnements personnels, inutilisable pour servir des clients.

**D11. Actions Claude Code (§7.14) : exception unique à D2**, tranchée par Claude sur
délégation de l'utilisateur. Elles passent par le compte Claude de l'utilisateur, ne coûtent
rien à Vox2AI, sont déjà désactivées par défaut. Elles restent **inchangées, hors forfait,
non mises en avant**, et **hors des gardes de connexion et de quota** de Vox2AI.

## 3. Le calcul

### 3.1 Tout se compte en micro-euros

Pas d'unité « crédit » en interne : l'utilisateur ne voit qu'une barre (D6). Tous les
montants sont des **entiers en micro-euros** (1 µ€ = 0,000001 €), sans arrondi au crédit
supérieur. La v1 arrondissait au crédit de 0,001 € : une demande à 0,0001 € aurait été
facturée dix fois son coût (revue Codex). En micro-euros, l'écart d'arrondi est
négligeable. Le mot « crédits » reste le vocabulaire de l'interface.

### 3.2 La formule

Les prestataires ne renvoient pas un prix mais une **consommation** : jetons d'entrée, de
sortie, de cache et de réflexion, images, caractères ou secondes d'audio. D'où :

```
coût_usd        = Σ (quantité × prix unitaire)          barème du prestataire, version v_b
coût_eur        = coût_usd × taux_usd_eur               taux administratif, version v_t
débit_calculé   = arrondi(coût_eur × coefficient × 10⁶)   coefficient, version v_c
débit_prélevé   = min(débit_calculé, solde restant)
dépassement     = débit_calculé − débit_prélevé
```

- Les versions `v_b`, `v_t` et `v_c` sont **celles en vigueur à l'admission de la
  demande**, écrites dans le grand livre : le calcul se refait à l'identique plus tard.
- Le **taux dollar → euro** est fixé par l'administration et revu une fois par mois : pas
  de conversion en temps réel.
- Les jetons de réflexion se comptent comme de la sortie, même invisibles : c'est pourquoi
  on lit la consommation renvoyée, sans jamais l'estimer.
- Ce « coût » est un **coût conventionnel** (barème public, taux fixé), pas la facture
  exacte au centime près.

**Les API de coûts en dollars** (chez Anthropic, `cost_report` de l'API d'administration ;
OpenAI a un équivalent) rendent des montants **par jour et pour toute l'organisation**. Elles
ne peuvent pas débiter un utilisateur ; elles servent au **rapprochement quotidien** (§6).
Un écart peut venir d'un barème périmé, d'appels non débités (§3.3), d'autres usages du
même compte ou d'un décalage horaire : l'alerte oblige à regarder, elle ne désigne pas la
cause. D'où une règle d'exploitation : **un compte prestataire (ou un espace de travail)
dédié au service Vox2AI**, que rien d'autre n'utilise.

### 3.3 Ce qui est débité : la règle la plus simple

**Si le prestataire a rendu une consommation, on débite.** Peu importe que l'application ait
ensuite affiché la réponse : le serveur ne peut pas prouver l'affichage, et une règle « perdu
= gratuit » ne serait pas implémentable proprement (revue Codex). Donc :

| Cas | Débit utilisateur | Coût pour Vox2AI |
|---|---|---|
| Réponse du prestataire, avec consommation | **oui** | oui |
| Réponse rendue, mais l'application l'a perdue (réseau coupé) ou jugée invalide localement | **oui** | oui |
| Erreur du prestataire sans consommation (4xx, 5xx) | non | non |
| Délai dépassé côté serveur : consommation inconnue | non | **oui, absorbé**, et visible en supervision ; le **coût maximal de la tentative** (plafonds du §4.3 au barème en vigueur) est imputé **au seul plafond du jour** (§3.5), jamais au solde, et enregistré à part comme montant prudent |
| Refus avant appel (solde nul, plafond, limite, coupe-circuit) | non | non |

### 3.4 Les garde-fous, sans réservation ni verrou (D5)

Avant chaque appel, le serveur vérifie, dans cet ordre :

1. le **coupe-circuit** de l'opération ;
2. la **limite par minute** : 20 demandes par utilisateur et par minute, toutes opérations
   confondues ;
3. le **plafond du jour** (§3.5) ;
4. le **solde** de la période : strictement positif.

Puis il appelle avec les **plafonds de taille** de l'opération (§4.3), qui bornent le coût
d'une demande. Le règlement après réponse est **atomique** (une transaction qui lit le
solde et écrit le débit), pour ne jamais perdre un débit quand deux réponses arrivent en
même temps. Mais les appels eux-mêmes ne sont pas bloqués pendant leur exécution.

**Le dépassement accepté, chiffré (revue Codex).** Plusieurs demandes peuvent franchir les
contrôles ensemble avant d'être réglées. La borne se calcule ainsi :

```
exposition max ≈ demandes admises pendant la durée max d'une demande
               × tentatives par demande × coût max d'une tentative
```

- La limite par minute est une **fenêtre glissante de 60 s** (20 admissions au plus).
- Le **délai du §4.3 couvre la demande entière**, repli compris : le repli n'a que le temps
  restant. Aucune demande ne dure donc plus de 60 s, et au plus 20 sont en vol à la fois.
- Avec un niveau 5 routé vers un modèle de la gamme Opus (5 $ / 25 $ le million de
  jetons), la tentative la plus chère est une question avec image et 4 096 jetons de sortie :
  environ 0,15 € majoration comprise. Deux tentatives au plus (principal puis repli).

Soit **20 × 2 × 0,15 € ≈ 6 € d'exposition au pire par utilisateur**, sur une rafale
délibérée. Ce montant est accepté (D5), et mesuré par le grand livre. Router le niveau 5 vers
un modèle plus cher relève ce plafond d'autant : toute modification de la table du routeur
refait ce calcul. Ce montant est accepté (D5), et mesuré par le
champ `dépassement` du grand livre.

### 3.5 Le plafond du jour

- **Assiette** : la **consommation théorique** du jour, soit la somme des `débit_calculé`
  **plus** le coût majoré des appels non débités mais coûteux (délais dépassés). Un appel
  qui coûte à Vox2AI compte toujours dans le plafond, même s'il n'est pas débité : sinon des
  échecs répétés passeraient sous tous les radars.
- **Montant** : **25 % de l'enveloppe de référence**. Pour un abonné, c'est son enveloppe
  mensuelle ; pour un compte qui n'a que les crédits offerts, ce sont ces crédits (20 €,
  donc 5 € par jour).
- **Jour** : de minuit à minuit, heure de Paris.

### 3.6 Le calendrier des enveloppes

Deux sortes d'enveloppes, consommées dans cet ordre :

1. **Crédits offerts** : créés à l'inscription, **sans expiration** pendant le
   développement (champ d'expiration prévu, vide pour l'instant) ;
2. **Enveloppe mensuelle** du palier : créée à chaque renouvellement.

Règles :

- **Renouvellement** au jour anniversaire de l'abonnement ; un abonnement du 29, 30 ou 31
  se renouvelle le dernier jour des mois plus courts.
- Le renouvellement est une **tâche planifiée idempotente** : une seule enveloppe par
  utilisateur et par période (contrainte d'unicité en base).
- **Pas de report** : à l'échéance, le reste de l'ancienne enveloppe est perdu.
- Un compte **sans abonnement** n'a que les crédits offerts.
- Un **changement de palier** (administratif pour l'instant) prend effet au prochain
  renouvellement. Exception : le passage d'aucun abonnement à un abonnement ouvre la
  première enveloppe immédiatement.
- Une demande est **réglée sur la période en cours au moment de son règlement**. Les
  réponses qui arrivent juste après un renouvellement se paient donc sur la nouvelle
  enveloppe : ce sont les quelques demandes en vol à cet instant (au plus 20, §3.4), et
  c'est plus simple que de rouvrir l'ancienne.

## 4. L'architecture

```
Vox2AI (Windows)                         Serveur Vox2AI (Laravel, landing-page/)   Prestataires
────────────────                         ───────────────────────────────────────   ────────────
Vox2AiProvider ── jeton d'appareil ──▶   POST /api/v1/ai/{opération}
  (IAiProvider, §7.18)                     1. authentifie l'appareil
SpeechService ─────────────────────▶       2. coupe-circuit, limite/minute, plafond jour, solde
                                           3. ajoute NOS consignes (prompt système)
                                           4. routeur : opération + niveau → modèle ─────▶ Anthropic / OpenAI / …
                                           5. lit la consommation     ◀──────────────────
                                           6. calcule et règle (transaction)
                                     ◀──   7. résultat + état du quota
Barre de quota ◀── GET /api/v1/me/quota
```

### 4.1 L'application envoie la demande, le serveur ajoute nos consignes

Une demande IA contient deux choses différentes :

- **ce que dit l'utilisateur** : le texte dicté, sa question, son instruction, l'image. Ça
  part **tel quel**, comme aujourd'hui ;
- **nos consignes cachées** : le prompt système (« tu es un correcteur, ne reformule
  jamais… »), le modèle, les outils, les plafonds. **Cette partie-là passe côté serveur.**

Sinon, une copie modifiée de l'application pourrait écrire n'importe quelle consigne et
demander le modèle le plus cher, aux frais de Vox2AI. Les prompts dédiés d'aujourd'hui
(`AiRewriteService` : §7.12, §7.13, §7.15 ; plan 32 : `show_step`) **migrent côté serveur**,
ce qui permet de les corriger sans republier l'application. Les **fonctions pures de lecture
et de garde** (`TryReadOutput`, `IsPlausibleCorrection`, `TryReadTutorStep`,
`ResolveTarget`) **restent dans l'application**, qui continue de ne pas faire confiance à ce
qu'elle reçoit.

### 4.2 Les opérations

| Opération | Données de l'utilisateur | Réponse | Niveau (molette) |
|---|---|---|---|
| `correct` | `text` | `text` corrigé | hors molette |
| `rewrite` | `text`, `instruction` | `text`, `kind` (retouche / rédaction) | 1 à 5 |
| `ask` | `question`, `image` facultative | `text` | 1 à 5 |
| `speak` | `text` | audio WAV (octets) | hors molette |
| `tutor-step` | `goal`, `history` (résumé texte), `elements`, `image` facultative | l'objet `show_step` du plan 32 §4 | 1 à 5 |

Chaque demande porte un **`request_id`** (UUID créé par l'application). Il sert à **ne
jamais débiter deux fois** la même demande si l'application renvoie la requête après une
coupure. Le contenu n'étant jamais conservé, un renvoi d'une demande déjà traitée reçoit
`already_processed`, sans rejeu.

### 4.3 Les plafonds par opération (réglages serveur, valeurs de départ)

| Opération | Entrée max | Sortie max | Délai serveur | Tentatives |
|---|---|---|---|---|
| `correct` | 8 000 caractères | 1 024 jetons | 10 s | 1 + 1 repli |
| `rewrite` | 20 000 car. + instruction 2 000 | 4 096 jetons | 60 s | 1 + 1 repli |
| `ask` | 4 000 car. + image JPEG 1,5 Mo | 4 096 jetons | 60 s | 1 + 1 repli |
| `speak` | 4 000 caractères | — | 30 s | 1, sans repli |
| `tutor-step` | 150 éléments, 12 000 car. de résumé + image 1,5 Mo | 512 jetons | 30 s | 1 + 1 repli |

Une entrée qui dépasse est **refusée avant tout appel** (`input_too_large`), jamais tronquée
en silence.

### 4.4 Le routeur

Une table en base, modifiable sans republier l'application : pour chaque **opération et
niveau**, un modèle principal et **un** repli, avec les capacités exigées (texte, image,
outil strict, audio).

- **Le repli se déclenche sur une erreur 5xx, une surcharge (429) ou un délai dépassé**
  chez le prestataire principal. Jamais pour économiser en silence. Au plus un repli par
  demande.
- Une première tentative qui a coûté (délai dépassé) est **absorbée** par Vox2AI (§3.3) ;
  seule la tentative qui rend la réponse est débitée.
- Un repli ne va **jamais** vers un prestataire absent de la liste publiée des
  sous-traitants (§7).
- **Aucun changement de modèle en production sans test de qualité** sur un jeu d'exemples
  de l'opération (le lot 20 en a déjà un pour la correction).
- Les identifiants de modèle vivent dans cette table, **vérifiés sur la documentation du
  fournisseur** (règle du §7.18.6, déplacée côté serveur).

### 4.5 Les réponses et les statuts

Toute réponse du serveur, succès ou refus, porte l'**état du quota** :

```json
"quota": {
  "used_micro_eur": 12840000,
  "limit_micro_eur": 20000000,
  "period_end": "2026-10-24T00:00:00+02:00",
  "daily_remaining_micro_eur": 3100000,
  "revision": 418
}
```

`revision` croît à chaque règlement : l'application **ignore un état plus ancien** que celui
qu'elle affiche, pour qu'une réponse en retard ne fasse pas remonter la barre. Plusieurs
appareils d'un même compte partagent le même quota ; chacun le met à jour à sa prochaine
réponse.

Les refus ont un **code HTTP** et un **statut métier** distincts :

| HTTP | Statut métier | Signification | `retry_at` |
|---|---|---|---|
| 401 | `not_signed_in` / `session_expired` | pas de jeton, ou jeton révoqué ou expiré | — |
| 402 | `quota_exhausted` | enveloppe de la période épuisée | fin de période |
| 429 | `daily_cap_reached` | plafond du jour atteint | minuit, heure de Paris |
| 429 | `rate_limited` | plus de 20 demandes dans la minute | quelques secondes |
| 403 | `account_blocked` | compte bloqué par l'administration | — |
| 503 | `operation_disabled` | coupe-circuit actif sur l'opération | — |
| 503 | `service_unavailable` | prestataires ou compteur indisponibles | — |
| 422 | `input_too_large` / `invalid_request` | entrée hors plafonds ou mal formée | — |
| 409 | `already_processed` | `request_id` déjà réglé | — |

### 4.6 La connexion d'un appareil (RFC 8628, paramètres fixés)

1. L'application demande un code : le serveur rend un **code utilisateur** (8 caractères
   lisibles, par exemple `WDJB-MJHT`), un **code secret d'appareil** (jamais affiché), une
   **expiration de 10 minutes** et un **intervalle d'interrogation de 5 s**.
2. L'application ouvre le navigateur sur `vox2ai.com/connecter?code=WDJB-MJHT`.
3. L'utilisateur crée son compte ou se connecte, vérifie son e-mail à la création,
   **accepte les conditions** (D8), puis confirme le code.
4. L'application interroge le serveur avec le code secret et reçoit
   `authorization_pending`, `slow_down` (elle ralentit de 5 s), `access_denied` ou
   `expired_token`, jusqu'au succès.
5. En cas de succès : un **jeton d'appareil** (Sanctum), à **usage unique** pour le code,
   valable **90 jours** et prolongé à chaque usage, stocké par DPAPI dans un fichier
   **distinct des anciennes clés** (`vox2ai-session.dat`).
6. « Se déconnecter » révoque le jeton ; la page du compte liste et révoque les appareils.

### 4.7 Le serveur Laravel

**Dans le même projet que le site** (`landing-page/`, D10), groupe de routes `/api/v1`,
code sous `app/Ai/…` pour qu'une séparation reste possible plus tard. Motifs : les pages de
compte, de connexion d'appareil et d'abonnement sont des pages du site ; un seul
déploiement, une seule base, un seul domaine. On ajoute un cache pour la limite par minute.

**La base (décision du 24/09/2026, sur les prix relevés dans Laravel Cloud)** : **SQLite en
local et dans les tests** pendant tout le développement, sans aucun coût. En ligne, une
**Laravel MySQL** en configuration « Dev » (au plus 8,30 $ par mois, mise en veille après
5 minutes, 1 jour de sauvegarde), créée **seulement au moment de déployer** (recette R), pas
avant. Postgres « Dev » coûtait plus du double (au plus 19,35 $ par mois) sans sauvegarde,
et le plan n'utilise rien qui lui soit propre : tables, transactions, contraintes
d'unicité. Le code reste portable (migrations Laravel, aucun SQL spécifique), testé sous
SQLite et sous MySQL. Avant le paiement (P1), la base passe à une configuration avec au
moins 7 jours de sauvegarde : le grand livre ne doit pas se perdre. Le `CLAUDE.md` racine devra mentionner que ce dossier
héberge aussi l'API (lot C0).

Tables, **sans aucun contenu dicté** :

- `users`, `devices` (jetons), `device_codes` (codes RFC 8628) ;
- `plans` (paliers : nom, enveloppe mensuelle ; une ligne par palier, jamais une
  constante) et `subscriptions` (palier, jour anniversaire) ;
- `allowances` (enveloppes : type offert/mensuel, période, montant, consommé) ;
- `provider_prices`, `fx_rates`, `markups` (barème, taux, coefficient ; versionnés, avec date
  d'effet) ;
- `routes` (le routeur) et `operation_switches` (coupe-circuits) ;
- `ai_usage`, le **grand livre** : `request_id`, utilisateur, appareil, opération, niveau,
  tentatives (prestataire, modèle, résultat), consommation détaillée, `coût_usd`, versions
  `v_b`/`v_t`/`v_c`, `débit_calculé`, `débit_prélevé`, `dépassement`, enveloppe débitée,
  statut, horodatages. **Aucun texte, aucune image, aucun audio.**

## 5. Côté application

### 5.1 La modale « Activer l'IA » (D8)

C'est le **seul point d'entrée** vers l'IA, proposé à trois endroits : l'écran IA du premier
lancement (§17, qui ne demande plus de clé), l'onglet IA des Paramètres, et tout geste IA
tenté sans compte (bouton IA d'une bulle, raccourci de question, tuteur). Ce dernier point
change une règle actuelle : aujourd'hui, un geste IA sans prestataire disponible est
invisible ou refusé ; il doit désormais **proposer l'activation**.

1. **Ce qui change** : « Vos textes, et pour le tuteur une capture de la fenêtre, sont
   envoyés à Vox2AI et à ses prestataires. La dictée reste 100 % locale. »
2. **Les conditions** : CGU, politique de confidentialité, liste des prestataires.
3. **Créer un compte ou se connecter**, dans le navigateur (§4.6).
4. **Retour dans l'application** : « IA activée. 20 € de crédits offerts pour commencer. »

Les consentements par fonction (§7.12, §7.15, §7.13.9, plan 32) sont **conservés** : se
connecter n'active pas la correction automatique ni le tuteur. Leur texte nomme désormais
« Vox2AI » comme destinataire.

### 5.2 La barre de quota (D6)

- **Onglet IA des Paramètres** : barre « Crédits » (consommé sur enveloppe de la période,
  crédits offerts compris tant qu'il en reste), date de renouvellement, palier, bouton
  « Gérer mon compte » qui ouvre le site.
- **Menu de la zone de notification** : « Crédits : 64 % restants ».
- **Seuils** : à 20 % puis à 5 % restants, un seul message par seuil et par période,
  affiché **sur le badge** (§7.13.5), pas en notification Windows.
- La barre se met à jour avec chaque réponse (`quota`, §4.5), et à l'ouverture des
  Paramètres par `GET /api/v1/me/quota` : pas d'interrogation permanente.

### 5.3 Crédits épuisés, plafond du jour, service coupé (D7)

Jamais présentés comme une erreur. Le texte distingue **fin de mois** et **fin de journée**,
à partir de `retry_at` :

| Fonction | Comportement |
|---|---|
| Correction automatique | le texte brut est livré, comme aujourd'hui en cas d'échec (§7.15) ; le badge l'indique **une fois par session** : « Crédits épuisés — correction en pause jusqu'au {date} » ou « … jusqu'à demain » |
| Question, retouche | pas d'envoi ; le badge affiche le même message |
| Voix | la lecture ne démarre pas, sans message (le texte est déjà à l'écran) |
| Tuteur | l'étape en cours se termine, puis « Crédits épuisés : vous pourrez relancer le tuteur le {date} » (la session n'est pas conservée) |

Nouveaux statuts côté application, en remplacement de `NoKey` là où il ne veut plus rien
dire : `NotSignedIn`, `SessionExpired`, `QuotaExhausted`, `DailyCapReached`, `RateLimited`,
`AccountBlocked`, `OperationDisabled`, `ServiceUnavailable`. Chacun a son texte FR/EN
(§18) et une fonction pure qui décide de l'affichage.

### 5.4 La voix

`SpeechService` ne passe pas par `IAiProvider` : il lit aujourd'hui la clé OpenAI et appelle
le prestataire lui-même (`SpeechService.cs`, autour de la ligne 233). Il est raccordé à
l'opération `speak` du serveur (lot A6). **V1 sans streaming** : le serveur rend l'audio
entier, avec l'état du quota. C'est un recul assumé par rapport au §7.20, qui diffuse
aujourd'hui l'audio en continu : le premier son arrive plus tard. On l'accepte pour
simplifier (un seul format de réponse, un règlement unique) ; la diffusion en continu
reviendra dans un lot ultérieur, avec la question du règlement après un flux. La promesse du §7.20 « la voix vient du
prestataire qui a écrit la réponse » devient « la voix vient de Vox2AI » : le routeur peut
choisir un autre prestataire pour la synthèse. Le §7.20 est révisé en C0.

### 5.5 Le retrait des clés personnelles (D3)

À la première exécution de la version qui embarque ce plan :

- les fichiers **`credentials.dat`** et **`credentials-*.dat`** du dossier de données sont
  effacés, et les réglages de prestataire deviennent sans effet. Le jeton Vox2AI vit dans
  `vox2ai-session.dat` : aucun motif d'effacement ne peut l'atteindre ;
- un marqueur `ai.migratedToVox2Ai` dans `settings.json` empêche de rejouer la migration.
  Un effacement qui échoue est retenté au lancement suivant, et consigné au journal (sans
  contenu) ;
- **aucun transfert silencieux** : les fonctions IA d'un utilisateur existant sont
  suspendues jusqu'à ce qu'il passe par la modale « Activer l'IA » ;
- une notification unique l'explique : « L'IA de Vox2AI remplace votre clé personnelle.
  Activez-la pour continuer. »
- **Retour à une ancienne version** : elle ne trouvera plus de clé et en redemandera une.
  C'est accepté : on ne garde pas un secret inutile pour faciliter un retour arrière.

### 5.6 Le plan 32 sur ce socle

- **Les prompts et le schéma** du tuteur appartiennent **au serveur** en production. Le
  tuteur se développe d'abord sur un prestataire direct via `IAiProvider` (prompt dans la
  façade), puis bascule sur `tutor-step` sans modification de `TutorSession`.
- Le **mode sans image** du plan 32 (D6) est préservé : `image` est facultative.
- `TutorSession` traite les nouveaux refus (§5.3) : il termine l'étape en cours et
  s'arrête.

## 6. Garde-fous et exploitation

- **Protections minimales avant le premier appel réel** (lot B4a) : coupe-circuits, limite
  par minute, plafond du jour, solde, plafonds de taille, et **un budget mensuel posé dans la
  console de chaque prestataire**, qui reste le dernier rempart.
- **Rapprochement quotidien** : la somme des coûts calculés de la veille comparée au rapport
  de coûts du prestataire ; un écart de plus de 2 % déclenche une alerte (§3.2 sur les
  causes possibles).
- **Supervision quotidienne** : coût, marge réalisée, dépassements, appels coûteux non
  débités, consommation par utilisateur, et **total des crédits offerts consommés** (100
  comptes qui épuisent leurs 20 € coûtent à Vox2AI le prix fournisseur de 2 000 € de crédits).
- **Panne du compteur ou de la base** : toute nouvelle dépense est refusée
  (`service_unavailable`) ; la dictée locale continue.
- **Administration** : commandes Artisan d'abord (attribuer un palier, offrir des crédits,
  bloquer un compte, basculer un coupe-circuit), une interface ensuite ; double
  authentification pour y accéder.

## 7. Confidentialité et juridique

- **Le transit par le serveur est un traitement de données**, même sans stockage : Vox2AI
  devient responsable de traitement, les prestataires ses sous-traitants. Il faut les
  contrats, une liste publiée, les transferts hors UE et une procédure en cas de fuite.
- **Aucun contenu** dans les journaux, les traces HTTP, les rapports d'erreur, les files de
  tâches ni les sauvegardes : c'est un point d'audit du lot B4, pas une intention.
- **Conditions de chaque prestataire** : servir ses propres utilisateurs dans une
  application est un cas distinct de la revente d'accès brut à l'API ; le §4.1 place Vox2AI
  dans le premier cas. À vérifier prestataire par prestataire.
- **Documents** : CGU, politique de confidentialité, CGV de l'abonnement. Qualification des
  crédits et droit de rétractation : à faire valider par un juriste avant P1.
- **Promesse produit** : « Dictée locale gratuite, sans compte ; fonctions IA optionnelles
  via Vox2AI et ses prestataires. » Le site et le §1.1 de la spec sont repris en C0.

## 8. ⚠️ La rentabilité, à vérifier avant le paiement

Le principe « coût × coefficient » est gelé (D5) ; **le coefficient est un paramètre
serveur**, modifiable sans republier l'application. Sa valeur, la rentabilité d'un
abonnement (part d'enveloppe consommée, crédits offerts, frais de paiement, appels absorbés)
et le régime fiscal sont tranchés hors de ce dépôt. **Avant P1 : un comptable** sur le
régime et sur le coefficient.

## 9. Découpage en lots

Paiement absent : les lots livrent un système complet avec des crédits attribués par
commande d'administration. **Les coûts fournisseurs sont réels** : aucun appel réel avant
B4a.

| Lot | Produit | Contenu | Preuve |
|---|---|---|---|
| **C0** | racine + spec | `docs/CONTRAT-API-IA.md` : opérations, champs (types, unités, nullabilité, tailles max), réponses, statuts du §4.5, protocole du §4.6, versionnage `/api/v1`, **propriétaire : le serveur** (l'application s'y conforme ; une rupture ouvre `/api/v2`). **Exemples JSON partagés** (`docs/contrat-api-ia/exemples/`) que les tests Laravel et C# doivent accepter ou refuser à l'identique. Les règles métier communes vivent dans ce contrat ; les règles propres à Windows restent dans la SPEC, qui s'y réfère. Spec Windows : §1.1, §7.12, §7.13, §7.15, §7.16, §7.18, §7.20, §9.8, §13, §17, Annexe D 195. `CLAUDE.md` racine : l'API vit dans `landing-page/` | relecture ; exemples présents |
| **B1** | serveur | Migrations portables (SQLite en local, MySQL en ligne), comptes, e-mail vérifié, flux d'appareil du §4.6, jetons par appareil, révocation | tests : chaque réponse du RFC 8628, code expiré, code réutilisé, jeton révoqué |
| **B2** | serveur | Barème, taux, coefficient, enveloppes, calendrier du §3.6, formule du §3.2 (fonction pure), grand livre, règlement atomique | tests : micro-euros, ordre des enveloppes, anniversaire du 31, renouvellement rejoué, règlement concurrent, réponse après renouvellement, compte sans abonnement |
| **B4a** | serveur | Protections minimales : coupe-circuits, limite par minute, plafond du jour (assiette du §3.5), solde, plafonds de taille, statuts du §4.5 | tests : rafale au dernier micro-euro, plafond du jour avec appels absorbés, coupe-circuit, `input_too_large` |
| **B3** | serveur | Opérations `/api/v1/ai/*`, prompts serveur, routeur et repli du §4.4, lecture de la consommation par prestataire, `request_id` | faux client HTTP : consommation lue, repli sur 5xx/429/délai et jamais ailleurs, repli jamais vers un prestataire non listé, `already_processed` |
| **A1** | Windows | `Vox2AiProvider`, statuts du §5.3, lecture de `quota` et de `revision` | faux `HttpMessageHandler` ; exemples partagés de C0 ; réponse ancienne ignorée |
| **A2** | Windows | Connexion d'appareil, `vox2ai-session.dat`, déconnexion, session expirée | cycle complet sur doubles, sans navigateur ni réseau |
| **A3** | Windows | Modale « Activer l'IA », écran IA du §17, geste IA sans compte qui propose l'activation, migration du §5.5, retrait des deux anciens prestataires | tests-gardes : plus aucune lecture de `credentials*.dat`, marqueur de migration, effacement raté retenté ; localisation FR/EN |
| **A4** | Windows | Barre de quota, seuils sur le badge, messages du §5.3 (mois / jour) | fonctions pures : un seul message par seuil et par période |
| **A5** | Windows | Molette = niveau de qualité, correction hors molette | table niveau → opération |
| **A6** | Windows | Voix sur l'opération `speak` (§5.4) | faux transport ; quota mis à jour ; refus sans lecture |
| **B5** | serveur | Administration Artisan, supervision et rapprochement quotidiens | tests des commandes ; alerte d'écart |
| **R** | les deux | Recette réelle sur le compte prestataire dédié | critères ci-dessous |
| **P1** | serveur | *Plus tard* : paiement (Paddle), crédit seulement sur notification signée, doublons et événements hors ordre, remboursement, contestation | ouvert après le §8 |

**Ordre (revue Codex)** : C0 → B1 et B2 → **B4a** → B3, avec A1 et A2 en parallèle sur les
exemples partagés et des doubles → A3, A4, A5, A6 → B5 → R. P1 attend le comptable.

**Critères de sortie de R** :

- **coût** : 50 demandes réelles (20 corrections, 10 questions, 10 retouches, 5 voix,
  5 étapes de tuteur) ; écart entre le coût calculé et le rapport du prestataire < 2 % sur
  la journée, sur le compte dédié ;
- **latence de la correction** avec le serveur intermédiaire : médiane ≤ 1,6 s et p95 ≤ 3 s
  (référence : 1,2 s en direct, Annexe D 114) ;
- **cas adverses**, tous rejoués : rafale au dernier crédit, double règlement d'un même
  `request_id`, compte avec seulement les crédits offerts, réponse arrivée après un
  renouvellement, coupure réseau après génération, migration d'une installation qui avait
  une clé.

## 10. Ce que ce plan NE fait PAS

- Il ne touche pas la transcription locale (D1).
- Pas de paiement réel avant P1.
- Aucun prix par demande visible (D6).
- Pas de clé personnelle, même en option (D3).
- Pas de modification des actions Claude Code (D11).
- Pas de streaming en v1, ni pour le texte ni pour la voix.
- Pas de système d'amis : il pourra réutiliser ces comptes, dans un plan à part.

## 11. Questions ouvertes

Toutes les décisions nécessaires au code sont prises. Restent, **sans bloquer le code** :

1. Les **paliers** réels (noms, prix, enveloppes), avec la facturation (P1).
2. Le **montant définitif** des crédits offerts, et leur éventuelle expiration, avant
   l'ouverture au public.
3. Le **régime fiscal** et la valeur définitive du coefficient (§8), avec un comptable,
   avant P1.
