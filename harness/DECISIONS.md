# Décisions d'architecture — campagne « multi-prestataires »

> Les décisions prises EN ROUTE par l'agent, qu'aucun document ne tranchait.
> Une entrée = le choix, l'alternative écartée, la raison. C'est ce qui évite
> qu'un tour suivant défasse un choix délibéré en croyant corriger un oubli.
> Les décisions déjà GELÉES sont au §2.1 de `docs/PLAN-27-MULTI-PRESTATAIRES-IA.md` :
> ne les rediscute pas ici.

<!-- Format :
## [P2] Titre de la décision
**Choix** : …
**Écarté** : … parce que …
-->

## [P2] `InvalidateClient()` entre dans `IAiProvider`, avec un corps VIDE par défaut
**Choix** : le contrat gagne `void InvalidateClient() { }` (membre d'interface a
implémentation par défaut). La façade délègue au prestataire COURANT, comme le demande la
tâche ; le client HTTP mis en cache est du TRANSPORT, donc l'affaire du prestataire.
**Écarté** : un test de type (`if (Prestataire is AnthropicApiProvider a)`) — c'est
exactement le « est-ce Anthropic ? » que le §7.18.1 proscrit. Écarté aussi un membre
d'interface ABSTRAIT : il aurait forcé à modifier le `FauxPrestataire` du fichier de
tests de [P1], ce que la tâche interdit (« sans modifier aucun test existant »).
**Note de spec** : le tableau des membres du §7.18.1 ne cite pas ce membre, pas plus qu'il
ne cite `Id` ni `DisplayName`, posés par [P1] — il liste l'essentiel, il n'est pas
exhaustif. Rien du §7.18 n'est contredit ; pas d'Annexe D consommée à ce tour.


## [P3] `CredentialStore.HasKey` : propriété convertie en deux SURCHARGES
**Choix** : `HasKey` était une PROPRIÉTÉ ; C# interdit qu'un même nom soit à la fois
propriété et méthode (CS0102), donc la surcharge `HasKey(string providerId)` demandée par
la tâche est impossible sans toucher la forme sans identifiant. Elle devient
`HasKey()` + `HasKey(string)`, comportement identique, et les 17 sites d'appel passent de
`.HasKey` à `.HasKey()` — dont 6 lignes d'assertions de `CredentialStoreTests` : mise à
jour de SYNTAXE, aucune assertion touchée, aucun test retiré (critère 5 de `SPEC.md`
préservé). `Load`/`Save`/`Clear` sont, eux, de vraies surcharges : rien n'a bougé.
**Écarté** : garder la propriété et nommer la méthode `HasKeyFor(string)` — zéro churn,
mais un nom qui n'est dans aucun document et que les tâches [O*]/[U*] ne connaissent pas.


## [O3] `AiSettings.Compat` posé ICI, une tâche avant [O4]
**Choix** : le transport ne compile pas sans base URL ni modèle — les quatre appels
n'auraient rien à poster. `Models/Settings.cs` reçoit donc `CompatProviderSettings`
(`BaseUrl`, `Model`, `FastModel`) et `AiSettings.Compat`, le strict nécessaire.
[O4] garde tout le reste de sa matière : `Preset`, la table des cinq préréglages de
`SettingsBounds`, les bornes de `Sanitize` et le test de non-régression du parc.
**Écarté** : injecter la configuration par un délégué au constructeur — un détour pour
contourner l'ordre des tâches, qui aurait laissé deux sources de vérité à réconcilier
en [O4]. Écarté aussi de porter `Preset` dès maintenant : il ne sert qu'à l'UI (§9.8)
et à `Sanitize`, aucun des deux n'étant de ce tour.
