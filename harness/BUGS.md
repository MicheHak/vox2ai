# Défauts trouvés hors tâche & reste-à-faire humain — « mémoire-perf »

> Deux choses, volontairement au même endroit : c'est la file d'action de
> l'humain quand la campagne se termine.
>
> 1. **Défauts découverts hors tâche** — l'agent les CONSIGNE et ne les corrige
>    pas : une correction non demandée n'est ni testée ni relue.
> 2. **Reste-à-faire humain** — tout ce qui ne passe pas la grille d'une tâche
>    automatisable : vérification à l'œil, recette manuelle, décision produit,
>    appel réseau, publication. À poser D'AVANCE, avant de lancer la boucle.
>
> La boucle ajoute elle-même une ligne ici quand elle commite un **sauvetage**
> (travail d'un tour coupé, tests verts mais tâche non relue).

## Reste-à-faire humain

- [ ] **Lot B du PLAN-25** : dérouler le protocole de mesure du §4 — script de
      surveillance 2-3 h d'usage réel (§4.1), zoom GC `dotnet-counters` sur 10
      dictées (§4.2), CPU au repos en deux passes sans/avec bulle ouverte
      (§4.3). Micro et usage réel : jamais la boucle.
- [ ] **Lots C et D du PLAN-25** : trancher les décisions de spec (compaction
      LOH §5.5.1 ; instance partielle §5.5.3/§5.8 ; gel de la bulle vivante
      §7.11.3) APRÈS les mesures du lot B, amender `docs/SPEC.md`, puis
      seulement coder — nouvelle campagne ou session interactive.
- [ ] **Relecture ciblée des tâches SANS-TEST** : [A3], [A4] et [E4] n'ont pas
      de test discriminant possible (micro/modèle réels requis) — relire ces
      trois commits sur pièces.
- [ ] Relecture des commits de la campagne (`git log --oneline`, identifiants
      `[A2]`…), recette rapide au micro, relance de VoxLocal
      (`bin/Release/net8.0-windows/win-x64/VoxLocal.exe`).
- [ ] **Hérités, hors campagne** : la relecture lot par lot + recette au micro
      de la campagne d'audit du 29/07 restent à faire (voir `harness/BUGS.md`
      archivé au commit `52d9e01`) ; la branche `campagne-parametres` (PLAN-24,
      armée, jamais lancée) est encore sur le moteur v1.1.0 — rejouer
      `init.sh --export` depuis la source avant de la reprendre.
- [ ] **Environnement** : un `VoxLocal.exe --mcp-stdio` lancé par une session
      Claude ÉLEVÉE (VS Code administrateur) résiste au `Stop-Process` du
      harness et verrouille l'exe — fermer cette session (ou tuer le processus
      en élevé) avant toute campagne ; constaté le 27/08 (PID 7128).

## Défauts découverts hors tâche

<!-- Format : - [ ] **titre** (fichier:ligne) — ce qui cloche, ce qu'on attendait -->

- [ ] **`MMDevice` abandonné au démarrage** (`App.xaml.cs:343`) — la résolution
      du périphérique n'y sert qu'à journaliser `FriendlyName` : le wrapper COM
      n'est ni passé à `AudioCapture.Start()` ni disposé. Fuite unique par
      lancement, hors des sites listés par [A4] et par le PLAN-25 §3.1 : laissée
      en l'état, à trancher par un humain (disposer sur place, ou ne lire que le
      `Kind`).
