# Journal de bord — campagne « onboarding »

> Une entrée par tour, écrite par l'agent au moment du commit : ce qu'il a
> fait, le résultat des tests, les décisions d'interprétation prises faute de
> pouvoir poser une question. C'est ce que lit le tour suivant, qui n'a aucune
> mémoire — et qui paie CHAQUE caractère de ce fichier en contexte.
> **Une entrée = 300 caractères au plus** ; le détail complet vit dans le
> message de commit. Au-delà de 15 entrées détaillées, résumer les plus
> anciennes en une ligne chacune (le volume compte, pas le nombre de lignes).

<!-- Format : - **[T1]** description — tests : n/n verts — note éventuelle -->
- **[S1]** §17 (parcours, 9 sous-§) et §18 (langues) neufs ; exception bornée au §7.10.1 ; reprise `Range` au §3.4 ; nœud `onboarding` + `appearance.language` au §10.1 ; routage §3.4/§13 désambiguïsé — tests : 1087/1087 verts (aucun code) — Annexe D **185** consommée.
- **[L1]** Infra localisation (§18) : `Resources/Strings[.en].resx` (neutre = fr), `Loc.T` / `{loc:T Cle}`, `LocalizationCatalog` pur, `appearance.language` borné par `Sanitize`, culture posée dans `OnStartup`. Garde de parité vérifiée discriminante — tests : 1124/1124 verts (base 1087).
- **[L2a]** `SettingsWindow.xaml` : 156 libellés vers `Param_*` (8 signes en dur, liste blanche nommée). `en` = `fr` en attendant [L4] (parité exige non vide, pas juste). 3 gardes rejouées ROUGES sur l'arbre d'avant — tests : 1128/1128 verts.
- **[L2b]** 45 littéraux (pas 36) des 5 XAML restants migrés ; garde (b) du §18.5 sur `UI/*.xaml` (pure `Reperer`, liste blanche : `sk-ant-…`), rejouée ROUGE sur un littéral réintroduit. Titres de fenêtre migrés aussi ⇒ [L4] listera « VoxLocal Note/Badge » — tests : 1137/1137 verts.
- **[L3a]** 119 clés (~138 littéraux) des 3 fichiers du code-behind des Paramètres migrées vers `Loc.T`/`Loc.F` (nouveau, formats à trous). 4 gardes, les 4 rouges sous mutation. Journaux intacts : un `_log.Info` avait été migré par erreur, remis en français — tests : 1141/1141 verts.
- **[L3b]** 109 clés neuves (~150 littéraux) pour les 6 fichiers du lot : `App.xaml.cs`, favoris, bulle. Couloirs de la palette = table de CLÉS (statique construite avant la culture). Gardes 2 et 4 rejouées ROUGES sur l'arbre d'avant, garde 4 contre-testée sur 3 lignes contrefaites — tests : 1150/1150 verts.
- **[L3c]** 95 clés (~135 littéraux) pour les 9 fichiers de `Services/`/`Core/` : causes du §3.4, erreurs des deux prestataires, Actions, session, sélection, injection, image. Garde (b) sur le texte ENTIER (valeur seule sur sa ligne) : elle a trouvé « Impossible d'ouvrir le micro. », sans accent. Défaut de `Cancel` → sentinelle vide — tests : 1169/1169 verts.
- **[L4]** Les 528 valeurs de `Strings.en.resx` traduites (elles recopiaient le français). Garde 3 du §18.5 : aucune valeur anglaise = française hors liste blanche NOMMÉE (6 clés, justifiées) ; + liste blanche tenue honnête, + parité des trous de format. §18.5/§18.6 amendés AVANT le code — tests : 1172/1172 verts.
- **[R1]** Reprise `Range` : `ModelPartialCache` (`models/.partial/`, hors stagings ; `ShouldResume`/`KeepPartial` PURES) + `DownloadArchiveAsync` (206 ajoute, 200 écrase, 416/valideur changé jettent). « Partiel > annoncé » : bout en bout via 416. 8 tests, 7 rouges sous mutation — tests : 1180/1180.
- **[O1]** Nœud `onboarding` (`Completed`/`Step`) + `ClampOnboardingStep` (0..6 = les 7 écrans nominaux, lecture retenue). Le nœud ABSENT vaut « terminé » comme le nul : défaut de propriété = `CreateRepaired()`, seul `CreateDefault()` arme. 13 tests, 3 mutations rouges (défaut, `??=`, borne) — tests : 1193/1193 verts.
- **[O2]** Coquille `OnboardingWindow` (fond sombre §7.10.1, gabarit, points, « Passer ») + `OnboardingFlow` PURE : `NextStep`, `Passer`, `Reprendre`, `Gestes`, `Libelles`. 23 clés fr/en. 5 mutations ⇒ 16 rouges, les 3 sauts dans les deux sens. Lecture : « Passer » navigue vers ⑦ — tests : 1243/1243 verts.
- **[O3]** Écran ① : `OnboardingWelcome` (langue via `SettingsService.Save` → `PersistResult` ; bascule SEULEMENT si succès, mémoire remise sinon) + départ du téléchargement à la SORTIE de l'écran, une fois — « Passer » aussi (§17.6 : il n'annule pas le téléchargement). 3 mutations ⇒ 7 rouges — tests : 1257/1257 verts.
- **[O4]** Écran ② : `MicCheck` PURE (`Verdict` crête+compte, `PanneAAfficher`, `ReglagesDeConfidentialite` → URI + `UseShellExecute`) + `OnboardingMicro` (anneau 45 mesures à 15 Hz) + la vue (LevelMeter, sélecteur, panne). 3 mutations ⇒ 5 rouges. Lecture : la panne micro est un ÉTAT de ② (l'énum de [O2] n'a que Attente/Conflit) — tests : 1278/1278 verts.
- **[O5]** Écran ③ : `OnboardingHotkey` (`Capuchons` et `EstLAppuiAttendu` PURES, `Remplacer` = RegisterHotKey PUIS écriture §9.7) + la vue (capuchons, champ `HotkeyRecorder`, écran de conflit au message du gestionnaire). 4 mutations ⇒ rouges. Lecture : « Changer la touche » ouvre le champ SUR ③, sans naviguer — tests : 1294/1294 verts.
