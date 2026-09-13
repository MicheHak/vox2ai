# PLAN 31 — Le parcours de premier lancement (§17), et l'interface en deux langues (§18)

> **Document de référence de la campagne « onboarding ».** Le §2 est **GELÉ** : ses
> décisions priment sur tout, y compris sur une meilleure idée trouvée en cours de route.
> Elles sortent de la maquette du 12/09/2026 (`docs/maquettes/onboarding/`) et de
> l'arbitrage utilisateur du 13/09/2026 sur les quatre points restés ouverts.
>
> Base : commit `60203bf`, produit `1.2.0`, **1087 tests verts** (audit Astra clos et mergé).

## 1. Le constat

Aujourd'hui, le « parcours d'installation » de VoxLocal, c'est **le téléchargement, et rien
d'autre**. `App.EnsureModelThenLoad` constate que le modèle est absent, ouvre
`ModelDownloadWindow` en `ShowDialog()` — une modale de 520 px, une barre indéterminée —
et attend 460 Mo. Puis la fenêtre se ferme et l'application est dans la zone de
notification. C'est tout.

Ce que l'utilisateur n'a jamais vu à ce stade :

- que son micro fonctionne — la panne la plus fréquente est le refus de Windows, **muet** ;
- quelle touche appuyer — `Ctrl + ²` n'est écrit nulle part hors des Paramètres ;
- que la touche est peut-être **déjà prise** par une autre application (`TryRegister` échoue,
  un avertissement part au journal, l'écran ne dit rien) ;
- à quoi ressemble une dictée réussie ;
- qu'une IA peut être branchée, et que rien ne sort de la machine sans elle.

Et s'il ferme la fenêtre de téléchargement, il reçoit une notification de zone de
notification — « Ouvrez les Paramètres pour réessayer » — sur une application qu'il vient
d'installer et dont il ne connaît pas encore les Paramètres.

Ce que le dépôt permet déjà, et sur quoi ce plan s'appuie sans rien réinventer :

- l'installation du modèle est **transactionnelle** et rend une **cause** typée, pas une
  exception (`ModelInstallResult`, `Describe`, §3.4, Annexe D 183-184) ;
- `AudioDeviceManager` énumère, suit le défaut sur le rôle `Console` et signale le hotplug ;
- `UI/Controls/LevelMeter.cs` est un vumètre sans allocation au rendu, déjà au langage Glass ;
- `UI/Controls/HotkeyRecorder.cs` sait capturer un raccourci de remplacement ;
- `HotkeySettings.CreateDefault()` choisit déjà `Ctrl + ²` ou `Ctrl + `` ` `` selon la
  disposition clavier (§6.1, Annexe B) ;
- `HotkeyManager.TryRegister` rend un `error` exploitable et **restaure** l'ancien raccourci ;
- `CredentialStore.Save(providerId, key)` chiffre par DPAPI, **une clé par prestataire** (§7.18.7) ;
- `UI/Controls/BrandBadge.cs` + `ProviderBrand.Of` peignent la marque sur le **couple**
  prestataire + préréglage (Annexe D 167) ;
- `Persistence.PersistResult` fait remonter un échec d'écriture jusqu'à l'écran (§9.7).

## 2. Décisions GELÉES (13/09/2026)

### 2.1 La forme

1. **Sept écrans, un sujet par écran**, plus **un écran d'attente conditionnel** :
   ① Bonjour et langue · ② Micro · ③ Touche · (⟳ Attente) · ④ Première dictée · ⑤ IA ·
   ⑥ Gestes · ⑦ C'est prêt. Les maquettes font foi sur le rendu :
   `docs/maquettes/onboarding/` (ouvrir `preview.html` dans un navigateur).
2. **Une seule fenêtre**, `UI/OnboardingWindow.xaml`, qui change de page. Pas sept fenêtres :
   sept fenêtres, c'est sept fois le risque de focus du §7.17.6 et aucune transition possible.
3. **Le gabarit ne bouge pas d'un écran à l'autre** : bandeau d'identité, titre, UNE ligne de
   sous-titre, le contenu, un bouton, les points de progression. Rien d'autre. Ce qui a été
   coupé de la maquette l'a été volontairement (§4).
4. **Fond sombre, sans chrome, dégradé animé** — quatre masses aux mêmes places sur tous les
   écrans, palette d'aura du §7.11 (`#7C5CFF #2EA6FF #F0447A #FF7A3D`). C'est une
   **exception assumée** au langage Glass du §7.10, qui veut toutes les autres fenêtres
   claires et achromatiques : l'installation est un moment à part. Elle doit être écrite
   comme exception dans la spec, pas subie. Le badge, lui, reste **clair** (§7.10.11).
5. **« Passer » sur tous les écrans sauf le dernier.** Passer marque le parcours terminé et
   pose l'application dans la zone de notification. Ce qui ne se passe pas : le
   téléchargement du modèle, sans lequel l'application ne transcrit rien.
6. **Le parcours se reprend où il s'est arrêté.** Un nœud `onboarding` dans `settings.json`
   retient `completed` et `step`. Tuer l'application au troisième écran ne renvoie pas au
   premier.

### 2.2 La langue — l'interface passe réellement en deux langues

> **Arbitrage utilisateur du 13/09/2026.** Question posée : le sélecteur de l'écran ① promet
> une traduction qui n'existe pas — le retirer, localiser pour de bon, ou en faire la langue
> de dictée ? Réponse : *« en profiter pour mettre la sélection de langue et la faire
> marcher, il y a pas beaucoup de texte dans l'app »*.

7. **Deux cultures : `fr` (neutre) et `en`.** Le français reste la culture **neutre** —
   `Resources/Strings.resx` — pour qu'une clé non traduite retombe en français plutôt que sur
   une chaîne vide. L'anglais vit dans `Resources/Strings.en.resx`.
8. **La surface a été mesurée le 13/09/2026, pas estimée** : **207 littéraux uniques** dans
   les `UI/*.xaml` (attributs `Text` / `Content` / `Header` / `ToolTip` / `Title`), et de
   l'ordre de **500 chaînes visibles** côté C# une fois les journaux écartés (812 littéraux
   accentués hors commentaires, dont 284 lignes de journalisation). Ce n'est pas « pas
   beaucoup », c'est un lot à part entière — d'où les quatre tâches `[L*]` du §6. Le chiffre
   est écrit ici pour qu'aucun tour de boucle ne le redécouvre au milieu du gué.
