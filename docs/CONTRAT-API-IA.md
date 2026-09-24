# Contrat API IA — application Windows ↔ serveur Vox2AI

> **Version du contrat : v1 (préfixe `/api/v1`).** Rédigé le 24/09/2026, lot C0 du
> `windows/docs/PLAN-33-IA-INCLUSE-CREDITS.md` (gelé). Aucun code n'existe encore de part et
> d'autre.
>
> **Propriétaire : le serveur** (`landing-page/`, projet Laravel). L'application Windows
> s'y conforme. Une évolution **compatible** (champ facultatif ajouté, nouveau statut que
> l'application traite comme `service_unavailable` si elle ne le connaît pas) reste en
> `/api/v1` et se consigne au §10. Une **rupture** (champ retiré ou renommé, sens changé)
> ouvre `/api/v2`, et `/api/v1` reste servi tant que des versions de l'application
> l'utilisent.
>
> **Priorité des textes.** Ce contrat fait foi pour tout ce qui traverse le réseau entre les
> deux produits. Les règles propres à l'application (affichage, badge, consentements) restent
> dans `windows/docs/SPEC.md`, qui renvoie ici. Les règles propres au serveur (calcul,
> grand livre, routeur) restent dans le plan 33 puis dans la documentation du serveur. En cas
> de contradiction sur un format d'échange, **ce document gagne**, et l'autre texte est
> corrigé.
>
> **Exemples partagés** : `docs/contrat-api-ia/exemples/`. Chaque fichier `*.valide.json`
> doit être accepté, et chaque `*.invalide.json` refusé, **à l'identique** par les tests
> Laravel et par les tests C#. Ajouter un cas au contrat, c'est ajouter son exemple.

## 1. Transport

- **HTTPS uniquement**, base `https://www.vox2ai.com/api/v1`. L'application refuse toute
  redirection (règle §7.18.4.2 de la spec Windows, conservée).
- Corps en **JSON UTF-8** (`Content-Type: application/json`), dans les deux sens. Pas de
  multipart : les octets (image, audio) voyagent en **base64** dans le JSON.
- **Taille maximale d'une réponse : 4 MiB** (plafond déjà appliqué par l'application,
  §7.18.4.2). Le serveur ne rend jamais plus.
- **Authentification** : en-tête `Authorization: Bearer <jeton d'appareil>` sur toutes les
  routes, sauf les deux routes de connexion d'appareil (§3).
- En-tête **`X-Vox2AI-Client`** : `windows/<version de l'application>` (par exemple
  `windows/1.5.0`). Il sert au support et à refuser une version trop ancienne
  (`client_outdated`, §6). Il n'est pas une preuve d'identité.
- **Dates** : ISO 8601 avec fuseau (`2026-10-24T00:00:00+02:00`).
- **Montants** : entiers en **micro-euros** (`*_micro_eur`, 1 € = 1 000 000). L'application
  ne les montre jamais tels quels : elle en tire une barre (§5).

## 2. Enveloppes communes

### 2.1 Succès

```json
{
  "request_id": "3f1c2a9e-6b1d-4c1e-9a55-2f0d8c7b1a42",
  "result": { },
  "quota": { }
}
```

### 2.2 Refus

```json
{
  "request_id": "3f1c2a9e-6b1d-4c1e-9a55-2f0d8c7b1a42",
  "error": {
    "status": "quota_exhausted",
    "retry_at": "2026-10-24T00:00:00+02:00"
  },
  "quota": { }
}
```

- `request_id` est **repris** de la requête quand elle en portait un, `null` sinon.
- `error.status` est **toujours** l'un des statuts du §6. Il n'y a **pas de message** rendu
  par le serveur : c'est l'application qui choisit le texte affiché, dans la langue de son
  interface (§18 de la spec Windows).
- `error.retry_at` est présent pour les statuts qui l'annoncent (§6), `null` sinon.
- `quota` est présent **dès que l'utilisateur est identifié**, même en cas de refus ; absent
  pour `not_signed_in` et `session_expired`.

### 2.3 L'objet `quota`

