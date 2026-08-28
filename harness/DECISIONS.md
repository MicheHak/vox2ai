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


## [O4] `Preset` par défaut = « Personnalisé », et non un fournisseur
**Choix** : `CompatProviderSettings.Preset` vaut `custom` à la création, base URL vide.
La tâche ne tranchait pas le défaut, et le critère 5 de `SPEC.md` demande un `Compat`
« par défaut » pour un settings.json d'avant la campagne — la lecture la plus simple est
« neutre ». Conséquence directe : Sanitize forçant la base URL du préréglage, un défaut
`openai` aurait écrit `https://api.openai.com/v1` dans le settings.json de TOUT le parc
au premier chargement, en désignant un fournisseur tiers à la place de l'utilisateur.
**Écarté** : défaut `openai` (liste déroulante pré-remplie, plus accueillante) — le
prestataire compatible est de toute façon inutilisable sans modèle saisi, donc le
pré-remplissage ne fait gagner qu'un clic dans les Paramètres ([U1] le rendra).

## [O4] `OpenAiCompatProvider` enregistré sur les TROIS sites, pas deux
**Choix** : la tâche cite « les deux sites de `new AiRewriteService` » ; il y en a trois
dans `App.xaml.cs` (démarrage normal, `--selftest-correction`, `--selftest-puissance`).
Le prestataire est enregistré aux trois : un auto-test qui câblerait Anthropic malgré
`ai.provider` mesurerait autre chose que l'installation réelle, et donnerait un rapport
faux en silence. Le garde-fou voulu par le §2.1.8 (auto-tests réservés à Anthropic) est
la tâche [F1] — un arrêt explicite, pas un repli muet.
**Écarté** : ne pas enregistrer sur les sites d'auto-test — c'est précisément le repli
silencieux, et il consommerait la clé Claude de l'utilisateur sans le lui dire.


## [U1] `SettingsService` prend un dossier optionnel, comme `CredentialStore`
**Choix** : le test de fumée exigé par la tâche passe par `Save()`. Sans dossier
paramétrable, il écraserait le `settings.json` RÉEL de qui lance la suite (provider
= openai-compat, préréglage groq, modèle bidon). `CredentialStore` porte déjà ce
paramètre pour la raison exactement symétrique (« écraser la vraie clé API ») : on
reprend son commentaire et sa forme. Les autres tests de la classe gardent `null` et
continuent de lire les vrais réglages sans rien écrire.
**Écarté** : sauvegarder puis restaurer le vrai fichier — une coupure au milieu du
test laisserait l'utilisateur avec des réglages qu'il n'a jamais choisis.

## [U1] Le sélecteur de modèle de correction est GRISÉ sur le prestataire compatible
**Choix** : `AutoCorrectModelCombo` est le catalogue de modèles Claude ; hors
Anthropic la correction emploie `Compat.FastModel` à défaut `Compat.Model` ([O5]).
Le laisser actif proposerait un réglage qui ne commande rien — le piège que
l'Annexe D 81 interdit. Grisé et non masqué : contrairement à l'échelle de puissance,
il redevient utile dès le retour sur Claude, et la légende dit quel modèle sert.
**Écarté** : le masquer (l'utilisateur croirait le réglage disparu) ; le laisser
actif (réglage mort).

## [U2] `AiPowerController.IsAvailable` exige aussi la CAPACITÉ du prestataire
**Choix** : le prédicat de disponibilité du contrôleur devient
`prestataire.IsAvailable && Capabilities.SupportsPowerScale`. La molette a trois
surfaces (hook global, badge, bulle de note) et les deux dernières ne consultent
que ce prédicat : le corriger là le corrige partout, d'une seule écriture, sans
qu'aucune surface n'ait à savoir quel prestataire répond (§7.18.1). Le hook
global, lui, passe par la fonction pure `WheelApplies`, qui ajoute le réglage
`PowerWheelGlobal` — terme propre à lui seul, que le badge et la bulle ne doivent
surtout pas hériter (ils sont le REPLI de qui a coupé le geste global).
**Écarté** : ne toucher que le hook — le badge et la bulle auraient continué de
déplacer des crans Claude sur le prestataire compatible, silencieusement.