9. **Ce qui NE se localise PAS**, et c'est contractuel : les **journaux** (§10.3 — ils ne sont
   jamais sous les yeux de l'utilisateur et servent au diagnostic en français), les
   **commentaires**, les **messages de commit**, les noms de tests. La convention « tout en
   français » du `CLAUDE.md` reste vraie partout sauf pour les chaînes **visibles**.
10. **Résolution à la construction de la fenêtre**, par une extension de balisage
    `{loc:T Cle}` et un accès statique `Loc.T("Cle")` côté C#. Pas de rechargement à chaud :
    un changement de langue **depuis les Paramètres** annonce un redémarrage, en clair.
    Justification : le seul moment où la langue change réellement est l'écran ①, *avant*
    qu'aucune autre fenêtre n'existe — payer une infrastructure de notification sur toutes
    les liaisons pour un cas qui n'arrive jamais serait du coût sans usage.
11. **Deux tests-gardes ferment le lot**, et ce sont eux qui font la valeur :
    (a) toute clé présente dans une culture l'est dans l'autre, aucune valeur vide,
    aucune clé orpheline ; (b) **aucun littéral français visible ne subsiste** dans
    `UI/*.xaml` ni dans les appels d'interface recensés — un balayage qui échoue si une
    chaîne est réintroduite en dur. Sans (b), la localisation se défait toute seule au
    premier lot suivant.
12. **Le choix de l'écran ① s'écrit dans `appearance.language`** et reste modifiable dans
    Paramètres › Apparence. Défaut : la culture de Windows si c'est `fr`, sinon `en`.