| Champ | Type | Sens |
|---|---|---|
| `used_micro_eur` | entier ≥ 0 | consommé sur la période en cours, crédits offerts compris |
| `limit_micro_eur` | entier ≥ 0 | enveloppe totale de la période : reste des crédits offerts + enveloppe mensuelle |
| `period_end` | date ou `null` | fin de la période ; `null` pour un compte sans abonnement (crédits offerts seuls) |
| `daily_remaining_micro_eur` | entier ≥ 0 | reste avant le plafond du jour |
| `revision` | entier ≥ 1 | croît à chaque règlement |

Règles pour l'application :

- elle **ignore** un `quota` dont la `revision` est **inférieure ou égale** à celle qu'elle
  affiche déjà ;
- `used_micro_eur` peut **dépasser** `limit_micro_eur` du montant de la dernière demande
  (dépassement accepté, plan 33 §3.4) : la barre plafonne alors à 100 %.

## 3. Connexion d'un appareil (RFC 8628)

### 3.1 `POST /device/code` — sans authentification

Requête :

```json
{ "client": "windows", "device_name": "PC-de-Michel" }
```

- `device_name` : 1 à 64 caractères, affiché dans la liste des appareils du compte.

Réponse `200` :

```json
{
  "device_code": "Ag_EE-b5CNkO3v1Pq9wZ8t2ZkF4hRk0m",
  "user_code": "WDJB-MJHT",
  "verification_uri": "https://www.vox2ai.com/connecter",
  "verification_uri_complete": "https://www.vox2ai.com/connecter?code=WDJB-MJHT",
  "expires_in": 600,
  "interval": 5
}
```

- `device_code` : secret, **jamais affiché** ni journalisé par l'application.
- `user_code` : 8 caractères parmi `BCDFGHJKLMNPQRSTVWXZ` (sans voyelles ni chiffres
  ambigus), affichés en deux groupes de quatre séparés par un tiret.
- L'application ouvre `verification_uri_complete` dans le navigateur par défaut.

### 3.2 `POST /device/token` — sans authentification

Requête :

```json
{ "device_code": "Ag_EE-b5CNkO3v1Pq9wZ8t2ZkF4hRk0m" }
```

L'application interroge toutes les `interval` secondes. Réponses :

| HTTP | Corps | Conduite de l'application |
|---|---|---|
| 200 | `{ "access_token": "…", "token_type": "Bearer", "expires_in": 7776000 }` | stocke le jeton (DPAPI, `vox2ai-session.dat`), arrête d'interroger |
| 400 | `{ "error": "authorization_pending" }` | continue |
| 400 | `{ "error": "slow_down" }` | ajoute 5 s à l'intervalle, continue |
| 400 | `{ "error": "access_denied" }` | arrête : l'utilisateur a refusé |
| 400 | `{ "error": "expired_token" }` | arrête : proposer de recommencer |

Ces quatre codes d'erreur sont ceux du RFC 8628 et **ne suivent pas** l'enveloppe du §2.2 :
c'est le format standard du protocole.

- Un `device_code` ne délivre **qu'un seul** jeton.
- `expires_in` du jeton : **90 jours**, prolongés de 90 jours à chaque requête
  authentifiée réussie.

### 3.3 `POST /device/logout` — authentifié

Corps vide. Réponse `204`. Révoque le jeton de **cet** appareil. L'application efface
ensuite `vox2ai-session.dat`, même si l'appel a échoué (hors ligne).

## 4. Le compte vu par l'application

### 4.1 `GET /me`

Réponse `200` :

```json
{
  "result": {
    "plan": { "id": "essentiel", "name": "Essentiel" },
    "capabilities": {
      "operations": ["correct", "rewrite", "ask", "speak", "tutor-step"],
      "images": true,
      "levels": [1, 2, 3, 4, 5]
    }
  },
  "quota": { }
}
```

- `plan` est `null` pour un compte sans abonnement.
- `capabilities.operations` : les opérations **actuellement servies** (un coupe-circuit en
  retire une). L'application masque une fonction absente de cette liste.
- `capabilities.images` : faux ⇒ l'application n'envoie jamais d'image (`ask`,
  `tutor-step`).
- L'application appelle `/me` après la connexion, au démarrage si un jeton existe, et à
  l'ouverture de l'onglet IA des Paramètres. Jamais en boucle.

### 4.2 `GET /me/quota`

Réponse `200` : `{ "quota": { … } }`. Même objet qu'au §2.3.

## 5. Les opérations IA

