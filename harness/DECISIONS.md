# Décisions d'architecture — campagne « onboarding »

> Les décisions prises EN ROUTE par l'agent, qu'aucun document ne tranchait.
> Une entrée = le choix, l'alternative écartée, la raison. C'est ce qui évite
> qu'un tour suivant défasse un choix délibéré en croyant corriger un oubli.

<!-- Format :
## [T3] Titre de la décision
**Choix** : …
**Écarté** : … parce que …
-->

## [L1] `Loc.T(cle)` et `Loc.TDans(cle, culture)` — deux NOMS, pas deux surcharges
**Choix** : la lecture dans une culture explicite porte un nom distinct.
**Écarté** : la surcharge `T(cle, CultureInfo)` — un couple « avec / sans
CultureInfo » fait déclencher **CA1304 sur chaque appel** de la forme courte,
or dépendre de la culture en vigueur EST le contrat de `T` ; le build est à
zéro avertissement et aucun analyseur ne doit être désarmé pour verdir.

## [L1] Le défaut de `appearance.language` est la chaîne VIDE, borné par `Sanitize`
**Choix** : `AppearanceSettings.Language = ""` ; `Sanitize` la ramène à `fr`/`en`
selon `CultureInfo.InstalledUICulture` (fonction pure `BornerLangue`, §10.1 pt 3).
**Écarté** : un initialiseur de propriété qui lirait la culture — chaque
`new AppearanceSettings()`, y compris au milieu d'une désérialisation, dépendrait
alors de la culture du thread, qu'un autre test aurait pu poser (suite parallèle).
`InstalledUICulture` et non `CurrentUICulture` : celle de Windows, pas celle que
VoxLocal vient de se poser à lui-même — sinon la réparation se mordrait la queue.

## [L1] La parité se lit sur les ressources EMBARQUÉES, pas sur les `.resx` du dépôt
**Choix** : `Loc.Instantane(culture)` via `GetResourceSet(…, tryParents: false)`.
**Écarté** : relire les fichiers `.resx` depuis le disque — le test dépendrait
d'un chemin relatif au dépôt, et vérifierait la source plutôt que l'artefact
réellement livré. `tryParents: false` est le point : avec repli, l'anglais
paraîtrait complet en héritant du français et la garde ne garderait plus rien.


## [L2b] Les titres des fenêtres SANS chrome passent au catalogue, ils ne sont pas mis en liste blanche

Quatre des cinq fenêtres migrées portent `WindowStyle="None"` : leur `Title`
n'est peint nulle part (« VoxLocal Note », « VoxLocal Badge », « VoxLocal
Puissance », « VoxLocal — Favoris »). On pouvait donc les nommer dans la liste
blanche de la garde (b) comme des identifiants techniques.

**Choix** : les migrer quand même. La garde reste alors une règle sans
exception de forme — *tout* `Title` passe par `{loc:T …}` —, et personne n'a à
juger au cas par cas si une fenêtre a du chrome avant d'ajouter un libellé. La
liste blanche garde une seule entrée (`sk-ant-…`), et un test vérifie qu'elle
n'est pas du poids mort.

**Conséquence pour [L4]** : « VoxLocal Note » et « VoxLocal Badge » sont
identiques en anglais — ils devront figurer dans la liste blanche NOMMÉE des
noms propres du test de traduction, avec « VoxLocal » lui-même.

**Écarté** : quatre entrées de liste blanche portant des mots français
(« Puissance », « Favoris »). Une exception qui contient un mot à traduire finit
toujours par en abriter un vrai.

## [R1] « Partiel plus gros que la taille annoncée » : un 416, pas un 206 menteur

Le §3.4 (révision plan 31, point 3) jette le partiel dont la taille dépasse celle
annoncée par le serveur. En HTTP, un serveur cohérent ne peut PAS annoncer ce cas dans
un 206 : la plage demandée commence à la taille du partiel, donc au-delà de la fin du
fichier — il répond **416**. La règle de taille reste donc une fonction pure
(`ModelPartialCache.KeepPartial`, testée telle quelle, et qui refuse dès l'ÉGALITÉ : à
taille égale, une reprise se solderait elle aussi en 416), et le bout en bout passe par
le 416. Sans cette branche, un partiel trop gros figeait la tentative sur un 416
définitif, le partiel n'étant jamais supprimé.

**Écarté** : forger un `Content-Range` contradictoire dans le double de transport.
`ContentRangeHeaderValue` le refuse à la construction, et l'ajouter sans validation le
rend illisible à la lecture typée — le test aurait prouvé l'inverse de ce qu'il dit.

## [O2] La coquille du parcours — trois lectures prises faute de pouvoir demander

