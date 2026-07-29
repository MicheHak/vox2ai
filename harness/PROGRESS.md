# Journal de bord — une ligne par tour (la plus récente en haut)

> Format : `T<n> · <tâche> · <fait> · tests <x>/<y> · Annexe D <n° pris ou —>`
> Au-delà de 40 lignes : résumer les plus anciennes en un paragraphe.

T3 · A3 (P1, code) · reprise d'un chantier ouvert (arbre sale, marqueur `// DISCRIMINATION TEMPORAIRE` laissé par le tour coupé) : `UpdateRestMotion(energy)` n'était branché QUE sur la surcharge palette de `SetAura`, pas sur la surcharge simple qu'empruntent `SetLiving`/survol → gel jamais armé. Prouvé discriminant : test rouge avant (assertion « geler l'horloge du verre »), vert après avoir décommenté l'appel · tests **277/277** · Annexe D — (couvert par 143, A3 = étape code sans amende spec)

T2 · A2 (P2, code) · `StartPulse()` déplacé APRÈS la garde `!AllowMotion` dans `GlassSurface.SetAura` + sonde interne `IsPulseRunning` ; 2 tests dont un témoin (mouvement réduit forcé par réflexion sur le setter privé, cf. `DECISIONS.md`) · tests **275/275** · Annexe D — (couvert par 143) · ⚠ **tour coupé par le plafond interne AVANT le commit** : travail sauvé et vérifié hors boucle (`--rescue`), tâche à relire par un humain — et cochée seulement après coup

T1 · A1 (spec lot A) · encadré de correction §7.11.3 (D116 levée, P1+P2) + note §7.10.1 + Annexe D 143 · tests 273/273 · Annexe D **143** (⚠ §6 disait 141, mais 141/142 déjà consommés par les commits auto-update/PDB — prochain libre = 144)