`POST /ai/{opération}`, authentifié. Requête commune :

```json
{
  "request_id": "3f1c2a9e-6b1d-4c1e-9a55-2f0d8c7b1a42",
  "level": 3,
  "input": { }
}
```

- `request_id` : **UUID v4** créé par l'application, **unique par demande**. Un renvoi du
  même identifiant après une coupure reçoit `already_processed` (§6), sans nouveau débit et
  sans rejeu : le contenu n'est jamais conservé.
- `level` : entier de 1 à 5 pour `rewrite`, `ask` et `tutor-step` ; **`null` obligatoire**
  pour `correct` et `speak` (hors molette).
- Les plafonds ci-dessous se comptent en **caractères Unicode** (points de code). Une entrée
  qui dépasse est **refusée** (`input_too_large`), jamais tronquée. L'application vérifie
  les mêmes plafonds **avant** d'envoyer, pour ne pas consommer de réseau inutilement.

### 5.1 `correct`

| Champ | Type | Contrainte |
|---|---|---|
| `input.text` | chaîne | 1 à 8 000 caractères |
| `input.terms` | liste de chaînes | facultatif ; au plus 200 termes de 1 à 64 caractères (vocabulaire de l'utilisateur, §9.6) |

Résultat : `{ "text": "…" }`. L'application applique ensuite ses propres gardes
(`IsPlausibleCorrection`, §7.15) avant de livrer.

### 5.2 `rewrite`

| Champ | Type | Contrainte |
|---|---|---|
| `input.text` | chaîne | 1 à 20 000 caractères |
| `input.instruction` | chaîne | 1 à 2 000 caractères |

Résultat : `{ "text": "…", "kind": "rewrite" }`, `kind` valant `rewrite` (le texte
transformé, qui remplace l'original) ou `draft` (un texte nouveau, qui part en bulle). Même
sens que `AiOutputKind` (§7.13.4).

### 5.3 `ask`

| Champ | Type | Contrainte |
|---|---|---|
| `input.question` | chaîne | 1 à 4 000 caractères |
| `input.image` | objet ou `null` | `{ "media_type": "image/jpeg", "data": "<base64>" }`, au plus 1,5 Mio une fois décodé |

Résultat : `{ "text": "…", "image_used": true }`. `image_used` est faux si l'image n'a pas
pu être prise en compte (le bandeau de la bulle le dit, Annexe D 103).

### 5.4 `speak`

| Champ | Type | Contrainte |
|---|---|---|
| `input.text` | chaîne | 1 à 4 000 caractères |

Résultat : `{ "media_type": "audio/wav", "data": "<base64>" }`, au plus 2 Mio une fois
décodé. L'audio vit en mémoire le temps de la lecture, jamais sur disque (§7.20).

### 5.5 `tutor-step`

| Champ | Type | Contrainte |
|---|---|---|
| `input.goal` | chaîne | 1 à 4 000 caractères : la question dictée |
| `input.history` | liste | au plus 15 entrées `{ "proposed": chaîne ≤ 160, "signal": "click" \| "next" \| "lost", "observed": chaîne ≤ 240 }` ; total ≤ 12 000 caractères |
| `input.observation_id` | chaîne | 1 à 64 caractères ; identifiant et révision de l'observation (plan 32, D20) |
| `input.window` | objet | `{ "app": chaîne ≤ 64, "width": entier, "height": entier }` : dimensions de la capture en pixels |
| `input.elements` | liste | au plus 150 `{ "id": "e1"…"e150", "type": chaîne ≤ 32, "name": chaîne ≤ 80, "x", "y", "w", "h": entiers }`, coordonnées en pixels de la capture |
| `input.image` | objet ou `null` | comme `ask` ; `null` en mode « sans image » (plan 32, D6) |

Résultat : l'objet `show_step` du plan 32 §4 :

```json
{
  "status": "step",
  "caption": "Clique sur Partager, en haut à droite.",
  "target": { "element": "e17" },
  "expect": "Choisir l'écran"
}
```

- `status` : `step`, `done`, `cannot_help`, `need_scroll` ou `undetermined` (le serveur n'a
  pas obtenu d'étape exploitable après sa relance).
- `target` : `null`, `{ "element": "eN" }` ou `{ "x", "y", "w", "h" }`.
- L'application **revalide tout** localement (`TryReadTutorStep`, `ResolveTarget`, plan 32
  §4) : le serveur ne fait pas autorité sur la validité d'une cible.

## 6. Les statuts

| HTTP | `error.status` | Sens | `retry_at` |
|---|---|---|---|
| 401 | `not_signed_in` | aucun jeton, ou jeton inconnu | `null` |
| 401 | `session_expired` | jeton expiré ou révoqué | `null` |
| 402 | `quota_exhausted` | enveloppe de la période épuisée | fin de période, ou `null` si crédits offerts seuls |
| 429 | `daily_cap_reached` | plafond du jour atteint | minuit suivant, heure de Paris |
| 429 | `rate_limited` | plus de 20 demandes sur 60 s glissantes | instant où une place se libère |
| 403 | `account_blocked` | compte bloqué par l'administration | `null` |
| 409 | `already_processed` | `request_id` déjà traité | `null` |
| 422 | `input_too_large` | entrée hors des plafonds du §5 | `null` |
| 422 | `invalid_request` | JSON mal formé, champ manquant, `level` invalide, opération inconnue | `null` |
| 426 | `client_outdated` | version de l'application plus servie | `null` |
| 503 | `operation_disabled` | coupe-circuit actif sur cette opération | `null` |
| 503 | `service_unavailable` | prestataires ou compteur indisponibles | `null` ou estimation |

**Tout statut inconnu** de l'application est traité comme `service_unavailable`. Tout
code HTTP non listé aussi.

Correspondance côté application (plan 33 §5.3) : `NotSignedIn`, `SessionExpired`,
`QuotaExhausted`, `DailyCapReached`, `RateLimited`, `AccountBlocked`,
`OperationDisabled`, `ServiceUnavailable`. `already_processed`, `input_too_large`,
`invalid_request` et `client_outdated` sont des défauts de l'application : ils sont
journalisés (sans contenu) et présentés comme un échec générique, sauf `client_outdated`,
qui invite à mettre l'application à jour.

## 7. Délais

| Opération | Délai serveur (demande entière, repli compris) | Délai côté application |
|---|---|---|
| `correct` | 10 s | 12 s, et le délai dédié du §7.15 reste le plafond |
| `rewrite`, `ask` | 60 s | 65 s |
| `speak` | 30 s | 35 s |
| `tutor-step` | 30 s | 35 s |
| `/me`, `/me/quota`, `/device/*` | 5 s | 10 s |

Le délai de l'application est légèrement plus long que celui du serveur, pour recevoir un
`service_unavailable` plutôt que de couper elle-même.

## 8. Confidentialité

- Le serveur **ne journalise aucun contenu** : ni `text`, `instruction`, `question`,
  `goal`, `history`, `elements[].name`, ni `image`, ni `data` audio. Seuls `request_id`,
  l'opération, le niveau, les tailles, les durées et les montants.
- L'application ne journalise **jamais** `device_code`, `user_code`, `access_token` ni le
  contenu d'une requête (§13 de la spec Windows).

## 9. Exemples

Dans `docs/contrat-api-ia/exemples/` :

| Fichier | Doit être |
|---|---|
| `correct.requete.valide.json` | accepté |
| `correct.reponse.valide.json` | accepté |
| `correct.requete.level-interdit.invalide.json` | refusé (`level` non nul) |
| `correct.requete.texte-trop-long.invalide.json` | refusé (`input_too_large`) |
| `ask.requete.image.valide.json` | accepté |
| `tutor-step.requete.valide.json` | accepté |
| `tutor-step.reponse.valide.json` | accepté |
| `tutor-step.reponse.deux-cibles.invalide.json` | refusé (`target` à la fois élément et rectangle) |
| `refus.quota-epuise.valide.json` | accepté |
| `refus.statut-inconnu.valide.json` | accepté, et traité comme `service_unavailable` |
| `device-token.en-attente.valide.json` | accepté |

Le fichier `correct.requete.texte-trop-long.invalide.json` porte un texte de 8 001
caractères : il est généré par les tests à partir d'un gabarit (`"text": "@8001"`) plutôt
que stocké en clair.

## 10. Historique

| Date | Version | Changement |
|---|---|---|
| 24/09/2026 | v1 | Création (lot C0 du plan 33) |
