# Décisions d'architecture prises pendant la campagne

> Une entrée par décision non triviale : le choix, l'alternative écartée, la
> raison. Les décisions déjà arbitrées par l'audit (§6) n'ont pas à être
> re-consignées ici — seulement celles prises en route.

## T2 (A2) — Simuler « mouvement réduit » dans un test sans nouvelle API produit

`GlassEnvironment.AllowMotion` n'a pas de setter accessible (get interne, set
privé) et son état est statique/partagé. Pour prouver P2 il faut pourtant forcer
`AllowMotion = false`.

- **Choix** : réflexion sur le setter privé (`GetSetMethod(nonPublic:true)`),
  encadrée par sauvegarde/restauration en `finally`, et test placé dans la
  collection `[Collection("WPF")]` (sérialisée) pour qu'aucune autre classe ne
  lise l'état muté en parallèle. Observation de l'horloge par une sonde interne
  `GlassSurface.IsPulseRunning` (modèle d'`AuraLayer.IsPulsing`, déjà en place).
- **Alternative écartée** : ajouter un setter de test à `GlassEnvironment`.
  Refusé : c'est de l'API produit créée pour les tests, sur un état global
  sensible qui a déjà `SetMode/SetAura/SetTheme` publics — un quatrième mutateur
  brouillerait la frontière. La réflexion reste confinée au projet de tests.
- **À réutiliser** au lot A3 (mêmes fichiers, mêmes horloges à observer).