**« Passer » mène à l'écran ⑦, il ne ferme pas la fenêtre.** Le §17.6 dit qu'il « marque
le parcours terminé et pose l'application dans la zone de notification », la maquette
`CarteFlux.dc.html` dit « saute droit à ⑦ ». Les deux se rejoignent si Passer navigue
vers ⑦, qui est précisément l'écran qui écrit `completed` sous `PersistResult` : une
seule porte de sortie, un seul endroit qui persiste, et le §17.7 (« `completed` ne
s'écrit qu'à l'écran ⑦ ou par Passer ») reste vrai au mot près.

**Le troisième saut conditionnel du §17.3 (« Retoucher » retiré) n'est pas dans
`NextStep`** : ce n'est pas une navigation mais un contenu d'écran. Il vit dans
`OnboardingFlow.Gestes(état)`, pure et testée dans les deux sens, que [O9] consommera.
Le mettre dans `NextStep` aurait obligé cette fonction à rendre autre chose qu'un écran.

**Les deux écrans de panne micro et réseau ne sont pas dans l'énumération.** L'attente
et le conflit y sont parce que `NextStep` les insère ; les pannes micro et réseau
s'atteignent sur un verdict (`MicCheck`) ou un échec de téléchargement, qui sont le
sujet de [O4] et [O6]. Les déclarer ici sans leur logique aurait été du décor.

## [O7] L'écran ④ écoute la session par une INTERFACE, pas par la classe concrète

`OnboardingTrial` reçoit un `IEcouteDeDictee` — deux événements, `AccumulatedTextChanged`
et `SessionEnded` — que `TranscriptionSession` implémente **sans une ligne de plus** :
l'interface ne fait que NOMMER ce qui existait déjà (§5.5, §5.6). Deux raisons : l'écran
se prouve alors sans micro, sans moteur et sans fenêtre (doctrine `BuildInvocation`), et
surtout aucun chemin neuf ne s'ouvre dans la session — la décision 2 de `harness/SPEC.md`
demande une ÉCOUTE, pas une dérivation du pipeline.

**Une session annulée (Échap) ne remplace rien.** Lecture prise faute de pouvoir
demander : effacer le texte affiché ferait passer une annulation pour un échec de
transcription, et ferait reculer le verdict sans qu'il se soit rien passé.

**« Ni injection ni presse-papiers » se prouve sur le CODE du parcours.** Un effet absent
ne se teste pas par son absence d'effet : la garde balaie `Core/Onboarding*.cs` et la
fenêtre, commentaires retirés (ils citent `TextInjector` justement pour dire qu'il n'est
pas là), et un contre-test prouve qu'elle parle sur une injection réintroduite.

## [O10] Le branchement : ce que la fonction pure ne dit pas, et qu'il a fallu trancher

`StartupRoute` ne décide QUE de l'écran d'ouverture (§17.8). Trois questions restaient,
tranchées faute de pouvoir demander — chacune par la lecture la plus simple :

1. **Le moteur se charge pendant le parcours, pas après.** L'écran ④ démontre une vraie
   dictée (§17.4) : sans moteur prêt, il n'aurait rien à écouter. Le chargement part donc
   dès que la bascule du modèle a eu lieu (§3.4 point 6) — tout de suite si le modèle est
   déjà là, sinon à la fin RÉUSSIE de l'installation —, et une seule fois
   (`Interlocked`) : le parcours le réclame depuis le fil de l'installation puis depuis le
   fil d'interface, et deux `Load` concurrents sur une instance sherpa-onnx ne se font
   jamais (§5.8).

2. **Le conflit de raccourci ne notifie plus au premier lancement.** La table de routage
   du §13 le dit : pendant le parcours, l'écran de conflit (§17.5 point 2) prend la place
   de l'écran ③. Poser en plus une notification et la fenêtre de paramètres par-dessus
   l'accueil dirait deux fois la même chose, dont une par-dessus l'autre. La cause est
   retenue telle quelle et passée à l'écran ; hors parcours, le §6.4 est intact.

3. **Fermer la fenêtre annule la tentative** (§5.3 du plan), et un modèle absent à la
   sortie donne la même issue que le chemin de réparation : état `Error`, notification, et
   le modèle reste retéléchargeable depuis les Paramètres (§9.3). « Passer » n'annule
   rien (§17.6) — il navigue vers ⑦, la fenêtre reste ouverte.

**Les deux chemins se prouvent par la STRUCTURE du code.** Une fonction pure juste ne
garantit pas qu'on lui obéit : la garde de `StartupRouteTests` vérifie sur `App.xaml.cs`
que chaque fenêtre n'a qu'un point d'ouverture, qu'aucune des deux méthodes ne cite
l'autre, et que `EnsureModelThenLoad` ne relit jamais `completed` lui-même — un second
décideur écrit à la main divergerait en silence.
