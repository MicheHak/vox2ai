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

