# Décisions d'architecture — campagne « audit Astra »

> Les décisions prises EN ROUTE par l'agent, qu'aucun document ne tranchait.
> Une entrée = le choix, l'alternative écartée, la raison. C'est ce qui évite
> qu'un tour suivant défasse un choix délibéré en croyant corriger un oubli.

<!-- Format :
## [T3] Titre de la décision
**Choix** : …
**Écarté** : … parce que …
-->

## [S2] Où vit le contrat du tube MCP (AST-08)
**Choix** : la révision « sens retour borné, drainage retiré » est écrite au **§2.5**,
à la suite immédiate de la correction de juillet qui borne la lecture (Annexe D 160),
avec renvoi explicite au §7.14 et à la décision 3 de `harness/SPEC.md`.
**Écarté** : l'écrire dans §7.14, comme le libellé de la tâche le suggérait — le §7.14
décrit les Actions dictées et ne contient **aucune** sous-section sur le tube ; couper le
contrat du tube en deux moitiés éloignées aurait créé la « section contradictoire » que le
critère 5 de `harness/SPEC.md` interdit.

## [S2] Le plafond de réponse IA est une sous-section du transport
**Choix** : §7.18.4.1 (adresse) et §7.18.4.2 (plafond d'octets) sont deux sous-sections
neuves sous §7.18.4, qui décrit le transport `openai-compat` ; §9.8 (onglet IA) n'est pas
dupliqué, il hérite de la règle d'adresse par renvoi.
**Écarté** : un paragraphe dans §9.8 — l'onglet applique la règle, il ne la définit pas ;
et la vérification qui compte est celle du transport, pas celle de la saisie.