### 2.3 Le micro — écran ②

13. **L'écran ouvre le micro et montre l'onde en direct.** Il réutilise `AudioDeviceManager`
    (résolution §5.1.3, rôle `Console`), `AudioCapture` et `LevelMeter`. Aucun nouveau chemin
    audio, aucun octet écrit sur disque (§13, non négociable).
14. **Le bouton « Continuer » s'arme quand on a été entendu**, pas au bout d'un délai. La
    décision est une **fonction pure** `MicCheck.Verdict(fenêtre de RMS) → Silencieux |
    TropFaible | Entendu`, testée sans micro. Le seuil tient compte de l'AGC ×15 (§5.3) : le
    micro de référence sort 1 à 3 % de l'amplitude utile (Annexe D).
15. **L'écran de panne dit la vérité et donne la sortie** : sélecteur de périphérique, un
    bouton qui ouvre **`ms-settings:privacy-microphone`** (`Process.Start` avec
    `UseShellExecute`), et « Continuer quand même ». Le refus de confidentialité Windows est
    la panne micro la plus fréquente **et la plus muette** : Windows ne dit rien, le flux est
    simplement silencieux.

### 2.4 La touche — écran ③

16. **Deux capuchons de touche, et l'appui réel fait avancer.** Le libellé vient de
    `HotkeySettings.CreateDefault()`, qui connaît déjà la disposition clavier — jamais un
    « Ctrl + ² » codé en dur dans la vue.
17. **Le bouton « Continuer » reste disponible** à côté de l'appui : n'enfermer personne dont
    la touche est captée ailleurs.
18. **Si `TryRegister` a échoué, l'écran de conflit prend la place**, avec `HotkeyRecorder`
    pour choisir un remplaçant, et le message d'erreur rendu par `HotkeyManager` — pas un
    texte inventé. Le raccourci retenu passe par `SettingsWindow.Save()` (§9.7), jamais par
    `_settings.Save()`.

### 2.5 Le modèle — le téléchargement court derrière le parcours

19. **Le téléchargement démarre à la fin de l'écran ①** et tourne pendant que l'utilisateur
    traverse ② et ③. C'est le cœur du plan : aujourd'hui l'attente **est** l'onboarding ;
    demain elle se cache derrière lui.
20. **L'écran d'attente est CONDITIONNEL.** Il n'apparaît que si l'utilisateur atteint la
    première dictée avant la fin du téléchargement. Sur une connexion correcte, il ne se
    montre jamais.
21. **Une seule installation à la fois** : `models\install.lock` refuse déjà la seconde
    (`AlreadyRunning`, §3.4 point 7). Le parcours ne contourne pas le verrou, il l'observe.
22. **La panne réseau ne bloque pas le reste** : « Continuer » configure la suite, seule la
    première dictée attend. `Réessayer` relance.

### 2.6 La reprise d'un téléchargement coupé — dans le périmètre

> **Arbitrage utilisateur du 13/09/2026** : la reprise par en-tête `Range` entre dans la
> campagne. Elle était jusqu'ici notée comme non implémentée au §3.4 (« un échec relance le
> téléchargement complet »).

23. **Le fichier partiel vit HORS des stagings**, dans `models\.partial\`. C'est la décision
    structurante, et elle est là pour protéger le contrat d'AST-09b : les `staging-*` sont
    **balayés au début de chaque tentative** (`RemoveStagings`, la reprise du disque après
    un plantage), et y loger le partiel obligerait à faire une exception dans ce balayage —
    c'est-à-dire à fragiliser le seul mécanisme qui garantit qu'aucune installation
    mi-ancienne mi-neuve ne survit. Le cache de reprise est un sujet **distinct** de
    l'atomicité de la bascule, il vit dans un dossier distinct.
24. **Le protocole** : si un partiel existe pour l'archive visée, la requête porte
    `Range: bytes=<taille>-`. Réponse **206** ⇒ on ajoute à la suite. Réponse **200** ⇒ le
    serveur ignore la reprise, on repart de zéro et on écrase le partiel. Tout autre code ⇒
    cause existante, inchangée.
25. **Le partiel est jeté** — et la tentative repart de zéro — si l'un de ces trois points
    tombe : plus de **7 jours**, `ETag`/`Last-Modified` différent de celui mémorisé, ou
    taille partielle **supérieure** à la taille annoncée. Un partiel n'est pas un actif :
    dans le doute, on le jette, on ne devine pas.
26. **Un partiel corrompu se solde en `InvalidArchive`**, échec contrôlé existant, et le
    partiel est supprimé — la tentative suivante repart entière. La table
    `ModelIntegrity.ReferenceHashes` étant **vide** (§3.4 point 4), l'extraction est la seule
    barrière : c'est dit, ce n'est pas caché.
27. **Aucune borne existante n'est relâchée** : taille téléchargée, taille extraite, nombre
    d'entrées, échéance liée de 30 min, inactivité de 60 s. La reprise **ajoute** un chemin,
    elle n'en assouplit aucun.

### 2.7 L'IA — écran ⑤, avec saisie de la clé

> **Arbitrage utilisateur du 13/09/2026** : le parcours va jusqu'à la saisie de la clé API,
> et non jusqu'à une simple proposition.

28. **Deux cartes : Claude (`anthropic`) et ChatGPT (`openai-compat` + préréglage `openai`).**
    La marque est peinte par `BrandBadge` d'après `ProviderBrand.Of(provider, preset)` — sur
    le **couple**, jamais sur le seul prestataire (Annexe D 167). Les pictogrammes de la
    maquette sont des **placeholders** : ne pas les recopier.
29. **« Plus tard » est le choix par défaut** et n'est pas un second rôle : il est aussi
    visible que les deux autres.
30. **La clé va dans `CredentialStore.Save(providerId, cle)`** — DPAPI, un fichier par
    prestataire (§7.18.7). **Jamais dans `settings.json`**, jamais dans le journal
    (`CredentialStore.Mask`).
31. **Aucun appel réseau depuis le parcours d'installation.** Pas de bouton « Vérifier la
    clé ». Deux raisons, chacune suffisante : la promesse produit est que rien ne sort sans
    que l'utilisateur l'ait voulu, et une installation n'est pas le moment de le lui
    demander ; et une clé invalide se signale déjà, en français, au premier usage réel
    (§7.12.4). Corollaire pratique : cette décision rend le lot **entièrement testable en
    boucle**, là où une validation réseau ne l'aurait jamais été.
32. **`ai.enabled` ne passe à vrai que si une clé a été réellement saisie.** Le défaut reste
    **faux** (§7.12.1, non négociable) : « Plus tard » laisse l'état d'origine intact.
33. **Une saisie à forme de clé n'est jamais un modèle** (Annexe D 164) : l'écran réutilise
    les gardes existantes, il ne les réécrit pas.
34. **La frontière se dit sur l'écran, en une phrase** : « Du texte déjà transcrit peut
    sortir. Votre voix, jamais. » C'est exact (§7.12, §7.13.9, §7.20) et c'est la seule
    formulation autorisée à cet endroit.

### 2.8 La première dictée — écran ④

> **Arbitrage utilisateur du 13/09/2026** : l'écran **écoute la session**, il n'injecte pas.

35. **Aucune injection.** L'écran s'abonne au texte de la session et l'affiche lui-même.
    `TextInjector`, le presse-papiers et `FocusProbe` ne sont pas sur ce chemin.
36. **Tout le reste est le vrai pipeline** : raccourci global, badge, VAD, décodage,
    post-traitement. Ce qui est démontré est réel ; seule la dernière marche — l'arrivée du
    texte dans l'application d'à côté — est racontée plutôt que jouée.
37. **Le verdict est une fonction pure** `TrialVerdict(texte) → EnAttente | Concluant`,
    testée sans micro. Le bouton « Continuer » reste disponible : un micro capricieux ne doit
    pas retenir quelqu'un en otage à l'avant-dernier écran.

### 2.9 Les gestes et la fin — écrans ⑥ et ⑦

38. **Deux raccourcis, pas quatre** : Dicter et Retoucher. La dictée continue (§7.19) et la
    palette de favoris (§7.17) sont **nommées en une ligne**, avec l'endroit où les activer.
    Quatre lignes à retenir le jour de l'installation, personne ne les retient.
39. **Si « Plus tard » a été choisi à l'écran ⑤, « Retoucher » disparaît** — il demande une
    IA. Ne jamais afficher un raccourci grisé que personne ne sait expliquer.
40. **`onboarding.completed` s'écrit par un chemin qui rend un `PersistResult`** (§9.7) : une
    écriture ratée ne s'annonce **jamais** « enregistré ». Si elle échoue, l'écran le dit et
    propose de réessayer — sinon le parcours se rejouerait à chaque démarrage, et c'est
    exactement le genre de défaut qu'on ne découvre qu'en production.

### 2.10 Le branchement — deux chemins, jamais fondus

41. **Premier lancement** (`!onboarding.completed`) ⇒ `OnboardingWindow`, qui pilote
    elle-même le téléchargement.
42. **Modèle absent alors que le parcours est terminé** (§3.5 échoue : dossier supprimé,
    installation corrompue) ⇒ le chemin actuel, `ModelDownloadWindow`, **inchangé**.
43. **Ces deux chemins ne se fondent pas.** Le second est une réparation, il doit rester
    court et sans cérémonie ; le premier est un accueil. Les mélanger produirait un parcours
    de sept écrans devant quelqu'un qui utilise l'application depuis six mois.

## 3. Le flux, de bout en bout

| # | Écran | Ce qui se passe derrière | Sortie |
|---|---|---|---|
| ① | Bonjour, langue | rien | choix de la langue ⇒ **le téléchargement démarre** |
| ② | Micro | capture ouverte, RMS échantillonné | `MicCheck.Verdict` ⇒ Entendu, ou écran de panne |
| ③ | Touche | `TryRegister` déjà joué au démarrage | appui réel, ou Continuer, ou écran de conflit |
| ⟳ | Attente | le téléchargement, **s'il n'est pas fini** | fin du téléchargement, ou panne réseau |
| ④ | Première dictée | session réelle, badge, décodage | `TrialVerdict` ⇒ Concluant, ou Continuer |
| ⑤ | IA | `CredentialStore.Save` si une clé est saisie | prestataire retenu, ou « Plus tard » |
| ⑥ | Gestes | rien | lecture seule |
| ⑦ | C'est prêt | `onboarding.completed`, `PersistResult` | zone de notification |

Trois écrans de panne, jamais sur le chemin nominal : micro muet, touche déjà prise,
connexion interrompue. La carte complète est dans `docs/maquettes/onboarding/CarteFlux.dc.html`.

## 4. Ce que le débat a écarté — ne pas y revenir

- **Une vidéo ou une animation d'introduction.** Elle pèse, elle se regarde une fois, et elle
  ne prouve rien sur la machine de celui qui installe.
- **Injecter le texte dans un champ de l'écran ④.** C'est le vrai mécanisme et c'est plus
  convaincant, mais la preuve deviendrait une recette humaine : rien de ce chemin n'est
  vérifiable par la boucle. Arbitré le 13/09/2026 en faveur de l'écoute de session.
- **Valider la clé API par un appel réseau** (§2.7 point 31).
- **Un bloc-notes bac à sable à l'écran ④**, montrant le brouillon vivre dans la capsule *et*
  le texte final atterrir ailleurs. C'était la meilleure explication possible du mécanisme.
  Coupé pour la même raison que le reste : un sujet par écran. **Arbitrage assumé** — c'est
  le seul écran sur lequel ce plan ne parierait pas sans un vrai premier utilisateur.
- **Faire du parcours une page de l'installeur Inno.** L'installeur est volontairement léger
  (§3.2) et son nettoyage est déjà un défaut ouvert (AST-04) : ne rien lui ajouter.
- **Une étape « restaurer depuis une autre machine ».** Il n'y a rien à restaurer : les
  réglages tiennent dans un JSON et le modèle se retélécharge.
- **Toute télémétrie**, y compris anonyme, y compris « juste le taux d'abandon ».

## 5. Points durs

### 5.1 La localisation amende une convention du dépôt

`CLAUDE.md` dit « Tout en français : commentaires, journaux, UI, commits ». Après ce plan,
l'UI est l'exception — et c'est exactement le genre de changement que la règle n° 1 interdit
de faire en silence. La spec (§18) le dit **avant** qu'une ligne de code bouge, et
`CLAUDE.md` est corrigé dans le lot de clôture.

### 5.2 Le fond sombre sort du §7.10

Toutes les autres fenêtres de VoxLocal sont claires, en verre achromatique, avec une seule
aura colorée. Le parcours d'installation est sombre, sans chrome, avec un dégradé animé. Ce
n'est pas une dérive, c'est une exception — mais une exception non écrite devient, six mois
plus tard, un précédent que quelqu'un invoque pour la fenêtre suivante. Elle est bornée dans
la spec : **le parcours de premier lancement, et lui seul**.

### 5.3 Un téléchargement qui court pendant qu'on clique

Le modèle se télécharge pendant que l'utilisateur traverse ② et ③. Trois précautions :
le verrou `install.lock` reste la seule autorité sur la concurrence ; le moteur n'est
**pas** chargé tant que la bascule n'a pas eu lieu (§3.4 point 6) ; et fermer la fenêtre
annule la tentative, exactement comme aujourd'hui.

### 5.4 La reprise touche du code que l'audit Astra vient de durcir

`ModelDownloader` a été rendu transactionnel il y a deux jours (Annexe D 184). La reprise
`Range` est le premier ajout depuis. Le §2.6 point 23 l'isole délibérément hors des stagings
pour que le contrat d'AST-09b reste **littéralement** le même. Un correctif qui recrée la
panne qu'un correctif précédent a fermée est le scénario le plus coûteux du dépôt : il est
déjà arrivé (Annexe D 184, la résolution qui aurait élu un `staging-*`).

### 5.5 La fenêtre est au premier plan pendant une vraie dictée

À l'écran ④, `OnboardingWindow` est activable et au premier plan. Le raccourci global part
quand même (`RegisterHotKey` est système-wide), le badge est `WS_EX_NOACTIVATE` et ne vole
pas le focus, et Échap est posé par le hook pendant `Speaking` seulement (§7.19). Rien de
neuf n'est nécessaire — mais rien de ceci ne doit être « simplifié » non plus.

### 5.6 Un parcours qui ment sur sa propre fin se rejoue pour toujours

Le point 40 n'est pas de la ceinture-bretelle. `SaveLocked` rendait `void` et `Save()`
annonçait « enregistré » sans rien demander : c'est le constat AST-10, corrigé il y a deux
jours. Le réintroduire ici coûterait un parcours de sept écrans à chaque démarrage, sur
disque plein — et le défaut serait invisible sur toute machine saine.

## 6. Découpage en lots (compatible campagne harness)

| Lot | Tâche | Ce qui la prouve |
|---|---|---|
| **S1** | Spec : §17 (parcours), §18 (langues), exception au §7.10, contrat de reprise `Range` au §3.4, nœud `onboarding` au §10.1. Annexe D au prochain numéro libre. **Aucun code.** | relecture ; aucune section contradictoire |
| **L1** | Infrastructure de localisation : `Resources/Strings.resx` + `.en.resx`, `Loc.T`, extension `{loc:T}` | catalogue pur : clé manquante, clé orpheline, valeur vide |
| **L2** | Migrer les **207** littéraux des `UI/*.xaml` | test-garde : aucun littéral visible en dur dans les XAML |
| **L3** | Migrer les chaînes visibles du C# (notifications, `Describe`, bandeaux, badge) — **journaux exclus** | test-garde ; non-régression des libellés existants |
| **L4** | Traduction anglaise complète | parité des clés, aucune valeur vide, aucune valeur non traduite hors liste blanche |
| **R1** | Reprise `Range` : `models\.partial\`, 206/200, purge 7 jours / `ETag` / taille | transport double : reprise acceptée, refusée, partiel périmé, partiel corrompu |
| **O1** | Nœud `onboarding` dans `Settings` + `Sanitize` + réparation nœud par nœud (§10.1) | JSON nul, JSON valide, idempotence |
| **O2** | `OnboardingWindow` : coquille, navigation, « Passer », reprise à l'étape | machine de navigation **pure** : `NextStep`, sauts conditionnels |
| **O3** | Écran ① — Bonjour et langue ; démarrage du téléchargement | la langue retenue est persistée ; le téléchargement est lancé une seule fois |
| **O4** | Écran ② — micro, `MicCheck.Verdict`, écran de panne + `ms-settings:` | verdict pur sur fenêtres de RMS synthétiques |
| **O5** | Écran ③ — touche, appui réel, écran de conflit + `HotkeyRecorder` | conflit simulé ⇒ écran de conflit ; remplaçant persisté par le chemin §9.7 |
| **O6** | Écran d'attente **conditionnel** + panne réseau | téléchargement fini d'avance ⇒ écran sauté ; cause `Network` ⇒ écran de panne |
| **O7** | Écran ④ — première dictée par écoute de session, `TrialVerdict` | verdict pur ; texte vide ⇒ en attente |
| **O8** | Écran ⑤ — IA, `BrandBadge`, saisie de clé DPAPI par prestataire | clé écrite chez le bon prestataire ; « Plus tard » ⇒ `ai.enabled` inchangé ; aucun appel réseau |
| **O9** | Écrans ⑥ et ⑦ — gestes conditionnels, fin, `PersistResult` | écriture ratée ⇒ jamais « c'est prêt » |
| **O10** | Branchement dans `App.xaml.cs` : premier lancement vs modèle absent, **distincts** | parcours terminé + modèle absent ⇒ ancien chemin, pas le nouveau |
| **Z1** | Documentation : §4.1, `CLAUDE.md`, cohérence de la spec | la doc dit ce que le code fait |
| **Z2** | Vérification du fini, critère par critère (`harness/SPEC.md`) | chaque critère coché avec sa preuve |

## 7. Ce que ce plan NE fait PAS

1. **Il ne touche pas `installer/VoxLocal.iss`** ni le parc déjà installé — AST-04 reste
   ouvert et humain (`harness/BUGS.md`).
2. **Il ne localise ni les journaux, ni les commentaires, ni les commits, ni les noms de
   tests.**
3. **Il ne valide aucune clé API**, et n'émet aucune requête réseau depuis le parcours.
4. **Il ne touche pas au moteur de transcription** ni au pipeline audio : il les observe.
5. **Il n'ajoute aucune télémétrie.**
6. **Il ne remplit pas `ModelIntegrity.ReferenceHashes`** — inventer un hash est interdit
   (§3.4 point 4).
7. **Il ne juge pas la qualité de la traduction anglaise** : la boucle garantit la parité des
   clés, pas l'anglais.

## 8. Restes humains

1. **Relire la traduction anglaise** — de l'ordre de 700 chaînes. La boucle prouve qu'aucune
   n'est vide ou orpheline ; elle ne prouve pas qu'elles sont justes.
2. **Recette réelle du parcours** : micro réel, refus de confidentialité Windows, touche
   captée par une autre application, connexion coupée à mi-téléchargement, reprise `Range`
   sur une vraie coupure, disque plein.
3. **L'œil sur le rendu sombre** : la maquette est du HTML, la cible est WPF. Le dégradé
   animé, les capuchons de touche et l'onde ne se transposent pas tout seuls.
4. **Trancher si le sélecteur de langue reste dans Paramètres › Apparence**, ou s'il
   n'appartient qu'au premier lancement.
5. **Relever les empreintes officielles du modèle** (§3.4 point 4) — toujours pas fait.
6. **Décider du sort de `ModelDownloadWindow`** une fois le parcours en place : elle garde un
   rôle (§2.10 point 42), mais son habillage date d'avant.
