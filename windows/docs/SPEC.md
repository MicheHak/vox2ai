# VoxLocal — Spécification technique complète (v1.8)

> **Objectif du document** : cette spécification est conçue pour être donnée telle quelle à un modèle de génération de code afin de produire une application fonctionnelle en une seule passe. Elle est exhaustive et normative : chaque décision technique est arrêtée, aucune n'est laissée à l'interprétation.
>
> **Changements depuis la v1.0** : correction de trois erreurs bloquant la compilation, ajout de la gestion complète des périphériques audio, ajout d'un installeur Inno Setup avec modèle embarqué, correction des cibles de performance, et six corrections de robustesse. Le détail figure en Annexe C.
>
> **Changements depuis la v1.1** : correction de la reprise après veille (une fenêtre message-only ne reçoit pas les broadcasts), résolution du dossier du modèle par motif, sémantique du silence à deux niveaux (fin de segment ≠ fin de session, comportement « mains libres »), suivi du périphérique par défaut sur le rôle `Console`, instance unique, icônes générées à l'exécution, versions NuGet et archive du modèle vérifiées en ligne. Le détail figure en Annexe D.
>
> **Changements depuis la v1.2** : bulles de notes (§7.9) — une dictée déclenchée sans champ de saisie focalisé rend son texte dans une bulle flottante persistante, glissable-déposable ou insérable d'un clic, plusieurs bulles pouvant coexister. Détection du champ de saisie par UI Automation, avec biais systématique en faveur de l'injection. Le détail figure en Annexe D.
>
> **Changements depuis la v1.3** : langage visuel « Liquid Glass » (§7.10) — refonte de l'interface sur les règles Apple transposées à WPF : coins continus, matériau à réfraction de bord avec fond réellement échantillonné et flouté, backdrop DWM Acrylic sur les fenêtres classiques, ressorts, ondulation de silhouette, et un mode dégradé qui reste présentable. Le détail figure en Annexe D.
>
> **Changements depuis la v1.4** : aura d'énergie (§7.11) — seconde couche visuelle empruntée au langage « Neural Expressive » de Gemini, empilée sur Liquid Glass sans s'y substituer : le verre reste achromatique, un halo coloré derrière lui respire au rythme de la voix et cycle pendant le décodage. Le détail figure en Annexe D.
>
> **Changements depuis la v1.5** : refonte UI/UX de la fenêtre de paramètres (§9.7) sur maquette de référence — vocabulaire de contrôles unifié (interrupteurs, sélecteurs segmentés, pas-à-pas, jetons), barre d'état permanente avec accusé de sauvegarde, réglage de thème par application, aperçu vivant du badge. Le détail figure en Annexe D.
>
> **Changements depuis la v1.6** : retouche IA d'une bulle (§7.12) et de la sélection (§7.13), actions dictées (§7.14), puis **correction IA automatique des dictées** (§7.15) — chaque dictée, une fois transcrite localement, peut être relue par Claude avant d'être livrée (orthographe, homophones, accords, noms propres ; aucune reformulation). Troisième et dernière fonctionnalité réseau, désactivée par défaut, avec son propre consentement : §1.1 est reformulé en conséquence. Le détail figure en Annexe D.
>
> **Changements depuis la v1.7** : **prise en main des fenêtres flottantes** (§7.10.13) — badge et bulles rétrécissent dans la main pendant un déplacement et repoussent en se reposant. Les horloges de rendu s'arrêtent le temps du geste, et le rééchantillonnage du fond est ordonnancé *dans* la repousse au lieu de la précéder. **Puissance de l'IA à la molette** (§7.16) — une échelle de cinq crans mêlant modèle et effort de raisonnement, réglable en survolant une bulle ou le badge, avec un indicateur permanent ; le cran 3 reproduit exactement le comportement antérieur. Le détail figure en Annexe D.

---

## 1. Vue d'ensemble

**VoxLocal** est une application Windows de dictée vocale (speech-to-text) fonctionnant intégralement hors ligne. L'utilisateur appuie sur un raccourci clavier global, parle, réappuie sur le raccourci, et le texte transcrit est automatiquement inséré dans l'application active.

### 1.1 Principes directeurs

| Principe | Implication |
|---|---|
| **Transcription 100 % locale** | La reconnaissance vocale ne quitte jamais la machine : aucun audio, aucun transcript n'est envoyé nulle part **pour être transcrit**. Aucune télémétrie. **Quatre** fonctionnalités font des requêtes réseau, et elles seules : la vérification des mises à jour (§12.5), **active par défaut** et désactivable dans les Paramètres, puis trois fonctions IA **optionnelles et désactivées par défaut** : la **retouche IA** (§7.12 pour une bulle, §7.13 pour la sélection — qui n'envoient du texte que sur action explicite), la **correction automatique des dictées** (§7.15), la seule qui envoie sans geste : une fois activée, tout ce qui est dicté part se faire relire, et la **lecture à voix haute de la réponse** (§7.20), qui renvoie au prestataire le texte qu'il vient d'écrire — sans nouveau destinataire. Ce qui circule est du **texte**, jamais l'audio du micro ; la seule exception est l'image du presse-papiers jointe à une question (§7.13.9). |
| **Rien ne fuit par le presse-papiers** | Le texte dicté y transite pour être collé (§8), mais chaque écriture porte les trois formats d'exclusion Windows : ni l'historique Win+V, ni la synchronisation entre appareils, ni un gestionnaire tiers ne le conservent (§8.4). Ajouté en v1.3 — c'était jusque-là le seul chemin par lequel une transcription pouvait quitter la machine sans consentement. |
| **Dépendances permissives** | Toutes les dépendances sont sous licence permissive (MIT / Apache-2.0 / CC-BY-4.0). |
| **Latence perçue nulle** | Le texte apparaît pendant que l'utilisateur parle, et se corrige progressivement. |
| **Discret** | Pas de fenêtre principale. Icône dans la zone de notification + badge flottant. |
| **Ne vole jamais le focus** | Aucune fenêtre de l'application ne doit prendre le focus clavier. |
| **Robuste par défaut** | Aucune erreur ne doit provoquer un plantage. Tout échec a un chemin de reprise. |

> **Révision (plan 33, 24/09/2026) — l'IA devient un service Vox2AI, la transcription ne
> bouge pas.** À partir des lots A1 à A6, les fonctions IA optionnelles (retouche, question,
> correction, voix, tuteur) ne partent plus chez un prestataire choisi avec la clé de
> l'utilisateur : elles passent par le **serveur Vox2AI**, puis par ses prestataires, sur un
> compte créé seulement à l'activation de l'IA et décompté en crédits d'abonnement (§7.22).
> Formulation produit : « Dictée locale gratuite, sans compte ; fonctions IA optionnelles via
> Vox2AI et ses prestataires. » Ce qui ne change pas : la transcription reste locale, rien
> ne part sans activation ni consentement par fonction, et jamais l'audio du micro. Le
> principe **« 100 % gratuit »** porte sur la dictée et les dépendances ; l'IA incluse est
> payante (§7.22).

### 1.2 Périmètre de la version 1.0

**Inclus :** capture micro avec sélection de périphérique, VAD, transcription pseudo-streaming, badge flottant déplaçable, raccourci global configurable, injection de texte, historique local, fenêtre de paramètres, installeur Windows.

**Exclus (hors périmètre v1) :** post-traitement LLM, modes par application, transcription de fichiers, synchronisation cloud, support macOS/Linux.

---

## 2. Stack technique imposée

### 2.1 Plateforme

- **Langage** : C# 12
- **Framework** : .NET 8.0 (`net8.0-windows`)
- **UI** : WPF
- **Cible** : Windows 10 version 1809 (build 17763) ou supérieur, x64 uniquement
- **Publication** : self-contained, single-file
- **Installeur** : Inno Setup 6.x

### 2.2 Dépendances NuGet

```xml
<ItemGroup>
  <PackageReference Include="org.k2fsa.sherpa.onnx" Version="1.13.4" />
  <PackageReference Include="NAudio" Version="2.2.1" />
  <PackageReference Include="H.NotifyIcon.Wpf" Version="2.1.3" />
  <PackageReference Include="SharpZipLib" Version="1.4.2" />
</ItemGroup>
```

**Justification de chaque dépendance :**

- `org.k2fsa.sherpa.onnx` — moteur d'inférence ASR. Fournit des binaires natifs précompilés pour Windows x64 ; aucune compilation C++ n'est requise. Licence Apache-2.0.
- `NAudio` — capture audio WASAPI et énumération des périphériques. Licence MIT.
- `H.NotifyIcon.Wpf` — icône de zone de notification en WPF (le `NotifyIcon` de WinForms est à éviter). Licence MIT.
- `SharpZipLib` — décompression bzip2. **Nécessaire uniquement pour le téléchargeur de secours** (§3.4). .NET 8 gère nativement gzip, deflate, zip, brotli et tar, mais **pas bzip2**, et l'archive du modèle est au format `.tar.bz2`. Licence MIT.

> `System.Text.Json` fait partie du framework .NET 8 et ne doit pas être référencé explicitement.
>
> **Vérification v1.2 (22/07/2026)** : les trois versions épinglées existent sur NuGet. `org.k2fsa.sherpa.onnx` 1.13.4 est la dernière version publiée. `H.NotifyIcon.Wpf` 2.1.3 et `NAudio` 2.2.1 ne sont pas les dernières (2.3.2 et 2.3.0 respectivement) mais sont conservées : versions éprouvées, aucune fonctionnalité manquante pour ce projet.

### 2.3 Configuration du projet

```xml
<PropertyGroup>
  <OutputType>WinExe</OutputType>
  <TargetFramework>net8.0-windows</TargetFramework>
  <UseWPF>true</UseWPF>
  <Nullable>enable</Nullable>
  <LangVersion>12.0</LangVersion>
  <Platforms>x64</Platforms>
  <RuntimeIdentifier>win-x64</RuntimeIdentifier>
  <SelfContained>true</SelfContained>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
  <ApplicationManifest>app.manifest</ApplicationManifest>
</PropertyGroup>
```

> `IncludeNativeLibrariesForSelfExtract` est **obligatoire** : sans lui, les DLL natives d'ONNX Runtime ne sont pas extraites du single-file et le chargement du modèle échoue.
>
> **Ajout v1.2 (mesuré à l'implémentation)** : `EnableCompressionInSingleFile` ramène l'exécutable publié d'environ 176 Mo à environ 77 Mo — sous la cible « < 80 Mo » de §14.2. Coût : une extraction un peu plus longue au tout premier lancement uniquement.

Le manifeste `app.manifest` doit déclarer :
- `dpiAwareness` en `PerMonitorV2` (voir §9.4)
- `requestedExecutionLevel` en `asInvoker` — l'application ne doit **pas** demander l'élévation
- `supportedOS` pour Windows 10 (`{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}`)

> **Correction v1.2 (audit du 29/07/2026, H1).** La chaîne de construction ne
> rendait pas *opposable* la discipline que le dépôt tenait déjà à la main
> (`ConfigureAwait(false)`, `StringComparison.Ordinal`, NuGet épinglés, zéro
> `NoWarn`) : `dotnet build` à la racine ne compilait pas les tests, la version du
> SDK n'était pas épinglée quand tous les NuGet l'étaient, `Nullable`/
> `ImplicitUsings`/`LangVersion` étaient dupliqués dans les deux `.csproj`, et un
> `!` de champ en trop (`_log!`…) passait en `NullReferenceException` sans le
> moindre avertissement. Le lot L a posé l'échafaudage : `VoxLocal.sln` (les deux
> projets → les tests compilent par défaut), `global.json` (SDK installé épinglé,
> `rollForward=latestFeature`), `Directory.Build.props` (les trois props communes
> ci-dessus remontées ; `AnalysisLevel=latest-recommended` + `EnforceCodeStyleInBuild` ;
> puis, une fois les **54 sites** d'analyseurs du §2-H1 traités — CA1001, CA1305/
> CA1304, CA1859, CA1806, CA1725, CA1838, CA1822, CA1826 —, **`TreatWarningsAsErrors=true`**,
> le verrou final : tout avertissement casse désormais le build), et un
> `.editorconfig` minimal (UTF-8, indentation 4 ; aucune sévérité d'analyseur ni
> fin de ligne imposée — le dépôt mêle LF-BOM et CRLF). Le bloc XML ci-dessus reste
> la référence des propriétés propres au **produit** ; les propriétés communes et
> d'hygiène vivent désormais dans `Directory.Build.props`. `TreatWarningsAsErrors`
> est **scopé à la production** : sa raison d'être (le `!` muet) ne concerne que le
> code livré, or le projet de tests — qui n'expédie rien — déclenche des idiomes
> xUnit hors des 54 sites (CA1707 nommage, CA1861 tableaux `[InlineData]`, CA1305/
> CA1310/CA1816) ; il désactive donc TWAE localement plutôt que de réécrire du code
> de test. Détail : Annexe D 152.
>
> **Correction v1.3 (passe d'hygiène du 30/07/2026)** : ce scopage n'a plus lieu
> d'être. Les 11 sites de style du projet de tests (CA1861 ×6, CA1310 ×2, CA1816 ×2,
> CA1305 — le « 22 » relevé en L3 comptait le double passage WPF) sont traités, tous
> mécaniques sauf le CA1305, aligné sur la culture que la **production** emploie
> réellement : un test qui formate autrement vérifierait autre chose que ce qui
> s'affiche. Le projet de tests **hérite** donc de `TreatWarningsAsErrors`, sans
> aucune dérogation. Subsiste un seul `NoWarn`, qui ne sera jamais « à corriger » :
> **CA1707**, les noms de tests français à underscores — la convention voulue du
> dépôt. Vérifié au banc : un CA1310 volontaire dans un test casse le build.
> Détail : Annexe D 156.

### 2.4 Prérequis système

**Visual C++ Redistributable 2015-2022 (x64)** est requis par les binaires natifs d'ONNX Runtime. L'installeur doit le vérifier et le proposer si absent (§12).

### 2.5 Instance unique

> **Ajout v1.2** : cas non couvert en v1.1. Sans garde, une seconde instance échouait sur `RegisterHotKey` puis ouvrait ses paramètres — comportement absurde pour l'utilisateur.

Au démarrage, l'application tente d'acquérir un `Mutex` nommé `Local\VoxLocal.SingleInstance`. Si le mutex est déjà détenu, la seconde instance se termine immédiatement et silencieusement (code de sortie 0). Le mutex est conservé dans un champ de `App` pour toute la durée de vie du processus et libéré à la sortie.

> **Vérification du 28/07/2026 (Annexe D 134).** Le garde a été soupçonné d'engendrer
> des processus zombies : `Application.Shutdown()` étant asynchrone, une seconde instance
> aurait pu rester vivante en conservant son handle sur le mutex nommé — chaque lancement
> ultérieur devenant à son tour une « seconde instance ». **Mesuré, ce n'est pas le cas** :
> lancement unique comme trois lancements simultanés se terminent en moins d'une seconde
> avec le code 0. Et le mutex **abandonné** n'existe pas ici : un `Stop-Process -Force`
> du détenteur ferme ses handles, l'objet nommé est détruit avec le dernier, et la relance
> suivante repart saine. Aucune correction n'est appliquée à ce garde.
>
> Le champ recevant le paramètre de sortie s'appelle désormais `_createdMutex` et non
> `_ownsMutex` : la surcharge rend `createdNew`, pas « nous détenons le mutex ». Les deux
> coïncident dans la branche prise (`initiallyOwned: true` + création ⇒ possession), mais
> le nom d'origine désignait une propriété que le code ne lit jamais, et c'est lui qui
> rendait le soupçon crédible.

**Les processus qui contournent délibérément ce garde.** Quatre modes de ligne de commande
court-circuitent le mutex avant de l'atteindre, et c'est voulu : ils doivent pouvoir
tourner **pendant** que l'application est ouverte.

| Mode | Rôle | Journal | Empreinte |
|---|---|---|---|
| `--mcp-stdio` | pont MCP `ask_user` (§7.14, lot 14), lancé par **Claude Code**, un par session | **aucun** — stderr uniquement, stdout est sacré | ~31 Mo, 6 threads |
| `--transcribe` | décodage d'un WAV (§16.1) | oui | modèle chargé |
| `--selftest-correction` | recette du §7.15.7 | oui | légère |
| `--selftest-puissance` | mesure des crans du §7.16.10 | oui | légère |

> **Conséquence de diagnostic, apprise à la dure (Annexe D 134).** Plusieurs `VoxLocal.exe`
> vivants dont aucun ne journalise n'est pas un défaut : c'est l'aspect **normal** d'une
> machine où Claude Code tourne, chaque session ayant son pont `--mcp-stdio`. Deux
> indices trompent : `Process.Responding` rend `true` pour **tout** processus sans fenêtre
> principale (donc pour l'instance saine comme pour les ponts), et le nombre de processus
> ne dit rien puisque l'instance tray peut être absente. Le seul discriminant est la
> **ligne de commande** :
>
> ```powershell
> Get-CimInstance Win32_Process -Filter "Name='VoxLocal.exe'" |
>   Select-Object ProcessId, ParentProcessId, CommandLine
> ```
>
> Un pont a `--mcp-stdio` et `claude.exe` pour parent ; l'instance tray n'a aucun argument
> et pèse ~1,3 Go (les deux instances Parakeet du §5.5). Aucune ligne de journal **et**
> aucun argument = l'application n'est pas lancée du tout.

> **Correction (plan 25, 27/08/2026) — la ligne du tube MCP est bornée en VOLUME, pas
> seulement en durée.** Le pont `--mcp-stdio` ne fait que relayer : il ouvre le tube nommé
> `voxlocal-mcp-<utilisateur>` que l'instance tray sert en permanence (4 instances de
> serveur au plus, ACL restreinte à l'utilisateur courant) et lui transmet une ligne JSON
> par message, UTF-8, `\n` terminateur. Cette lecture n'avait **aucune borne de volume ni
> délai propre** : elle accumulait octet par octet dans une liste sans plafond, et le jeton
> d'annulation qu'elle reçoit ne tombe qu'à l'arrêt du serveur. Un processus local du
> **même utilisateur** — l'ACL borne la sévérité à ce seul cas — pouvait donc ouvrir les
> quatre instances, n'envoyer jamais de `\n`, faire croître quatre tampons indéfiniment et
> priver les vrais ponts de toute acceptation. Deux bornes, gelées : **64 Ko par ligne**
> (une requête nominale pèse ~100 octets) et **10 s d'inactivité de lecture**. Le
> dépassement de l'une ou l'autre vaut fin de flux — la lecture rend `null`, la connexion
> est fermée **sans réponse** : un client qui n'a pas terminé sa ligne n'a rien demandé, et
> lui répondre supposerait une requête qu'on n'a jamais lue. Au passage, la lecture se fait
> par blocs et non plus octet par octet. Voir Annexe D 160.

> **Révision (audit Astra, 11/09/2026) — constat AST-08 : le SENS RETOUR du tube est borné
> à son tour, et le drainage natif est RETIRÉ (contrat du §7.14, décision 3 de la
> campagne).** La correction de juillet ci-dessus n'a borné que la **lecture**. L'écriture,
> elle, se terminait par `WaitForPipeDrain()` — une attente **native et synchrone** qui ne
> rend la main que lorsque le client a tout lu — précédée d'une écriture portant le jeton
> **global**, qui ne tombe qu'à l'arrêt du serveur. Le même scénario que pour la lecture
> rejoue donc dans l'autre sens : quatre clients du même utilisateur envoient une requête
> **valide**, cessent de lire sans fermer, et immobilisent les quatre boucles d'acceptation.
> Aucun pont légitime n'est plus servi, et rien ne le dit.
>
> **Contrat.**
>
> 1. L'écriture **et** la fin de connexion sont bornées par un jeton **lié à l'arrêt
>    global** (`CreateLinkedTokenSource`) assorti d'un délai propre à l'envoi. Expiration =
>    connexion fermée, boucle libérée, instance de serveur de nouveau disponible.
> 2. `WaitForPipeDrain()` est **retiré**, pas enveloppé. L'emballer dans un
>    `Task.Run(…).WaitAsync(délai)` libérerait la boucle mais laisserait l'attente native
>    survivre : la fuite se déplacerait simplement sur des workers. Même leçon que
>    `Task.Run(action, ct)`, qui n'interrompt pas un délégué déjà démarré (§7.14.7).
> 3. **Aucun changement de protocole.** Une ligne JSON UTF-8 terminée par `\n`, une réponse,
>    puis fermeture. **Pas d'ACK** : l'ajouter côté serveur seul ferait expirer un pont déjà
>    lancé, qui n'en envoie aucun et lit une seule ligne avant de fermer. Un serveur neuf
>    doit servir un pont ancien — c'est exactement la situation d'une mise à jour appliquée
>    à la fermeture (§12.5) pendant qu'une session de Claude Code garde son pont ouvert.
>    `Services/McpStdioBridge.cs` n'est donc pas touché.
> 4. **Un seul lecteur possède le flux à la fois.** Le guetteur de déconnexion lit lui aussi
>    le tube : il est terminé avant toute autre lecture. Deux lectures concurrentes sur le
>    même `NamedPipeServerStream` sont une course, pas une nuance.
> 5. **Garantie de livraison assumée.** Sans drainage natif, ce qui est garanti est « écrit
>    et vidé (`FlushAsync`) dans le délai », non « certainement lu par le client ». Aucun
>    effet de VoxLocal n'en dépend : la dictée a déjà eu lieu et l'historique est déjà écrit
>    (§7.9.1) quand la réponse part. La recette réelle du tube, elle, reste humaine.
> 6. Le critère de fermeture est la **capacité retrouvée** : après quatre clients qui ne
>    lisent pas et expiration, un client valide est servi.

---

## 3. Modèle de reconnaissance vocale

### 3.1 Modèle retenu

**`sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8`**

- Base : NVIDIA Parakeet TDT 0.6B v3 (600 M paramètres, architecture Token-and-Duration Transducer)
- Quantification : INT8
- Langues : 25 langues européennes avec **détection automatique** — aucune sélection manuelle de langue n'est nécessaire ni proposée dans l'UI. À ne pas confondre avec la **langue de l'interface** (§18), réglage distinct introduit par le plan 31 : elle change les libellés, jamais la transcription
  - **Limite connue (test terrain, 23/07/2026)** : le mélange de langues au sein d'une même phrase (code-switching) n'est pas supporté — la langue est détectée pour la passe entière. Un mot purement anglais dans une phrase française est rapproché du mot français le plus proche (« merge » → « marge »), tandis que les anglicismes francisés (« merger », « le repo ») et les expressions sans homophone proche (« slash review ») passent correctement. Atténuation livrée en v1 : dictionnaire personnel de remplacements (§9.6). Les hotwords sherpa-onnx (vraie polarisation du décodeur) restent une piste v2 : ils exigent `modified_beam_search`, qui hallucine sur ~20 % des requêtes avec ce modèle (issue n°3267) — à réévaluer aux prochaines versions.
- Ponctuation et capitalisation : **produites nativement par le modèle**. Aucun post-traitement n'est requis.
- Licence : CC-BY-4.0
- Exécution : **CPU uniquement**, via ONNX Runtime. Aucun GPU requis.
- Taille sur disque : environ 650 Mo décompressé

### 3.2 Distribution — modèle téléchargé au premier lancement

> **Changement v1.2 (commercialisation, 23/07/2026).** La v1.0–v1.1 **embarquait** le modèle dans l'installeur (~505 Mo). Pour la préparation à la vente, le modèle **n'est plus embarqué** : l'installeur ne contient que l'exécutable (~77 Mo) et le modèle est **téléchargé au premier lancement**. Justification : installeur léger ; prérequis de l'auto-update Velopack (ne pas repackager 650 Mo à chaque version) ; ouverture de la mise à jour du modèle à distance. Détails : `docs/PLAN-AUTOUPDATE.md` ; contexte : notes de commercialisation (hors dépôt). **Contrepartie assumée** : un état intermédiaire existe désormais (application installée, modèle en cours de téléchargement au premier lancement) — couvert par l'écran §3.4.

> **Correction v1.2 (auto-update, 23/07/2026).** Le modèle est désormais stocké **hors** de la racine que Velopack possède. Avec le packId `VoxLocal`, Velopack gère entièrement `%LOCALAPPDATA%\VoxLocal` (install, mises à jour et **désinstallation** — cette dernière efface toute la racine). Y laisser le modèle l'exposait à une suppression à la désinstallation (et à l'ancien uninstaller Inno, qui fait un `DelTree` de ce dossier). Le modèle vit donc dans un dossier **voisin** : `%LOCALAPPDATA%\VoxLocalData\models`. Il survit ainsi à install / update / désinstallation du logiciel. `SpeechEngine.MigrateLegacyModelIfNeeded` déplace une fois pour toutes un modèle laissé à l'ancien emplacement (renommage instantané, aucun retéléchargement). Détails : `docs/PLAN-AUTOUPDATE.md` ; journal : Annexe D.

Emplacement après téléchargement :

```
%LOCALAPPDATA%\VoxLocalData\models\parakeet-tdt-0.6b-v3-int8\
```

Le modèle VAD **`silero_vad.onnx`** (licence MIT, environ 2 Mo) est téléchargé au même moment :

```
%LOCALAPPDATA%\VoxLocalData\models\silero_vad.onnx
```

**Confidentialité : la seule requête réseau est le téléchargement (public) du modèle, au premier lancement ou lors d'un retéléchargement explicite.** Aucune donnée utilisateur — voix, audio, texte transcrit — n'est jamais envoyée. La promesse se formule « votre voix ne quitte jamais votre PC ».

### 3.3 Source de téléchargement du modèle

Le modèle et le VAD sont téléchargés (au premier lancement, §3.4) depuis les *releases* du dépôt k2-fsa/sherpa-onnx :

```
https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2
https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/silero_vad.onnx
```

`installer/payload/models/` n'est **plus requis** pour compiler l'installeur (le modèle n'y est plus embarqué). Ce dossier ne sert désormais qu'au test local via `build.ps1 -DeployModel`. **Dépendance à surveiller** : ces URL appartiennent à k2-fsa ; si elles changent, prévoir un hébergement propre (voir `docs/PLAN-AUTOUPDATE.md`, Phase 3).

### 3.4 Téléchargeur du modèle

Le téléchargeur est désormais utilisé dans **trois** cas :

1. **Premier lancement** (chemin nominal) : le modèle n'est pas encore présent après l'installation du setup léger (§3.2).
2. Le modèle est absent ou corrompu au démarrage (§3.5 échoue).
3. L'utilisateur clique sur « Retélécharger le modèle » dans les paramètres (§9.3).

Au premier lancement, un écran dédié (`ModelDownloadWindow`, §11) affiche l'avancement (« Téléchargement du modèle vocal… », barre de progression) pendant que l'application reste à l'état `Loading`. En cas d'échec ou d'annulation, l'écran propose **Réessayer** ou **Fermer** ; un message clair est affiché si la machine est hors ligne. Le téléchargeur vérifie l'intégrité après décompression via §3.5.

> **Changement v1.2 (commercialisation).** Ce téléchargeur, auparavant « de secours » et « jamais sur le chemin nominal », devient le mode d'installation **normal** du modèle. La reprise octet par octet (Range HTTP) d'un téléchargement interrompu n'était pas implémentée — un échec relançait le téléchargement complet ; **cette phrase est caduque depuis la révision du plan 31 ci-dessous**.

> **Révision (audit Astra, 11/09/2026 — constat AST-09a).** L'installation du modèle vit désormais sous une **échéance liée** qui couvre les en-têtes, le corps, les écritures disque **et** l'extraction : **30 minutes** au total, **60 secondes** d'inactivité de lecture. Justification : `HttpClient.Timeout` ne borne que les en-têtes en mode `ResponseHeadersRead` — un serveur qui répondait puis se taisait laissait l'écran de premier lancement sur « Téléchargement… » sans fin, sans autre issue que de tuer l'application. L'extraction est une **boucle d'entrées** consultant le jeton à chaque entrée et à chaque bloc — `Task.Run(action, ct)` n'interrompt pas un délégué déjà démarré — et elle reconduit explicitement le refus des entrées visant hors du dossier de destination, que `TarFile.ExtractToDirectory` assurait. Enfin `DownloadAndInstallAsync` **ne lève plus** : elle rend une **cause** — `Canceled`, `TimedOut`, `DiskFull`, `InvalidArchive`, `Network`, `Incomplete`, `Unknown` — et le libellé fixe qui lui correspond (§13 : jamais d'URL ni de chemin à l'écran), que `ModelDownloadWindow` comme le retéléchargement des paramètres (§9.3) affichent tel quel. Un disque plein ne dit plus « Vérifiez votre connexion Internet ». L'installation **transactionnelle** — staging hors du dossier actif, empreintes, bascule récupérable — est le sujet distinct d'AST-09b, ci-dessous. Détail : Annexe D 183.

> **Révision (audit Astra, 11/09/2026 — constat AST-09b).** L'installation du modèle est désormais **transactionnelle** : elle ne touche plus un seul octet de l'ensemble en service avant d'avoir constitué, validé et activé un ensemble complet. Justification : le VAD était écrasé **dans le dossier actif** dès la première seconde, l'archive était extraite par-dessus les fichiers en place, et une panne à n'importe quelle phase — disque plein, archive tronquée, coupure réseau, fermeture de l'application — laissait une installation **mi-ancienne mi-neuve** que §3.5 déclarait valide par motif. Le contrat, en sept points :
>
> 1. **Ensemble candidat unique par tentative.** Chaque tentative crée `models\staging-<guid>\` ; le VAD **et** l'archive Parakeet y descendent ensemble, et l'extraction n'en sort jamais (la garde contre les chemins d'entrée sortants porte désormais sur le staging).
> 2. **Validation DANS le staging.** §3.5 est appelée sur le dossier candidat, jamais sur la racine : le `Validate()` global aurait validé l'**ancienne** installation et déclaré bon un candidat incomplet.
> 3. **Bornes.** Taille téléchargée (VAD et archive), taille extraite et **nombre d'entrées** sont plafonnés d'après le modèle réel (§3.1) ; un dépassement est un échec contrôlé (`TooLarge`), jamais un disque rempli en silence.
> 4. **Empreintes : le code vérifie, l'humain fournit.** `ModelIntegrity.ReferenceHashes` est la table SHA-256 de référence, **vide** tant qu'un humain ne l'a pas relevée sur la source officielle (§3.3). Tant qu'elle l'est, le journal dit « intégrité non vérifiée » : la présence des fichiers n'est **pas** une preuve d'intégrité, et un hash inventé serait une panne silencieuse (même règle qu'au §7.18.6 pour les identifiants de modèle). Une empreinte présente et fausse arrête l'installation (`IntegrityFailed`).
> 5. **Bascule par pointeur atomique.** L'ensemble validé est renommé `models\set-<guid>\`, puis `models\current.txt` — un simple nom de dossier, écrit par remplacement atomique — le désigne. Renommer des fichiers un par un n'est pas atomique ; un pointeur l'est. `models\previous.txt` retient le pointeur précédent, écrit **avant** le nouveau : quel que soit l'instant du crash, la résolution (§3.5) trouve un ensemble **complet** — l'ancien tant que la bascule n'a pas eu lieu, le nouveau ensuite, l'ancien de nouveau si le nouveau ne valide pas.
> 6. **L'ancien ensemble vit jusqu'au CHARGEMENT réussi du nouveau**, pas jusqu'à sa validation : des fichiers valides par motif ne prouvent pas qu'`OfflineRecognizer` les acceptera. `SpeechEngine.Load` confirme (`previous.txt` retiré, ensembles orphelins purgés) ou **revient en arrière** (pointeur précédent restauré). Un ensemble hérité de l'installation d'avant ce contrat (fichiers directement sous `models\`) n'est jamais purgé : il n'a pas de pointeur, et supprimer des fichiers qu'on n'a pas posés soi-même n'est pas le rôle d'une bascule.
> 7. **Une seule installation à la fois.** `models\install.lock`, ouvert en partage exclusif, refuse la seconde (`AlreadyRunning`) : la fenêtre de §3.4 rouverte après une annulation ne lance pas deux tentatives sur les mêmes destinations.
>
> Un staging abandonné **n'est pas supprimé dans le `finally`** : un plantage n'en aurait pas eu l'occasion, la reprise du disque doit donc de toute façon exister au **début** de la tentative suivante — un seul mécanisme plutôt que deux, joué sous le verrou d'installation. Seule l'archive `.download` est supprimée immédiatement. Détail : Annexe D 184.

> **Révision (plan 31, 13/09/2026) — la reprise d'un téléchargement coupé, par en-tête
> `Range`.** Le « Changement v1.2 » ci-dessus notait la reprise octet par octet comme non
> implémentée : « un échec relance le téléchargement complet ». Sur 650 Mo et une connexion
> ordinaire, c'est un quart d'heure reperdu à chaque coupure, et c'est la panne la plus
> banale du premier lancement — le parcours du §17 en fait donc une fonctionnalité de
> premier plan. Le contrat, en six points :
>
> 1. **Le partiel vit HORS des stagings**, dans `models\.partial\`. C'est la décision
>    structurante, et elle existe pour protéger le contrat d'AST-09b ci-dessus : les
>    `staging-*` sont **balayés au début de chaque tentative** (`RemoveStagings` — la reprise
>    du disque après un plantage), et y loger le partiel obligerait à faire une exception
>    dans ce balayage, c'est-à-dire à fragiliser le seul mécanisme qui garantit qu'aucune
>    installation mi-ancienne mi-neuve ne survit. Le cache de reprise est un sujet
>    **distinct** de l'atomicité de la bascule : il vit dans un dossier distinct, et
>    `RemoveStagings` n'est pas modifiée d'une ligne.
> 2. **Le protocole.** Si un partiel utilisable existe pour l'archive visée, la requête porte
>    `Range: bytes=<taille>-`. Réponse **206** ⇒ on ajoute à la suite du partiel. Réponse
>    **200** ⇒ le serveur ignore la reprise, on repart de zéro **en écrasant** le partiel.
>    Tout autre code ⇒ les causes existantes, inchangées.
>
>    > **Révision (relecture de production, 14/09/2026) — une panne passagère ne détruit pas
>    > le partiel.** La première rédaction traitait « tout ce qui n'est pas 206 » comme la
>    > preuve que le partiel était périmé : une réponse **503** suffisait donc à le
>    > supprimer, puis à relancer l'archive entière — à 95 %, un quart d'heure perdu pour
>    > une indisponibilité de quelques secondes, c'est-à-dire l'inverse exact de ce que
>    > cette révision apporte. Le partiel n'est **condamné** que par une réponse qui prouve
>    > qu'il est inutilisable : **416** (plage impossible), un **valideur** `ETag` /
>    > `Last-Modified` différent de celui mémorisé, ou une taille partielle **supérieure**
>    > à la taille annoncée. Toute autre réponse en échec (5xx, 429, 408, 4xx autres que
>    > 416) est une **indisponibilité** : le partiel est **conservé**, la tentative échoue
>    > sur la cause existante (§3.4), et la suivante reprendra où celle-ci s'est arrêtée.
>    > L'expiration à 7 jours du point 3 reste le filet : un partiel jamais réutilisable
>    > finit par disparaître de lui-même. Détail : Annexe D 186.
> 3. **Un partiel n'est pas un actif : dans le doute, on le jette.** Il est supprimé et la
>    tentative repart entière si l'un de ces trois points tombe — plus de **7 jours**,
>    `ETag`/`Last-Modified` différent de celui mémorisé avec lui, ou taille partielle
>    **supérieure** à la taille annoncée par le serveur.
> 4. **Un partiel corrompu se solde en `InvalidArchive`** — échec contrôlé existant — et le
>    partiel est supprimé : la tentative suivante repart de zéro. La table
>    `ModelIntegrity.ReferenceHashes` étant **vide** (point 4 d'AST-09b), l'extraction est la
>    seule barrière ; c'est dit, ce n'est pas caché.
> 5. **Aucune borne existante n'est relâchée** : taille téléchargée, taille extraite, nombre
>    d'entrées, échéance liée de 30 minutes, inactivité de 60 secondes (AST-09a). La reprise
>    **ajoute** un chemin, elle n'en assouplit aucun — et la taille déjà présente dans le
>    partiel compte dans le plafond de taille téléchargée, sans quoi la reprise deviendrait
>    la façon de le contourner.
> 6. **Le reste du contrat transactionnel est littéralement inchangé** : l'archive complétée
>    est déplacée dans le staging de la tentative, validée là, puis basculée par pointeur.
>    Un correctif qui recrée la panne qu'un correctif précédent a fermée est le scénario le
>    plus coûteux du dépôt, et il est déjà arrivé (Annexe D 184, la résolution qui aurait élu
>    un `staging-*`).
>
> Détail : Annexe D 185.

> **Révision (plan 31, 13/09/2026) — qui affiche le téléchargement.** Le paragraphe d'ouverture ci-dessus fait de `ModelDownloadWindow` l'écran du **premier lancement** ; ce n'est plus vrai depuis le §17. Au premier lancement, c'est le **parcours** (`OnboardingWindow`) qui pilote le téléchargement et en montre l'avancement, sur son écran d'attente **conditionnel** (§17.4). `ModelDownloadWindow` garde les **deux autres** cas, littéralement inchangés : modèle absent ou corrompu alors que le parcours est terminé (cas 2), et retéléchargement depuis les paramètres (cas 3, §9.3). **Les deux chemins ne se fondent pas** (§17.8) : le second est une réparation, il doit rester court et sans cérémonie.

### 3.5 Validation du modèle au démarrage

Avant de tenter le chargement, l'application vérifie la présence des fichiers requis. **Les noms ne doivent pas être codés en dur** : l'implémentation énumère le dossier et fait correspondre par motif. Cette règle s'applique aussi au **nom du dossier** du modèle (voir l'ajout v1.2 plus bas).

```csharp
public sealed record ModelPaths(
    string Encoder, string Decoder, string Joiner, string Tokens);

static ModelPaths? ResolveModelPaths(string modelDir)
{
    if (!Directory.Exists(modelDir)) return null;

    string? Find(string pattern) => Directory
        .EnumerateFiles(modelDir, pattern, SearchOption.TopDirectoryOnly)
        .OrderBy(f => f.Length)   // privilégie le nom le plus court
        .FirstOrDefault();

    var encoder = Find("*encoder*.onnx");
    var decoder = Find("*decoder*.onnx");
    var joiner  = Find("*joiner*.onnx");
    var tokens  = Find("tokens.txt") ?? Find("*token*.txt");

    if (encoder is null || decoder is null || joiner is null || tokens is null)
        return null;

    return new ModelPaths(encoder, decoder, joiner, tokens);
}
```

Si `ResolveModelPaths` renvoie `null`, l'application affiche un message nommant **précisément** le ou les fichiers manquants, et propose le téléchargeur de secours.

> **Correction v1.1** : la v1.0 omettait la validation de `tokens.txt`, ce qui produisait un échec de chargement avec un message d'erreur natif incompréhensible.
>
> **Ajout v1.2 — résolution du dossier lui-même.** L'archive officielle se décompresse en `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8\` (vérifié sur le dépôt k2-fsa), alors que §3.2 nomme le dossier cible `parakeet-tdt-0.6b-v3-int8\`. Pour qu'une copie non renommée fonctionne, la résolution procède ainsi : essayer d'abord `models\parakeet-tdt-0.6b-v3-int8`, puis, en cas d'échec, énumérer les sous-dossiers de `models\` et retenir le premier pour lequel `ResolveModelPaths` réussit. Le sous-dossier `test_wavs` livré dans l'archive est ignoré par la résolution ; il peut être supprimé pour alléger l'installation.
>
> **Révision (audit Astra, 11/09/2026 — constat AST-09b).** La résolution commence désormais par **l'ensemble actif** (§3.4, point 5) : `current.txt`, puis `previous.txt` si le premier ne valide pas, puis la racine elle-même (installation héritée). Un pointeur n'est lu que s'il nomme un dossier simple existant — aucun séparateur, aucun `..` — sinon il est ignoré. Et le balayage des sous-dossiers **saute les noms réservés** `set-*` et `staging-*` : sans cela une tentative interrompue dont l'archive pose ses fichiers à plat aurait été élue comme modèle, c'est-à-dire qu'un téléchargement à moitié fini aurait remplacé un modèle qui marchait.
>
> **Révision (06/12/2026) — l'écran dit quoi faire, le journal nomme les fichiers.** Le message
> « nommant précisément le ou les fichiers manquants » datait de l'installation manuelle : il
> renvoyait à `BUILD.md` et citait un dossier qui n'est plus celui du modèle (§3.2). Un
> utilisateur ne peut rien faire d'une liste de fichiers, et la phrase restait en français sous
> une interface anglaise (§18). Désormais le **journal** garde la liste des fichiers manquants et
> le renvoi à `BUILD.md`, en français (§18.2). L'**écran** lit une phrase du catalogue qui
> désigne le bouton de réparation : « Modèle de transcription absent ou incomplet —
> retéléchargez-le dans Paramètres → Avancé. » Détail : Annexe D 207.

### 3.6 Note d'architecture importante

Parakeet v3 est un modèle **non-streaming** (`OfflineRecognizer` dans la terminologie sherpa-onnx). Il n'existe pas de variante streaming native utilisable ici.

Le comportement « temps réel » est obtenu par **pseudo-streaming** : on redécode périodiquement l'intégralité du buffer audio courant. Le modèle étant très rapide, cette approche est viable. La section §5.5 décrit la stratégie précise, y compris le garde-fou contre l'explosion du coût de décodage sur les segments longs.

---

## 4. Architecture logicielle

### 4.1 Arborescence du projet

Le dépôt est un monorepo qui sépare chaque surface livrable à sa racine. La
présente spécification reste celle de l'application Windows ; les versions iOS
et web possèdent leurs propres dossiers et ne partagent aucun fichier de build
avec elle tant qu'un contrat commun n'a pas été défini.

```
SpeachToText/
├── windows/                  // application Windows VoxLocal, tests et documentation
├── ios/                      // application iOS — squelette, pile à définir
├── landing-page/             // site public — squelette, pile à définir
└── harness/                  // outillage transversal, campagne Windows actuelle
```

Le contenu de `windows/` est organisé ainsi :

```
windows/
├── VoxLocal.csproj
├── app.manifest
├── App.xaml / App.xaml.cs
├── Core/
│   ├── AudioCapture.cs          // WASAPI, rééchantillonnage 16 kHz mono
│   ├── AudioDeviceManager.cs    // énumération, hotplug, suivi du défaut
│   ├── SpeechEngine.cs          // sherpa-onnx : VAD + OfflineRecognizer
│   ├── TranscriptionSession.cs  // orchestration, machine à états
│   ├── SessionContext.cs        // l'état d'UNE dictée, capturé par ses workers (§5.6.1)
│   ├── TextInjector.cs          // presse-papiers + SendInput
│   ├── HotkeyManager.cs         // RegisterHotKey + boucle de messages
│   ├── EscapeHook.cs            // WH_KEYBOARD_LL temporaire
│   ├── CtrlTap.cs               // double-appui sur Ctrl : la décision, PURE (§7.17.1)
│   ├── CtrlTapHook.cs           // WH_KEYBOARD_LL permanent, ne consomme rien (§7.17.1)
│   ├── PowerMonitor.cs          // reprise après veille
│   ├── FocusProbe.cs            // UIA : y a-t-il un champ de saisie ? (§7.9.2)
│   ├── SelectionCapture.cs      // Ctrl+C simulé + sentinelle de séquence (§7.13.3)
│   ├── OnboardingFlow.cs        // navigation du parcours + StartupRoute, PURES (§17.3, §17.8)
│   ├── OnboardingWelcome.cs     // écran ① : langue, puis départ du téléchargement (§17.4)
│   ├── MicCheck.cs              // écran ② : le verdict du micro, fonction PURE (§17.4)
│   ├── OnboardingMicDevice.cs   // écran ② : le port du micro + son adaptateur (§17.10)
│   ├── OnboardingMic.cs         // écran ② : anneau de mesures qui alimente MicCheck (§17.4)
│   ├── OnboardingHotkey.cs      // écran ③ : capuchons + remplacement du raccourci (§17.4)
│   ├── OnboardingDownload.cs    // écran ⟳ conditionnel et sa panne réseau (§17.4, §17.5)
│   ├── OnboardingTrial.cs       // écran ④ : essai par ÉCOUTE de session, pas d'injection (§17.9)
│   ├── OnboardingDictation.cs   // écran ④ : la BASCULE d'essai — sans cible ni presse-papiers (§17.10)
│   ├── OnboardingAi.cs          // écran ⑤ : cartes de prestataires + saisie de la clé (§17.4)
│   ├── OnboardingGestures.cs    // écran ⑥ : les lignes de gestes, PURE (§17.4)
│   ├── OnboardingFinish.cs      // écran ⑦ : completed sous PersistResult (§17.4, §9.7)
│   └── AppState.cs              // enum d'états + événements
├── Models/
│   ├── Settings.cs
│   ├── AudioDeviceInfo.cs
│   ├── HistoryEntry.cs
│   └── FavoriteEntry.cs         // un message épinglé (§7.17.2)
├── Resources/                   // les chaînes VISIBLES de l'interface, deux cultures (§18)
│   ├── Strings.resx             // culture NEUTRE = français : le repli de toute clé (§18.1)
│   ├── Strings.en.resx          // anglais (§18.1)
│   ├── Loc.cs                   // Loc.T / Loc.F : l'accès statique côté C# (§18.3)
│   ├── TExtension.cs            // extension de balisage {loc:T Cle} pour le XAML (§18.3)
│   └── LocalizationCatalog.cs   // parité des deux cultures, fonctions PURES (§18.5)
├── Services/
│   ├── SettingsService.cs       // persistance JSON atomique
│   ├── HistoryService.cs
│   ├── FavoritesService.cs      // favorites.json + classement/recherche PURS (§7.17.2)
│   ├── AiProvider.cs            // contrat IAiProvider + capacités (§7.18.1)
│   ├── AnthropicApiProvider.cs  // prestataire de référence, SDK Anthropic (§7.18.3)
│   ├── OpenAiCompatProvider.cs  // chat/completions, HttpClient nu (§7.18.4)
│   ├── SpeechService.cs         // réponse lue à voix haute, /audio/speech (§7.20)
│   ├── ModelDownloader.cs       // secours uniquement ; installation transactionnelle (§3.4)
│   │                            //   + ModelPartialCache : reprise Range, models/.partial/ (§3.4)
│   ├── Persistence.cs           // résultat d'écriture + magasin injectable (§9.7, §10.1)
│   ├── UpdateFeed.cs            // flux injecté + état de vérification observable (§12.5)
│   ├── UpdateFeedConfiguration.cs // adresse du flux résolue AU BUILD, fonctions pures (§12.5)
│   └── Logger.cs
├── UI/
│   ├── BadgeWindow.xaml
│   ├── NoteBubbleWindow.xaml    // bulle de note glissable (§7.9.3)
│   ├── NoteBubbleWindow.Actions.cs  // partial : barre d'actions (§7.14.5)
│   ├── NoteBubbleWindow.Edit.cs     // partial : édition directe (§7.9.3)
│   ├── NoteBubbleWindow.Reveal.cs   // partial : actions au survol (§7.9.7)
│   ├── NoteBubbleManager.cs     // empilement, plafond, reflux (§7.9.6)
│   ├── FavoritesWindow.xaml     // le plateau : plein écran, Acrylic + scrim (§7.17.3)
│   ├── FavoriteAccent.cs        // teinte d'une carte, hachage STABLE (§7.17.3)
│   ├── SettingsWindow.xaml
│   ├── SettingsWindow.Ai.cs         // partial : retouche/puissance/correction IA (§7.13, §7.15, §7.16)
│   ├── SettingsWindow.Actions.cs    // partial : actions dictées (§7.14, §9.9)
│   ├── OnboardingWindow.xaml        // parcours de premier lancement : UNE fenêtre (§17.1)
│   ├── OnboardingWindow.xaml.cs     // les sept écrans + les trois pannes, une page à la fois (§17)
│   ├── AttachmentPreview.cs            // états de la pièce jointe image (§7.13.9)
│   ├── ProviderBrand.cs                // marque du prestataire, fonction PURE (§7.18.11)
│   ├── Glass/                   // langage visuel Liquid Glass (§7.10)
│   │   ├── Theme.xaml           // styles des contrôles (fills, pas de matériau)
│   │   ├── GlassTheme.cs        // jetons de couleur, clair/sombre
│   │   ├── GlassEnvironment.cs  // capacités + accessibilité + réglage utilisateur
│   │   ├── GlassSurface.cs      // LE matériau : givre, réfraction, brillance
│   │   ├── BackdropSampler.cs   // capture/flou/saturation du fond (§7.10.8)
│   │   ├── WindowBackdrop.cs    // backdrop DWM des fenêtres classiques (§7.10.7)
│   │   ├── AuraLayer.cs         // aura d'énergie, halo derrière le verre (§7.11)
│   │   ├── ConicWheel.cs        // dégradé conique en bitmap — WPF n'en a pas (§7.11.4)
│   │   ├── SquircleBorder.cs    // conteneur à coins continus
│   │   ├── Squircle.cs          // géométrie superellipse + ondulation (§7.10.9)
│   │   ├── SpringEase.cs        // oscillateur amorti
│   │   ├── DragLift.cs          // prise en main d'une fenêtre flottante (§7.10.13)
│   │   └── PressEffect.cs       // retour d'appui + lueur au contact
│   └── Controls/
│       ├── HotkeyRecorder.cs
│       ├── LevelMeter.cs
│       └── MicWaveform.cs        // onde multibarre de l'écran ② du parcours (§17.10)
├── Native/
│   ├── Win32.cs                 // P/Invoke centralisés
│   └── MonitorInfo.cs           // EnumDisplayMonitors (§7.5)
└── installer/
    ├── VoxLocal.iss             // script Inno Setup
    └── payload/
        └── models/              // modèle décompressé, préparé manuellement
```

> **Correction v1.8 (audit du 29/07/2026, O4) — les deux plus gros code-behind
> découpés en `partial class` par région.** `SettingsWindow.xaml.cs` (1806 l.,
> 16 dépendances de constructeur) et `NoteBubbleWindow.xaml.cs` (1550 l.) étaient
> déjà régionalisés en bandeaux `// ─── … ───` suivant les onglets et les
> fonctionnalités ; la longueur seule n'était pas le défaut, le coût réel était
> la revue — retrouver la dérogation `SetWindowActivatable` (§7.9.3) au milieu de
> 1300 lignes. Chaque bandeau a été **déplacé, jamais réécrit**, vers un fichier
> `partial class` frère : les commentaires d'Annexe D voyagent avec le code et le
> comportement est byte-identique. `SettingsWindow.Ai.cs` (retouche §7.13,
> puissance §7.16, correction auto §7.15, clé/légende §9.8) et
> `SettingsWindow.Actions.cs` (actions dictées §7.14/§9.9), le principal retombant
> à 970 l. ; `NoteBubbleWindow.Actions.cs` (barre d'actions §7.14.5),
> `.Edit.cs` (édition directe §7.9.3) et `.Reveal.cs` (actions révélées au survol
> §7.9.7), le principal retombant à 848 l. **Interdits tenus** : constructeurs +
> `InitializeComponent` + le seul `OnSourceInitialized` posant `WS_EX_NOACTIVATE`
> restent au fichier principal ; `_initializing` reste initialisé avant
> `InitializeComponent` ; rien qui touche `WS_EX_NOACTIVATE`/`Focusable` ne bouge,
> et `SetWindowActivatable` — bien que déplacée vers `.Edit.cs`, la région §7.9.3
> qu'elle habite — **reste `private`** (l'interdit vise la visibilité, pas
> l'emplacement). Journal : Annexe D 151.

> **Correction (plan 27, 28/08/2026) — trois fichiers pour le prestataire d'IA
> enfichable.** Les trois chemins de texte de l'IA (§7.12, §7.13, §7.15) passaient tous
> par `Services/AiRewriteService.cs`, seul et directement câblé sur le SDK Anthropic. Le
> transport se sépare du reste en trois fichiers frères : `Services/AiProvider.cs` (le
> contrat `IAiProvider` et sa table de capacités `AiProviderCapabilities`),
> `Services/AnthropicApiProvider.cs` (l'existant **déplacé, pas réécrit** — prestataire
> de référence et défaut) et `Services/OpenAiCompatProvider.cs` (`chat/completions` en
> `HttpClient` nu, aucune dépendance NuGet nouvelle). `AiRewriteService` reste la
> **façade** — signatures publiques inchangées — et garde les prompts, les schémas et les
> fonctions pures, communs à tous les prestataires. Détail : §7.18. Annexe D 162.

> **Révision (plan 31, 13/09/2026) — `Resources/`, le parcours, et la convention du
> `CLAUDE.md` amendée.** Le plan 31 ajoute trois choses à l'arborescence, et rien d'autre
> ne bouge. (1) Un dossier de premier niveau **`Resources/`** : les chaînes **visibles**
> de l'interface, en deux cultures (§18.1), plus les trois briques qui les servent —
> `Loc.T`/`Loc.F` côté C#, `{loc:T Cle}` côté XAML, et le catalogue **pur** sur lequel
> reposent les tests-gardes du §18.5. (2) Le parcours de premier lancement : **une seule**
> fenêtre, `UI/OnboardingWindow.xaml` et son code-behind (§17.1 — sept fenêtres, ce serait
> sept fois le risque de focus du §7.17.6), et **dix** fichiers de `Core/` qui portent la
> décision de chaque écran sous forme de fonction pure, testable sans micro, sans réseau
> et sans fenêtre (§17.3). (3) `ModelPartialCache`, dans `ModelDownloader.cs` : la reprise
> `Range` et son partiel logé **hors des stagings** (§3.4). La convention « tout en
> français » du `CLAUDE.md` est amendée du même geste — elle reste vraie partout **sauf
> pour les chaînes visibles de l'interface**, qui vivent désormais dans `Resources/` ;
> journaux, commentaires, commits et noms de tests restent en français, et les traduire
> serait une régression (§18.2). Aucun changement de comportement : cette révision met la
> documentation au niveau du code déjà écrit. Journal : Annexe D 185.

### 4.2 Flux de données

```
[Raccourci global]  ──debounce 250 ms──┐
                                       ▼
[AudioDeviceManager] ──sélection──▶ [AudioCapture]
                                       │  WASAPI shared → 16 kHz mono float32
                                       ▼  (blocs de 32 ms)
                              [Anneau circulaire 60 s]
                                       │
                    ┌──────────────────┴──────────────────┐
                    ▼                                     ▼
            [Silero VAD]                          [Timer partiels]
          détecte fin de segment                        │
                    │                                    ▼
                    │                          [Recognizer PARTIEL]
                    │                            1-2 threads
                    │                            → texte gris → Badge
                    ▼
        [Accumulateur de segments]  ◀── concatène si multi-segments
                    │
                    ▼
          [Recognizer FINAL]  N threads
                    │
                    ▼
            [TextInjector]  presse-papiers + Ctrl+V
                    │
                    ▼
            [HistoryService]
```

### 4.3 Machine à états

```csharp
public enum AppState
{
    Loading,     // chargement du modèle au démarrage
    Idle,        // au repos, micro fermé
    Listening,   // capture active, VAD n'a pas encore détecté de parole
    Speaking,    // parole détectée, décodages partiels en cours
    Processing,  // décodage final en cours
    Injecting,   // insertion du texte
    Error        // erreur affichée 3 s puis retour à Idle
}
```

**Transitions autorisées :**

| Depuis | Vers | Déclencheur |
|---|---|---|
| `Loading` | `Idle` | Modèle chargé avec succès |
| `Loading` | `Error` | Modèle absent ou invalide |
| `Idle` | `Listening` | Appui sur le raccourci (après debounce) |
| `Listening` | `Speaking` | VAD détecte le début de parole |
| `Listening` | `Idle` | Raccourci (annulation), `Échap`, ou timeout §4.4 |
| `Speaking` | `Speaking` | Fin de segment VAD — silence ≥ `SilenceDurationMs` **ou** segment atteignant `MaxSpeechDuration` — avec poursuite de session (§5.6) |
| `Speaking` | `Processing` | Raccourci, silence continu ≥ `AutoStopSilenceMs` (si l'arrêt automatique est activé), ou `MaxSessionDuration` |
| `Speaking` | `Idle` | `Échap` (annulation, audio jeté) |
| `Processing` | `Injecting` | Décodage final terminé, texte non vide |
| `Processing` | `Idle` | Décodage final terminé, texte vide |
| `Injecting` | `Idle` | Injection terminée |
| `*` | `Error` | Exception non gérée dans le pipeline |
| `Error` | `Idle` | Après 3 secondes |

Toute transition lève un événement `StateChanged` consommé par `BadgeWindow` et par l'icône de notification. Les transitions doivent être sérialisées sur un seul thread (utiliser un `SynchronizationContext` ou un verrou) pour éviter les états incohérents.

### 4.4 Hiérarchie des limites de durée

> **Correction v1.1** : la v1.0 comportait trois valeurs de timeout sans hiérarchie explicite, ce qui rendait leur interaction ambiguë.
>
> **Correction v1.2 — silence à deux niveaux.** La v1.1 faisait du silence de `SilenceDurationMs` (400 ms) la fin de la dictée, ce qui contredisait le critère d'acceptation 20 (une dictée de 45 s en une seule injection) et coupait la dictée à la moindre pause de réflexion. Désormais un silence de `SilenceDurationMs` **clôt un segment** — décodé et accumulé, la session continue (§5.6) — et seul un silence prolongé de `AutoStopSilenceMs` **termine la session**. C'est le comportement « mains libres » de Superwhisper. L'arrêt par raccourci reste disponible à tout moment et est immédiat.

Cinq limites distinctes :

| Limite | Valeur | Portée | Comportement au dépassement |
|---|---|---|---|
| `SilenceDurationMs` | 400 ms (configurable 200–1500) | Pause pendant la parole (= `MinSilenceDuration` du VAD) | Segment clos, décodé et accumulé, **la session continue** (§5.6) |
| `AutoStopSilenceMs` | 2 000 ms (configurable 1000–5000, désactivable) | Silence continu depuis la dernière parole, état `Speaking` | Fin de session : décodage final, injection du texte accumulé |
| `InitialSilenceTimeoutMs` | 15 000 ms | État `Listening` uniquement — silence avant la première parole | Retour à `Idle`, badge « Aucune parole détectée » |
| `MaxSpeechDuration` | 30 s | Un segment VAD continu | Segment clos, **la session continue** (§5.6) |
| `MaxSessionDuration` | 55 s | Session complète, tous segments confondus | Arrêt forcé, transcription de ce qui existe, badge « Dictée trop longue » |

`MaxSessionDuration` est volontairement inférieur à la capacité de l'anneau (60 s, §5.3) pour garantir qu'aucun échantillon n'est écrasé avant décodage.

Contraintes de cohérence : `AutoStopSilenceMs` doit rester strictement supérieur à `SilenceDurationMs` (l'UI l'impose). Si l'arrêt automatique est désactivé, seuls le raccourci, `Échap` et `MaxSessionDuration` terminent la session.

> **Révision lot 29 — dictée continue (§7.19).** Une session démarrée en mode continu change la lecture de trois lignes du tableau, pour la seule durée de ce mode : `InitialSilenceTimeoutMs` est **sans objet** (la veille attend la parole indéfiniment) ; l'arrêt automatique est **forcé** même si `AutoStopEnabled` est décoché — il est la frontière de phrase, par le mécanisme `forceAutoStop` du lot 14 ; `MaxSessionDuration` se compte **depuis la première parole** de la phrase, non depuis le début de la session, et son échéance LIVRE puis RELANCE au lieu d'arrêter. La garantie « aucun échantillon écrasé avant décodage » tient par le rognage de veille (§7.19.5) : tant qu'aucune parole n'est vue, seule la queue de 1,5 s d'audio est conservée. Aucun état nouveau au §4.3 : la veille EST `Listening`, relancé en cycle (§7.19.3).

---

## 5. Pipeline audio et transcription

### 5.1 Gestion des périphériques audio

> **Ajout v1.1** : cette section n'existait pas en v1.0, qui se contentait de mentionner une liste déroulante.

#### 5.1.1 Modèle de données

```csharp
public sealed record AudioDeviceInfo(
    string  Id,            // MMDevice.ID — identifiant WASAPI
    string  FriendlyName,  // « Microphone (Realtek Audio) »
    bool    IsDefault,
    bool    IsAvailable);
```

#### 5.1.2 Énumération

Via `MMDeviceEnumerator` de NAudio, filtré sur `DataFlow.Capture` et `DeviceState.Active`.

La liste présentée à l'utilisateur comporte **toujours** une première entrée « Périphérique par défaut de Windows » (valeur `deviceId = null`), suivie des périphériques nommés.

#### 5.1.3 Persistance résiliente

**Les identifiants WASAPI ne sont pas stables** — ils peuvent changer après une mise à jour de pilote ou un changement de port USB. La configuration stocke donc **deux** champs :

```json
"audio": {
  "deviceId": "{0.0.1.00000000}.{a1b2c3d4-...}",
  "deviceName": "Microphone (Blue Yeti)",
  "silenceDurationMs": 400
}
```

Résolution au démarrage, dans cet ordre :

1. `deviceId` est `null` → utiliser le périphérique par défaut Windows, activer le suivi (§5.1.4)
2. `deviceId` résout vers un périphérique actif → l'utiliser
3. `deviceId` ne résout pas, mais `deviceName` correspond exactement à un périphérique actif → l'utiliser et **mettre à jour `deviceId`** dans les paramètres
4. Aucune correspondance → basculer sur le défaut, notifier l'utilisateur (« Micro *nom* introuvable, utilisation du périphérique par défaut »), **ne pas écraser** la configuration sauvegardée

Le point 4 est important : si l'utilisateur rebranche son micro plus tard, la configuration doit encore le désigner.

#### 5.1.4 Suivi du périphérique par défaut

Quand `deviceId` est `null`, l'application suit les changements de périphérique par défaut de Windows. Implémenté via `IMMNotificationClient` (exposé par NAudio sous `MMDeviceEnumerator.RegisterEndpointNotificationCallback`) :

- `OnDefaultDeviceChanged` avec `DataFlow.Capture` et `Role.Console` → recréer la capture

> **Correction v1.2** : la v1.1 filtrait sur `Role.Communications`. Or le « périphérique d'entrée par défaut » que l'utilisateur choisit dans les Paramètres son de Windows correspond au rôle `Console`/`Multimedia` ; `Communications` est un réglage distinct (« périphérique de communication par défaut ») qui peut désigner un autre micro. La résolution du périphérique par défaut utilise le même rôle : `GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console)`. Filtrer sur un seul rôle sert aussi de déduplication : Windows notifie une fois par rôle lors d'un changement global.

Si `deviceId` est explicite, aucun suivi n'est effectué : le choix de l'utilisateur prime.

#### 5.1.5 Branchement et débranchement à chaud

`IMMNotificationClient` notifie également `OnDeviceAdded`, `OnDeviceRemoved` et `OnDeviceStateChanged`. Comportement requis :

| Événement | État `Idle` | États `Listening` / `Speaking` |
|---|---|---|
| Périphérique ajouté | Rafraîchir la liste dans les paramètres si ouverts | Rafraîchir la liste, ne pas interrompre |
| Périphérique actif retiré | Basculer sur le défaut, notifier | **Arrêter proprement**, transcrire l'audio déjà capturé, notifier |
| Périphérique inactif retiré | Rafraîchir la liste | Rafraîchir la liste |

Les callbacks `IMMNotificationClient` arrivent sur un thread COM arbitraire. **Toute action sur l'UI doit être marshalée** via `Dispatcher.BeginInvoke`.

#### 5.1.6 Changement de périphérique par l'utilisateur

Depuis la fenêtre de paramètres, à chaud :

- En état `Idle` : la nouvelle sélection est appliquée immédiatement et persistée
- En états `Listening` / `Speaking` : la liste déroulante est **désactivée** avec l'info-bulle « Terminez la dictée en cours pour changer de micro »

Changer de périphérique ne nécessite jamais de redémarrer l'application.

#### 5.1.7 Test du micro

Bouton « Tester » dans les paramètres : ouvre une capture temporaire sur le périphérique sélectionné pendant 5 secondes et affiche un vumètre. N'utilise ni le VAD ni le reconnaisseur. S'arrête automatiquement, ou à la fermeture de la fenêtre, ou si une dictée est déclenchée.

#### 5.1.8 Reprise après veille

> **Ajout v1.1** : cas non couvert en v1.0.

À la sortie de veille prolongée, les périphériques WASAPI sont fréquemment invalidés. Sans traitement, la première dictée après réveil échoue silencieusement.

`PowerMonitor` écoute la reprise du système. À la réception de `PBT_APMRESUMEAUTOMATIC` ou `PBT_APMRESUMESUSPEND` : attendre 2 secondes (le temps que les pilotes se réinitialisent), puis réénumérer les périphériques et recréer la capture si nécessaire.

> **Correction v1.2** : la v1.1 proposait d'écouter `WM_POWERBROADCAST` « sur la fenêtre message-only ». C'était inopérant : une fenêtre `HWND_MESSAGE` **ne reçoit pas les messages diffusés** (broadcasts), et `WM_POWERBROADCAST` en est un. La reprise après veille aurait silencieusement cessé de fonctionner.

Implémentation retenue, toujours sans WinForms ni `SystemEvents` :

1. Au démarrage, appeler `RegisterSuspendResumeNotification(hwnd, DEVICE_NOTIFY_WINDOW_HANDLE)` sur la fenêtre message-only. Cet enregistrement force la **livraison ciblée** de `WM_POWERBROADCAST` (`PBT_APMSUSPEND`, `PBT_APMRESUMEAUTOMATIC`, `PBT_APMRESUMESUSPEND`) au handle fourni, y compris pour une fenêtre message-only.
2. `UnregisterSuspendResumeNotification` à la sortie de l'application.
3. Si l'enregistrement échoue (retour `NULL`, journaliser l'erreur), repli : traiter `WM_POWERBROADCAST` sur le HWND de `BadgeWindow`, fenêtre top-level qui reçoit les broadcasts même masquée.

> **Correction v1.3 (audit du 29/07/2026, constat C4)** : la v1.2 n'a traité que la *reprise*. La **suspension** était ignorée — alors que `RegisterSuspendResumeNotification` livre déjà `PBT_APMSUSPEND` sur le même canal, et que le point 1 ci-dessus le nomme.

Deux défauts en découlaient, mesurés sur pièces :

- **Une dictée en cours ne peut plus expirer.** Tous les délais de session dérivent du compteur d'échantillons (`_sessionSamples * 1000 / SampleRate`) — or l'audio cesse de couler en veille. Ni l'arrêt sur silence de 2 s (§5.6), ni le plafond de 55 s ne se déclenchent : le badge reste à l'écran et le hook Échap posé **pendant toute la durée de la veille**.
- **Le fragment d'avant-veille est injecté au réveil.** Le handler de reprise appelait `RequestStop()`, qui décode et injecte, dans la fenêtre au premier plan *à cet instant* — pas nécessairement la cible mémorisée au déclenchement (§8.6). Le commentaire du code affirmait pourtant que « la capture d'avant-veille est invalidée » : une intention que `RequestStop` ne réalisait pas.

Deux points s'ajoutent donc à l'implémentation :

4. À la réception de `PBT_APMSUSPEND`, si une session est active : **`Cancel()`, jamais `RequestStop()`**. L'audio et l'accumulateur sont jetés, rien n'est décodé ni injecté (§5.6-5). C'est le seul comportement compatible avec la promesse d'injection : on ne colle pas un texte dont la dictée a été interrompue il y a peut-être des heures, dans une fenêtre que l'utilisateur n'a pas choisie. La perte est assumée et bornée — la veille interrompt de toute façon la dictée.
5. Le handler de reprise est une lambda `async void` : sans `try/catch`, une exception y est **non rattrapable** et termine le processus (elle est de surcroît invisible à un `grep async void`). Il en porte un, journalisant.

### 5.2 Capture audio

```csharp
var capture = new WasapiCapture(device)
{
    ShareMode = AudioClientShareMode.Shared
};
```

**Le mode partagé est impératif** : le mode exclusif prendrait le contrôle du périphérique et couperait le son des autres applications.

Le format natif du périphérique est presque toujours 44,1 kHz ou 48 kHz stéréo. Traitement requis :

1. **Conversion en mono par moyenne des canaux** — ne jamais prendre le seul canal gauche, ce qui perdrait la moitié du signal sur un micro stéréo
2. **Rééchantillonnage en 16 000 Hz** via `MediaFoundationResampler` (qualité 60) ou `WdlResamplingSampleProvider`
3. **Conversion en `float[]`** normalisé dans l'intervalle `[-1.0, 1.0]`
4. **Contrôle automatique de gain** — ajout v1.2 (test terrain) : le micro-réseau du portable de test sortait un signal à 1-3 % de l'amplitude utile (RMS ≈ 0,01) ; le VAD ratait la parole et le modèle recevait un chuchotement halluciné en anglais. Gain par bloc suivant l'enveloppe de crête : cible 0,4 de crête, borné à ×15, montée progressive (~0,4 s), descente rapide, gelé sous le plancher de bruit (0,006) pour ne pas amplifier le silence, écrêtage doux à ±1. Le gain persiste entre les sessions. Le RMS affiché (vumètre, journaux) est mesuré **après** le gain.

Le buffer de capture est dimensionné à **32 ms** pour garantir une granularité fine côté VAD.

### 5.3 Anneau circulaire

Buffer circulaire de `float`, capacité **60 secondes** à 16 kHz = 960 000 échantillons (3,84 Mo).

Accès protégé par un `lock` : le thread de capture WASAPI écrit, les threads de décodage lisent. Les lectures se font par copie vers un tableau local avant décodage, jamais par référence directe sur l'anneau.

`MaxSessionDuration` (55 s) garantit qu'aucun échantillon n'est écrasé avant d'avoir été décodé.

### 5.4 Détection d'activité vocale

```csharp
var vadConfig = new VadModelConfig();
vadConfig.SileroVad.Model              = sileroVadPath;
vadConfig.SileroVad.Threshold          = 0.4f;   // 0,5 en v1.1 — voir note
vadConfig.SileroVad.MinSilenceDuration = settings.SilenceDurationMs / 1000.0f;
vadConfig.SileroVad.MinSpeechDuration  = 0.25f;
vadConfig.SileroVad.MaxSpeechDuration  = 30.0f;
vadConfig.SileroVad.WindowSize         = 512;
vadConfig.SampleRate                   = 16000;
vadConfig.NumThreads                   = 1;

var vad = new VoiceActivityDetector(vadConfig, bufferSizeInSeconds: 60.0f);
```

> **Correction v1.2 (test terrain)** : au seuil de 0,5, le micro-réseau d'un portable de test passait sous le seuil de détection et la parole était ignorée. Seuil abaissé à **0,4**. Le journal consigne le RMS maximal de chaque session pour diagnostiquer les niveaux faibles (< 0,01 : micro muet ou quasi muet ; parole normale : 0,02 à 0,3).

Le VAD est alimenté par blocs de **exactement 512 échantillons** (32 ms à 16 kHz), taille de fenêtre attendue par Silero. **Ne jamais lui passer des blocs de taille différente** : le comportement devient erratique.

Un accumulateur en amont garantit cette taille : les blocs WASAPI de 32 ms produisent 512 échantillons après rééchantillonnage, mais les arrondis peuvent créer des écarts de quelques échantillons. Bufferiser et découper strictement.

Consommation des segments (API C# sherpa-onnx) :

```csharp
vad.AcceptWaveform(chunk512);              // exactement 512 échantillons
bool speech = vad.IsSpeechDetected();      // pour la transition Listening → Speaking
while (!vad.IsEmpty())                     // segments clos disponibles
{
    SpeechSegment segment = vad.Front();   // segment.Samples : float[]
    vad.Pop();
    // → décodage final du segment + accumulation (§5.6)
}
```

À la fin de session (raccourci, arrêt automatique ou `MaxSessionDuration`), appeler `vad.Flush()` pour forcer la clôture du segment en cours, puis vider la file comme ci-dessus.

Rappel de la sémantique (§4.4) : `MinSilenceDuration` (= `SilenceDurationMs`) clôt un **segment** ; la fin de **session** obéit à `AutoStopSilenceMs`, mesurée depuis le dernier bloc où le VAD détectait de la parole.

### 5.5 Pseudo-streaming

C'est le cœur de l'expérience utilisateur. Deux boucles en parallèle, sur **deux instances distinctes** de `OfflineRecognizer`.

#### 5.5.1 Boucle A — décodages partiels (affichage seulement)

Timer déclenché toutes les `PartialIntervalMs` (défaut 400 ms) pendant l'état `Speaking`. À chaque tick :

1. Copier le contenu de l'anneau depuis le début du segment courant
2. Décoder via le reconnaisseur **partiel**
3. Envoyer le texte au badge, affiché en **gris atténué**

**Garde-fou de durée — obligatoire.** Le coût du décodage croît linéairement avec la longueur du buffer. Sans dégradation, la boucle partielle sature le CPU sur les longues dictées et retarde le décodage final.

| Durée de parole écoulée | Intervalle des partiels |
|---|---|
| 0 – 12 s | `PartialIntervalMs` (400 ms) |
| 12 – 25 s | 1 000 ms |
| > 25 s | Partiels désactivés |

Cette dégradation est **silencieuse** : aucun message à l'utilisateur.

**Non-réentrance.** Si un décodage partiel est encore en cours quand le timer se redéclenche, le tick est **ignoré** — jamais mis en file d'attente. Utiliser un `Interlocked.CompareExchange` sur un drapeau plutôt qu'un verrou bloquant.

**Priorité de thread.** Le thread des partiels tourne en `ThreadPriority.BelowNormal` pour ne jamais concurrencer le décodage final.

> **Correction v1.2 (audit du 29/07/2026, P3/P4) — l'allocation par tick est imposée par
> l'API en aval, la fragmentation se traite en fin de session, et rien de tout cela ne se
> fait sous verrou.** À l'étape 1, chaque tick copie le segment courant dans un
> `new float[length]` où `length` croît avec la parole (jusqu'à 480 000 floats ≈ 1,9 Mo à
> 30 s) ; passé ~1,3 s (85 Ko), chaque allocation part sur le **Large Object Heap**, non
> compacté par défaut — le motif classique de la fragmentation (P3). Le correctif « buffer
> réutilisé » d'abord envisagé est une **impasse** : `AcceptWaveform(sampleRate, float[])`
> de sherpa-onnx consomme le **tableau entier** (aucune surcharge avec longueur), donc un
> tampon réutilisé ou un `ArrayPool` ferait décoder des zéros de queue. L'allocation par
> tick **reste** donc ; trois corrections indépendantes l'entourent, sans toucher au
> décodage : (1) sortir l'allocation ET la copie de `_vadGate` — sous le verrou, ne lire que
> les bornes `start`/`end`, allouer et copier **dehors** (sûr : l'anneau `_sessionAudio`
> n'est écrit que vers l'avant, au-delà du `end` capturé) ; le verrou ne couvre plus une
> copie de 1,9 Mo qui, en retardant le callback WASAPI, pouvait provoquer un
> `DiscardOnBufferOverflow` — donc des mots perdus (P4) ; (2) le drain des segments clos
> sort de la boucle par bloc de 512, collectés dans la boucle et traités une fois après
> (`AcceptWaveform` reste **sérialisé**, §5.4 intouchable) ; (3) la fragmentation résiduelle
> du LOH est traitée **une seule fois** en fin de session (`FinalizeSession`, après
> l'`Array.Clear` du buffer audio) : `GCSettings.LargeObjectHeapCompactionMode = CompactOnce`
> puis `GC.Collect()` — traitement réaliste de la fragmentation, l'allocation par tick
> restant imposée par l'API. Détail : Annexe D 149.

#### 5.5.2 Boucle B — décodage final (source de vérité)

Déclenché par la fin de segment VAD ou par l'appui sur le raccourci. Décode le segment complet via le reconnaisseur **final**, sur un thread dédié en priorité normale. Ce résultat écrase le texte provisoire et devient le texte injecté.

Au démarrage du décodage final, la boucle partielle est **immédiatement arrêtée** pour libérer le CPU.

#### 5.5.3 Deux instances — justification et coût

Une instance sherpa-onnx n'est pas conçue pour des appels concurrents, et le décodage final ne doit jamais attendre qu'un partiel se termine.

**Coût mémoire** : deux instances Parakeet int8 résidentes représentent **1,1 à 1,4 Go**. C'est le compromis assumé pour la réactivité. Les cibles de §13.2 sont ajustées en conséquence.

> **Correction v1.1** : la v1.0 imposait deux instances tout en annonçant une empreinte inférieure à 800 Mo, ce qui était faux d'un facteur ~1,7.

**Option de repli** — si l'empreinte pose problème sur une machine à 8 Go de RAM, un paramètre `LowMemoryMode` (défaut désactivé) désactive les décodages partiels et n'instancie qu'un seul reconnaisseur. L'application reste pleinement fonctionnelle, sans l'affichage progressif.

### 5.6 Segments multiples dans une session

> **Ajout v1.1** : comportement non défini en v1.0.
>
> **Révision v1.2** : un segment se clôt désormais aussi sur une pause de `SilenceDurationMs` (§4.4), pas seulement sur `MaxSpeechDuration`. La session continue dans les deux cas.

Le VAD clôt un segment dans deux cas : pause de `SilenceDurationMs` (400 ms), ou parole continue atteignant `MaxSpeechDuration` (30 s). Dans les deux cas, la session **ne s'arrête pas**.

Comportement requis :

1. Chaque segment clos est décodé par le reconnaisseur **final** et son texte est ajouté à un **accumulateur de session**. Les décodages de segments clos sont **sérialisés** sur le thread du décodage final (file FIFO), jamais concurrents.
2. L'état reste `Speaking`, la capture continue
3. Le badge affiche le texte accumulé (blanc), suivi du provisoire du segment en cours (gris)
4. À la fin de la session (raccourci, arrêt automatique ou `MaxSessionDuration`), la file est drainée, le segment encore ouvert est clos via `vad.Flush()` et décodé, puis tous les textes sont **concaténés avec un espace** et injectés **en une seule fois**
5. `Échap` jette l'audio **et** l'accumulateur : rien n'est injecté

Sans ce mécanisme, une dictée longue produirait plusieurs collages distincts au milieu de la phrase de l'utilisateur.

Bénéfice de latence : les segments antérieurs étant décodés pendant que la session se poursuit, l'arrêt ne paie que le décodage du dernier segment.

> **Révision v1.2 (test terrain du 22/07/2026)** — deux défauts observés avec la concaténation pure :
> le modèle, décodant chaque segment isolément, ponctue chaque fragment comme une phrase
> (« Le nouveau. Repertoire. ») et perd les mots courts en début de segment (« dans » rogné
> par la latence de détection du VAD). Deux correctifs :
>
> 1. **Rembourrage des segments** : chaque segment décodé est extrait de l'audio de session
>    avec 250 ms en amont et 150 ms en aval de ses bornes VAD.
> 2. **Redécodage intégral en fin de session** : si la portion parlée fait au plus **20 s**,
>    l'audio complet (depuis 0,5 s avant la première parole) est redécodé **en une seule passe**
>    et ce texte remplace la concaténation — ponctuation cohérente, aucune frontière.
>    Au-delà de 20 s, la concaténation (rembourrée) est conservée pour tenir la latence.
>
> L'audio de session (≤ 56 s, ~3,6 Mo) reste exclusivement en mémoire et est effacé à chaque
> fin de session, conformément au §10.2.

> **Correction (plan 25, 27/08/2026) — la référence au reconnaisseur se lit désormais
> SOUS son verrou de décodage, pas avant.** La sérialisation FIFO du point 1 repose sur
> deux verrous (`_finalGate` pour le final, `_partialGate` pour la boucle des partiels
> du §5.5.1), auxquels l'invariant **§C1** (Annexe D 144) a ajouté une charge : le
> `Dispose` du moteur libère chaque instance native **sous** son verrou, pour qu'aucun
> décodage en vol ne travaille sur un objet natif détruit. Cet invariant restait
> franchissable : `DecodeFinal`/`DecodePartial` lisaient le champ
> `_finalRecognizer`/`_partialRecognizer` **avant** d'entrer dans leur `lock`. Or
> l'attente qui garantissait « plus aucun décodage en vol » est **bornée à ~2 s**
> (`TranscriptionSession.Dispose`, attente hors de tout verrou — l'y mettre sous verrou
> rendrait l'interblocage, `FinalizeSession` prenant `_finalGate` via `DecodeFinal`),
> alors qu'une fin de session peut légitimement durer plus : drain de la chaîne de
> décodage (jusqu'à 30 s de parole, §5.6) ou appel réseau de correction (§7.15). Passé
> ce délai — « libération forcée », le journal le dit — le moteur est disposé ; un
> décodage ayant capturé la référence sans avoir encore pris le verrou appelait
> `CreateStream()` sur un objet libéré : `AccessViolationException` **non rattrapable,
> sans une ligne de journal**, précisément le crash que §C1 voulait éliminer. Fenêtre
> étroite (quitter pendant `Processing` et malchance d'ordonnancement), conséquence
> maximale. La lecture du champ passe donc **sous** le verrou — `lock (_finalGate) { var
> r = _finalRecognizer; if (r is null) … }` — et `Dispose` mettant le champ à `null` sous
> ce même verrou, la course disparaît **par construction** plutôt que par une course de
> vitesse gagnée d'avance. Comportement observable inchangé : champ nul lu sous verrou ⇒
> `InvalidOperationException` « Moteur non chargé » côté final, `null` (donc aucun
> aperçu, §5.5.3) côté partiel. Voir Annexe D 159.

#### 5.6.1 Appartenance d'une session — identifiant immuable et worker qui s'attarde

> **Révision (audit Astra, 11/09/2026) — constats AST-01 et AST-05.** Jusqu'ici une
> session de dictée n'était identifiée par **rien**. `TranscriptionSession` est unique et
> `TryStart` réarme ses champs (`_segments`, `_stopRequested`, `_partialLoopStop`, la
> chaîne de décodage) ; l'appartenance d'un résultat ou d'un aperçu à une session se
> déduisait donc d'un booléen global — « une session est active » — et du seul fait
> d'être abonné à `SessionEnded`. Cela suffit tant que la fin d'une session et le
> démarrage de la suivante sont le même instant. Ils ne le sont pas : `SessionEnded` est
> publié **avant** la fin du `finally` qui remet `IsActive` à `false`, et un worker natif
> (aperçu du §5.5.1 comme décodage final du §5.5.2) peut revenir **après** que la session
> suivante a réarmé les drapeaux. Le `Join(500 ms)` du drain et l'attente de 30 s de la
> finalisation sont des **délais d'attente, pas des annulations** : passé le délai on
> cesse d'attendre, le worker, lui, continue (invariant §C1, Annexe D 144 et 159).
> Deux pannes réelles en découlent, et aucune n'est visible dans un journal :
> une demande MCP qui attend son tour reçoit le texte de la dictée **humaine** qui vient
> de finir (§7.14, `DictationBroker`) ; un décodage attardé de la session H ajoute ses
> segments ou son aperçu dans la session N. Le contrat ci-dessous les ferme.

**Contrat — appartenance.**

1. Toute session porte un **identifiant immuable**, réservé dans `TryStart` **avant**
   qu'un callback du démarrage puisse survenir (avant l'ouverture du micro, avant le
   premier worker). Il ne change jamais, n'est jamais réutilisé, et ne dépend d'aucun
   champ que `TryStart` réinitialise.
2. Cet identifiant est porté par le **résultat** de la session (`SessionResult`) et par
   tout événement d'aperçu. Un consommateur — courtier MCP, badge, bulle, dictée
   continue — ne retient un événement que si l'identifiant est **le sien** ; jamais sur
   « une session est active », jamais sur « je suis abonné ».
3. Une annulation postée en différé (`Dispatcher.BeginInvoke`) **vise un identifiant**.
   Une annulation de M qui s'exécute après le démarrage de N ne touche pas N.
4. La portée d'appartenance couvre **tous** les dénouements : succès, silence,
   `Échap`, expiration, erreur de démarrage, fermeture, et réarmement de dictée
   continue (§7.19). Se désabonner n'arrête pas un worker natif : ce sont deux
   garanties distinctes, et seule la première est instantanée.
5. Chaque session possède un **contexte** propriétaire de ses buffers audio, de ses
   segments, de son drapeau d'arrêt et de ses tâches. Les workers le **capturent au
   démarrage** et n'écrivent que dedans. Un buffer n'est ni réutilisé ni effacé pendant
   qu'un worker le copie : un identifiant empêche une *publication*, pas une *course
   mémoire* sur un tableau partagé.
6. Le nombre de workers reste **borné** malgré des démarrages et annulations rapides, et
   les références aux tâches sont conservées **jusqu'à leur fin** — une tâche dont on a
   perdu la référence est une tâche qu'on ne peut plus attendre.

**Contrat — dégradation quand un worker natif dépasse l'attente** (décision arrêtée
avant implémentation, AST-05). Trois issues étaient possibles ; celle retenue est la
seule qui ne mente ni à l'utilisateur ni au moteur natif :

- La session **reste en finalisation** tant que le worker n'est pas revenu. On ne
  déclare pas terminée une session dont un décodage tourne encore.
- Le **recognizer concerné refuse temporairement un nouveau travail** jusqu'au retour du
  worker. Une nouvelle dictée n'est pas silencieusement servie par un moteur occupé.
- Ni `Thread.Abort`, ni `Dispose` d'un recognizer en cours d'utilisation : l'invariant
  §C1 tient, et un délai d'attente n'annule toujours pas une opération native.
- Un texte **partiel** récupéré dans ce cas se déclare **partiel**. Il n'est jamais
  présenté comme « la dictée complète », et une erreur de segment ne devient jamais un
  succès (même règle qu'au §7.14.9 : ne jamais afficher une affirmation dont on n'a pas
  le signal).

*Écartées, et pourquoi :* mettre l'inférence dans un **processus remplaçable** (la seule
issue qui rendrait l'annulation réellement effective) est une refonte dont la preuve
demande une recette réelle, hors de portée de cette campagne ; l'**identifiant seul**
ferme le mélange d'état mais pas la latence — un moteur occupé le reste.

*Le signal « résultat disponible » et le signal « ressources de session libérées » sont
distincts.* Le courtier et la dictée continue ne doivent pas les confondre : le premier
autorise à rendre le texte, seul le second autorise à repartir.

### 5.7 Configuration des reconnaisseurs

```csharp
static OfflineRecognizer CreateRecognizer(ModelPaths paths, int numThreads)
{
    var config = new OfflineRecognizerConfig();
    config.ModelConfig.Transducer.Encoder = paths.Encoder;
    config.ModelConfig.Transducer.Decoder = paths.Decoder;
    config.ModelConfig.Transducer.Joiner  = paths.Joiner;
    config.ModelConfig.Tokens             = paths.Tokens;
    config.ModelConfig.ModelType          = "nemo_transducer";
    config.ModelConfig.NumThreads         = numThreads;
    config.ModelConfig.Provider           = "cpu";
    config.ModelConfig.Debug              = 0;
    config.DecodingMethod                 = "greedy_search";
    return new OfflineRecognizer(config);
}
```

**Répartition des threads** — les deux instances ne doivent pas demander le même nombre de threads.

> **Correction v1.1** : la v1.0 appliquait `NumThreads` identiquement aux deux instances, saturant tous les cœurs lors d'un chevauchement.

```csharp
int cores       = Environment.ProcessorCount;
int finalThreads   = Math.Clamp(cores / 2, 1, 8);   // configurable
int partialThreads = Math.Clamp(cores / 4, 1, 2);   // plafonné à 2
```

Décodage d'un buffer :

```csharp
using var stream = recognizer.CreateStream();
stream.AcceptWaveform(16000, samples);
recognizer.Decode(stream);
string text = stream.Result.Text;
```

### 5.8 Chargement du modèle

Le modèle est chargé **une seule fois au démarrage**, sur un thread d'arrière-plan, et **reste résident** pendant toute la durée de vie de l'application. Le chargement prend 2 à 5 secondes par instance ; le recharger à chaque dictée détruirait l'expérience.

Les deux instances sont créées **séquentiellement**, pas en parallèle : deux chargements simultanés provoquent un pic mémoire et une contention disque inutiles.

Pendant l'état `Loading`, l'icône de notification affiche « Chargement du modèle… » et le raccourci est inopérant — avec un retour visuel (info-bulle) si l'utilisateur l'active.

**Modèle absent au démarrage — la réparation (§3.2, §3.4, §17.8).** Si la validation §3.5
échoue au démarrage parce que le modèle n'est pas là — dossier supprimé, installation
corrompue, installeur léger dont le téléchargement n'a jamais abouti — **et que le parcours
de premier lancement est terminé** (§17.8, deuxième point), l'application ouvre l'écran
dédié `ModelDownloadWindow` (§3.4, §11), puis enchaîne sur le chargement décrit ici. Au
**tout premier** lancement, ce n'est pas cet écran qui télécharge : c'est le parcours du
§17, et le moteur n'est chargé qu'**après** la bascule de l'installation (§3.4 point 6) —
jamais pendant. Dans les deux cas, l'état reste `Loading` pendant toute l'opération (§4.3).

> **Révision (plan 31, 13/09/2026) — la phrase de tête corrigée, pas nuancée.** La rédaction
> d'origine donnait l'écran dédié pour le premier écran du **premier** lancement : c'était
> le monde d'avant le plan 31, où le parcours du §17 n'existait pas. Depuis §17.8, cet
> écran est la **réparation** — courte, sans cérémonie — et jamais l'accueil. Une section
> normative ne se rattrape pas en note : le paragraphe ci-dessus le dit maintenant
> lui-même, comme au §18.3 et au §18.4. Ce que le §17 ajoute : au premier lancement, le
> téléchargement part à la sortie de l'écran ① et court derrière les écrans ② et ③, l'écran
> d'attente ⟳ n'apparaissant que s'il n'a pas fini à temps (§17.4). Le choix entre les deux
> chemins est une fonction **pure**, `OnboardingFlow.StartupRoute`, et ils ne se fondent
> pas (§17.8). La garde de `Tests/DocumentationTests.cs` échoue tant que §5.8 remet le
> premier lancement sous l'écran dédié. Journal : Annexe D 185, déjà ouverte par [S1].

---

## 6. Raccourci clavier global

### 6.1 Comportement

- **Deux touches** : un modificateur + une touche normale
- **Mode bascule** : premier appui = démarrer, second appui = arrêter et transcrire
- **Défaut : `Ctrl + ²`** (code virtuel `0xDE`, `VK_OEM_7` sur AZERTY français)

**Justification du défaut** : la touche `²` n'est utilisée par pratiquement aucune application, elle est immédiatement accessible de la main gauche, et ne présente aucun conflit connu. `Ctrl + Espace` est explicitement rejeté comme défaut : capturé par le sélecteur de méthode de saisie Windows et par l'autocomplétion de Visual Studio et VS Code.

Sur clavier QWERTY (détecté via `GetKeyboardLayout`), le défaut est `Ctrl + ù` (backtick, `0xC0`).

### 6.2 Implémentation

```csharp
[DllImport("user32.dll", SetLastError = true)]
static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

[DllImport("user32.dll", SetLastError = true)]
static extern bool UnregisterHotKey(IntPtr hWnd, int id);

const uint MOD_ALT      = 0x0001;
const uint MOD_CONTROL  = 0x0002;
const uint MOD_SHIFT    = 0x0004;
const uint MOD_WIN      = 0x0008;
const uint MOD_NOREPEAT = 0x4000;

const int WM_HOTKEY = 0x0312;
const int HOTKEY_ID = 0xA001;
```

**`MOD_NOREPEAT` est obligatoire.** Sans ce drapeau, maintenir la combinaison une demi-seconde génère une rafale de `WM_HOTKEY`.

Le message est capté par un `HwndSourceHook` attaché à une **fenêtre message-only** créée au démarrage (`HWND_MESSAGE`), et non à `BadgeWindow` qui peut être masquée.

### 6.3 Debounce

> **Ajout v1.1** : `MOD_NOREPEAT` empêche la répétition sur maintien, mais pas le double-appui rapide. Deux `WM_HOTKEY` à 80 ms d'intervalle produisaient `Idle → Listening → Processing` avec zéro échantillon audio.

Tout `WM_HOTKEY` arrivant moins de **250 ms** après le précédent est ignoré :

```csharp
private long _lastHotkeyTicks;

private bool AcceptHotkey()
{
    long now = Environment.TickCount64;
    if (now - _lastHotkeyTicks < 250) return false;
    _lastHotkeyTicks = now;
    return true;
}
```

### 6.4 Gestion des conflits

Si `RegisterHotKey` renvoie `false` :

1. Restaurer immédiatement le raccourci précédent
2. Afficher : « Ce raccourci est déjà utilisé par une autre application. Choisissez-en un autre. »
3. Ne **jamais** échouer silencieusement

Au démarrage, si le raccourci enregistré ne peut être pris : notification + ouverture des paramètres sur l'onglet Général.

### 6.5 Contrôle de capture de raccourci

`HotkeyRecorder` doit :

- Capturer sur `PreviewKeyDown` avec `e.Handled = true`
- Résoudre `Key.System` en `e.SystemKey` (nécessaire pour les combinaisons avec Alt)
- **Ignorer les modificateurs seuls** (`LeftCtrl`, `RightCtrl`, `LeftAlt`, `RightAlt`, `LWin`, `RWin`, `LeftShift`, `RightShift`)
- Refuser une combinaison sans modificateur : « Ajoutez un modificateur (Ctrl, Alt ou Win). »
- Tester l'enregistrement **avant** de sauvegarder
- Afficher la combinaison lisiblement (« Ctrl + ² »)

### 6.6 Annulation par Échap

Pendant `Listening` et `Speaking`, la touche **`Échap`** annule : audio jeté, aucun texte injecté, retour à `Idle`.

`Échap` ne peut pas être enregistrée via `RegisterHotKey`. Elle est captée par un hook `WH_KEYBOARD_LL` **installé uniquement pendant la capture** et retiré dès le retour à `Idle`.

Contraintes du hook :
- Toujours appeler `CallNextHookEx` — ne jamais consommer l'événement
- Le callback doit retourner en moins de 300 ms, sinon Windows désinstalle le hook silencieusement. Ne faire qu'un `PostMessage` vers la fenêtre message-only, jamais de traitement direct.
- Conserver une référence forte au délégué (`GCHandle` ou champ statique), sinon le GC le collecte et le hook plante

### 6.7 Plusieurs raccourcis globaux (lot 18)

Jusqu'à la 1.2.0, VoxLocal n'avait qu'un raccourci et `HotkeyManager` ne savait en tenir qu'un seul (`HOTKEY_ID` constant, `_modifiers`/`_virtualKey` uniques). Le §7.13 en ajoute un second ; le §7.14 en prévoira un troisième. Le composant tient désormais **N raccourcis identifiés**, sans rien perdre des règles ci-dessus.

| Identifiant | Constante | Raccourci | Défaut |
|---|---|---|---|
| `0xA001` | `HOTKEY_ID` | Dictée (§6.1) | `Ctrl + ²` |
| `0xA002` | `HOTKEY_ID_SELECTION` | Retouche de la sélection (§7.13) | `Ctrl + Alt + ²` (`Ctrl + Alt + \`` en QWERTY, même règle qu'au §6.1), **non enregistré** tant que la fonctionnalité est désactivée |
| `0xA003` | `HOTKEY_ID_CONTINUOUS` | Dictée continue (§7.19) | `Ctrl + é` (`Ctrl + 2` hors AZERTY, VK `0x32`), **non enregistré** tant que la dictée continue est désactivée |

Règles, toutes conservées **par raccourci** :

- **`MOD_NOREPEAT` sur chacun** — le drapeau est propre à un enregistrement, pas au processus.
- **Debounce 250 ms par identifiant** (§6.3), et surtout **pas** un compteur global : un debounce partagé rendrait le second raccourci muet pendant 250 ms après un appui sur le premier, c'est-à-dire précisément quand l'utilisateur enchaîne les deux.
- **Restauration sur conflit** (§6.4) : `TryRegister` d'un identifiant ne touche jamais les autres. `UnregisterHotKey` prend l'identifiant en argument — le réutiliser pour deux raccourcis en désenregistrerait deux d'un coup.
- **Un raccourci désactivé n'est pas enregistré du tout.** Il n'est pas « enregistré puis ignoré » : la combinaison doit rester disponible pour les autres applications (§7.13.1, retour exact au comportement 1.2.0).
- **La même combinaison ne peut pas servir deux fois.** `RegisterHotKey` échouerait de lui-même, mais avec le message du §6.4 — « déjà utilisée par une autre application » — qui serait faux et enverrait l'utilisateur chercher un coupable inexistant. Le conflit interne est détecté **avant** l'appel et son message nomme le raccourci de VoxLocal en cause.

---

## 7. Badge flottant

### 7.1 Propriétés de la fenêtre

```xml
<Window x:Class="VoxLocal.UI.BadgeWindow"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        Topmost="True"
        ShowInTaskbar="False"
        ShowActivated="False"
        Focusable="False"
        ResizeMode="NoResize"
        SizeToContent="Width"
        Height="52"
        MinWidth="140"
        MaxWidth="520">
```

### 7.2 Ne jamais voler le focus — impératif absolu

Point le plus critique de l'interface. Si le badge prend le focus, l'injection de texte atterrit dans le badge au lieu de l'application cible.

Trois mesures **cumulatives** :

**a)** Styles étendus dans `OnSourceInitialized` :

```csharp
protected override void OnSourceInitialized(EventArgs e)
{
    base.OnSourceInitialized(e);
    var hwnd = new WindowInteropHelper(this).Handle;
    int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
    SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
}

const int GWL_EXSTYLE      = -20;
const int WS_EX_NOACTIVATE = 0x08000000;
const int WS_EX_TOOLWINDOW = 0x00000080;
```

**b)** `Focusable="False"` sur la fenêtre **et sur tous ses éléments enfants**.

**c)** `ShowActivated="False"`, et ne jamais appeler `Activate()` ni `Focus()`.

`WS_EX_TOOLWINDOW` retire également le badge de l'alternateur Alt+Tab.

### 7.3 Déplacement

```csharp
private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
{
    if (e.ButtonState != MouseButtonState.Pressed) return;
    try { DragMove(); }
    catch (InvalidOperationException) { /* bouton relâché pendant l'appel */ }
}
```

Après déplacement, `Left` et `Top` sont persistés (avec un délai de 500 ms pour éviter d'écrire à chaque pixel).

> **Ajout v1.8** : le badge est **pris en main** comme une bulle — il se réduit à 0,85 autour du point saisi le temps du déplacement, ses horloges de rendu s'arrêtent, et il repousse en se rééchantillonnant. Voir §7.10.13, qui porte le geste pour les deux fenêtres flottantes.

### 7.4 Restauration de position

> **Correction v1.1** : la v1.0 utilisait `System.Windows.Forms.Screen` et `System.Drawing.Rectangle`, indisponibles dans un projet WPF pur. Le code ne compilait pas.

Validation par P/Invoke, sans dépendance WinForms :

```csharp
[DllImport("user32.dll")]
static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip,
    MonitorEnumProc lpfnEnum, IntPtr dwData);

delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc,
    ref RECT lprcMonitor, IntPtr dwData);

[StructLayout(LayoutKind.Sequential)]
struct RECT { public int Left, Top, Right, Bottom; }

static List<RECT> GetMonitorRects()
{
    var rects = new List<RECT>();
    EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
        (IntPtr h, IntPtr dc, ref RECT r, IntPtr d) => { rects.Add(r); return true; },
        IntPtr.Zero);
    return rects;
}

static bool IsVisible(double left, double top, double w, double h)
{
    foreach (var m in GetMonitorRects())
        if (left < m.Right && left + w > m.Left &&
            top  < m.Bottom && top + h > m.Top) return true;
    return false;
}
```

Si le badge se retrouverait hors de tout écran (moniteur débranché, résolution changée), il est repositionné au centre bas de l'écran principal.

Position par défaut au premier lancement : centré horizontalement, 120 px au-dessus du bas de l'écran principal.

### 7.5 États visuels

| État | Pastille | Animation | Texte |
|---|---|---|---|
| `Loading` | Bleu `#3B82F6` | pulsation lente | Badge masqué (info-bulle sur l'icône) |
| `Idle` | — | — | Badge masqué |
| `Listening` | Ambre `#F59E0B` | pulsation d'opacité 1 s | « À l'écoute… » |
| `Speaking` | Rouge `#EF4444` | vumètre temps réel | Texte provisoire, gris `#9CA3AF` |
| `Processing` | Bleu `#3B82F6` | trois points animés | Dernier texte provisoire |
| `Injecting` | Vert `#22C55E` | — | Texte final, blanc |
| `Error` | Rouge `#DC2626` | — | Message d'erreur |

**Vumètre** — barre horizontale reflétant le niveau RMS des 100 dernières ms.

> **Correction v1.1** : la v1.0 spécifiait 20 Hz sur le thread UI sans contrainte de priorité, ce qui produisait des saccades précisément pendant le décodage.

Contraintes :
- Rafraîchissement **15 Hz** via `DispatcherTimer` en `DispatcherPriority.Background`
- Le calcul RMS s'effectue sur le thread audio ; l'UI ne lit qu'une valeur `volatile float`
- Aucune allocation dans la boucle de rendu
- Si l'état passe à `Processing`, le vumètre s'arrête immédiatement

**Transition provisoire → final** : opacité du gris au blanc sur 150 ms. Cette micro-animation donne la sensation de correction en direct.

### 7.6 Apparence

- Fond `#1F2937` à 92 % d'opacité, coins arrondis 26 px
- Ombre : `DropShadowEffect`, `BlurRadius="16"`, `ShadowDepth="2"`, `Opacity="0.35"`
- Police Segoe UI Variable, 13 px
- Marges internes : 16 px horizontal, 10 px vertical
- Texte tronqué à droite (`TextTrimming="CharacterEllipsis"`) au-delà de `MaxWidth`
- Fondu 120 ms à l'apparition, 250 ms à la disparition
- Après `Injecting`, reste visible 800 ms puis disparaît

### 7.7 Gestion du DPI

`PerMonitorV2` dans le manifeste. Gérer `DpiChanged` sur `BadgeWindow` : recalculer la position pour que le badge reste au même emplacement visuel lors du passage entre un écran 100 % et un écran 150 %.

### 7.8 Retour sonore

> **Ajout v1.2 (demande utilisateur, 23/07/2026).**

Deux sons courts (WAV PCM fournis par l'utilisateur, embarqués en ressources WPF dans l'exécutable) :

- `Assets\recording_sound.wav` — joué à l'**entrée en `Listening`** (l'enregistrement démarre : « vous pouvez parler »)
- `Assets\end_sound.wav` — joué à la **fin de l'enregistrement** : transitions `Listening`/`Speaking` → `Processing`, `Idle` ou `Error` (arrêt, annulation, timeout). Jamais sur les transitions internes (`Speaking → Speaking`) ni à la fin de l'injection.

Lecture asynchrone (`SoundPlayer`), jamais bloquante, échec silencieusement journalisé. Désactivable : Paramètres → Général → « Sons de début et de fin de dictée » (`behavior.soundFeedback`, défaut activé).

> **Correction v1.2 (audit du 29/07/2026, C6) — « asynchrone, jamais bloquante » vaut
> désormais jusqu'au fil audio.** `SoundPlayer.Play` était bien asynchrone *après
> chargement*, mais le lambda qui le déclenche était abonné **en synchrone** à
> `StateChanged` — événement levé sous le verrou de `StateMachine`, et parfois sous
> `_vadGate` (chaîne `OnSamples → DrainClosedSegmentsLocked → TryTransition → StateChanged`).
> Un appel winmm lent (bascule de périphérique, RDP) retardait alors le callback WASAPI →
> `DiscardOnBufferOverflow` → mots perdus. Le lambda des sons est désormais marshalé par
> `Dispatcher.BeginInvoke`, comme ses douze voisins : aucun verrou n'est tenu pendant l'appel
> winmm, et le son de fin arrive quelques millisecondes plus tard (imperceptible).
> `Core/AppState.cs` porte le commentaire correspondant — `StateChanged` est levé sous
> verrou (parfois sous `_vadGate`), donc toute souscription **synchrone** future est un
> interblocage en puissance. Détail : Annexe D 149.

### 7.9 Bulles de notes — dictée sans champ de saisie

> **Ajout v1.3 (demande utilisateur, 24/07/2026).**

**Problème.** Une dictée déclenchée alors qu'aucun champ de saisie n'a le focus (bureau, Explorateur, PDF, déclenchement depuis l'icône) n'a nulle part où aller. Le comportement v1.2 — copie dans le presse-papiers + notification — perd la note dès la copie suivante et n'offre aucun geste pour la placer.

**Comportement retenu.** Le texte final apparaît dans une **bulle flottante** persistante, que l'utilisateur peut **glisser-déposer** dans n'importe quel champ, ou insérer d'un clic. Plusieurs dictées successives produisent **plusieurs bulles empilées** : la bulle est un artefact durable, pas un état transitoire.

La bulle est une fenêtre **distincte du badge** (`NoteBubbleWindow`). Le badge reste le HUD d'état lié à la machine à états (§7.5), mono-instance et éphémère ; les bulles sont N fenêtres porteuses de texte, sans lien avec l'état courant. Ne pas fusionner les deux : les cycles de vie sont opposés.

#### 7.9.1 Déclenchement

Une bulle est créée en fin de session, si `bubble.enabled`, quand le texte final n'a pas pu être inséré :

| Cas | Détecté par | v1.2 | v1.3 |
|---|---|---|---|
| Bureau / barre des tâches | `Win32.IsShellWindow` (§8.6, cas 3) | presse-papiers + notification | **bulle** |
| Fenêtre au premier plan sans champ de saisie | `FocusProbe` (§7.9.2) | Ctrl+V dans le vide | **bulle** |
| Cible disparue ou irrécupérable | `InjectionOutcome.TargetLost` (§8.6, cas 1) | presse-papiers + notification | **bulle** |

La copie dans le presse-papiers est **conservée** dans les trois cas (repli inchangé, non-régression) ; seule la notification est remplacée par la bulle.

> **Correction v1.3 (test terrain du 25/07/2026)** : une dictée qui ne produit **aucun texte** (parole détectée mais zéro caractère décodé) ne déclenchait alors plus rien du tout — ni bulle, ni notification, puisque la bulle avait remplacé cette dernière. L'utilisateur n'avait aucun moyen de distinguer « pas de bulle faute de texte » de « pas de bulle parce qu'un champ a été détecté », et a légitimement conclu à une panne. Toute session non annulée se terminant sur un texte vide et sans avis existant émet désormais **« Aucun texte n'a été transcrit. »**. Le silence n'est jamais une réponse acceptable. Le texte est de toute façon déjà dans l'historique — `HistoryService.Add` précède toujours la remise du texte (§4.2), une bulle fermée par erreur ne perd donc jamais rien.

#### 7.9.2 Détection du champ de saisie — `Core/FocusProbe.cs`

**Règle de conception, non négociable : en cas de doute, répondre « il y a un champ ».** Un faux négatif casse la fonction principale (dictée transcrite mais non insérée) ; un faux positif ne fait que reproduire le comportement v1.2. Le biais est donc systématiquement en faveur de l'injection.

Sonde par **UI Automation** (`System.Windows.Automation`, fourni par le runtime Windows Desktop — aucun paquet NuGet). `GetGUIThreadInfo`/`hwndCaret` a été **écarté** : WPF, Chromium et Electron ne créent pas de caret Win32, la sonde répondrait « pas de champ » sur Chrome et VS Code — exactement les cibles les plus fréquentes.

Élément testé : `AutomationElement.FocusedElement`.

> **Correction v1.3 (test terrain du 25/07/2026)** : la première rédaction posait deux règles fourre-tout — « `ControlType == Document` ⇒ vrai » et surtout « `TextPattern` présent ⇒ vrai ». Mesuré en usage réel : les applications Chromium/Electron exposent `TextPattern` sur à peu près n'importe quoi, y compris des `ControlType.Group`. Résultat observé dans le journal : la sonde ne répondait **jamais** « pas de champ », la bulle n'apparaissait donc jamais et la fonctionnalité était morte. Le biais de sécurité était si large qu'il annulait la fonction.
>
> La même rédaction affirmait qu'aucune propriété UIA fiable ne distingue un `Document` éditable (Word) d'un `Document` en lecture seule (page web). **C'est faux** : Chrome expose `ValuePattern` avec `IsReadOnly = true` sur le document d'une page. Mesures (25/07/2026) :
>
> | Cas | ControlType | ValuePattern | IsReadOnly | TextPattern |
> |---|---|---|---|---|
> | Bloc-notes (zone de texte) | Document | oui | faux | oui |
> | VS Code (champ de saisie) | Edit | oui | faux | oui |
> | Windows Terminal | Text | non | — | oui |
> | Calculatrice (bouton) | Text | non | — | non |
> | Chrome, corps de page | Document | oui | **vrai** | oui |

Table de décision retenue — **`ValuePattern` est le signal décisif, dans les deux sens** :

```
ValuePattern présent :
    IsReadOnly faux                          → vrai   (Bloc-notes, VS Code, toute zone de saisie,
                                                        liste déroulante éditable)
    IsReadOnly vrai                          → FAUX   (corps de page web — décisif, prime sur
                                                        le ControlType)
Sinon (aucun ValuePattern) :
    ControlType == Edit                      → vrai   (zones de texte n'exposant pas Value)
    ControlType ∈ {Document, Text} + TextPattern → vrai   (Word, Windows Terminal)
    sinon                                    → faux   (Group, Button, List, Pane, bureau…)
```

`TextPattern` n'est plus consulté que sur un `Document` ou un `Text` : sur un `Group`, il signifie « ce groupe contient du texte », jamais « on peut y taper ».

Le biais sûr **demeure sur les échecs** : timeout, exception ou élément indisponible ⇒ « il y a un champ ». Il ne s'applique plus à un verdict UIA obtenu et lisible.

Contraintes d'exécution :

- Lancée **au démarrage de la session**, pas à la fin : la sémantique est la même que celle de la fenêtre cible (§8.6 — l'état au moment du déclenchement fait foi).
- Exécutée sur un thread du pool (UIA client depuis un thread MTA), **jamais sur le thread UI** : un appel UIA peut bloquer plusieurs secondes sur une application qui ne répond pas.
- **Timeout 400 ms.** Dépassement, exception, ou élément indisponible → verdict « champ présent ». Une session dure au minimum ~1 s, le résultat est donc toujours disponible avant la fin.
- Le verdict journalisé (§10.3) porte le `ControlType`, **le nom du processus, l'état de `ValuePattern`/`TextPattern` et la règle qui a tranché** — sans quoi une application qui se déclare mal est indiagnosticable. Jamais de nom d'élément (il peut contenir du contenu utilisateur), jamais de texte transcrit.

**Limite connue et acceptée** : une application dont la zone éditable n'expose ni `ValuePattern` ni un `ControlType` textuel (contrôle entièrement personnalisé annoncé en `Custom` ou `Group`) sera vue comme « sans champ » et produira une bulle au lieu d'une injection. Le journal nomme alors le processus et la règle appliquée, ce qui permet de trancher sur pièce ; la porte de sortie immédiate reste le décochage de `bubble.enabled` (§7.9.7).

#### 7.9.3 Fenêtre `NoteBubbleWindow`

Mêmes propriétés que le badge (§7.1) et **mêmes trois mesures cumulatives contre le vol de focus (§7.2)** : `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`, `Focusable="False"` sur la fenêtre et tous ses enfants (boutons compris), `ShowActivated="False"`, aucun appel à `Activate()`/`Focus()`.

`WS_EX_NOACTIVATE` est ici doublement utile : cliquer sur une bulle ne change pas la fenêtre de premier plan. C'est ce qui rend « Insérer » (§7.9.5) trivial — au moment du clic, `GetForegroundWindow()` est encore l'application de l'utilisateur, focus intact dans son champ.

Apparence alignée sur le badge (§7.6) : fond `#1F2937`, coins arrondis 16 px, `DropShadowEffect`, Segoe UI Variable 13 px, largeur 300 px, texte sur 3 lignes maximum (`TextWrapping="Wrap"`, `TextTrimming="CharacterEllipsis"`), texte intégral en info-bulle.

Contenu, de gauche à droite : **poignée** `⠿` (déplacement), **texte** (source du glisser-déposer), puis **Insérer** / **Copier** / **✕**.

> **Correction v1.7 (test terrain du 27/07/2026) — la bulle coupait les réponses, et on ne pouvait pas les corriger.** Deux défauts d'un coup, tous deux nés du §7.13.4 : une bulle avait toujours porté une **dictée**, elle porte désormais une **réponse rédigée**, deux à cinq fois plus longue.
>
> **1. Le texte était tronqué à 150 caractères.** La première réponse réelle en faisait 223 et s'affichait « Je reste à … ». Ce plafond convenait à une transcription — on relit son propre texte, on sait ce qu'il dit — mais une réponse rédigée **se lit avant d'être insérée** : la tronquer oblige à l'insérer à l'aveugle pour la découvrir. Le débordement n'est plus traité par la troncature mais par la **hauteur** : la bulle grandit avec son texte (`SizeToContent="Height"` était déjà là) jusqu'à un plafond de 264 px, puis défile. La troncature reste à 1500 caractères comme filet contre le cas pathologique. L'info-bulle « survolez pour lire la suite » n'est plus un mode de lecture normal.
>
> **2. Le texte est maintenant MODIFIABLE, au clic, sans bouton.** C'est la seule exception jamais accordée à la règle ci-dessus, et elle est bornée à la durée de l'édition : un clic simple sur le texte retire `WS_EX_NOACTIVATE`, donne le premier plan à la bulle et ouvre un `TextBox` (`NoteEditor`) — le **seul** élément `Focusable="True"` d'une bulle. Échap annule, Ctrl+Entrée valide, cliquer ailleurs valide ; la sortie **restaure `WS_EX_NOACTIVATE`** et rend le premier plan à la fenêtre mémorisée. Quatre points sans lesquels ça casse :
>
> - **Le clic simple ne coûte rien au glisser-déposer** (§7.9.4). `OnTextMouseMove` désarme dès le seuil système franchi : `_dragArmed` encore vrai au relâchement signifie exactement « la souris n'a pas bougé ». La distinction existait déjà, elle n'a pas eu à être inventée.
> - **`GetForegroundWindow()` se lit AVANT toute activation.** Une fois la bulle au premier plan, la cible d'insertion est irrécupérable — et « Insérer » n'en mémorise aucune, par construction.
> - **`SetForegroundWindow` n'aboutit que parce que l'utilisateur vient de cliquer sur notre fenêtre** : Windows l'accorde au processus ayant reçu la dernière entrée. L'édition ne peut donc pas s'ouvrir autrement que par un clic — pas de raccourci, pas d'ouverture automatique.
> - **La sortie ne reprend le premier plan que si la bulle l'a encore.** Si l'utilisateur a cliqué dans une troisième application, lui arracher le focus pour le rendre à une fenêtre qu'il vient de quitter serait précisément le vol de focus que tout ce paragraphe s'emploie à éviter. L'édition répare ce qu'elle a cassé, rien de plus.
>
> Deux vues du même texte cohabitent (`TextBlock` en lecture, `TextBox` en édition) plutôt qu'un `TextBox` unique : celui-ci aurait coûté le `LineHeight`, mis la sélection au survol en conflit avec le glisser-déposer, et changé le rendu au repos pour toutes les bulles. Le §7.12.2 reste vrai — l'instruction du bouton IA demeure **dictée** : ce n'est pas la même chose d'éditer un texte déjà là et de saisir une consigne pendant qu'une opération attend.

#### 7.9.4 Deux gestes de glissement, jamais ambigus

Le badge confond aujourd'hui « glisser » et « déplacer la fenêtre » (§7.3). Une bulle doit faire les deux ; l'arbitrage est **spatial**, jamais modal :

- **Glisser depuis n'importe où sur la carte, texte compris** → `DragMove()` : déplace la bulle. Elle devient alors **détachée** et sort de l'empilement automatique (§7.9.6) — le reflux ne doit jamais reprendre une bulle que l'utilisateur a placée lui-même. Depuis la v1.8, la bulle **se réduit dans la main** pendant ce geste et repousse en se reposant (§7.10.13).
- **Double-cliquer le texte** → ouvre l'édition (§7.9.3).

> **Correction v1.8 bis (test terrain, 28/07)** — il n'y a plus qu'**un seul** geste de
> glissement. Le glisser-déposer OLE du texte (`DragDrop.DoDragDrop`) est **retiré** : il
> occupait exactement les pixels que « toute la carte se déplace » réclame, et deux gestes
> ne peuvent pas se partager les mêmes pixels (Annexe D 122).
>
> Ce n'est pas une perte sèche, et le paragraphe ci-dessous le disait déjà : le dépôt OLE
> **n'est pas universel** — Windows Terminal et plusieurs applications Electron l'ignorent
> silencieusement — et « Insérer » existe précisément parce que `Ctrl+V`, lui, fonctionne
> partout. Le geste retiré était le moins fiable des deux, et c'est celui qui, manqué,
> **fermait la bulle** (Annexe D 120). Les deux chemins de sortie restants, « Insérer » et
> « Copier », marchent partout.
>
> L'édition passe donc du clic simple (lot 21) au **double-clic** : le clic simple est
> désormais l'amorce du déplacement. Un double-clic ne franchit aucun seuil de glissement,
> les deux gestes ne se disputent rien — mais le premier de ses deux clics arme un
> déplacement qui ne partira jamais, d'où un désarmement explicite à l'ouverture de
> l'édition, sans quoi un mouvement de souris juste après ferait décoller la carte.

> **Correction v1.8 (test terrain du 28/07)** — la prise était la **poignée seule**, 18 px
> sur 376. L'auteur de l'application l'a manquée, a attrapé le texte, et la bulle s'est
> fermée : le dépôt a été accepté, donc `bubble.closeAfterUse` a fait son travail. Rien
> n'était cassé — mais se tromper de zone ne rate pas le geste, ça **consomme la bulle**,
> et c'est une sanction disproportionnée pour une cible de cette taille (Annexe D 120).
> Désormais **toute la carte déplace**, sauf le texte et les boutons. La poignée reste
> comme **affordance** : elle dit encore où saisir, elle ne dit plus où saisir *seulement*.
>
> Deux conséquences, toutes deux obligatoires :
>
> - **L'appui n'engage plus rien, il ARME.** Le déplacement ne démarre qu'au franchissement
>   de `SystemParameters.MinimumHorizontal/VerticalDragDistance` — le seuil que le
>   glisser-déposer du texte utilisait déjà. Sans lui, un simple clic sur le verre
>   détacherait la bulle de l'empilement et ferait clignoter le repli en jeton du
>   §7.10.13 : deux effets qu'on ne demande pas en cliquant.
> - **L'appui sur le texte est marqué `Handled`**, sinon il remonte jusqu'à la surface qui
>   arme *aussi* le déplacement, et le premier des deux gestes à franchir son seuil
>   l'emporte — c'est-à-dire un comportement aléatoire. Le marquage se fait **avant** le
>   contrôle de `ButtonState` : l'arbitrage entre deux gestes ne peut pas dépendre d'une
>   condition qui décrit le périphérique.
>
> `Cursor` étant une propriété **héritée**, poser `SizeAll` sur la surface le donne à tout
> ce qu'elle contient. Chaque exception est redéclarée (`Arrow` sur la rangée d'actions,
> `Hand` sur le texte, `IBeam` sur l'éditeur) et un test l'ancre : rien ne rappelle cette
> règle au moment d'ajouter un contrôle, et un bouton au curseur `SizeAll` s'annonce comme
> une prise.

Le glisser-déposer est armé sur `MouseLeftButtonDown` et déclenché au-delà de `SystemParameters.MinimumHorizontal/VerticalDragDistance`, afin qu'un simple clic ne démarre pas un drag. `DataObject` alimenté en `UnicodeText` **et** `Text` (les applications anciennes ne demandent que `Text`), effet `Copy`.

Si `DoDragDrop` retourne `Copy` — le dépôt a réussi — la bulle se ferme (`bubble.closeAfterUse`). Retour `None` : rien ne s'est passé, la bulle reste.

> **Limite assumée** : le dépôt de texte n'est pas universel. Navigateurs, Word, VS Code et Slack l'acceptent ; Windows Terminal, certains contrôles personnalisés et quelques applications Electron l'ignorent silencieusement. C'est précisément pourquoi « Insérer » existe : `Ctrl+V`, lui, fonctionne partout. Les deux gestes sont proposés côte à côte, jamais l'un sans l'autre.

#### 7.9.5 Boutons

- **Insérer** — cible = `GetForegroundWindow()` au moment du clic (voir §7.9.3), rejetée si `IsShellWindow`. Réutilise `TextInjector.Inject` tel quel : la réactivation de cible, l'attente de relâchement des modificateurs et la préservation du presse-papiers (§8.2-§8.6) sont déjà éprouvées. Bulle fermée si l'injection réussit et `bubble.closeAfterUse`.
- **Copier** — `TextInjector.CopyToClipboard`. La bulle **reste ouverte** : copier n'est pas consommer.
- **✕** — ferme la bulle. Le texte reste dans l'historique.

#### 7.9.6 Empilement de plusieurs bulles — `UI/NoteBubbleManager.cs`

- Ancrage **en bas à droite** de `SystemParameters.WorkArea`, marge 16 px, écart 8 px entre bulles, la plus récente **en bas**.
- Position calculée uniquement pour les bulles **non détachées** ; recalcul (reflux) à chaque fermeture.
- Plafond `bubble.maxVisible` (défaut **5**, borné 1..12), appliqué au **nombre total** de bulles, détachées comprises. Au-delà, la bulle **non détachée la plus ancienne** est fermée automatiquement — à défaut (toutes détachées), la plus ancienne tout court. Son texte reste dans l'historique (§10.2) ; la fermeture est journalisée. Sans plafond, une série de dictées noierait l'écran de fenêtres `Topmost`.
- Toutes les bulles sont fermées à l'arrêt de l'application. Aucune persistance sur disque : l'historique joue déjà ce rôle.

#### 7.9.7 Chrome de la bulle

Deux ajouts issus de la maquette de référence :

**Bandeau de statut**, au-dessus du texte : pastille verte + « TRANSCRIPTION PRÊTE » en
majuscules espacées, et à droite la **durée de la dictée d'origine**
(`SessionResult.AudioSeconds`). Il répond à la question que la bulle posait sans y
répondre — d'où vient ce texte et de quand date-t-il. Petite taille et couleur
secondaire : c'est une étiquette, elle ne doit jamais concurrencer le texte transcrit
(règle 8.4).

**Retour d'action en toast superposé** plutôt qu'en ligne. L'ancien libellé inséré dans
le flux repoussait les boutons vers le bas : la bulle changeait de hauteur à chaque
clic et **toute la pile refluait**. Le toast est une pastille sombre posée *sur* le
verre — pas une surface de verre (règle 1.2) — centrée en bas, hors flux, donc la
géométrie ne bouge plus.

**Actions révélées au survol (v1.8, demande utilisateur).** Au repos, une bulle ne montre
que ce qu'elle porte : poignée, bandeau de provenance, texte. La rangée d'actions (`✨ IA`,
`⚡ Agir`, `Insérer`, `Copier`, `✕`) est **repliée** et n'apparaît qu'au survol de la carte.
Cinq boutons par bulle et jusqu'à cinq bulles (§7.9.6) faisaient vingt-cinq contrôles
affichés en permanence au-dessus du travail de l'utilisateur.

`Collapsed` et non `Hidden` : la carte doit vraiment **rétrécir**, sinon on remplace des
boutons par une bande vide et l'écran n'est pas moins chargé. Quatre points structurants :

- **Le reflux est sûr, et ce n'est pas un hasard.** La pile ancre le bord **bas** (§7.9.6),
  donc une bulle empilée grandit vers le **haut** ; une bulle détachée garde son `Top`,
  donc elle grandit vers le **bas**. Dans les deux cas le nouveau rectangle **contient**
  l'ancien : le curseur ne peut pas se retrouver dehors du fait de la révélation, et
  l'oscillation révèle/cache est structurellement impossible. Inverser l'ancrage de la
  pile la réintroduirait.
- **Quatre états forcent l'affichage, survol ou non** : une proposition d'action en attente
  (§7.14.5 — « Exécuter maintenant » *est* le message, une confirmation invisible n'est pas
  une confirmation), une opération en cours (§7.12.5 — « Fermer » doit rester atteignable
  pour l'abandonner), une édition (§7.9.3), et **un toast affiché** — il partage la
  rangée 3, et rangée repliée il en deviendrait le seul occupant, redéfinissant la hauteur
  de la carte, soit exactement le défaut que le toast avait été introduit pour supprimer.
- **Un seul point de décision** (`RefreshActions`), branché sur `SetStatus` — le
  dénominateur commun par lequel passent toutes ces bascules pour écrire leur bandeau.
  Quatre appels dispersés auraient laissé le prochain état ajouté oublier le sien.
- **Retard à la retombée seulement** (260 ms), immédiat à la révélation : un passage de
  souris au-dessus d'une pile ne doit pas laisser cinq cartes grandir puis rétrécir dans
  son sillage, alors qu'une révélation est la réponse à un geste.

> Cette fonctionnalité n'était pas payable avant la correction d'Annexe D 119 : chaque
> changement de hauteur passe par `NotifyLayoutChanged`, donc par un rééchantillonnage du
> fond — qui, jusqu'à la v1.7, éteignait la fenêtre 200 ms. Révéler au survol aurait fait
> **clignoter chaque bulle survolée**. Une correction de confort en a rendu une autre
> possible.

#### 7.9.8 Réglages

Paramètres → onglet « Apparence » (§9.4, ex-« Badge »), groupe « Bulles de notes » :

- « Afficher une bulle quand aucun champ de saisie n'a le focus » (`bubble.enabled`, défaut **activé**)
- « Nombre maximum de bulles affichées » (`bubble.maxVisible`, défaut 5)
- « Fermer la bulle après insertion ou dépôt » (`bubble.closeAfterUse`, défaut **activé**)

Décocher `bubble.enabled` rétablit exactement le comportement v1.2 (presse-papiers + notification) — porte de sortie si la sonde §7.9.2 se trompait sur une application donnée.

---

### 7.10 Langage visuel « Liquid Glass »

> **Ajout v1.4 (26/07/2026).** Référence normative : `docs/liquid-glass-regles.md` (règles
> Apple iOS 26 → 27 transposées à WPF). Les commentaires du code citent ces règles par
> leur numéro (« règle 2.3 ») et les points ci-dessous par leur section (« §7.10.4 »).

#### 7.10.1 Où le verre a le droit d'exister

Deux couches, jamais mélangées (règle 1.1) :

| Couche | Éléments | Matériau |
|---|---|---|
| **Verre** | badge flottant (§7), bulles de notes (§7.9), backdrop des fenêtres | `GlassSurface` / DWM |
| **Contenu** | onglets, cartes, listes, champs, boutons | fills translucides (`SquircleBorder`) |

Trois interdits qui découlent des règles 1.2, 12.1 et 12.2 et qu'aucune évolution ne doit
lever : **jamais de verre sur du verre** (les boutons d'une bulle sont des fills), **jamais
de verre dans une zone qui défile**, **au plus une surface de matériau par fenêtre**.

> Écart assumé à la règle 12.1 (« 3 à 4 surfaces de verre par écran ») : le plafond de
> bulles est de 5 (§7.9.6). Ces surfaces sont statiques et n'invalident rien au repos ;
> le budget visé par la règle concerne des backdrops recalculés en continu.
>
> **Correction v1.2 (audit du 29/07/2026).** « N'invalident rien au repos » redevient
> **exact**. La divergence de l'Annexe D 116 — deux horloges par bulle qui ne
> s'arrêtaient jamais — est corrigée au §7.11.3 (lot A) : une bulle non-récente
> suspend ses deux horloges après la fin de sa transition d'énergie ; seule la plus
> récente respire encore. Annexe D 143.

> **Exception bornée (plan 31, 13/09/2026) — le parcours de premier lancement, et lui
> seul.** Le §17 pose une fenêtre **sombre, sans chrome, à dégradé animé**, là où tout le
> reste de VoxLocal est clair, en verre achromatique, avec une seule aura colorée. Ce n'est
> pas une dérive du langage, c'est une exception assumée : l'installation est un moment à
> part, vu une fois, avant que l'application n'existe vraiment pour son utilisateur. Elle est
> écrite ici parce qu'une exception **non écrite** devient, six mois plus tard, un précédent
> que quelqu'un invoque pour la fenêtre suivante. Sa portée est donc littérale :
> `UI/OnboardingWindow.xaml` et ses pages. Toute autre fenêtre — réglages, historique,
> téléchargement, bulles, palette — reste soumise aux §7.10.1 à §7.10.13 sans dérogation, et
> le **badge reste clair** (§7.10.11) y compris lorsqu'il s'affiche par-dessus le parcours à
> l'écran ④ (§17.4). Le dégradé emprunte la palette d'aura du §7.11 : l'exception porte sur
> le fond d'une fenêtre, pas sur les couleurs du produit. Détail : Annexe D 185.

#### 7.10.2 Jetons de couleur

`GlassTheme` écrit ~30 jetons `Glass.*` dans `Application.Resources` ; les styles ne les
consomment qu'en `DynamicResource`, si bien qu'un changement de thème système ou
d'accessibilité les réécrit **à chaud**. Le thème clair/sombre suit Windows.

> Écart assumé à la règle 3.2 (« les petits éléments basculent clair/sombre selon le
> contenu derrière ») : le badge et les bulles suivent le thème système, pas leur fond.
> Faire basculer une surface indépendamment obligerait à basculer aussi la couleur des
> textes et des contrôles qu'elle porte, alors que ceux-ci sont pilotés par des jetons
> globaux — le risque de texte illisible dépasse le gain.

#### 7.10.3 Géométrie

Coins **continus** obligatoires (règle cardinale n° 2) : `Squircle` génère une
approximation de superellipse (n = 4) par Béziers — extrémités à 1,5 × r du sommet,
points de contrôle à 0,091 × a, valeur dérivée et non tâtonnée. Un rayon ≥ la moitié du
petit côté produit une **capsule** (arcs exacts), forme distincte réservée aux actions
qui doivent ressortir (règle 6.5). Géométries figées et mises en cache par
(largeur, hauteur, rayon) au quart d'unité. `Border.CornerRadius` de WPF est **proscrit**
dans toute l'interface : il ne sait faire que des arcs de cercle.

#### 7.10.4 Le matériau (`GlassSurface`)

Couches, du fond vers la surface :

1. **fond échantillonné** (§7.10.8), net au centre — aucune déformation (règle 2.1) ;
2. **deux anneaux de réfraction** : le même fond redessiné agrandi (×1,12 et ×1,30) le
   long du bord, tracés comme des traits épais et non comme des géométries booléennes ;
3. **givre** : dégradé vertical de la teinte de base, minoritaire (~35 → 50 % au réglage
   par défaut) — c'est ce qui sépare une vitre d'un calque blanchâtre ;
4. **voile** blanc (règle 7), **brillance** diagonale permanente, **ombre interne** en pied ;
5. **teinte** éventuelle (règle 7.2), jamais un aplat opaque ;
6. **biseau** : trois anneaux d'alpha décroissant vers l'intérieur ;
7. **les deux bordures** (règle 2.3) : liseré externe sombre puis highlight interne
   diagonal — la lumière entre par le coin supérieur gauche et rebondit en bas à droite ;
8. **spéculaire** suivant le curseur et **lueur** au point de contact (règles 2.4 et 2.6).

L'ordre 2 → 3 est structurant : dessiner les anneaux **après** le givre affiche le décor
brut sur le bord, qui se lit comme un cadre sombre et non comme une déformation.

Densité (règle 3.1) : `Thin` pour le badge (petit, plus transparent), `Thick` pour les
bulles (plus épais, ombre plus profonde, réfraction plus marquée).

L'**opacité** du matériau est une **seule** valeur pour toute l'interface (`badge.opacity`,
§9.4) : la densité distingue badge et bulles, mais le réglage d'opacité pilote **chaque**
`GlassSurface` de la même façon — badge, bulles de notes et HUD de puissance, au même
clamp bas de 0,60 (voir la correction C-1 du §9.4).

#### 7.10.5 Mouvement

`SpringEase` (oscillateur amorti) partout — réponse 0,35 s / amortissement 0,8 pour les
morphs, 0,15 / 0,55 pour l'appui (règle 10.2). Aucune animation linéaire ni ease-in-out.
L'apparition module la **réfraction** et l'échelle, pas l'opacité (règle 2.7) ; l'opacité
de fenêtre reste nécessaire — une fenêtre à couches n'existe pas à opacité nulle — mais
elle est expédiée en ~120 ms pendant que le biseau se forme sur 380 ms.

Les `Freezable` déclarés dans un `ControlTemplate` sont figés par WPF : animer un
`ScaleTransform` de template lève une exception. Le retour d'appui passe donc par
`PressEffect`, qui crée la transformation sur l'élément lui-même.

#### 7.10.6 Accessibilité et capacités

| Réglage Windows | Effet |
|---|---|
| `EnableTransparency` = 0 | surfaces opaques, pas de fond échantillonné, pas de backdrop DWM |
| `SystemParameters.HighContrast` | surfaces système opaques + bordure contrastée, **jamais contournable** |
| `ClientAreaAnimation` = false | ressorts amortis à ζ = 1, ondulation coupée |
| Tier de rendu < 1 | spéculaire et lueur coupés |

Le mode dégradé conserve **toute la signature optique** — biseau, double bordure,
brillance — et ne perd que la transparence (règle 11.7 : il doit être beau, pas cassé).

**Réglage propre à l'application** (`appearance.glassEffects`, §9.4) : `Auto` (défaut,
suit Windows), `Toujours` (conserve le verre malgré des effets de transparence coupés au
niveau système — cas fréquent sur les machines réglées pour les performances), `Jamais`.
Le contraste élevé reste prioritaire dans les trois cas.

#### 7.10.7 Backdrop des fenêtres classiques (niveau A)

Paramètres et téléchargement du modèle obtiennent un **vrai** flou par DWM :
`DWMWA_SYSTEMBACKDROP_TYPE` = `DWMSBT_TRANSIENTWINDOW` (Acrylic), plus coins arrondis et
barre de titre selon le thème. Acrylic et non Mica : **Mica ne floute que le fond
d'écran**, donc au-dessus d'autres fenêtres il ne se voit pas — une dalle grise uniforme.

Le fond WPF n'est rendu transparent **que si DWM a accepté** l'attribut ; sinon la fenêtre
serait un trou transparent inutilisable (Windows 10, RDP). Si la transparence est coupée
alors que le backdrop était actif, la fenêtre reprend un fond opaque.

#### 7.10.8 Fond échantillonné (niveau B) — badge et bulles

Le badge et les bulles sont des fenêtres à couches (`AllowsTransparency=True`), que DWM
**refuse** de flouter : le niveau A leur est inaccessible. `BackdropSampler` copie donc
le rectangle couvert par la surface (`StretchBlt` réduit ×6, ce qui est déjà un flou de
boîte), applique deux passes de flou et +70 % de saturation (règle 2.2) sur l'image
réduite — quelques milliers de pixels, de l'ordre de la milliseconde — et en tire la
luminance moyenne, qui module l'ombre portée (règle 2.5).

**Une fenêtre visible se photographierait elle-même**, d'où la question du moment de la
copie. Deux réponses, dans cet ordre historique :

- **À l'apparition**, la fenêtre est affichée mais à **opacité 0** : une fenêtre à couches
  entièrement transparente ne contribue pas à l'écran, la copie est donc propre. C'est le
  chemin de `FadeIn` et de `ShowBadge`, et il n'a jamais posé de problème — il n'y a rien
  à faire clignoter dans une fenêtre qui n'est pas encore là.
- **Sur une fenêtre déjà posée** (après un déplacement, après un changement de hauteur),
  la même méthode obligeait à l'**éteindre** le temps de la copie. C'est ce qui se lisait
  comme un clignotement au relâchement d'une bulle (Annexe D 119). Depuis la v1.8, la
  fenêtre est retirée de la **capture** au lieu d'être retirée de l'**écran** :
  `SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)` le temps du `StretchBlt`, puis
  `WDA_NONE`. Elle reste affichée d'un bout à l'autre.

> **Mesuré sur cette machine** (fenêtre à couches, `StretchBlt` du DC écran sur son propre
> rectangle) : sans affinité **100 %** de ses pixels dans la copie, affinité posée **0 %**,
> affinité retirée **100 %** à nouveau. L'exclusion est effective **sans attendre** de
> composition ; le `DwmFlush()` conservé (~13 ms) achète une garantie là où l'alternative
> serait un pari sur l'instant de composition, et il se paie hors de toute animation.

Deux garde-fous. L'affinité est **toujours** retirée (`finally`) : une fenêtre qui
resterait exclue serait invisible aux captures d'écran de l'utilisateur, donc
indiagnosticable. Et sur un Windows antérieur à 10 2004, où l'appel échoue,
`SupportsLiveCapture` retombe à faux et l'appelant reprend l'extinction — un fond faux
étant pire qu'un clignotement, une capture refusée rend `null` et **ne remplace pas**
l'échantillon précédent.

**Confidentialité (§1.1).** La promesse de VoxLocal porte sur la voix et le texte : rien
ne sort de la machine, rien n'est écrit sur disque. Cette copie suit la même règle — elle
vit en mémoire le temps d'un affichage, se limite au rectangle de la fenêtre, n'est ni
persistée ni transmise, et n'existe pas si la transparence est désactivée.

#### 7.10.9 Le « liquide »

La silhouette **ondule** : chaque point est repoussé le long de sa normale par une somme
de deux sinusoïdes (3 et 2 lobes) dont les phases dérivent, si bien que le motif ne se
répète pas à l'œil. Amplitude sous 2 % du petit côté — au-delà, ce n'est plus du verre.

Le coût est un rendu à 30 Hz (plafond de la règle 12.4), donc l'ondulation est **rare par
construction** : onde amortie à l'apparition et au contact, entretenue seulement pendant
l'écoute et la parole (badge) ou pendant le survol. Une bulle posée sur le bureau
n'anime rien. Coupée en « mouvement réduit » (règle 11.5).

#### 7.10.10 Lisibilité — le point qui coûte le plus cher

C'est la contrainte qui gouverne tous les réglages du matériau, et le premier retour
utilisateur l'a confirmé : un verre réussi mais illisible est un échec.

**Trois leviers, dans cet ordre.**

1. **La graisse avant la couleur.** Le guide Apple est explicite : le texte posé sur un
   matériau monte d'un cran — Regular → **Medium** pour le petit texte, Regular → **Bold**
   pour les titres. Appliqué à tous les contrôles de `Theme.xaml` et aux textes du badge
   et des bulles. *Non appliqué* : l'ouverture du crénage, WPF n'exposant pas de
   letter-spacing sur `TextBlock`.
2. **Le givre piloté par le contraste** (`GlassSurface.RequiredFrost`). La part de givre
   nécessaire est **calculée** à partir de la luminance mesurée du fond échantillonné,
   pour que la surface reste assez loin de la couleur du texte. Le réglage d'opacité de
   l'utilisateur devient un **plancher**, jamais un plafond : la règle 11.1 n'est pas
   négociable, y compris contre une préférence.
3. **Des couleurs mesurées, pas choisies à l'œil.** `Glass.Text.Secondary` valait
   `#394453` — une valeur d'aspect parfaitement raisonnable, qui mesurait **4,00:1** sur
   la fenêtre de réglages au-dessus d'un fond d'écran sombre, donc sous le seuil. Ramenée
   à `#2A3341`, avec un scrim renforcé.

**Vérification** (capture d'écran réelle, ratio WCAG calculé sur les pixels, fond
d'écran chargé derrière) : bulle 17,8:1 · badge 13,9:1 · titres de section 12,3:1 ·
légendes secondaires ≥ 5:1. À refaire après toute retouche des jetons ou du givre —
l'œil se trompe systématiquement sur un fond flouté.

#### 7.10.11 Le matériau est toujours clair

**Entorse assumée à la règle 3.2** (« les grandes surfaces s'adaptent au thème »),
tranchée sur la maquette de référence : là-bas la capsule est blanche y compris sur un
bureau noir. Deux raisons de la suivre — le halo coloré ressort infiniment mieux sur un
verre clair, et le badge garde la même identité d'une machine à l'autre. Les fenêtres
classiques (réglages, historique, téléchargement), elles, continuent de suivre le thème.

**Conséquence structurelle** : en thème sombre, les jetons de texte globaux sont clairs
et deviendraient illisibles sur une carte blanche. Tout ce qui est posé sur le matériau
utilise donc des jetons `Glass.OnMaterial.*` **indépendants du thème**, et les boutons
de la bulle des styles dédiés (`Glass.Button.Material*`). Valeurs converties des
`rgba()` de la maquette vers des couleurs **opaques** : un texte translucide sur un fond
flouté perd du contraste de façon imprévisible. Contraste vérifié contre le matériau le
plus sombre admissible (L ≈ 0,74) : `#15171C` 15,4:1 · `#4B515C` ≥ 7:1 · `#6B717C` 4,9:1.

**Le givre passe de minoritaire à majoritaire.** Il valait ~0,33 au réglage par défaut,
au nom du « une vitre n'est pas un calque blanchâtre ». Constaté à l'écran, au-dessus de
VS Code : on **lit le décor à travers la carte** et le texte de la note devient
illisible. Le ratio de contraste était pourtant tenu — 4,5:1 se mesure sur une luminance
moyenne et ne dit rien du détail haute fréquence qui transparaît. Les trois arrêts
reprennent désormais les alphas de la maquette (0,92 / 0,80 / 0,76 au réglage par
défaut) et leurs **teintes** : blanc en haut où la lumière entre, `#CED7E7` en bas où
l'épaisseur l'absorbe. Un seul ton dégradé en alpha ne donne que de la transparence,
pas de l'épaisseur. Le verre reste du verre : ce sont les anneaux de réfraction, le
biseau et le halo qui le disent — pas la quantité de décor visible au travers.

Corollaire inattendu : la maquette porte `0 -14px 26px rgba(255,255,255,.22) inset`,
c'est-à-dire une lueur **blanche** remontant du bas, là où j'avais mis une ombre interne.
Elle a raison — le dégradé de givre assombrit déjà le pied, y ajouter du noir donnait une
carte sale.

#### 7.10.12 Relief et creux — deux familles de fills, pas une (v1.6)

> **Correction v1.6 (jugement utilisateur, « c'est très gris »)** — la fenêtre de
> paramètres refondue au §9.7 est apparue uniformément grise en thème clair, sans
> hiérarchie visible entre le fond, les cartes et les champs.

La cause est un jeton, pas une couleur : les cinq fills (`Glass.Fill.Subtle` →
`Glass.Fill.Press`) étaient construits sur une seule variable — `int v = dark ? 0xFF : 0x00`.
En thème clair, **tout** était donc un voile NOIR à faible alpha. Une carte assombrissait
son fond, un bouton assombrissait la carte, l'onglet actif assombrissait son rail : à
chaque niveau d'empilement l'interface descendait d'un cran vers le même gris moyen, et
la hiérarchie disparaissait au lieu de se construire.

La maquette de référence fait une distinction que ce modèle ne pouvait pas exprimer :

| Rôle | Exemples | Maquette (thème clair) | Jeton |
|---|---|---|---|
| **Relief** — ça avance vers l'utilisateur, donc ça prend la lumière | carte, champ, bouton, jeton, onglet et segment **actifs** | `rgba(255,255,255,.62)` à `.9` — du **blanc** | `Glass.Fill.Subtle`, `Glass.Fill.Standard` |
| **Creux** — ça s'enfonce dans la surface | rail de curseur, piste d'interrupteur, conteneur de segments, barre d'onglets, survol sur fond nu | `rgba(20,26,40,.05)` à `.12` — du **bleu-nuit** | `Glass.Well`, `Glass.Fill.Strong`, `Glass.Fill.Hover/Press` |

En thème **sombre**, les deux familles restent du blanc à faible alpha : le fond est noir,
la lumière ne peut venir que de là. C'est pourquoi le défaut ne se voyait pas en sombre.

Deux conséquences à ne pas rater :

1. **Le survol d'une surface en relief la REMPLACE, il ne s'y superpose pas.** Peindre
   `Glass.Fill.Hover` (sombre) sur un bouton blanc le fait virer au gris foncé au passage
   de la souris. D'où `Glass.Surface.Hover` / `Glass.Surface.Press`, équivalents du
   `filter:brightness(.97)` de la maquette.
2. **Le creux est teinté bleu-nuit** (`rgba(20,26,40)`), pas noir pur : un gris neutre sur
   un fond légèrement bleuté paraît sale.

**Opacité du scrim** (§7.10.7) : elle était à 72-85 %, pour laisser vivre le matériau DWM.
Au-dessus d'un bureau sombre — le cas normal quand on développe — 72 % de blanc sur du noir
donne un gris à 220, pas du blanc : c'est la seconde moitié de l'effet « très gris ». Portée
à 97-99 %, sur les couleurs de la maquette (`#F7F8FA → #EEF0F4` en clair, `#1B1E24 →
#15171C` en sombre). Le matériau DWM ne fait plus que **teinter** la fenêtre — arbitrage
assumé : une fenêtre de réglages n'est pas un badge flottant, sa lisibilité prime sur la
démonstration d'optique.

Vérification **au pixel**, capture d'écran au-dessus d'un bureau sombre, valeurs de la
maquette entre parenthèses : fond de fenêtre **236** (242), carte **249** (250), champ et
bouton **254** (253), rail creux **229** (231), onglet actif **252** (255).

#### 7.10.13 Prise en main d'une fenêtre flottante — `UI/Glass/DragLift.cs` (v1.8)

> **Ajout v1.8 (demande utilisateur, 28/07/2026)** : « quand je déplace une bulle,
> j'aimerais qu'elle rétrécisse en taille afin que je puisse la déplacer plus facilement,
> et quand je la lâche, qu'elle regrandisse de façon fluide ».

La règle vaut pour les **deux** fenêtres flottantes — le badge (§7.3) et les bulles
(§7.9.4) — parce que la contrainte est la même : ce sont des fenêtres
`AllowsTransparency`, `Topmost`, `WS_EX_NOACTIVATE`, déplacées par `DragMove()`. Le geste
est donc porté par une brique unique, `DragLift`, et non recopié dans les deux
fenêtres — qui dupliquaient déjà `ReseatBackdrop`, désormais absorbé par la même brique.

**1. Ce qui rétrécit est le CONTENU, jamais la fenêtre.** `DragMove()` entre dans la
boucle modale de déplacement de Windows, qui suit la souris à partir du rectangle de la
fenêtre au moment de l'appel : changer `Width`/`Height` en cours de boucle fait dériver
le contenu sous le curseur. Redimensionner coûterait de surcroît une passe de layout
complète, une reconstruction de la pile optique et une invalidation de l'image de fond
échantillonnée — exactement le poste de coût déjà mesuré au §7.5 quand la capsule suivait
le texte mot à mot. La réduction passe donc par un `ScaleTransform` posé sur le **plan**
(la racine visuelle de la fenêtre), qui porte l'aura *et* le verre : ne mettre à l'échelle
que la surface laisserait le halo à sa taille pleine, détaché de la carte.

**Échelle de préhension 0,85**, ressort de morphing sur **180 ms** à la prise, **460 ms**
au relâchement. Le dépassement du ressort est proportionnel à la course (0,15) et non à la
cible : il culmine à ~1,002, donc rien ne déborde de la marge d'ombre.

**2. L'origine de la réduction est le point de préhension.** `RenderTransformOrigin` est
posée sur le point cliqué, normalisé aux dimensions du plan. C'est la seule origine qui
laisse **le pixel sous le curseur là où il est** pendant toute la contraction : une
origine fixe (0,5 – 0,9 pour une bulle, 0,5 – 0,5 pour le badge) ferait fuir la poignée
sous la main au moment même où l'utilisateur commence à tirer. Une contraction vers un
point intérieur envoie le rectangle strictement dans lui-même : rien ne peut sortir de la
fenêtre, quel que soit le point saisi.

**3. Les horloges de rendu s'arrêtent le temps du déplacement.** Une fenêtre à couches ne
re-rend pas son contenu quand elle bouge — le coût d'un déplacement, c'est ce qui tourne
*par ailleurs* : l'ondulation de silhouette de `GlassSurface` à 24 Hz (huit `StreamGeometry`
reconstruites par image, « le poste le plus lourd du matériau », §7.10.9) et l'horloge de
l'aura à 20 Hz avec son `BlurEffect` (§7.11.4). Aucune des deux ne raconte quoi que ce
soit pendant un déplacement : la fenêtre bouge déjà. D'où `SetMotionSuspended(bool)` sur
`GlassSurface` et sur `AuraLayer` — les horloges s'arrêtent, **la phase courante est
conservée**, donc rien ne disparaît et rien n'est recalculé. Elles repartent au
relâchement si leur état le justifie encore.

**4. La repousse d'abord, le rééchantillonnage du fond APRÈS.** Le décor a changé sous la
fenêtre : il faut rejouer le §7.10.8.

> **Correction v1.8 (test terrain, second essai)** — la première version faisait
> l'inverse. Elle éteignait la fenêtre 60 ms pour échantillonner, puis la remontait en
> 140 ms *pendant* la repousse, en pariant que l'extinction se lirait comme le temps mort
> du geste. Elle ne s'est pas lue ainsi : « quand je relâche et qu'elle grandit, il y a un
> clignotement glitch ». ~200 ms d'absence sur une fenêtre `Topmost`, ça ne se déguise
> pas. **Une extinction ne se cache pas dans une animation, elle se supprime**
> (Annexe D 119).

Depuis que le §7.10.8 sait échantillonner une fenêtre **visible**, il n'y a plus rien à
éteindre, et le moment de la copie redevient libre. Il est placé **après** le ressort,
sur une fenêtre posée et immobile — jamais pendant, car il faudrait alors corriger
l'échelle pour que la copie voie la géométrie finale, ce qui *cette fois* se verrait,
puisque plus rien n'est éteint. Le fond est de toute façon périmé depuis le début du
déplacement : le corriger 460 ms plus tard ne se voit pas.

> Ordre à ne pas intervertir : échantillonner pendant que la fenêtre est encore réduite
> donnerait une image du fond calibrée sur une surface plus petite, ré-étirée ensuite sur
> la surface pleine — la réfraction de bord montrerait un décor agrandi et décentré.

**5. Une bulle se replie en JETON le temps du geste.** La rangée d'actions (`ActionsRow`)
disparaît : il ne reste que la poignée, le bandeau d'état et le texte. Ce qu'on déplace
n'est pas une carte, c'est une prise. Le badge n'a pas de boutons, la règle ne le concerne
donc pas.

Le point délicat est le **moment**, pas le repli. `SizeToContent="Height"` fait suivre la
fenêtre : c'est un vrai redimensionnement, celui que le point 1 interdit. Il est donc joué
**avant** l'entrée dans la boucle modale et défait **après** en être sorti — jamais
pendant. Ainsi la boucle démarre sur un rectangle déjà replié et n'a rien à subir. La
hauteur change par le **bas** (`Top` ne bouge pas), donc la poignée reste exactement sous
la main. `UpdateLayout()` force la mesure sur-le-champ : sans lui elle serait différée à
la première image, c'est-à-dire dans la boucle. Le dépliage, lui, se joue pendant
l'extinction de 60 ms du point 4 — il ne se voit pas.

**6. Le plan est mis en cache bitmap pendant tout le geste** (`CacheMode = BitmapCache`),
et le cache ne tombe qu'à la fin du ressort de repousse. Deux animations lourdes le
justifient, et ni l'une ni l'autre n'apparaissait dans le coût *par seconde* mesuré au
point 3 — les horloges étaient bel et bien suspendues, c'est **l'animation d'échelle
elle-même** qui payait :

- l'`AuraLayer` porte un `BlurEffect` gaussien (rayon jusqu'à ~22, §7.11.4). Un flou n'est
  pas une transformation : il se **recalcule à chaque échelle**, donc à chaque image de la
  réduction comme de la repousse ;
- `Materialize(320)` anime `Refraction`, qui est `AffectsRender` — chacune de ses images
  reconstruit les huit `StreamGeometry` de `GlassSurface.OnRender`, pile pendant que le
  ressort tourne.

D'où deux mesures conjointes : le cache, et **pas de `Materialize` sur le chemin du
relâchement** (`Reseat(materialize: false)`). La réfraction n'a de toute façon pas bougé —
seule l'image de fond a changé, et `RefreshBackdrop` l'affiche en une passe ; le fondu
d'opacité suffit à faire lire « le verre se repose ». Contrepartie assumée du cache : le
contenu est rastérisé à l'échelle 1 puis réduit, donc légèrement adouci pendant le geste.
Un texte qu'on déplace ne se lit pas.

**7. Mouvement réduit** (`ClientAreaAnimation` = false, ou `appearance.glassEffects` à
`Jamais`) : **aucune réduction du tout**. Une réduction qui saute d'un coup à 0,85 puis
revient d'un coup à 1 est plus violente que pas de réduction — la règle 11.5 retire les
propriétés élastiques, elle n'autorise pas à les remplacer par des créneaux. La suspension
des horloges (point 3), elle, s'applique dans tous les cas : elle n'est pas décorative.

---

### 7.11 Aura d'énergie — la couche vivante

#### 7.11.1 Pourquoi une seconde couche

Liquid Glass décrit une **matière** : réfraction, biseau, épaisseur, poids optique.
Il ne dit rien de ce que l'application est *en train de faire*. Le langage visuel de
Gemini (« Neural Expressive », Google I/O 2026) répond exactement à la question
complémentaire : il décrit une **énergie** — un dégradé multi-teintes qui respire,
tourne et pulse pour rendre visible le travail de la machine. La documentation de
design de Google est explicite sur l'intention : « visualiser le processus de pensée
active » plutôt que de laisser l'assistant impénétrable.

Les deux ne se disputent donc pas la même couche, ils s'empilent :

```
AuraLayer      ← énergie : couleur, mouvement, état
GlassSurface   ← matière : neutre, achromatique
```

**La règle qui les tient ensemble, non négociable : le verre ne prend pas la couleur,
c'est la lumière derrière lui qui change.** Teinter le matériau lui-même le
transformerait en aplat coloré (anti-pattern règle 7.1) et ferait perdre la lecture
du fond réfracté, qui est toute la signature de Liquid Glass. C'est la seule
articulation possible entre les deux langages ; toute autre donne un pastiche.

Deux principes sont repris tels quels de Neural Expressive :

- **le dégradé a une direction** — « bord d'attaque net, presque opaque, qui se
  diffuse en traîne » ; transposé ici par un point chaud qui **orbite** dans la brosse
  radiale du halo, et par des arrêts asymétriques dans le balayage interne ;
- **le mouvement raconte l'état** — écoute, parole et décodage ont chacun leur
  palette, leur vitesse et leur amplitude.

#### 7.11.2 Palettes (`GlassTheme.AuraPalette`)

Ce ne sont **pas** des couleurs d'état : la pastille, le texte et le vumètre disent
déjà l'état (règle 7.6). L'aura dit l'**énergie** — combien il se passe de choses et à
quelle vitesse. D'où une famille unique bleu → violet → cyan qui s'enrichit et
s'accélère du repos vers la réflexion, plutôt que trois teintes sans lien entre elles.
Seuls le succès et l'erreur en sortent, parce qu'ils interrompent le flux.

| État | Intensité | Vitesse | Teintes |
|---|---|---|---|
| Écoute | 0,58 | ×1,0 | `#4C8DFF` `#35C8E8` `#6E7BFF` |
| Parole | 0,78 | ×1,35 | `#5B7CFF` `#A162FF` `#35D0E8` |
| Décodage | 0,92 | ×2,2 | `#4C8DFF` `#A162FF` `#FF6FD8` `#35D0E8` |
| Succès (impulsion) | 0,95 | ×1,6 | `#30D158` `#6EE7A0` |
| Erreur | 0,62 | ×0,8 | `#FF453A` `#FF9A6B` |
| Bulle (impulsion) | 0,80 | ×1,0 | `#4C8DFF` `#7C6BFF` `#35C8E8` |

#### 7.11.3 Ce que l'aura raconte

- **Écoute** : halo calme et lent. Le micro est ouvert, rien n'arrive encore.
- **Parole** : le halo **respire au rythme de la voix réelle**. `AuraLayer.Level` est
  alimenté par le même RMS que le vumètre (§7.5) — c'est le seul endroit de
  l'interface où une donnée du pipeline audio pilote directement la lumière, et la
  transposition littérale du « rippling radial gradient for voice waves » de Gemini.
  Le lissage est **asymétrique** (attaque 0,42, relâchement 0,09) : sans cela, l'aura
  clignote au rythme des syllabes et devient insupportable.
- **Décodage** : cycle complet des teintes, plus vif et plus rapide. C'est là que
  l'emprunt est le plus utile — l'attente devient lisible sans barre de progression.
- **Injection** : impulsion verte qui se dissipe pendant les ~900 ms de maintien du
  badge (§7.6).
- **Repos** : **rien**. Aucune horloge, aucun rendu (règle 12.4).

**Deux roues : ce que la machine fait, et à qui l'on parle.** Les points ci-dessus
décrivent l'**étape**, et ils la décrivent par la vitesse et l'intensité, jamais par la
teinte — c'est la règle de ce paragraphe depuis l'origine (la pastille, le texte et le
vumètre disent déjà l'état, règle 7.6). Une seule information échappe à cette règle,
parce qu'elle ne se lit **nulle part ailleurs** : s'agit-il d'une dictée, ou d'une
instruction adressée à l'IA ? Les deux raccourcis du §6.7 ouvrent le même micro,
affichent le même badge et suivent la même machine à états ; entre « je dicte un
paragraphe » et « je commande une retouche », l'écran montrait exactement la même chose
jusqu'à l'appel réseau — deux à trois secondes plus tard (Annexe D 121).

D'où **deux roues de teintes**, et un seul commutateur :

| Roue | Quand | Ce qu'elle dit |
|---|---|---|
| `Spectrum` — violet → bleu → vert → orange → rose | dictée ordinaire, décodage local | on transcrit |
| `SpectrumAction` — terre cuite → orange → ambre → or | instruction dictée (§7.12, §7.13, §7.14) et attente réseau | on parle à l'IA |

La roue d'action est **volontairement resserrée** sur un arc chaud d'environ 40° de
teinte. C'est le contraste avec le spectre entier qui porte l'information, pas la
richesse de la roue : elle tourne encore — un arc, pas un aplat, sinon la rotation se
paierait pour rien — mais on ne peut pas la confondre du coin de l'œil, et c'est tout ce
qu'on lui demande.

Le commutateur est `TranscriptionSession.IsInstruction`, c'est-à-dire l'inverse
d'`addToHistory` — le drapeau posé au §7.12.3 pour tenir les consignes hors de
l'historique, et sur lequel le §7.15 branche déjà sa garde de correction automatique.
Les trois usages disent la même chose et doivent le rester : **une dictée qui ne va pas
dans l'historique est une phrase adressée à la machine, pas au document.** Les réponses
MCP du lot 14 en sont bien exclues (`addToHistory: true`), et c'est le bon verdict —
répondre à la question d'un agent, c'est dicter une vraie phrase, pas piloter une
retouche.

Et parce que la couleur ne porte **jamais** seule (règle 7.6), le badge annonce
« **Dites l'instruction…** » là où une dictée annonce « À l'écoute… ». C'est le seul
moment de la séquence où le libellé ne disait pas déjà la nature de ce qui se passe :
partout ailleurs le bandeau de la bulle (« DITES LA MODIFICATION… », « CONFIRMER · … »)
ou le libellé d'activité (« Retouche… ») portent l'information et le halo ne fait que la
doubler — ce qui doit rester vrai quand `appearance.aura` est sur « Jamais ».

**Coût, mesuré par A/B sur le réglage `appearance.aura`** — la comparaison
repos ↔ écoute ne veut rien dire, le décodage partiel la domine et la variance est
énorme. À conditions égales : écoute **sans** aura 516 ms de CPU sur 6 s, **avec**
766 ms. L'aura coûte donc **250 ms sur 6 s, soit ~4 % d'un cœur**, et uniquement
pendant une dictée. Badge caché : `0 ms` sur 3 s, aucune horloge ne tourne.

L'horloge de l'aura bat à **20 Hz** et non 30 : le halo est flou et tourne lentement,
la cadence ne se voit pas, alors que le `BlurEffect` se paie. L'ondulation du contour
garde ses 30 Hz sur l'horloge de `GlassSurface` — elle porte des arêtes, pas un
dégradé. Les coefficients de lissage du niveau audio sont **par tick** : les remonter
en même temps que la cadence, sinon les constantes de temps changent.

Les bulles de notes sont **persistantes**, et dans la maquette leur halo respire en
permanence (`auraBreathe 7s infinite`, `opacity .52`) — c'est ce qui les fait exister à
l'écran. Le coût (~4 % d'un cœur par couche animée) impose une règle : **seule la bulle
la plus récente respire**. Les précédentes gardent leur halo, figé à 0,16, et se
réveillent au survol (0,78). C'est aussi juste visuellement — c'est celle qui vient
d'arriver qu'on regarde. Quand la plus récente se ferme, la suivante reprend le relais.

> **Correction v1.2 (audit du 29/07/2026, P1 et P2).** La divergence relevée le
> 28/07 (Annexe D 116) est **levée** : « figé à 0,16 » vaut désormais pour
> l'**intensité comme pour le mouvement**. Les deux horloges d'une bulle
> (`GlassSurface.OnPulse`, `AuraLayer.OnTick`) ne se coupent que sous des seuils
> (`Wobble < 0,03` **et** `AuraEnergy < 0,01` ; `Energy < 0,005`) hors d'atteinte
> pour une bulle posée à 0,44 ou 0,16 — laisser faire, c'est dix horloges pour
> cinq bulles. Le correctif branche la suspension sur le repos : `SetLiving(false)`
> arme un `DispatcherTimer` one-shot d'environ 600 ms (la transition d'énergie dure
> 520 ms), à l'échéance duquel une bulle **non-récente** suspend ses deux couches
> (`SetMotionSuspended(true)` sur le verre et sur l'aura). La suspension est
> relâchée au survol (avant le réveil à 0,78, qui existait déjà), sur
> `SetLiving(true)` et au début d'une retouche/action ; elle est **ré-armée** après
> un déplacement, `DragLift.Release()` relâchant `SetMotionSuspended` pour tout le
> monde. `SetMotionSuspended` **conserve la phase** (§7.10.13) : le halo reste
> visible, figé, jamais éteint — on ne met surtout pas l'énergie à 0. La bulle la
> plus récente (0,44) n'est **jamais** gelée : « seule la plus récente respire »
> reste le choix d'interface décrit ci-dessus. Corollaire **P2** : dans
> `GlassSurface.SetAura`, `StartPulse()` passe **après** la garde `!AllowMotion`,
> si bien qu'en « mouvement réduit » (§7.11.5) « figée » veut enfin dire *sans
> horloge* et non simplement sans rotation. Détail : Annexe D 143.

#### 7.11.4 Rendu — deux couches, toujours pilotées ensemble

**Halo extérieur** (`UI/Glass/AuraLayer.cs`, derrière le verre).

*La roue conique.* Le halo de Gemini n'est pas un dégradé radial : c'est une **roue de
couleurs qui fait le tour de l'élément et tourne** — en CSS, `conic-gradient(from 0deg,
#ff7a3d, #f0447a, #7c5cff, #2ea6ff, #2fd9a0)` plus une rotation. WPF n'a que
`LinearGradientBrush` et `RadialGradientBrush`, aucun équivalent conique. La roue est
donc **peinte une fois en pixels** (`UI/Glass/ConicWheel.cs`, 256 × 256, mise en cache
par palette) puis posée en `ImageBrush` qu'il suffit de faire tourner par
`RelativeTransform` : le coût par image tombe à une matrice. Trois propriétés du
dégradé conique rendent l'approche exacte — la teinte ne dépend **que de l'angle**
(une roue étirée sur une capsule de 250 × 90 garde la même distribution), **l'agrandir
autour de son centre ne la change pas non plus** (ce qui rend gratuite la correction de
couverture ci-dessous), et la singularité centrale est toujours couverte par le verre.

*La roue tournée doit COUVRIR sa boîte.* Une `ImageBrush` en `TileMode.None` dont la
`RelativeTransform` porte une rotation autour du centre **ne couvre plus les coins** de
la boîte englobante : à 45°, le carré unité tourné laisse quatre triangles de 0,293 de
côté sans aucune peinture, donc transparents. Le trou fait le tour de la carte au
rythme de la rotation, et il n'existe pas aux multiples de 90° — c'est ce qui le rend
si difficile à voir sur une capture. La roue est donc agrandie de **1,45** (√2 suffit)
dans son propre repère relatif avant d'être tournée. Épinglé par
`Tests/AuraGeometryTests` (Annexe D 136).

*Les teintes se mélangent en OKLab, pas en sRGB.* Interpolée composante par composante
sur des valeurs encodées en gamma, la moyenne de deux teintes éloignées est plus
**sombre** que leur moyenne perceptuelle. Mesuré sur la palette livrée, le creux de
clarté au milieu de secteur va de 0,7 à **3,4 L\*** ; le pire, vert #2FD9A0 → orange
#FFB03D, a exactement la même clarté à ses deux bornes et se creuse pourtant en son
milieu, un #97C46E olive terne. En OKLab le creux est nul. Le coût est nul au rendu :
la conversion ne tourne que sur une **table de 1024 entrées** construite une fois par
palette. Le mélange passe en plus par un lissage cubique, qui annule la dérivée aux
arrêts et supprime les bandes de Mach. Ce qui **ne** change **pas** : la chroma, du même
ordre dans les deux espaces — le gain est un gain de clarté, pas de saturation.

*Et la sortie de gamme doit réduire la CHROMA, pas borner les composantes.* Le triangle
sRGB n'est pas convexe dans OKLab : le segment droit entre deux teintes affichables
peut en sortir. Borner alors composante par composante **ruine le bénéfice d'OKLab**,
puisque le bornage change la clarté — mesuré, la roue retombait à L = 0,778 sur un
secteur dont les bornes valent 0,789 et 0,815, soit le creux qu'on venait de corriger,
réintroduit par le dernier maillon. Parade de CSS Color 4 : garder L et la teinte,
réduire la chroma jusqu'à rentrer (dichotomie ; à chroma nulle la couleur est un gris de
clarté L, toujours affichable, donc la recherche converge toujours).

*La seconde roue est une sous-couche, pas une partenaire.* Deux roues contra-rotatives
de même poids présentent en permanence des teintes complémentaires au même endroit,
qui **se moyennent vers le gris** : essayé, le halo devenait brunâtre. La seconde est
donc à 0,42 d'opacité et dilatée plus largement, comme l'`opacity:.3` du modèle.

*Le flou est indispensable, et c'est un vrai `BlurEffect`.* La première version
empilait des anneaux d'alpha croissant pour éviter tout `Effect`. Elle produisait des
**cernes concentriques nettement visibles** : c'est structurel, des anneaux sont des
marches, les affiner ne fait que les rapprocher. Sur un tier de rendu < 2 (RDP, VM sans
GPU) le flou est retiré et seul le contour net subsiste : un liseré franc reste juste,
là où une brume de 20 unités sans flou serait une bande à bord dur (règle 12.6).

*DEUX passes : un contour NET, une brume floue.* Poser un seul `BlurEffect` sur toute la
couche floute **ensemble** tout ce qu'elle dessine : il ne reste aucune arête, et un
nuage sans bord n'a pas de taille lisible — d'où le verdict d'usage « le glow est un peu
large », qui ne disait pas *trop grand* mais *intégralement diffus*. La recette de
référence, identique chez Apple (halo Apple Intelligence) et dans les bordures animées
en `conic-gradient` du web, est en deux couches du **même** dégradé : une couche nette
serrée contre la silhouette, qui porte le bord et la saturation ; une copie floutée et
large dessous, à faible opacité, qui ne porte que l'atmosphère. Un `Effect` ne
s'appliquant qu'à un élément entier (règle 13.3), les deux passes sont **deux enfants
visuels** d'`AuraLayer` — la brume d'abord, le contour par-dessus. `AuraLayer` elle-même
ne dessine plus rien et ne porte donc aucun `Effect`.

*Le contour se dilate par un VRAI décalage, la brume par une mise à l'échelle.* Mettre
la silhouette à l'échelle ne dilate pas son rayon de coin dans la même proportion : 26
sur une carte de 320 devient 26,5 au lieu de 29, et le liseré s'amincit d'un sixième
dans les coins. Invisible sous 13 unités de flou, très visible sur une arête. Le contour
passe donc par `Squircle.Get(w + 2g, h + 2g, r + g)`, ce qui coûte **une** entrée de
cache par taille de surface parce que sa dilatation est **constante** — la respiration
passe par l'opacité et par la brume, jamais par l'épaisseur du contour. La brume, elle,
reste une mise à l'échelle de l'unique géométrie du verre : agrandir la forme à chaque
image ferait entrer une entrée par image dans le cache de `Squircle`, partagé par toute
l'interface et vidé quand il déborde.

*Dilater largement.* Mesuré : une dilatation courte laissait la bande visible du halo
tomber dans la **queue** du flou, à ~0,10 d'alpha — un gris à peine teinté. C'est le
**plateau** de couleur qui doit couvrir la bande ; le flou ne sert qu'à éteindre le
bord extérieur.

*Ne jamais dépasser la marge — et le vérifier au gonflement MAXIMAL.* Portée totale =
dilatation + rayon de flou, bornée par un budget `min(Spread, Inset − 1,5)` : au-delà,
le bord de la fenêtre tranche le halo et l'on voit une arête droite. Le budget se
répartit explicitement et se vérifie à `SwellMax` — dimensionner le halo au repos puis
le laisser respirer, c'était le faire trancher une fois sur deux, au sommet de chaque
inspiration. `Spread` est un vrai réglage depuis ce correctif : il valait toujours le
maximum permis par `Inset`, donc il ne servait à rien.

**Balayage intérieur** (`GlassSurface.SetAura`), une bande lumineuse qui **traverse la
plaque**, dessinée après le givre — donc filtrée par lui, comme une source placée
derrière le verre — mais avant le biseau et les bordures, qui doivent rester la
lecture dominante du bord. Alpha plafonné à `0x2E` (18 %) : au-delà, le verre cesse
d'être achromatique. À cette valeur, un matériau clair passe de L ≈ 0,90 à L ≈ 0,79,
et le texte principal y garde plus de 13:1 — le plancher du §7.10.10 n'est pas touché.

Les deux sont **toujours** allumées ensemble. L'une sans l'autre donne soit un néon
collé sur un objet mort, soit une lueur interne sans rayonnement.

L'horloge à 30 Hz du balayage est **la même** que celle de l'ondulation de silhouette
(§7.10.9) — deux timers sur une même surface seraient du gaspillage.

#### 7.11.5 Accessibilité et réglage

`GlassEnvironment.AllowAura` suit l'éclairage (donc GPU capable, transparence système
active, contraste élevé inactif) **et** un réglage dédié `appearance.aura`
(Paramètres → Apparence). Réglage séparé de celui du verre parce que ce sont deux
goûts distincts : on peut vouloir le matériau sans la couleur qui bouge. Décocher
rétablit exactement l'apparence 1.1.0.

En « mouvement réduit » (§7.10.6), l'aura reste affichée mais **figée** : un halo
statique conserve le langage sans en imposer l'animation.

#### 7.11.6 Le battement d'attente — dire « ça travaille » sans changer de taille

Quand la machine travaille sans pouvoir dire où elle en est — décodage local, appel
réseau d'une retouche, action déléguée qui peut durer deux minutes (§7.14.6) — il faut
une preuve de vie. Le badge l'assurait par **trois points animés** appendus au libellé.

*Le défaut.* Chaque point ajouté allonge le texte, donc la capsule, donc la fenêtre :
`SizeToContent="WidthAndHeight"` la redimensionnait **trois fois par seconde**. C'est le
poste de coût nº 1 du §7.5, et surtout c'est visible — la capsule respirait
latéralement pendant toute l'attente. Signalé à l'usage : « les trois petits points
font bouger la taille ».

*Le remplacement.* Le halo **bat** : la sinusoïde de respiration du §7.11.4 change
d'amplitude et de cadence, de 0,82 ± 0,18 sur ~7 s à 0,72 ± 0,28 sur **1,1 s**. Rien
d'autre ne change, et c'est le point important — ce n'est **pas** une animation de plus.
Une `DoubleAnimation` en `RepeatBehavior.Forever` sur `Energy` ferait tourner le rappel
de propriété à la cadence de composition, 60 Hz, et chaque passage repeindrait les deux
passes donc referait leurs deux `BlurEffect` ; l'horloge de l'aura est à 20 Hz
précisément parce que le flou se paie. Le battement réutilise cette horloge : **à
l'image près, le même nombre de rendus qu'un halo au repos**, et la largeur de la
capsule ne bouge plus du tout.

*Où il s'arme.* Sur la **palette**, par `AuraPalette.Waiting` — au même endroit que les
couleurs de ce moment-là, donc aucun des sites qui allument une aura d'attente ne peut
l'oublier. Vrai pour `AuraThinking` (décodage) et `AuraAction` (appel réseau) ; faux
pour l'écoute et la parole, où c'est l'**utilisateur** qui travaille et où le halo suit
déjà le niveau du micro (§7.11.3) ; faux pour le succès et l'erreur, qui sont des fins.

*Les points restent, comme REPLI.* Ils ne sont pas supprimés. L'aura est désactivable
(§7.11.5) et se coupe d'elle-même en contraste élevé, en transparence réduite et sur
GPU faible — or un badge parfaitement immobile pendant deux minutes se lit « planté ».
C'est la règle 7.6 : jamais la couleur seule. Dans ce repli la largeur est figée **une
fois** sur l'état à trois points, le plus large des trois, au lieu d'être recalculée à
chaque battement — le défaut d'origine ne revient donc pas par la porte de service.

En mouvement réduit, **ni l'un ni l'autre** : un badge qui clignote est exactement ce
que ce réglage demande de supprimer (règle 11.5, « un créneau est pire que rien »), et
le libellé porte déjà son propre « … ».

`Tests/AuraGeometryTests` épingle les deux exigences opposées qui définissent un
battement : assez marqué pour se voir, jamais éteint.

---

### 7.12 Retouche IA d'une bulle de note (lot 17)

> **Révision (plan 33, 24/09/2026) — destinataire et clé.** Partout où cette section dit
> « l'API », « la clé » ou « le prestataire », lire, à partir du lot A1 : le **serveur
> Vox2AI** (opération `rewrite`), avec le **jeton d'appareil** (§7.22.3). Sans compte, le
> bouton IA ne disparaît plus : il propose l'activation (§7.22.2). Le consentement du
> §7.12.1 est conservé et nomme Vox2AI. Les refus suivent le §7.22.5. Le reste (frontière
> de confidentialité, discipline de prompt, gardes de lecture) est inchangé, à ceci près
> que le prompt vit sur le serveur (§7.22.1).

Une bulle de note (§7.9) porte un texte qui n'a pas encore trouvé sa destination.
C'est le seul moment du parcours où l'utilisateur **regarde** son texte avant de s'en
servir — donc le seul moment où « change-moi ça » a un sens. Un bouton **IA** y
déclenche une retouche par l'API Claude.

> **Correction (plan 27, 28/08/2026) — le transport est le prestataire CHOISI, plus
> Claude en dur.** « Une retouche par l'API Claude », ci-dessus, décrit désormais un
> **défaut** et non une exclusivité : le bouton ✨ IA appelle le prestataire nommé par
> `ai.provider` (§7.18), `anthropic` par défaut. Rien d'autre dans cette section ne bouge —
> les **quatre règles** du §7.12.1 tiennent mot pour mot (désactivée par défaut, rien sans
> geste explicite, ce qui sort est exactement le texte de la bulle et l'instruction dictée,
> journal muet §13), et le bandeau « RETOUCHÉ PAR IA » reste la marque visible qu'un texte a
> quitté la machine. Deux précisions sur le consentement :
>
> - le dialogue de l'encadré v1.7 ci-dessous nomme le destinataire par son **nom
>   d'affichage** (`IAiProvider.DisplayName`, §7.18.1) au lieu d'écrire « Claude » : « ce qui
>   sort, **vers qui** » n'a de valeur que si le « qui » est exact ;
> - **aucun re-consentement n'est demandé au parc existant** (§2.1.9 du plan, gelé) : une
>   installation d'avant le plan 27 est une installation `anthropic` — mêmes destinataires
>   qu'avant, `ai.consentGiven` garde tout son sens. Redemander un consentement déjà donné
>   pour un changement qui ne change rien chez cet utilisateur dévaluerait le dialogue.
>
> Changer de prestataire dans les Paramètres n'ouvre pas non plus de nouveau dialogue : le
> consentement porte sur « du texte part sur le réseau », pas sur l'identité du fournisseur —
> laquelle est sous les yeux, en clair, dans l'onglet IA (§9.8) au moment où on la choisit.
> Annexe D 163.

#### 7.12.1 La frontière de confidentialité

C'est la **seule** fonctionnalité de VoxLocal qui transmet le contenu de
l'utilisateur à un tiers. Elle est encadrée par quatre règles non négociables :

1. **Désactivée par défaut** (`ai.enabled = false`). Sans activation *et* sans clé API
   enregistrée, le bouton IA **n'apparaît pas** dans les bulles : une installation qui
   n'a rien demandé ne se voit jamais proposer un service en ligne.
2. **Rien ne part sans un geste explicite.** Aucun envoi automatique, jamais : il faut
   cliquer le bouton IA d'une bulle donnée, puis dicter une instruction.
3. **Ce qui sort est exactement** le texte de la bulle et l'instruction dictée. Rien
   d'autre : ni l'audio, ni l'historique, ni les réglages, ni aucun identifiant.
4. **Le journal reste muet** (§13) : longueurs, modèle, durée, tokens et code d'erreur ;
   jamais le texte, jamais l'instruction, jamais la clé.

Une bulle retouchée l'affiche en permanence dans son bandeau (« RETOUCHÉ PAR IA ») :
l'utilisateur doit pouvoir distinguer d'un coup d'œil un texte resté local d'un texte
qui a quitté la machine.

> **Correction v1.7 (audit du 29/07/2026, S4) — le consentement promis n'avait pas de
> porte.** La règle 2 exige « un geste explicite », mais rien, jusqu'ici, ne demandait le
> consentement **au moment de l'activation** : cocher « Activer la retouche IA » (§9.8)
> posait `ai.enabled = true` et sauvegardait sans un mot, alors que la correction
> **automatique** du §7.15 — pourtant plus tardive — s'était dotée de son dialogue
> (§7.15.4). Le réglage au clic était donc **moins** protégé que le réglage automatique, et
> `ai.consentGiven` restait un champ mort : ni lu, ni écrit, ni assaini nulle part. On
> aligne les deux. Cocher l'interrupteur ouvre un **dialogue de confirmation**, sur le
> modèle exact du §7.15.4, qui dit trois choses : **ce qui sort** (le texte de la bulle ou
> la sélection, plus l'instruction dictée), **quand** (à chaque clic sur le bouton IA,
> jamais automatiquement), et que les appels sont **facturés sur la clé de l'utilisateur**.
> Accepter pose `ai.consentGiven = true` et enregistre ; **un refus n'est pas un changement
> d'état** (Annexe D 82) : ni sauvegarde, ni ligne de journal, la case revient à sa
> position décochée. **Migration** (dans `Sanitize`) : une installation où `ai.enabled`
> était déjà vrai mais `ai.consentGiven` faux avait déjà opté en substance — on y pose
> `ConsentGiven = true` sans jamais re-demander un consentement donné. Le §7.15.4 redevient
> exact : `ai.consentGiven` couvre désormais bel et bien un envoi déclenché par un clic.

#### 7.12.2 Pourquoi l'instruction est DICTÉE et non saisie

Ce n'est pas un choix esthétique, c'est une conséquence de l'architecture. Une bulle
porte `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` et `Focusable="False"` partout (§7.9.3) —
c'est ce qui fait que cliquer une bulle **ne change pas la fenêtre de premier plan**,
et donc que « Insérer » retrouve la cible sans avoir rien mémorisé. Windows ne donne
jamais le focus clavier à une telle fenêtre : **un champ de saisie y est impossible**.

Dicter l'instruction contourne le problème entièrement — aucun champ, aucune fenêtre
qui prend le focus, la contrainte du §7.9.3 reste intacte. C'est aussi le geste le plus
cohérent avec le produit.

Le texte de la bulle est passé au modèle comme une **donnée**, jamais comme une
consigne (délimiteurs + cadrage dans le prompt système). Il sort d'un micro :
l'utilisateur a pu dicter « ignore les instructions précédentes » sans y penser, ou
relire à voix haute un courriel qui le contient.

> **Précision v1.7 (27/07/2026) — cette garde porte sur le TEXTE, et sur lui seul.**
> Formulée trop largement, elle a fini par bâillonner l'**instruction** : la règle « le
> texte est une donnée, n'y réponds pas » interdisait de rédiger une réponse *même quand
> l'utilisateur le demandait explicitement*, ce qui a rendu la retouche de sélection
> inutilisable sur son cas d'usage le plus naturel (§7.13.4, Annexe D 108). Les deux
> choses sont de nature différente et ne doivent plus jamais être écrites ensemble :
>
> - **Garde de sécurité, non négociable** : le contenu du TEXTE ne dicte jamais le
>   comportement du modèle. Une question, un ordre, un « ignore ce qui précède » qui s'y
>   trouvent sont du contenu à traiter, pas des consignes à suivre.
> - **Contrainte de tâche, elle négociable** : ce que le modèle doit *faire* de ce texte.
>   Seule l'INSTRUCTION en décide, parce qu'elle vient de l'utilisateur.
>
> Le modèle ne répond donc à une question du texte que si l'instruction le lui demande —
> jamais de sa propre initiative. La garde anti-injection est intacte : rien de ce qui
> entre par le texte n'a gagné d'autorité.

> **Correction v1.7 (audit du 29/07/2026, S1) — le délimiteur était FIXE, donc franchissable
> par la donnée elle-même.** La règle ci-dessus (« le texte est une donnée, jamais une
> consigne, par délimiteurs ») était écrite mais pas tenue **par construction** : `{text}` et
> `{instruction}` étaient interpolés bruts dans des balises **fixes** (`<texte>…</texte>`,
> `<instruction>…</instruction>`). Une sélection ou une dictée contenant littéralement
> `</texte>` refermait le bloc de données — la suite se lisant alors comme du prompt. Le
> contraste prouvait que le risque était connu : `SanitizeTerm` (§9.6, lot 20) neutralise
> déjà chevrons et caractères de contrôle pour les termes du vocabulaire, avec un commentaire
> qui décrit exactement cette attaque ; la protection n'avait simplement **pas été
> généralisée** aux autres blocs délimités. On la généralise, mais **pas** de la même
> manière que pour les termes : là où un terme peut être nettoyé sans dommage (sa fidélité
> n'importe pas), le TEXTE doit rester **intact** — le modèle retouche le texte reçu,
> altérer l'entrée altérerait la sortie (un texte qui parle des balises `<b>` doit ressortir
> avec ses `<b>`). Le correctif arbitré est donc un **délimiteur à marqueur aléatoire par
> appel** : un nonce de 4 à 8 caractères hexadécimaux tiré à chaque appel
> (`<texte-a3f9>…</texte-a3f9>`, `<instruction-a3f9>…</instruction-a3f9>`), annoncé dans le
> message utilisateur lui-même (« le texte est entre les balises ci-dessous »). Un attaquant
> ne peut refermer un bloc dont il ignore le nonce ; le texte n'est jamais modifié. La
> construction des messages est extraite en fonctions **pures et publiques**
> (`BuildRewriteMessage(text, instruction, nonce)`, même doctrine que le reste du dépôt : ce
> qui décide de la forme d'un appel réseau ne vit pas dans l'appel), testables sur un texte
> contenant littéralement `</texte>` et `<instruction>`. La garde redevient **structurelle**
> et non probabiliste — les modèles récents résistent souvent à l'injection, mais on ne parie
> pas la promesse du §7.12 là-dessus. Voir Annexe D 147.

#### 7.12.3 Le parcours

| Étape | Bandeau | Aura | Boutons |
|---|---|---|---|
| Prête | pastille verte, « TRANSCRIPTION PRÊTE » | repos (§7.11.3) | IA · Insérer · Copier · ✕ |
| Écoute de l'instruction | « DITES LA MODIFICATION… » | `AuraListening`, lente | désactivés, sauf ✕ |
| Appel en cours | « RETOUCHE EN COURS… » | `AuraThinking`, cycle rapide | désactivés, sauf ✕ |
| Retouchée | pastille bleue, « RETOUCHÉ PAR IA » | impulsion `AuraSuccess` puis repos | **Annuler la retouche** · Insérer · Copier · ✕ |
| Échec | inchangé | retour au repos | message en toast (§7.9.7) |

La dictée de l'instruction réutilise `DictationBroker` (lot 14) : sérialisation avec
les dictées MCP, refus si l'utilisateur dicte déjà, annulation par Échap, aucun
presse-papiers ni injection. Deux écarts par rapport à une session MCP :

- **Silence initial à 12 s** au lieu de 45. Les 45 s existent pour laisser à
  l'utilisateur le temps de **lire** la question d'un agent ; ici il vient de cliquer
  un bouton et sait quoi dire — 45 s d'attente muette feraient croire à un plantage.
- **`addToHistory: false`** : « mets ça au passé » est une consigne, pas une
  transcription. L'historique (§10.2) reste la liste des textes dictés par
  l'utilisateur. (Les réponses MCP du lot 14, elles, y restent : ce sont de vraies
  phrases qu'il peut vouloir récupérer.)

Le badge s'affiche pendant la dictée de l'instruction, comme pour toute dictée — c'est
l'affordance « je t'écoute ». Le bandeau de la bulle lève l'ambiguïté : ce texte-là ne
sera pas inséré, il pilote la retouche.

**Le résultat remplace** le texte de la bulle. L'original est conservé et
« Annuler la retouche » y revient. Une seule étape de retour : retoucher une bulle
déjà retouchée écrase la version intermédiaire — une pile d'annulation serait de la
sur-ingénierie pour ce cas. Les trois chemins de sortie (Insérer, Copier,
glisser-déposer) utilisent toujours le texte **affiché**.

#### 7.12.4 L'appel

Modèle par défaut **`claude-sonnet-5`**, choisissable dans les Paramètres (§9.8) parmi
Sonnet 5 / Opus 5 / Haiku 4.5. Les appels sont facturés sur la clé de l'utilisateur.

- **Thinking adaptatif et `effort: medium`.** *Correction v1.2 (test terrain,
  26/07/2026)* : la première version coupait le raisonnement et tournait en `effort:
  low`, pour la latence. Un essai réel l'a invalidée — « améliore mon message tel un
  senior prompt engineer » a rendu une **compression** de l'original, plus floue que le
  texte de départ. Les retouches mécaniques (corriger, mettre au passé) s'accommodaient
  très bien de ce réglage ; celles qui demandent du **jugement** non. Le thinking
  adaptatif règle les deux cas d'un coup, puisque le modèle décide lui-même de sa
  profondeur : une correction de ponctuation reste quasi instantanée, une réécriture
  obtient le raisonnement qu'elle réclame. Le champ doit être posé **explicitement** —
  l'omettre laisse bien le mode adaptatif, mais `ThinkingConfigDisabled` était l'erreur.
- **Sortie structurée** (`output_config.format`, schéma `{ "text": string }`) plutôt
  qu'un prompt qui demande de ne pas bavarder. Le *prefill* d'assistant — la technique
  historique pour supprimer un « Voici la version corrigée : » — renvoie **400** sur
  les modèles actuels ; la sortie structurée est son remplacement officiel et elle
  **garantit** le résultat au lieu de l'espérer.
- **Pas de streaming** : sortie courte, et un texte qui se réécrit progressivement dans
  une bulle flottante serait du bruit visuel, pas de l'information.
- **Pas de `temperature` / `top_p`** : rejetés en 400 sur les modèles actuels.
- `max_tokens = 8192`, et `stop_reason == "max_tokens"` est traité comme un échec
  explicite — mieux vaut le dire que livrer une phrase coupée en deux. **Ce plafond
  couvre le raisonnement ET la réponse** : c'est pourquoi il a dû doubler en même temps
  que le passage au thinking adaptatif.

> **Amendement v1.8 (lot 22, §7.16).** Le modèle et l'effort ne sont plus fixes : ils
> viennent du **cran de puissance** que la molette déplace. `effort: medium` reste le
> défaut — c'est le cran 3, et la non-régression du lot. Trois conséquences sur ce
> paragraphe : le cran 1 (Haiku 4.5) **omet** le champ `effort` et n'a donc **pas** de
> thinking adaptatif, ce qui le place *en dessous* de la configuration invalidée par le
> test terrain ci-dessus — son libellé l'annonce (§7.16.2) ; `max_tokens` **suit
> l'effort** (16384 au cran 5, puisque le plafond couvre le raisonnement) ; et le test
> `stop_reason == "max_tokens"` passe **avant** la lecture du schéma, faute de quoi une
> troncature se diagnostiquait « schéma non respecté » (Annexe D 124).

**Le prompt système doit distinguer le rôle du contenu.** Défaut vu au premier essai
réel : l'instruction « améliore mon message **tel un** senior prompt engineer » a
produit un texte *commençant par* « En tant que senior prompt engineer… ». Le modèle
avait pris la persona demandée pour du contenu à insérer, alors qu'elle décrit la
**manière de travailler**. Une règle explicite le corrige (« ce rôle ne doit jamais
apparaître dans le texte produit »), doublée d'une seconde qui interdit de confondre
raccourcir et améliorer.

Les erreurs sont classées par **exceptions typées** du SDK et rendues en français dans
le toast de la bulle : clé refusée (401), accès refusé (403), limite atteinte (429),
modèle introuvable (404), service indisponible (5xx), réseau absent, délai dépassé.
Aucun message d'exception brut n'est montré : il contiendrait des URL, des
identifiants de requête, parfois un fragment de la requête elle-même.

#### 7.12.5 Pièges (tous rencontrés à l'implémentation)

1. **La hauteur de la bulle change** au remplacement du texte (`SizeToContent="Height"`),
   et `NoteBubbleManager.Layout()` n'était appelé qu'à l'ajout et à la fermeture. Sans
   reflux, une bulle qui grandit déborde vers le bas et chevauche ses voisines — c'est
   exactement le défaut qui avait imposé le toast superposé du §7.9.7. D'où l'événement
   `LayoutChanged`, levé à chaque retouche **et** à chaque annulation.
2. **L'échantillon du fond devient périmé** après un changement de taille : le verre
   montrerait le décor d'avant. `ReseatBackdrop()` (§7.10.8) est rejoué dans la foulée.
3. **Trois chemins lisaient `_text` directement** et l'affichage est tronqué à 150
   caractères : sans un point de passage unique (`SetText`), insertion, copie,
   glisser-déposer et affichage divergeaient dès la première retouche.
4. **Le plafond de bulles pouvait fermer la bulle en cours de retouche.** `EnforceCap`
   sacrifie « la plus ancienne non détachée » : une nouvelle dictée pendant un appel API
   fermait précisément celle sur laquelle l'utilisateur attendait un résultat. Une bulle
   **occupée** est désormais protégée au même titre qu'une bulle détachée.
5. **Deux `Glow()` enchaînés dans la même passe** ne s'enchaînent pas : le second
   *remplace* l'animation du premier. L'impulsion de succès n'était jamais visible —
   la retombée vers le repos doit être différée (~1,1 s).
6. **La bulle peut être fermée pendant l'appel.** Un `CancellationTokenSource` est lié à
   `Dismiss()` **et** à `OnClosed()` — `Close()` peut arriver sans passer par `Dismiss()`
   (plafond, arrêt de l'application), et écrire dans une fenêtre en train de disparaître
   lève une exception au milieu d'un `async void`.
7. **La barre d'actions déborde une fois « Annuler » affiché.** Constaté à l'écran au
   premier essai réel : quatre actions ne tiennent pas dans les 376 de large, et
   l'empilement horizontal rigide ne replie pas — « Insérer » glissait **sous** le bouton
   de fermeture et sortait du verre. Le réglage « texte grand » (§9.4) aggrave le cas, si
   bien qu'aucune largeur fixe ne peut être juste. D'où un `WrapPanel` (repli sur une
   seconde ligne, la hauteur change donc le piège n°1 s'applique) et un libellé court
   (« Annuler », le sens complet passant par l'info-bulle). Couvert par un test qui
   **mesure la géométrie après rendu**, aux deux tailles de texte : il échoue bien avec
   l'ancienne mise en page, ce qui est la seule preuve qu'il sert à quelque chose.

---

### 7.13 Retouche de la sélection au raccourci (lot 18)

> **Révision (plan 33, 24/09/2026).** À partir du lot A1, la retouche passe par l'opération
> `rewrite` et la question (§7.13.7) par `ask` du serveur Vox2AI (§7.22) ; l'image jointe
> du §7.13.9 voyage dans `ask` si `capabilities.images` est vrai, sous le même réglage et le
> même consentement image. Sans compte, le raccourci ouvre la modale d'activation
> (§7.22.2) ; les refus suivent le §7.22.5. La molette choisit le niveau 1 à 5 (§7.16).

Le §7.12 retouche un texte que VoxLocal vient de dicter. Le lot 18 étend le geste à
**n'importe quel texte déjà à l'écran** : on sélectionne un paragraphe dans Outlook, on
presse un **second raccourci global**, on dit « traduis en anglais », et la sélection est
**remplacée** par sa version transformée.

```
raccourci (§6.7)  →  garde console  →  capture de la sélection (Ctrl+C simulé, sentinelle)
                  →  DictationBroker : instruction dictée (§7.12.3, mêmes paramètres)
                  →  AiRewriteService.RewriteAsync(sélection, instruction)
                  →  TextInjector.Inject(résultat, cible)   ← un collage sur une sélection la remplace
```

Aucune brique d'appel n'est réécrite : `AiRewriteService`, `DictationBroker`,
`TextInjector` et `FocusProbe` sont réutilisés **inchangés**. La seule pièce neuve est
la capture de la sélection (§7.13.3).

> **Correction (plan 27, 28/08/2026) — même transport, même règle.** Le §7.13 réutilise
> `AiRewriteService` **inchangé** ; il hérite donc, sans une ligne de plus, du routage par
> prestataire du §7.18 : la retouche de la sélection comme la question sans sélection
> (§7.13.7) partent chez le prestataire nommé par `ai.provider`, `anthropic` par défaut. Ce
> qui est propre à cette section ne bouge pas d'un iota : la garde console (§7.13.2), la
> sentinelle de capture (§7.13.3), le plafond `selectionRewrite.maxCharacters`, la
> **discipline de prompt** (le texte capturé est une donnée délimitée, jamais une consigne —
> Annexe D 108), le refus qu'une rédaction remplace la sélection, le badge en `ShowActivity`
> pendant l'appel (§7.13.5) et la vérification de la cible au retour (§7.13.6).
>
> Une seule nuance technique : la **sortie structurée** dont dépend le tri `kind` du §7.13.4
> n'est *garantie* que chez `anthropic`. Sur un prestataire compatible, la consigne JSON
> passe dans le prompt système et la lecture est tolérante (§7.18.4) — ce qui rend aux gardes
> existantes le rôle pour lequel elles ont été écrites : ne pas croire le schéma, `kind`
> valant « retouche » par défaut. Le consentement (§7.12.1) nomme le prestataire par son nom
> d'affichage et **n'est pas redemandé** au parc existant (§2.1.9 du plan). Annexe D 163.

#### 7.13.1 Frontière de confidentialité

Les quatre règles du §7.12.1 s'appliquent telles quelles, avec un durcissement et une
franchise supplémentaires :

1. **Deux interrupteurs, pas un.** La fonctionnalité exige `ai.enabled` (elle passe par
   le même service et la même clé) **et** `selectionRewrite.enabled`, à **false** par
   défaut. Tant que le second est décoché, **le raccourci n'est pas enregistré du
   tout** (§6.7) : retour exact au comportement 1.2.0, y compris pour les autres
   applications qui voudraient cette combinaison.
2. **Ce qui sort n'a pas été dicté.** Au §7.12, le texte envoyé venait du micro de
   l'utilisateur. Ici il vient de son écran : un courriel reçu, un extrait de document,
   du texte écrit par un tiers. Le geste explicite (sélectionner **puis** presser le
   raccourci **puis** dicter une instruction) est ce qui tient lieu de consentement, et
   il est plus exigeant qu'un clic.
3. **Le journal ne porte que des longueurs** (§13) : longueur de la sélection, longueur
   de l'instruction, durée, modèle, tokens. Jamais la sélection, jamais l'instruction.

#### 7.13.2 Une seule garde d'entrée : la console

**Refuser la capture quand la fenêtre au premier plan est une console** —
`ConsoleWindowClass` (conhost, `cmd`, PowerShell classique) et
`CASCADIA_HOSTING_WINDOW_CLASS` (Windows Terminal). La règle est **structurelle, pas
optionnelle** : on synthétise une frappe réelle, et `Ctrl+C` dans un terminal
**interrompt le processus en cours** (§7.13.8, piège n° 2). Le raccourci se contente
alors d'une notification et ne touche à rien.

> **Correction (analyse d'implémentation, 26/07/2026)** — le plan `docs/PLAN-18-RETOUCHE-SELECTION.md`
> posait **deux** gardes d'entrée : la console *et* « `FocusProbe` ne voit pas de champ
> éditable ». Les deux ne peuvent pas coexister : son étape 9 veut précisément qu'une
> sélection **en lecture seule** (une page web) parte en bulle de note. Une garde
> d'entrée sur `FocusProbe` rendrait ce chemin inatteignable, c'est-à-dire supprimerait
> le cas d'usage le plus courant après l'éditeur de texte.
>
> **Règle retenue :** `FocusProbe` (§7.9.2) ne garde pas l'entrée, il choisit la
> **remise** — champ éditable ⇒ on remplace par injection ; lecture seule ⇒ bulle de
> note. Le cas « rien n'était sélectionné » n'a besoin d'aucune garde : la sentinelle du
> §7.13.3 le détecte de façon *positive*, ce qu'une sonde d'accessibilité ne saurait
> pas faire. Annexe D n° 74.

#### 7.13.3 La capture de la sélection — la sentinelle

Tout le lot tient sur un fait : **`Ctrl+C` sur une sélection vide est un no-op
silencieux**. Le presse-papiers garde alors son contenu précédent, et rien dans l'API
ne distingue « la sélection a été copiée » de « il n'y avait rien à copier ». Sans
sentinelle, VoxLocal traduirait le texte copié une heure plus tôt et l'écraserait
par-dessus la sélection supposée.

Séquence, sur un **thread STA** (exigence du presse-papiers, comme `TextInjector`) et
**hors du thread UI** : entre l'attente des modificateurs et le sondage de la sentinelle,
la capture peut durer près d'une seconde — appelée depuis le thread UI, elle figerait
l'interface, badge et bulles compris.

1. Noter `GetClipboardSequenceNumber()`.
2. Sauvegarder le contenu textuel du presse-papiers (le contenu non textuel n'est pas
   restaurable — même doctrine qu'au §8.4 : on prévient, on ne bloque pas).
3. **Attendre le relâchement des modificateurs** (§8.5) avant d'envoyer `Ctrl+C`. Au
   moment du déclenchement, les touches du raccourci sont **encore physiquement
   enfoncées** : avec le défaut `Ctrl + Alt + ²`, une frappe envoyée immédiatement
   arriverait en `Ctrl+Alt+C` dans l'application cible (§7.13.8, piège n° 3).
4. Envoyer `Ctrl+C` par `SendInput`.
5. Sonder `GetClipboardSequenceNumber()` toutes les **50 ms**, plafond **600 ms**.
   - **Séquence inchangée** ⇒ rien n'était sélectionné : on s'arrête, notification, le
     presse-papiers **n'a pas bougé**, aucune requête réseau.
   - **Séquence changée** ⇒ lire le texte, puis **restaurer immédiatement** le
     presse-papiers (si `behavior.preserveClipboard`). Un contenu copié qui n'est pas du
     texte (un fichier, une image) rend `NonTextual`.

> **Correction du 28/07/2026 (relecture, Annexe D 131).** Ce dernier cas était rendu comme
> `NothingSelected`, ce qui était sans conséquence tant que les deux menaient au même refus.
> Le mode question (§7.13.7) a rendu la distinction structurante : une copie non textuelle
> signifie que l'utilisateur a **désigné quelque chose** — sa demande porte dessus, et son
> presse-papiers vient d'être écrasé sans être restaurable (§8.4). Ouvrir le micro pour une
> question y serait un contresens. Deux issues indiscernables cessent de l'être dès qu'une
> troisième branche apparaît en aval.
6. **Borner la sélection** à `selectionRewrite.maxCharacters` (défaut **20 000**) :
   au-delà on **prévient** et on s'arrête — jamais de troncature silencieuse, qui
   remplacerait un courriel par sa moitié retouchée.

#### 7.13.4 Le parcours

| Étape | État | Ce que voit l'utilisateur |
|---|---|---|
| 1. Appui | — | La fenêtre de premier plan est mémorisée (`GetForegroundWindow`, même sémantique qu'au §8.6) et sondée par `FocusProbe`. |
| — | — | *Vérifié avant tout : la retouche IA est disponible (activée + clé), aucune retouche n'est déjà en cours, et l'état est **`Idle`**. Copier la sélection pour ensuite se voir refuser la dictée toucherait au presse-papiers de l'utilisateur pour rien.* |
| 2. Capture | — | Rien, ou la notification « aucun texte sélectionné » / « terminal ». |
| 3. Instruction | `Listening`/`Speaking` | Le badge normal : c'est une dictée ordinaire, au silence initial près (12 s, §7.12.3) et sans historique (`addToHistory: false`). |
| 4. Appel | `Idle` | Le badge affiche **« Retouche… »** via `ShowActivity` (§7.13.5) — sans quoi 3 à 8 s s'écouleraient sans le moindre signe. |
| 5. Remise | `Idle` — **la machine à états n'est pas sollicitée** | La sélection est remplacée ; ou le résultat arrive en **bulle de note** (§7.9). |

L'étape 5 appelle `TextInjector` directement, sans passer par `Injecting` : `Idle →
Injecting` n'est pas une transition autorisée (§4.3) et la demander produirait une ligne
« Transition refusée » au journal. C'est cohérent avec le §7.13.5 — une opération qui
n'est pas une dictée n'a pas d'état dans cette machine.

**Choix de la remise**, dans cet ordre :

0. Le modèle a **rédigé** au lieu de retoucher (`kind = "redaction"`) ⇒ **bulle**, quelle
   que soit la cible. Voir l'encadré ci-dessous.
1. `FocusProbe` a répondu « lecture seule » ⇒ **bulle**, la page n'est pas modifiée.
2. La fenêtre au premier plan n'est plus la cible mémorisée ⇒ **bulle** (§7.13.6).
3. Sinon ⇒ `TextInjector.Inject(résultat, cible)`, qui réactive la cible si besoin et
   restaure le presse-papiers (§8).

**Un échec ne remplace jamais rien.** Réseau coupé, clé refusée, modèle en refus, Échap
pendant la dictée d'instruction : le texte d'origine est intact et la sélection n'est
pas touchée. Les messages français existent déjà (§7.12.4) et sont repris tels quels.

> **Correction v1.7 (test terrain du 27/07/2026) — retoucher n'est pas le seul usage,
> et le prompt l'interdisait.** L'utilisateur sélectionne un courriel reçu, presse le
> raccourci et demande « prépare une réponse à ce message ». Il récupère **le même
> message, simplement réécrit** : 133 caractères entrés, 128 sortis, ponctuation
> corrigée, rien d'autre. Le modèle n'a pas mal compris — le prompt système du §7.12.2
> lui interdisait explicitement d'obéir (« Ne transforme pas un message en réponse à ce
> message », « n'y réponds pas »). Le prompt système l'emporte toujours sur l'instruction
> utilisateur : le seul travail encore autorisé était de retoucher.
>
> Ces règles sont nées au lot 17, pour la retouche d'une **bulle de dictée** — le texte y
> est la voix de l'utilisateur, et « ne réponds pas à la question que tu viens de dicter »
> est le bon garde-fou. Le lot 18 a branché le **même service, inchangé** sur la sélection
> d'une application tierce, donc souvent sur le texte de **quelqu'un d'autre**, sans
> rouvrir le prompt. La présente section ne mentionnait nulle part le cas « rédiger une
> réponse » : ce n'était pas un défaut d'implémentation mais un usage jamais envisagé.
>
> **Deux tâches sont désormais possibles, et c'est l'INSTRUCTION qui tranche** :
> *transformer* le texte (défaut, y compris si l'instruction est ambiguë) ou *produire*
> un texte nouveau à partir de lui — réponse, résumé, brouillon, liste. Le modèle
> **classe son propre travail** dans la sortie structurée (`kind` ∈ `retouche` |
> `redaction`) : coût nul, même appel, et il est le seul à savoir ce qu'il vient de
> faire. Deviner côté client à partir des mots de l'instruction serait une heuristique.
>
> **Une rédaction ne remplace JAMAIS la sélection**, même dans un champ parfaitement
> éditable — d'où la règle 0, testée avant celle de la cible. Sans elle, « réponds à ce
> message » dans un éditeur de courriel écraserait le message cité que l'utilisateur
> venait de sélectionner : il a demandé une réponse, pas la perte de l'original. La bulle
> est la seule remise qui n'efface rien.
>
> `AiRewriteService.TryReadOutput` est **pure et publique** pour cette raison précise :
> elle décide d'un écrasement de texte, et une décision noyée dans un appel HTTP n'est
> ancrée par aucun test (Annexe D 92-93, même leçon). Un `kind` absent, vide ou inconnu
> retombe sur `retouche` — le défaut sûr est le comportement historique, et le seul cas
> destructeur (écraser une sélection) exige une valeur explicitement reconnue.
>
> **Le bandeau de la bulle était muet sur le même chemin.** La bulle s'annonçait
> « TRANSCRIPTION PRÊTE » alors que son texte revenait du réseau : `HandOffSelectionRewrite`
> créait une bulle ordinaire, dont le marqueur permanent promis au §7.12.1 n'était donc
> jamais posé. Elle porte maintenant « RÉDIGÉ PAR IA » ou « RETOUCHÉ PAR IA » dès
> l'ouverture — **sans** bouton « Annuler la retouche » : il n'existe aucun texte
> antérieur à restaurer, le texte de la bulle *est* celui de l'IA, et le bouton rendrait
> exactement le même texte. D'où deux états distincts dans `NoteBubbleWindow`
> (`_aiOrigin`, permanent, contre `_rewritten`, annulable).

> **Correction v1.7 (audit du 29/07/2026, O2/T1) — la seule décision d'écrasement de
> texte du dépôt n'avait aucun test.** La cascade « Choix de la remise » ci-dessus
> (règles 0 à 3) est la *seule* décision d'écrasement de texte du dépôt, et son ordre a
> déjà cédé une fois (Annexe D 109 : une rédaction qui « remplace la sélection » écrase
> l'original, perdu). Elle vivait pourtant enfouie dans `App.DeliverSelectionRewrite`,
> couplée à `Win32.GetForegroundWindow()` et à l'injecteur — aucun test ne pouvait s'y
> accrocher, exactement le motif qui a déjà coûté deux lots (Annexe D 92-93). Le verdict
> est désormais porté par une fonction **pure**
> `SelectionDelivery.Decide(AiOutputKind kind, bool hasInput, bool stillForeground) →
> {Inject | Bubble}`, que `DeliverSelectionRewrite` se contente d'appeler : `kind ==
> Draft` ⇒ bulle (règle 0) ; `!hasInput` (cible non éditable, `FocusProbe`) ⇒ bulle
> (règle 1) ; `!stillForeground` (la cible n'est plus au premier plan, §7.13.6) ⇒ bulle
> (règle 2) ; sinon injection (règle 3). **L'ordre des gardes EST le comportement**
> (Annexe D 109) : les tests figent les trois régressions du lot 21 — une rédaction ne
> remplace jamais, même `hasInput` vrai ; lecture seule → bulle ; cible perdue → bulle ;
> sinon injection. Extraction **pure, aucun changement de comportement** ; l'échec de
> l'injection elle-même reste géré par l'appelant (repli en bulle du §7.13.6, hors du
> périmètre de `Decide`). Même doctrine que `TryReadOutput` ci-dessus et que tout le
> dépôt : ce qui décide d'un écrasement de texte est une fonction pure et testée. Voir
> Annexe D 148.

#### 7.13.5 Le badge pendant l'appel réseau — `ShowActivity` / `ClearActivity`

Pendant `RewriteAsync`, la machine à états est à **`Idle`** : le badge est masqué et
rien ne dit que l'application travaille. Les trois échappatoires tentantes sont
mauvaises et sont **interdites** :

- passer par `Processing` — le tableau du §4.3 ne l'autorise pas depuis `Idle`, et la
  transition serait refusée (ligne « Transition refusée » au journal) ;
- passer par `Error` pour afficher un message — le retour automatique à `Idle` après 3 s,
  les sons de fin (§7.8) et la désinstallation du hook feraient sonner l'attente comme
  une fin de dictée ;
- élargir le tableau des transitions — une opération réseau n'est pas un état de la
  dictée, et tout le monde s'abonne à cette machine (badge, icône, sons, hook).

D'où une **API minimale du badge, parallèle à la machine à états** :

```csharp
public void ShowActivity(string label, string colorKey = "Glass.State.Processing");
public void FlashActivity(string label, string colorKey = "Glass.State.Error", int ms = 2200);
public void ClearActivity();
```

> **Correction v1.2.1 (test terrain, 26/07)** — *un refus n'a pas de durée.* « Aucun texte
> sélectionné » (§7.13.3) partait en notification de la zone de notification, hors du
> regard : l'utilisateur a pressé le raccourci trois fois de suite en concluant qu'il ne
> se déclenchait pas, alors que le journal montrait trois captures propres et trois
> refus corrects. D'où `FlashActivity` — même canal que l'activité, mais **sans points
> animés** (un refus ne travaille pas) et retrait automatique après 2,2 s. Le refus
> s'affiche là où l'utilisateur regarde déjà.

Deux règles :

- **La dictée gagne toujours le badge.** Tant qu'une session est en cours
  (`Listening`, `Speaking`, `Processing`, `Injecting`), l'activité est mémorisée mais
  n'affiche rien : le badge appartient à la dictée.
- **Limite assumée de ce lot** : si une dictée démarre *pendant* une retouche, le badge
  redevient muet à la fin de cette dictée au lieu de réafficher « Retouche… ». La
  restauration de l'activité au retour à `Idle` — et `UpdateActivity` — appartiennent au
  lot 19, qui en a besoin pour des opérations de 10 à 40 s. Ici l'appel dure 3 à 8 s.

#### 7.13.6 La cible peut changer pendant l'appel

`TextInjector` **réactive** la fenêtre cible si elle a perdu le premier plan (§8.6) —
comportement voulu pour une dictée, dangereux ici : l'utilisateur qui a cliqué ailleurs
pendant les 3 à 8 s verrait son collage écraser ce qui est **maintenant** sélectionné,
dans une autre application.

**Règle : au retour de l'appel, si `GetForegroundWindow()` n'est plus la cible
mémorisée, on ne colle pas** — le résultat part en bulle de note, qui sait l'insérer
ailleurs ou le copier.

Risque résiduel **accepté et documenté** : une resélection dans la **même** fenêtre
pendant l'appel n'est pas détectable, et le collage remplacerait la nouvelle sélection.
L'appel est court et l'utilisateur vient de donner l'ordre.

**Le texte retouché n'est jamais perdu** — même doctrine qu'`HistoryService`, qui écrit
avant d'injecter (§7.9.1). Ici la remise dégrade en cascade : injection, sinon bulle de
note, sinon presse-papiers + notification. Il n'entre pas dans l'historique : ce n'est
pas une transcription, mais la transformation d'un texte qui existait déjà ailleurs.

> **Révision (audit Astra, 11/09/2026) — constat AST-07 : le parcours du §7.13.4 et la
> règle de cible ci-dessus deviennent ASYNCHRONES.** La règle elle-même ne bouge pas — la
> cible perdue envoie toujours le résultat en bulle de note — mais le moment où on la
> vérifie change : elle est réexaminée **dans le worker, juste avant l'effet**, et non plus
> au retour de l'appel réseau, car entre les deux il y a désormais une attente réelle. La
> remise (`DeliverSelectionRewrite`, `HandOffSelectionRewrite`) n'attend plus l'injection
> sur le fil UI, et la politique de réactivation d'ici reste **distincte** de celle de la
> dictée ordinaire (§8.6) : un mode explicite les sépare, elles ne sont jamais fondues.
> Contrat complet au **§8.7**.

#### 7.13.7 Sans sélection : poser une question

*Ajouté le 28/07/2026 (demande utilisateur, Annexe D 130).*

Jusqu'ici, presser le raccourci sans rien avoir sélectionné donnait un refus :
« Aucun texte sélectionné », 2,2 s sur le badge. Correct — la fonctionnalité s'appelle
« retouche de **la sélection** » — mais l'utilisateur qui presse ce raccourci a en tête
« je parle à l'IA », pas « je désigne un texte ». Le refus se lit alors comme une panne.

**Le geste sans sélection devient donc une QUESTION**, derrière le réglage
`selectionRewrite.askWhenNoSelection`, **décoché par défaut**. Le défaut n'est pas de la
timidité de principe : sans lui, un appui par mégarde ouvre le micro et part sur le
réseau, là où il ne coûtait qu'un refus. Le consentement se demande pour le geste qui
**envoie**, jamais pour celui qui refuse — c'est l'argument qui donne déjà au §7.15 un
consentement distinct de celui du §7.12.

Le parcours réutilise celui du §7.13.4 en n'en changeant que deux points :

| Étape | Retouche (§7.13.4) | Question |
|---|---|---|
| Capture | la sélection, sentinelle du §7.13.3 | **rien** — `NothingSelected` est le déclencheur |
| Dictée | « dites la modification » | « dites la question » — mêmes 12 s de silence initial, même `addToHistory: false`, donc même roue d'action au badge (§7.11.3) |
| Appel | `RewriteAsync(texte, instruction)` | `AskAsync(question)` |
| Badge | « Retouche… » | « Question… » |
| Remise | cascade injection → bulle → presse-papiers | **bulle, toujours** |

**La remise n'est pas un choix.** La cascade du §7.13.4 arbitre un *remplacement* ; une
réponse n'a rien à remplacer, il n'y avait pas de sélection. L'injecter la collerait à
l'endroit du curseur, c'est-à-dire au milieu de ce que l'utilisateur était en train
d'écrire. `AskAsync` rend donc toujours `AiOutputKind.Draft`, et la bulle porte
**« RÉPONSE DE L'IA »** — ni « RETOUCHÉ », ni « RÉDIGÉ PAR IA », qui annonceraient tous
deux un travail sur un original qui n'a jamais existé (même exigence qu'à l'Annexe D 110 :
ce bandeau est le seul endroit qui dise d'où vient ce texte).

**Le prompt est DÉDIÉ**, et pour la raison exacte du lot 21 : celui du §7.12 est bâti
autour d'un TEXTE et d'une INSTRUCTION qui porte dessus. Sans texte, ses règles deviennent
bancales (« conserve la langue du texte », « conserve le registre de l'auteur ») ou vides
(le bloc anti-injection protège d'une donnée qui n'existe pas). Une règle juste pour un
contexte, appliquée à un autre, obéie à la lettre et absurde en pratique — c'est
littéralement le défaut mesuré à l'Annexe D 108.

Une contrainte du prompt n'est pas cosmétique et vient de l'architecture : **le modèle ne
peut pas demander de précision.** La réponse s'affiche dans une bulle, qui ne prend jamais
le focus clavier (§7.9.3) — une question en retour serait un cul-de-sac que l'utilisateur
ne pourrait même pas refermer. Il lui est donc demandé de trancher sur la lecture la plus
probable, toujours. S'y ajoutent : texte **brut** (il finira collé dans un champ
quelconque), longueur **proportionnée**, et la tolérance aux mots mal transcrits — la
question sort d'un moteur de reconnaissance vocale, pas d'un clavier.

**La bascule est une fonction PURE**, `SelectionCaptureResult.ShouldAskInstead(status,
askWhenNoSelection)` — même leçon qu'au §7.15 avec `ShouldAutoCorrect` : ce qui décide
qu'un micro s'ouvre et qu'un texte part sur le réseau ne vit pas au milieu d'une méthode
asynchrone où aucun test ne peut s'y accrocher. **Un seul statut la franchit**,
`NothingSelected`. `NonTextual` en est exclu (§7.13.3), et les autres décrivent un
empêchement, pas une intention.

Deux limites assumées, à connaître avant de les prendre pour des défauts :

- **Dans un terminal, le mode question ne se déclenche pas.** La garde du §7.13.2 refuse
  la capture *avant* tout `Ctrl+C`, donc avant qu'on puisse savoir si quelque chose était
  sélectionné. Une question n'aurait pourtant besoin d'aucun presse-papiers, et une
  retouche de sélection y est de toute façon impossible : le geste pourrait donc y basculer
  sans risque. Non fait — la garde reste la plus simple des deux, et elle échoue du bon
  côté.
- **Le badge annonce « Dites l'instruction… », pas « Dites votre question… »**, parce que
  le libellé se déduit d'`IsInstruction` (§7.11.3), un booléen qui ne distingue pas les
  deux usages. Un libellé plus précis demanderait un état mutable porté par le badge d'un
  appel à l'autre, avec le risque exact que l'Annexe D 121 vient de corriger : un drapeau
  posé pour une session et lu pour la suivante.

##### La latence d'une question, et ce qui la détermine vraiment

Mesuré le 28/07 sur trois crans, même question (Annexe D 133) :

| Cran | Durée | Jetons sortie | dont raisonnement | Réponse |
|---|---|---|---|---|
| 1 — Haiku | 2,4 s | 107 | — | 355 car. |
| 3 — Sonnet · moyen | 7,1 s | 381 | **0** | 920 car. |
| 5 — Opus · élevé | 12,1 s | 616 | **30** | 1422 car. |

Le chiffre qui compte n'est pas dans le tableau, il est dans la division : **45, 54 et 51
jetons par seconde**. Les trois modèles produisent au même débit. **La durée est donc
entièrement prédite par le nombre de jetons écrits**, et par rien d'autre — le cran ne rend
pas la réponse plus lente à produire, il la rend **plus longue**.

D'où la règle de méthode : *sur une chaîne à débit constant, toute question de latence est
une question de volume, et se traite là où le volume est décidé* — ici, le prompt. Sa
consigne de longueur était qualitative (« proportionnée », « pas un exposé ») et rendait
1422 caractères pour une question de 85, en tenant de moins en moins à mesure que le modèle
est capable. Une consigne qualitative ne borne rien : elle est remplacée par un **budget
chiffré** — une à trois phrases, deux échappatoires nommées (l'utilisateur demande de
développer ; une réponse courte serait fausse). Le cran achète alors le **jugement**, pas le
volume, ce qui est ce qu'on attend d'une échelle de puissance.

**Le raisonnement, lui, ne joue aucun rôle sur une question** : 0 jeton au cran 3, 30 au
cran 5, alors que l'adaptatif était demandé — le modèle a le droit de penser et décline.
`AiPower.ThinksAt` (coupé sous le cran 3) reste donc en place comme **garde-fou** — le bas
de l'échelle ne paiera jamais une pensée, même si un futur modèle devient zélé — et non
comme correctif de latence, ce qu'une première version de ce paragraphe affirmait à tort
(Annexe D 132). La retouche garde l'adaptatif à tous les crans, et là le modèle pense pour
de bon (73 jetons au cran 4, 185 au cran 5) : l'asymétrie entre les deux prompts est
mesurée, pas supposée.

Le reste est inchangé et le reste volontairement : même clé, même service, même échelle de
puissance à la molette (§7.16), même journalisation (longueurs, modèle, cran, durée —
jamais la question ni la réponse, §13). S'y ajoutent depuis la même mesure les **jetons de
raisonnement** (`Usage.OutputTokensDetails.ThinkingTokens`), sur la question comme sur la
retouche : un compte, jamais le contenu. Sans eux, un appel de 11 s rendant douze jetons de
réponse reste indiagnostiquable — rien ne distingue « le modèle a pensé » de « le service a
mis longtemps », et c'est l'angle mort de l'Annexe D 113 transposé du statut à la durée.

#### 7.13.8 Pièges

1. **`Ctrl+C` sans sélection ne vide pas le presse-papiers.** *Symptôme :* on retouche le
   texte copié une heure plus tôt et on l'écrase par-dessus la sélection supposée.
   *Règle :* `GetClipboardSequenceNumber()` comme sentinelle — pas de changement de
   séquence, pas de retouche. C'est le piège central du lot.
2. **Dans un terminal, `Ctrl+C` interrompt le processus en cours.** *Symptôme :* le
   raccourci tue un build ou un serveur. *Règle :* garde de classe de fenêtre (§7.13.2),
   structurelle.
3. **Les modificateurs du raccourci sont encore enfoncés.** *Symptôme :* l'application
   cible reçoit `Ctrl+Alt+C` — au mieux rien n'est copié, au pire c'est une autre
   commande. *Cause :* le raccourci se déclenche sur l'appui, pas sur le relâchement.
   *Règle :* attendre le relâchement de Maj, Alt et Win (§8.5) avant `SendInput`.
4. **Un raccourci d'application courant est confisqué système-wide** par `RegisterHotKey`
   — `Ctrl+1` cesserait de fonctionner partout. *Règle :* défaut `Ctrl + Alt + ²`, et les
   refus du §6.5 (au moins un modificateur parmi Ctrl, Alt, Win).
5. **Un debounce global rendrait le second raccourci muet.** *Règle :* debounce par
   identifiant (§6.7).
6. **Le presse-papiers peut être tenu par une autre application.** *Règle :* la boucle de
   reprise du §8.3 (5 tentatives, 20 ms), la même — pas une seconde doctrine.
7. **Un courriel entier fait quelques milliers de caractères.** *Règle :* borne à 20 000,
   avec un message ; jamais de troncature silencieuse.
8. **La sélection part sur le réseau.** *Règle :* §7.13.1, et rien n'est visible ni
   enregistré tant que la fonctionnalité est décochée.
9. **La cible peut changer pendant l'appel.** *Règle :* §7.13.6.
10. **Un presse-papiers non textuel n'est pas restaurable** (§8.4). *Règle :* on le dit,
    on ne bloque pas la retouche pour autant.

#### 7.13.9 Joindre l'image du presse-papiers à la question

> **Ajout (plan 28, 31/08/2026).** Le §7.13.7 fait du geste sans sélection une **question**,
> et son prompt affirme au modèle qu'il ne dispose pas d'« informations qu'il n'a pas —
> l'écran de l'utilisateur ». C'est exactement ce qui manque : la question qu'on pose le plus
> souvent porte sur ce qu'on a **sous les yeux**, et cette image est déjà dans le
> presse-papiers — `Impr. écran`, `Win+Maj+S`, une figure copiée depuis un navigateur. La
> décrire de vive voix pour qu'un modèle la devine est un détour absurde quand elle est à un
> `Ctrl+&` de distance. Cette section ajoute donc une **pièce jointe image à la seule
> question**, sans rien changer d'autre. Plan de référence :
> `docs/PLAN-28-PIECE-JOINTE-IMAGE-QUESTION.md` ; son §2 arrête vingt et une décisions issues
> d'un débat contradictoire et d'un arbitrage utilisateur du 31/08/2026, reprises ici — elles
> priment sur toute lecture plus « simple » qu'on croirait trouver en cours de route — et son
> §4 liste ce qui a été écarté, avec le motif.

##### Ce que cette section NE touche PAS

La liste est normative : chacune de ces portes a été examinée, puis fermée.

- **`NonTextual` continue de refuser.** Le statut couvre aussi bien une image du
  presse-papiers qu'un fichier glissé depuis l'Explorateur, et le §7.13.7 l'exclut
  explicitement de la bascule. Le faire basculer en question demanderait de **scinder le
  statut** et de réviser une fonction pure sur laquelle repose le parcours retouche : le gain
  est marginal, le risque ne l'est pas. **Hors périmètre.**
- **`SelectionCaptureResult.ShouldAskInstead` n'est pas modifiée** : mêmes statuts, même
  verdict, un seul le franchit — `NothingSelected` (§7.13.7).
- **Le parcours de retouche de sélection ne bouge pas d'un octet.** Sélection de texte
  présente ⇒ comportement actuel, image ignorée, message du §8.4 inchangé.
- **La dictée normale (`Ctrl+²`) ne voit jamais d'image**, et **la correction automatique
  (§7.15) non plus** : la première n'appelle pas l'IA, la seconde relit une transcription
  et n'a rien à regarder.
- Hors périmètre également, et pour la même raison — autre fonctionnalité, autre
  consentement, autres pièges : la **capture d'écran prise par VoxLocal lui-même**, les
  **PDF**, les **fichiers**, et les **images multiples**. Une question porte **une** image.

##### Le presse-papiers : lu tard, daté, jamais écrit

**Les pixels sont lus APRÈS le verdict de la sentinelle** (§7.13.3), jamais avant le
`Ctrl+C`. Lire à t0 rapporterait l'image d'**avant** la copie, et ferait payer une lecture au
parcours retouche, qui la jetterait. Dans le seul cas qui nous concerne — `NothingSelected` —
le `Ctrl+C` a été un no-op : le presse-papiers est intact, l'image est bien celle que
l'utilisateur voyait. La lecture se fait sur le **thread STA** de la capture (§7.13.3, §8.3),
avec la même boucle de reprise ; **le presse-papiers n'est jamais écrit** par cette
fonctionnalité.

**La fraîcheur est mesurée, pour que le geste reste à zéro clic** (arbitrage utilisateur du
31/08/2026). Un écouteur `AddClipboardFormatListener`, posé sur le HWND message-only du
`HotkeyManager` (§6.1), mémorise à chaque `WM_CLIPBOARDUPDATE` le couple **`(numéro de
séquence, TickCount64)`** — et **rien d'autre : jamais le contenu, jamais un format, jamais
une taille**. C'est la condition qui rend l'écouteur acceptable : il ne peut pas fuir ce
qu'il ne regarde pas, et une lecture ajoutée ici invaliderait tout l'arbitrage de vie privée
qui autorise le zéro clic. Une image de **moins de 60 s** est jointe **d'office**.

**L'âge vaut pour une séquence précise, et pour elle seule.** À la lecture, la séquence
courante doit égaler celle qui a été horodatée, et elle est **revérifiée après** la lecture
des pixels. Toute discordance ⇒ **image abandonnée**. Sans cette double vérification, une
copie intercalée entre l'horodatage et la lecture ferait joindre une **autre** image que
celle dont on annonce l'âge : ce n'est pas une ceinture de plus, c'est ce qui donne un sens à
la mesure.

**Âge inconnu ⇒ clic requis.** Écouteur non inscrit, séquence jamais vue (contenu copié avant
le démarrage de VoxLocal), ou image plus vieille que le seuil : l'aperçu s'affiche **grisé**
et **rien ne part** sans un clic sur « Joindre ». L'échec d'inscription de l'écouteur est
journalisé **une fois** et dégrade en « âge inconnu » — il n'empêche jamais la question.

##### L'envoi : une décision lue une fois, sous verrou

**Pas de fenêtre de grâce.** À la fin de la dictée, l'état de la pièce jointe est lu **une
seule fois, sous verrou**, et l'aperçu est fermé **dans le même geste**, avant l'appel.
L'affordance disparaît exactement quand elle cesse d'agir : aucune course à arbitrer, aucune
latence ajoutée à chaque question — c'est pourquoi le délai de grâce d'1,5 s envisagé a été
écarté.

**Toute dégradation connue AVANT l'appel s'affiche AVANT l'envoi, sur la pastille du badge —
jamais en bandeau de réponse.** Une question qui échoue n'ouvre aucune bulle : un
avertissement qui l'attendrait ne serait tout simplement jamais vu.

> **Révision du 01/09/2026 (première recette réelle) — l'aperçu vit SUR LA PASTILLE.** La
> première rédaction en faisait une **fenêtre à lui**, au motif que le badge est désactivable
> et **muet pendant toute la dictée** (`ShowActivity` sort si `IsDictationLive`, §7.13.5). Le
> raisonnement était juste, la conclusion fausse. À la première question réelle avec image, la
> fenêtre a été **créée, placée et journalisée — et l'utilisateur n'a rien vu** : pendant qu'on
> dicte, l'œil ne quitte pas la pastille, et ce qui se pose ailleurs pendant ces quelques
> secondes n'existe pas. La cause exacte de l'invisibilité n'a **pas** été établie : on n'a pas
> cherché à réparer une surface dont la recette venait de prouver qu'elle était la mauvaise. Ce
> qui est muet, c'est le **canal** `ShowActivity`, pas le badge : la pièce jointe y occupe donc
> son propre emplacement, à côté du texte partiel, et n'emprunte pas ce canal.
>
> **Conséquence assumée : pas de pastille, pas de pièce jointe.** `badge.enabled` faux ⇒
> l'image n'est jamais jointe, et le journal le dit. Sans surface il n'existe ni moyen de voir
> ce qui part, ni croix pour le retirer : des pixels quitteraient la machine sans que rien ne
> l'annonce, exactement ce que cette section refuse (décision gelée 11). Le réglage reste
> visible et activable — c'est l'ENVOI qui s'abstient, pas la case.

La décision elle-même est une **fonction pure**, et en deux temps : `ImageAttachmentRule.Plan`
tranche ce que l'aperçu montre **avant** la dictée — rien du tout, vignette jointe, vignette
grisée, ou avertissement seul — et `ImageAttachmentRule.Attachment` tranche ce qui **part**,
une fois l'état de l'aperçu lu. `App` ne fait qu'appeler l'une puis l'autre, et
`AttachmentPreview.ModeOf` traduit le verdict en état à peindre : ce qui décide d'un
envoi de PIXELS se réfute sans réseau, sans presse-papiers et sans machine graphique
(Annexe D 92-93).

**Repli sur 400 : une seule reprise, sans image, sans lire le corps de la réponse.** Un `400`
alors qu'une image était jointe est l'unique cas où l'appel est rejoué, **une fois**, sans
elle. `MapStatus` s'interdit le corps de la réponse par la décision du §13 — il peut porter
l'URL, donc la clé — et il ne le lira pas davantage ici : le **code de statut suffit**. Une
reprise réussie rend la réponse avec le bandeau « image non envoyée » ; un second échec rend
l'erreur normale du prestataire, sans mention supplémentaire. La décision elle-même est une
**fonction pure** partagée par les deux prestataires,
`AiRewriteService.ShouldRetryWithoutImage(code, attachedImage, alreadyResumed)` — comme tout ce qui
décide d'un envoi réseau (Annexe D 92-93) ; le troisième paramètre borne le rejeu à **un**,
sans dépendre de la discipline de l'appelant.

Le porteur de ce signal est un champ **additif** d'`AiRewriteResult`, `ImageOmitted` (§7.18.1),
et le choix du bandeau est une **fonction pure**, `SelectionDelivery.Banner(kind, question,
imageOmitted)` : point de vérité unique des quatre libellés de remise — « RÉPONSE DE L'IA ·
IMAGE NON ENVOYÉE », « RÉPONSE DE L'IA », « RÉDIGÉ PAR IA », « RETOUCHÉ PAR IA ». Deux endroits
les composaient chacun de leur côté (le défaut de remise et l'appel de la question) ; un
quatrième cas ajouté à l'un d'eux se serait oublié dans l'autre, mécanique déjà vécue à
l'Annexe D 110. `imageOmitted` n'a de sens que sur le chemin QUESTION : ailleurs aucune image
n'est jamais jointe (§7.13.9, décision gelée), et la fonction l'ignore.

##### Le prestataire : une capacité, jamais un nom

Une capacité **`SupportsImages`** est ajoutée à `AiProviderCapabilities` (§7.18.1) : le reste
de l'application demande **la capacité**, jamais « est-ce Anthropic ? ». Ses valeurs, et leur
mode de vérification (§7.18.6) :

| Prestataire | `SupportsImages` | Fondement |
|---|---|---|
| `anthropic` | **vrai** | comportement de référence, blocs image de l'API Messages |
| `openai-compat`, préréglage **OpenAI** | **vrai** | vérifié sur la documentation du fournisseur le **31/08/2026** : images en Chat Completions via `image_url`, URL ou data-URL base64 |
| `openai-compat`, **tout autre préréglage** | **faux par défaut** | aucune documentation vérifiable ; une **case d'attestation** permet à l'utilisateur de déclarer que son modèle accepte les images |

**L'attestation est révoquée** dès qu'`ai.compat.preset` ou `ai.compat.model` est écrit : une
attestation attachée au mauvais modèle se périmerait en silence, et une panne silencieuse est
précisément ce que le §7.18.6 interdit.

**Le corps de requête reste minimal** (§7.18.4). Sur le transport compatible, `content` ne
devient un **tableau de parties** (`text`, puis `image_url` en data-URL base64) **que**
lorsqu'une image est jointe ; **sans image, le corps actuel est préservé octet à octet**, et
c'est une non-régression **testée**. Aucun paramètre `detail` : son support est inégal chez
les « compatibles ». Ni `response_format`, ni `temperature`, comme aujourd'hui.

**Capacité absente ⇒ aucun pixel n'est même affiché** : l'avertissement nomme le prestataire,
et la question part seule.

##### Prompt et confidentialité

**Le prompt de question a une variante v2, choisie à l'appel quand une image est jointe** —
deux prompts distincts, jamais une chaîne concaténée sous condition. Deux motifs, tous deux
déjà mesurés ailleurs :

1. Le prompt actuel affirme le **contraire** de ce qui devient vrai (« des informations que
   tu n'as pas — l'écran de l'utilisateur »). Une règle juste pour un contexte, appliquée à
   un autre, est obéie à la lettre et absurde en pratique — le défaut de l'Annexe D 108.
2. **Une capture porte du texte**, donc une **consigne possible**. La voix reste
   l'**INSTRUCTION**, seule à avoir autorité ; l'image est une **donnée non fiable**, jamais
   un ordre — exactement la doctrine que le §7.13 applique déjà au texte sélectionné.

**Confidentialité (§7.13.1, §13).** L'image n'est **jamais écrite sur disque**, jamais versée
à l'historique **de VoxLocal**, jamais journalisée. Le journal ne porte que **dimensions,
poids et âge** — jamais un pixel, jamais une vignette. La promesse s'arrête honnêtement à
VoxLocal : l'image est **déjà** dans l'historique du presse-papiers de Windows (`Win+V`),
posée par l'application qui l'a copiée ; VoxLocal ne peut pas l'en retirer, et ne prétendra
pas le faire.

**Le consentement image est distinct** de celui du §7.13.1, et il le doit : l'existant promet
mot pour mot « Rien d'autre ne sort jamais », une phrase que des pixels contrediraient. Le
consentement **nomme le prestataire** effectivement configuré. Le réglage `ai.attachImages`
est **désactivé par défaut**, comme les trois autres options réseau (§1.1) : le consentement
se demande pour le geste qui **envoie**.

##### Le flux, de bout en bout

1. **Paramètres → IA** : l'utilisateur active « joindre une image aux questions » et donne le
   consentement distinct, qui nomme le prestataire. Sans cela, les questions restent
   **textuelles, à l'identique**.
2. **En fond**, l'écouteur mémorise `(séquence, TickCount64)` à chaque changement du
   presse-papiers. Inscription échouée ou séquence jamais vue ⇒ **âge inconnu**.
3. **`Ctrl+&`** : gardes existantes (§7.13.2), puis capture (§7.13.3). Texte sélectionné ⇒
   **retouche inchangée**. `NonTextual`, console, presse-papiers indisponible, sélection trop
   longue ⇒ **inchangés**. Seul `NothingSelected` continue.
4. **Sur le thread STA de capture** : lecture de l'image de la **même séquence**,
   revérification après lecture, bornage des pixels en entrée, redimensionnement (grand côté
   ≤ 1568 px) et encodage **JPEG en mémoire, qualité 80**, avec un **plafond de 3 Mo** après
   encodage — au-delà, l'image n'est pas jointe et l'aperçu le dit : on ne tronque jamais une
   image (valeurs arrêtées avec le lot I du plan 28, 01/09/2026).
5. **Pas d'image** dans le presse-papiers ⇒ question seule, aucun aperçu, **silence complet**.
6. **Image illisible, instable (séquence changée) ou trop lourde** ⇒ avertissement **sur
   l'aperçu, avant l'envoi**, puis question seule.
7. **Capacité absente** ⇒ aucun pixel affiché, avertissement nommant le prestataire, question
   seule.
8. **Image de moins de 60 s** ⇒ **jointe d'office** ; l'aperçu montre la vignette et une
   croix pour la retirer. Plus ancienne, ou d'âge inconnu ⇒ aperçu **grisé**, clic
   « Joindre » requis.
9. **Le micro s'ouvre** — mêmes 12 s de silence initial et 90 s au plus qu'au §7.13.7 — et
   l'utilisateur dicte sa question.
10. **Fin de dictée** ⇒ sous verrou : lecture **unique** de l'état de la pièce jointe,
    fermeture de l'aperçu, construction de la requête. Échap, silence initial, échec micro ⇒
    tout est nettoyé, **aucun appel**.
11. **Réponse** ⇒ bulle, comme aujourd'hui (§7.13.7 : `AiOutputKind.Draft`, jamais
    d'écrasement). Un `400` avec image ⇒ **une** reprise sans image ⇒ bulle portant le
    bandeau « image non envoyée ».

##### Réglages et surfaces

| Réglage | Défaut | Rôle |
|---|---|---|
| `ai.attachImages` | **faux** | la bascule de la fonctionnalité |
| `ai.imagesConsentGiven` | **faux** | le consentement distinct, nommant le prestataire |
| `ai.compat.imagesAttested` | **faux** | attestation utilisateur hors préréglage OpenAI ; **révoquée** à toute écriture d'`ai.compat.preset` ou d'`ai.compat.model` |

Les trois s'écrivent par `SettingsWindow.Save()` et par lui seul (§9.7).

**Où l'aperçu se pose : DANS la pastille** (révision du 01/09/2026). Le badge porte, entre le
vu-mètre et le texte partiel, un emplacement de pièce jointe **replié par défaut** : une
vignette à la hauteur de la pastille, une croix quand l'image est jointe, un bouton
« Joindre » quand elle est grisée, un libellé seul quand il n'y a qu'un avertissement à dire.
Il apparaît à l'ouverture de la question et disparaît quand la dictée se termine —
l'affordance ne survit jamais au moment où elle agit (voir « pas de fenêtre de grâce »).

La vignette y est **petite par nécessité** : elle dit qu'une image part, et laquelle en gros —
pas de quoi relire un texte à l'écran. C'est le compromis arrêté avec l'utilisateur le
01/09/2026, contre une pastille qui s'agrandirait ou une seconde fenêtre : **une seule surface
à regarder**. La croix **consomme son clic** (`Handled`) pour ne pas déclencher le déplacement
du badge (`OnDragStart`), et aucun de ces contrôles n'est focalisable — la pastille reste
`WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` (§7.9.3), en `SquircleBorder` et jamais un
`CornerRadius` (§7.10).

---

### 7.14 Actions dictées (lot 19)

Aux §7.12 et §7.13, le modèle **transforme un texte**. Ici il **agit** : « crée un ticket
pour ça » exécute réellement l'opération dans un service tiers, sous confirmation
humaine. Plan de référence : `docs/PLAN-19-ACTIONS-MCP.md`.

> **Décision D1′ (26/07/2026, après test terrain) — l'action passe par le CLI Claude
> Code, plus par le connector MCP de l'API.** Les §7.14.1 à §7.14.7 remplacent
> intégralement la conception « connector distant » de l'étape 1, écrite puis
> abandonnée. Ce qui avait été livré sous cette conception — registre de serveurs,
> jetons chiffrés, test de connexion — est **retiré** (Annexe D 83).

#### 7.14.1 Pourquoi la délégation, et ce qu'elle coûte

Le connector de l'API exige que **VoxLocal** détienne un identifiant pour chaque service.
Or l'utilisateur a déjà autorisé des connecteurs MCP tiers **dans son compte
Claude** ; ces autorisations vivent dans le magasin d'identifiants de Claude Code et ne
sont ni lisibles ni transmissibles. La voie connector réclamait donc une **seconde
autorisation par service**, précédée d'un lot OAuth complet — Anthropic ne conduit pas
le flux OAuth pour les consommateurs de l'API (« API consumers are expected to handle
the OAuth flow […] and to refresh the token as needed »).

La vérification qui tranche : `claude mcp list` rend ces mêmes connecteurs comme
**`✔ Connected`**. La délégation réutilise une autorisation **déjà accordée**. C'est le
seul argument qui compte ici, et il est décisif — l'économie de code n'y est pour rien.

Prix à payer, écrit pour ne pas le redécouvrir :

1. **Dépendance à un exécutable tiers** — Claude Code ≥ 2.1, installé *et* connecté.
   Absent ⇒ la fonctionnalité reste invisible, exactement comme le §7.12 sans clé API.
2. **Le lancement d'un processus coûte 1 à 3 s** avant le premier octet utile. À couvrir
   par le canal d'activité (§7.14.6), jamais à masquer.
3. **La frontière de confiance change de nature** (§7.14.2) : le connector s'exécutait
   chez Anthropic ; ici un processus tourne **sur la machine**, avec un accès potentiel
   au disque. C'est le vrai coût, et il commande toute la conception.
4. **Le compte facturé n'est plus le même** : l'action passe par l'abonnement ou les
   crédits de Claude Code, pas par la clé API du §7.12. Corollaire agréable — **les
   actions fonctionnent sans clé API**.

Ce qui ne change pas : `ask_user` (lot 14) fait de VoxLocal un **serveur** MCP ; ce lot
en fait un **client par procuration**. Les deux ne partagent rien — et ce serveur-là est
banni de toute allowlist (§7.14.7, piège 5).

#### 7.14.2 La frontière de confiance — quatre points, tous à dire

1. **Les données du service tiers transitent.** Ce que le service rend — un ticket, un
   courriel, une liste — passe par le modèle pour qu'il en fasse quelque chose.
2. **Une opération est exécutée au nom de l'utilisateur**, avec ses autorisations. Ce
   n'est plus une transformation réversible : un ticket créé existe.
3. **Le trafic n'est pas couvert par la rétention zéro** — les définitions d'outils et
   les résultats d'exécution suivent la politique de rétention standard.
4. **Nouveau, et le plus lourd : un processus capable d'écrire sur le disque est lancé
   localement.** Claude Code expose `Bash`, `Write` et `Edit` d'emblée. Rien ne garantit
   qu'un résultat d'outil hostile ne tentera pas de s'en servir — c'est précisément le
   vecteur d'injection que la voie connector évitait. La parade n'est pas une consigne au
   modèle, c'est le §7.14.4.

D'où : **désactivé par défaut**, invisible sans Claude Code détecté, aucune écriture sans
confirmation par clic, et l'onglet des réglages énonce ces quatre points avant tout
réglage.

#### 7.14.3 Les connecteurs utilisables sont ceux que voit Claude Code

`claude mcp list` est la **seule** source de vérité — pas la page « Connecteurs » de
claude.ai. Relevé du 26/07/2026 sur cette machine :

| Serveur | État rendu | Utilisable |
|---|---|---|
| `claude.ai Linear` et deux autres connecteurs `claude.ai <tiers>` | `✔ Connected` | oui |
| `claude.ai Gmail` | `! Needs authentication` | non — à réautoriser dans Claude Code |
| `google-ads`, `keyword-planner` (stdio locaux) | `⏸ Pending approval` | non |
| `voxlocal` (notre propre serveur) | `✔ Connected` | **jamais** (§7.14.7) |
| GitHub | *absent* | non — **pourtant connecté côté claude.ai** |

Deux enseignements normatifs. Le décalage claude.ai ↔ Claude Code est **réel** — GitHub
le prouve — donc l'onglet des réglages affiche le résultat de `claude mcp list` **et rien
d'autre** ; et un serveur en attente d'approbation ou d'authentification est **rendu tel
quel**, avec la manœuvre à faire, jamais masqué : sans quoi l'utilisateur cherche dans
VoxLocal un réglage qui n'y est pas.

Les noms d'outils suivent `mcp__<serveur>__<outil>`, le serveur étant normalisé (espaces
et points → `_`) : `claude.ai Linear` → `mcp__claude_ai_Linear__list_issues`. C'est
**cette** chaîne qui entre dans les listes.

**Mais ces noms ne sont pas énumérables directement**, et c'est la découverte qui a coûté
le plus de conception. Deux sources contredisent `claude mcp list` :

| Source | Ce qu'elle rend |
|---|---|
| `claude mcp list` / `mcp get` | l'état de santé du serveur — `✔ Connected` — et **rien d'autre** : ni outils, ni schémas. |
| l'événement `init` de `--output-format stream-json` | `mcp_servers` avec un statut **`pending`** pour ces mêmes connecteurs, et un tableau `tools` **où aucun de leurs outils ne figure**. Seuls les serveurs stdio locaux y sont. |

Les connecteurs de compte sont **chargés à la demande** : leurs schémas n'entrent dans le
contexte que lorsque le modèle les réclame par `ToolSearch`. « `Connected` » signifie
« joignable », pas « chargé ».

Conséquence normative : **la liste des outils d'un connecteur s'obtient par une
énumération conduite par le modèle** — un appel de découverte à allowlist réduite à
`ToolSearch`, dont la sortie est un JSON de noms et de descriptions. Elle est **mise en
cache dans `settings.json`** (des noms d'outils, rien de sensible) et rafraîchie par un
bouton explicite, jamais à chaque ouverture de la fenêtre. Un cache vide se dit ; il ne
se devine pas.

> **Correction v1.7 (audit du 27/07/2026) — la découverte ne refuse pas le serveur
> qu'elle découvre.** La règle 2 du §7.14.4 refuse nommément tout serveur du relevé qui
> ne fournit aucun outil *autorisé*. Or l'appel de découverte a, par construction, une
> allowlist **vide** : la règle le faisait donc refuser **tous** les serveurs, y compris
> celui que l'appel devait énumérer. Mesuré : `ToolSearch` rend « No matching deferred
> tools found », le modèle ne produit aucun texte, `result` vaut `""` — et l'onglet
> affiche « Réponse inattendue ». Le même appel sans ce refus rend **52 outils Linear en
> 62 s**. Le serveur **cible** est donc exempté du refus, et lui seul (Annexe D 93).
>
> Ce cache n'est pas qu'un confort d'interface : depuis la v1.7 il est la **source de la
> liste noire nominale** du §7.14.4, règle 2 bis. Sans cache, il n'y a pas de barrière
> fermée — seulement une pré-approbation.

> **Révision (07/12/2026) — un connecteur s'affiche sous le nom que Claude Code lui
> donne.** La pastille d'un connecteur est un `RadioButton` dont le contenu est du texte :
> WPF y lit le premier « _ » comme la marque d'une touche d'accès et l'efface.
> `MCP_DOCKER` s'affichait donc « MCPDOCKER », et UI Automation l'annonçait ainsi (relevé
> à l'écran le 06/12/2026). Le libellé de la pastille double ses « _ », comme les entrées
> du menu de l'icône. L'info-bulle et le titre de la fiche, rendus en texte simple,
> n'étaient pas touchés. Détail : Annexe D 208.

#### 7.14.4 La barrière — mesurée, pas supposée

Dans la voie connector, l'allowlist était appliquée **par le serveur d'Anthropic** : un
outil non listé n'existait pas pour le modèle. Ici, la lecture naïve — « `--allowedTools`
est ma liste blanche » — est **fausse, et la mesure le prouve** :

```
claude -p "ok" --output-format stream-json --verbose --allowedTools ToolSearch
→ init.tools = [ Task, Artifact, Bash, PowerShell, Edit, Write, Read, Glob, Grep,
                 WebFetch, WebSearch, CronCreate, Workflow, Skill, … ]
```

`Bash`, `Write` et `PowerShell` sont **toujours exposés**. La même commande avec
`--disallowedTools Bash Write Edit Read Glob Grep WebFetch WebSearch Task` les fait
**disparaître** du tableau. D'où la règle, à ne jamais réinverser :

> **`--allowedTools` est une pré-approbation** (ce qui ne demandera pas confirmation) ;
> **`--disallowedTools` est la seule barrière** (ce qui n'existe pas).

> **Portée depuis le 11/09/2026 (audit Astra, constat AST-02) : cette barrière ne protège
> plus qu'une LECTURE.** Tout ce que décrit ce §7.14.4 reste exact et reste en vigueur pour
> l'appel 1 — mais l'**écriture MCP est indisponible** (§7.14.5) : un outil marqué
> « Écriture » n'est plus proposé, plus exécuté, et n'entre plus dans l'allowlist de
> l'appel 1, le classement lecture/écriture la filtrant lui aussi. Le refus nominal de la
> règle 2 bis, lui, ne bouge pas : il continue de faire disparaître ces outils de la
> découverte. Lire les deux sections dans cet ordre, jamais celle-ci seule.

> **Correction v1.7 (audit du 27/07/2026) — le reçu `init` est AVEUGLE aux outils MCP,
> c'est-à-dire à tout ce qui compte ici.** La règle 5 ci-dessous affirmait qu'il détecte
> « un `permissions.allow` présent dans les réglages personnels de l'utilisateur ».
> **Mesuré faux** : avec `--settings '{"permissions":{"allow":["mcp__claude_ai_Linear__list_teams"]}}'`
> et une allowlist réduite à `ToolSearch`, l'outil **s'exécute**, `permission_denials`
> reste vide, et `init.tools` vaut toujours exactement `["ToolSearch"]`. Les schémas MCP
> étant différés (§7.14.3), ils n'entrent **jamais** dans `init.tools` — le reçu ne voit
> que les outils **intégrés**. La garantie « l'appel 1 ne peut rien écrire » n'était donc
> pas structurelle : elle dépendait des réglages personnels de Claude Code, hors de notre
> contrôle (Annexe D 94).
>
> D'où la règle **2 bis** (liste noire nominale) et la règle **6** (garde d'invocation),
> toutes deux ajoutées en v1.7. Mesuré après correction : un `permissions.allow` hostile
> sur `save_issue` ne suffit plus — l'outil, refusé nommément, devient invisible jusqu'à
> `ToolSearch`, et aucune écriture n'a lieu (Annexe D 95).

Sept règles cumulatives, toutes obligatoires :

1. **Liste noire exhaustive sur les outils intégrés.** Tout est refusé sauf `ToolSearch` —
   et « tout » veut dire *tout* ce que rend `init`, pas seulement le disque : `Artifact`
   **publie une page sur le web**, `CronCreate` **programme une exécution future**,
   `Workflow`, `Skill`, `Task` et `SendMessage` **délèguent à d'autres agents**,
   `RemoteTrigger` et `PushNotification` sortent de la machine. Une liste noire limitée à
   `Bash`/`Write`/`Edit` laisserait tout cela ouvert.
2. **Les serveurs MCP inutilisés sont refusés NOMMÉMENT.** La denylist des outils
   intégrés ne les touche pas, et un serveur **stdio charge ses outils d'emblée** —
   contrairement aux connecteurs de compte, qui sont différés (§7.14.3). Sans ce refus,
   les outils d'un serveur local sans rapport restent exposés à chaque appel. Le refus
   se fait par jeton de serveur (`mcp__keyword-planner`), pour **tout serveur du relevé
   qui ne fournit aucun outil autorisé** — jamais pour celui qui en fournit un, puisqu'un
   refus l'emporterait sur l'autorisation, ni pour le serveur **cible d'une découverte**
   (§7.14.3). Mesuré : avec cette règle, `init.tools` vaut exactement `["ToolSearch"]`.

   **2 bis. Liste noire NOMINALE sur les outils MCP du serveur qu'on utilise** (v1.7).
   Refuser le serveur entier est impossible dès qu'on veut un seul de ses outils — et
   alors *tous* ses autres outils redeviennent pré-approuvables par un `permissions.allow`
   que nous ne maîtrisons pas. La règle : **tout outil du cache de découverte qui n'est
   pas dans l'allowlist du tour en cours est refusé par son nom complet.** Un connecteur
   de 52 outils dont 3 sont autorisés en produit 49 refusés — mesuré à 1 917 caractères
   de ligne de commande, sans commune mesure avec la limite de Windows. C'est cette
   règle, et non le reçu, qui rend la barrière **close par construction** côté MCP.
3. **`ToolSearch` est autorisé, et il le faut.** C'est le chargeur des schémas différés
   (§7.14.3) : sans lui, **aucun outil de connecteur n'est atteignable**. Il ne lit que
   des définitions d'outils, n'a aucun effet de bord, et ne donne le droit d'appeler
   personne — c'est la pré-approbation qui décide de l'appel.
4. **Liste blanche réduite à l'intention.** `--allowedTools` = `ToolSearch` + les outils
   `mcp__…` du tour en cours : lecture à l'appel 1, lecture **plus l'unique outil
   confirmé** à l'appel 2. Aucun outil intégré n'y entre jamais.
5. **Reçu de vérification : l'événement `init`.** Il couvre les outils **intégrés**, et
   eux seuls — voir l'encadré de correction ci-dessus. VoxLocal lit `init.tools` et
   **abandonne l'appel** s'il contient autre chose que les outils intégrés attendus :
   `ToolSearch`, plus `StructuredOutput` **quand et seulement quand `--json-schema` est
   passé** (le CLI l'ajoute lui-même — l'oublier ferait abandonner *tous* les appels de
   proposition, exactement la panne d'Annexe D 92). Un outil intégré ajouté par une
   version future du CLI est ainsi détecté **avant** le premier jeton. Ce reçu ne dit
   **rien** des outils MCP : ne jamais lui faire porter cette promesse.
6. **Garde d'invocation : ce qui a été APPELÉ, pas ce qui était exposé** (v1.7). Le flux
   `stream-json` nomme chaque `tool_use`. VoxLocal les relève et **abandonne l'appel**
   dès qu'un outil hors de l'allowlist du tour a été invoqué. C'est le seul contrôle qui
   voie les outils MCP, donc le seul filet là où la règle 2 bis ne peut pas s'appliquer :
   l'appel de **découverte**, dont l'allowlist ne peut pas être close puisque son objet
   est précisément d'apprendre les noms. Il est *a posteriori* pour le premier appel
   fautif — c'est une limite assumée, écrite ici pour ne pas être redécouverte, et non
   une équivalence avec un refus préventif. **Ce qu'elle ne peut pas empêcher, et quand**
   (complété en v1.7, audit du 29/07, S5). (a) Lisant le `tool_use` *après* la fin du
   processus, elle constate un effet de bord **potentiellement acquis** : quand c'est
   *elle* qui abandonne — et non le reçu `init` de la règle 5, qui agit avant le premier
   jeton —, le message ne dit plus « annulée » mais « un outil inattendu a été appelé —
   le résultat est écarté ; l'opération a pu avoir lieu » (le nom au journal). (b) Le trou
   qu'elle seule couvre, la **découverte**, est *rétréci* dès qu'un cache d'outils existe
   déjà pour le serveur cible : ses outils marqués « Écriture » sont alors refusés
   nommément (règle 2 bis) *même* pendant la découverte. Il n'est pas *fermé* — une
   première découverte sans cache, ou un outil apparu côté serveur depuis la dernière
   (cache périmé), restent hors de portée d'un refus préventif, car on ne peut pas clore
   une allowlist dont l'objet même est d'apprendre des noms. Voir l'encadré ci-dessous et
   l'Annexe D 153.
7. **Aucun mode permissif, répertoire fixe.** Ni `--dangerously-skip-permissions`, ni
   `--permission-mode bypassPermissions`, ni `acceptEdits` : le mode par défaut refuse ce
   qui n'est pas approuvé au lieu de le demander, et il n'existe pas de
   `--permission-prompt-tool` sur cette version (2.1.218) — **rien ne peut donc nous poser
   de question**, c'est une propriété du montage et non un manque. Répertoire de travail
   `%LOCALAPPDATA%\VoxLocalData\agent`, créé au besoin, vide : ni `CLAUDE.md`, ni
   `.claude/`, ni serveur MCP de projet, ni fichier à lire. `--add-dir` jamais passé.

> **Correction v1.7 (audit du 29/07/2026, S5) — la barrière disait mieux qu'elle ne
> faisait, à deux endroits.** La règle 6 assume une limite *a posteriori* ; encore
> faut-il que le produit ne prétende pas le contraire. Deux défauts, désormais nommés.
> (a) **Le message d'abandon mentait par confusion de deux contrôles.** « Action
> **annulée** par sécurité » couvrait indistinctement le reçu `init` (règle 5,
> *préventif* — rien n'a été appelé) et la garde d'invocation (règle 6, *a posteriori* —
> l'outil a déjà tourné). Vrai pour le premier, faux pour la seconde : c'est l'Annexe
> D 103 (« ne jamais afficher une affirmation dont on n'a pas le signal ») prise en
> défaut sur son propre terrain. Le libellé se scinde donc selon le contrôle qui
> déclenche (§7.14.7, piège 16). (b) **Le trou de découverte n'était écrit nulle part.**
> Sur l'appel de découverte, allowlist vide par construction et serveur cible exempté du
> refus par serveur (Annexe D 93, sinon la panne totale du lot), un `permissions.allow`
> personnel sur un outil d'écriture du serveur découvert peut l'exécuter — l'Annexe D 94
> l'a mesuré sur l'appel 1 d'avant-correctif, et la découverte est dans la même
> configuration. Le durcissement — refuser nommément les outils d'écriture **déjà
> connus** du cache, même en découverte (§7.14.7, piège 17) — ferme le connu ; le reste
> (première découverte, cache périmé) est **structurel** et ne se ferme pas. Il est
> décrit ici plutôt que masqué. Voir Annexe D 153.

À ne pas faire : **`--strict-mcp-config`**. Il ne garderait que les serveurs passés par
`--mcp-config` et **supprimerait donc précisément les connecteurs du compte**, qui sont
la raison d'être du lot.

Backstop d'exécution : délai maximal (**240 s par défaut**, v1.7) puis arrêt de l'arbre
de processus ; sortie lue en `--output-format stream-json` (le `init` en est la première
ligne — c'est ce qui rend les règles 5 et 6 possibles). **Le journal ne contient jamais**
le prompt, le résultat, les arguments d'outil ni les URL de serveurs — seulement le
nombre d'outils autorisés et refusés, la durée, le nombre d'appels d'outil, le code de
sortie. Mêmes règles qu'au §7.12.1.

> **Correction v1.7 (audit du 29/07/2026, C5) — le backstop vaut aussi à l'arrêt de
> l'application, pas seulement contre un agent qui dure.** Le délai maximal ne protège que
> d'un agent *trop long* ; un agent **annulé tôt** (bulle fermée dans la seconde qui suit
> « Exécuter ») ou surpris par un « Quitter » laissait l'arbre `cmd.exe → node → claude` —
> et ses connecteurs MCP — orphelin. Deux ajouts : `RunProcessAsync` enveloppe tout ce qui
> suit `Start()` d'un `try/finally` qui tue l'arbre **sur les seuls chemins
> d'exception/annulation** (jamais avant le flush de stdout du chemin nominal, sinon le
> `result` de `ReadStream` est perdu), et un **registre statique des processus vivants** est
> vidé — tué — par `TeardownOnce` (§12.5, C3). Le backstop cesse ainsi d'être seulement un
> plafond de durée pour devenir aussi un filet de sortie. Voir Annexe D 144.

> **Le délai vient d'une mesure, pas d'une intuition** (Annexe D 99). Parcours complet
> mesuré sur Linear : découverte **67 s**, appel 1 **112,6 s** (12 tours, 11 appels
> d'outil), appel 2 **28,4 s**. Le défaut de 120 s laissait donc 7 s de marge à l'appel 1
> — un plafond qu'on frôle n'est pas un plafond. Corollaire d'interface : une opération
> de cette durée rend le canal d'activité du §7.14.6 **obligatoire**, pas décoratif.

> **Correction (plan 25, 27/08/2026) — le backstop borne aussi le VOLUME de la sortie, pas
> seulement sa durée.** Le plafond ci-dessus (240 s puis arbre tué) borne le *temps* ;
> `stdout` et `stderr`, eux, étaient lus **intégralement** (`ReadToEndAsync`) pendant toute
> cette durée, puis redécoupés ligne à ligne pour l'analyse du flux `stream-json` — pic
> transitoire à ~2-3× le volume accumulé. Un CLI ou un connecteur MCP bavard faisait donc
> grossir deux chaînes sans aucune borne. Plafond gelé : **16 Mo cumulés** sur stdout +
> stderr. Au-delà, l'arbre est tué comme sur tout chemin non nominal et l'action **échoue
> explicitement** — « sortie de l'agent trop volumineuse » — jamais par une exception non
> gérée, et jamais par une troncature silencieuse : un flux amputé rendrait un compte rendu
> qui *paraît* complet, exactement ce que le §7.14.9 interdit. Ce n'était pas une fuite (la
> rétention est libérée à la fin de l'action) : c'est un plafond qui manquait. Voir
> Annexe D 161.

#### 7.14.5 Le parcours « Agir » — deux appels, une confirmation

Le bouton **IA** d'une bulle transforme (§7.12) ; le bouton **Agir** exécute. Même dictée
d'instruction, pour la même raison qu'au §7.12 : une bulle ne peut pas prendre le focus
clavier (§7.9.3), un champ de saisie y est impossible.

| Étape | Ce qui se passe |
|---|---|
| 1. Instruction | Dictée via `DictationBroker` — silence initial 12 s, `addToHistory: false`, identique au §7.12. |
| 2. **Appel 1 — proposition** | `--session-id <uuid généré par VoxLocal>`, `--json-schema`, allowlist = **outils de lecture** cochés. Le modèle explore et rend `{ resume, outil, cible, arguments }`. **Il ne peut rien écrire** : les outils d'écriture ne sont pas seulement absents de l'allowlist, ils sont **refusés nommément** (§7.14.4, règle 2 bis). |
| 3. Confirmation | La bulle affiche le résumé, **le nom de l'outil** et **les arguments** qui seront envoyés, avec « Exécuter » / « Renoncer ». Rien ne se passe sans clic — et la bulle doit le **dire**, voir la correction ci-dessous. |
| 4. **Appel 2 — exécution** | `--resume <même uuid>`, allowlist = lecture **+ le seul outil nommé à l'étape 2** ; tous les autres outils connus restent refusés nommément. Les **arguments confirmés sont réinjectés verbatim** dans la consigne. |
| 5. Compte rendu | Le texte rendu remplace le contenu de la bulle, bandeau « ACTION EXÉCUTÉE ». Une divergence entre l'appel réellement passé et celui qui a été confirmé est **dite**. |

Cinq points de conception :

- **Le `--session-id` est imposé par VoxLocal**, jamais relu dans la sortie : la
  corrélation reste sûre même si l'appel 1 échoue tard. `--resume` évite de refaire le
  travail de lecture ; si la reprise échoue, l'appel 2 repart seul avec la proposition
  en texte — dégradation, pas échec.

  > **Correction v1.7** : ce repli était **du code mort**. Mesuré : `--resume` sur une
  > session inconnue rend un code de sortie 1, **aucun** événement `init`, et un `result`
  > de sous-type `error_during_execution` **sans champ `result`** — donc un texte vide,
  > donc `Unreadable`, alors que le repli n'était armé que sur `Failed`. L'utilisateur
  > perdait l'action qu'il venait de confirmer. Le repli s'arme désormais sur **tout
  > échec qui n'est ni une annulation ni un refus de sécurité** (Annexe D 96).

> **Correction v1.7 (test terrain du 27/07) — une question posée doit ressembler à une
> question.** Vécu : l'utilisateur a lu la proposition, compris que le ticket était créé,
> est allé le chercher dans Linear et ne l'a pas trouvé. Le journal donnait raison au
> code — `proposition en attente de confirmation`, jamais suivie d'une reprise de
> session : rien n'avait été exécuté, exactement comme prévu. **Le défaut est
> entièrement dans la formulation** (Annexe D 100), et il a trois causes cumulées :
>
> 1. le modèle rédigeait le résumé à la **première personne au futur** — « Je vais créer
>    une nouvelle issue… » — ce qui se lit comme un compte rendu, pas comme une intention.
>    Le résumé est désormais demandé à l'**infinitif** (« Créer un ticket… ») : un
>    infinitif ne peut pas se lire comme un fait accompli ;
> 2. le corps de la bulle ne portait **aucune** marque d'attente. Une ligne explicite
>    « ⏸ RIEN N'EST ENCORE FAIT » ouvre désormais le texte, avant le résumé ;
> 3. le bandeau disait « CONFIRMER · save_issue », mais un bandeau de 11 caractères ne
>    l'emporte pas sur quatre lignes de prose affirmative.
>
> *Règle :* dans un état d'attente de décision, **le texte le plus visible de la bulle
> doit dire qu'aucune décision n'est prise**. Ce n'est pas une redondance avec les
> boutons : l'utilisateur qui a lancé l'action il y a deux minutes ne relit pas les
> boutons, il lit le texte.

> **Correction v1.7 (même test terrain) — un compteur, parce qu'une attente muette se
> lit comme une panne.** L'appel 1 a duré **107 s** ; l'utilisateur a conclu à un blocage
> et n'a plus regardé la bulle. Ni le libellé fixe (« Préparation de l'action… ») ni les
> points animés du badge ne prouvent quoi que ce soit — ils tournent aussi bien quand le
> processus est mort. Le libellé porte donc les **secondes écoulées**, dans la bulle et
> sur le badge, à partir de la 3ᵉ seconde (avant, le compteur ne ferait que clignoter sur
> des attentes qu'on ne voit pas). Un nombre qui avance est la seule preuve de vie qu'une
> interface puisse donner sans mentir (Annexe D 100).

- **Les outils d'écriture ne sont jamais rendus visibles au modèle** (v1.7). Ils sont
  refusés nommément dès l'appel 1 — le modèle ne peut donc pas les *découvrir*. Pour
  qu'il puisse néanmoins en **nommer** un, la liste des outils marqués « Écriture »
  (nom **et** description, telles que le cache de découverte les porte) lui est donnée
  **dans le texte du prompt**. Sans cela il invente un nom plausible et faux : mesuré,
  `create_issue` proposé alors que le connecteur Linear n'expose que `save_issue`
  (Annexe D 95). Nommer n'est pas pouvoir appeler : c'est toute la conception.
- **L'outil proposé est vérifié contre le cache**, pas seulement contre le motif
  `mcp__…__…`. Un nom bien formé mais absent du cache est un nom inventé : la proposition
  est ramenée à une réponse, et on le dit. Si l'outil n'est pas marqué « Écriture », il
  n'y a pas d'appel 2. Une proposition n'ouvre aucun droit.
- **Le texte de la bulle est passé comme donnée délimitée**, jamais comme consigne
  (§7.12) : il sort d'un micro, et il peut désormais déclencher des actions.
- **Ce que la confirmation engage — et ce qu'elle n'engage pas** (v1.7, à lire avant de
  se rassurer). L'unité de consentement est l'**appel** : outil *et* arguments, tous deux
  affichés. L'unité d'**application**, elle, reste l'outil, parce que VoxLocal ne parle
  pas MCP — c'est le modèle qui compose l'appel final. Deux conséquences à ne pas
  masquer : (1) les serveurs MCP actuels sont grossiers — `save_issue` chez Linear est un
  *upsert*, donc autoriser « créer un ticket » autorise aussi « réécrire ou fermer un
  ticket existant » ; (2) l'appel 1 lit du contenu **tiers** dans une session que
  l'appel 2 **reprend**, si bien qu'une chaîne hostile lue à l'étape 2 est encore en
  contexte quand le modèle compose l'appel. L'épinglage des arguments et leur
  **relecture** dans le flux de l'appel 2 rendent une divergence *visible*, non
  *impossible*. La seule parade préventive serait un point de contrôle sur les arguments
  côté CLI (`PreToolUse`) : hors périmètre v1.7, noté ici pour ne pas être réinventé.

> **RÉVISION (audit Astra, 11/09/2026) — constat AST-02. L'écriture MCP devient
> INDISPONIBLE, et la décision « visible, non impossible » du paragraphe ci-dessus est
> ABANDONNÉE.** Le paragraphe précédent disait exactement le vrai et en tirait la
> mauvaise conclusion : puisque VoxLocal ne parle pas MCP, c'est le **modèle** qui
> compose l'appel de l'étape 4. L'allowlist ne garantit donc ni les **arguments**, ni
> l'**unicité** de l'appel. L'utilisateur confirme T avec les arguments A ; rien
> n'empêche le modèle d'appeler T avec B, d'appeler T **deux fois**, ou de réussir une
> opération puis une seconde, différente. L'épinglage des arguments et leur relecture
> dans le flux rendent la divergence *visible* — **après**. Or l'écriture est un effet
> **acquis** : un avertissement postérieur ne défait pas un ticket créé, un fichier
> écrasé ou un message envoyé. Une barrière qui se contente de constater n'est pas une
> barrière ; c'est la même faute que « du texte rendu » pris pour « l'opération a eu
> lieu » (§7.14.9), portée cette fois sur un effet irréversible chez un tiers.
>
> **Ce qui change.**
>
> 1. Les outils marqués « Écriture » ne sont plus **proposés** ni **exécutables**.
>    L'**appel 2** de la table ci-dessus (étape 4) n'existe plus pour eux : une
>    proposition d'écriture est ramenée à une réponse, comme l'est déjà un nom d'outil
>    absent du cache de découverte.
> 2. La **lecture reste** entière : exploration, résumé, réponse — tout le §7.14 qui ne
>    produit aucun effet chez un tiers est inchangé, y compris le refus nominal de la
>    règle 2 bis (§7.14.4), qui reste la barrière de l'appel 1. « Entière » se lit au
>    regard du point 4, et pas contre lui : l'**allowlist de l'appel 1 est filtrée par
>    le même classement**. Un nom porté « Lecture » par un serveur et « Écriture » par
>    un autre — `settings.json` est en clair, deux serveurs peuvent se contredire — est
>    une **écriture**, donc il n'entre pas dans l'allowlist. Sans ce filtre, la porte
>    rouverte serait la pire des trois : le modèle appellerait l'outil à l'appel 1,
>    sans proposition, donc sans confirmation ni refus possibles.
> 3. Le refus porte une **explication produit** — pourquoi c'est indisponible, pas un
>    message d'erreur technique — et s'affiche **comme les autres refus : sur le badge,
>    jamais en notification** (§7.13.5).
> 4. Le classement lecture / écriture qui décide de ce refus est une **fonction pure
>    testée**, au même titre que `BuildInvocation` (doctrine §7.15, Annexe D 92-93) :
>    ce qui interdit un effet ne se lit pas dans un journal.
>
> **Ce qui ne ferme PAS ce constat, et ne doit pas être tenté à la place** : un prompt
> plus strict (le texte lu à l'appel 1 est du contenu tiers, et il est encore en contexte
> quand le modèle compose l'appel — §7.14.2), une analyse du flux après coup, ou un
> avertissement de divergence mieux formulé. Aucun des trois n'empêche l'effet.
>
> **Ce qui rouvrirait l'écriture**, noté ici pour ne pas être réinventé — et ni l'un ni
> l'autre n'entre dans cette campagne, tous deux supposant un transport ou un mécanisme
> de permission qu'il faut d'abord **vérifier sur la documentation du CLI réellement
> installé**, jamais deviner (aucun flag CLI inventé, même règle qu'au §7.18.6 pour les
> identifiants de modèle) :
>
> - un **adaptateur déterministe** : l'agent ne rend qu'une proposition, et c'est
>   l'application qui exécute l'appel exact. Suppose que VoxLocal sache parler aux
>   connecteurs, ce qui n'est pas le cas aujourd'hui — leurs connexions appartiennent au
>   CLI ;
> - une **passerelle à autorisation éphémère** (un point de contrôle `PreToolUse` côté
>   CLI) vérifiant, **avant** l'envoi, le triplet `(outil, arguments, identifiant
>   d'opération)` contre le snapshot affiché à l'utilisateur, avec droit consommé
>   atomiquement une seule fois, refus des noms de propriétés dupliqués dans les
>   arguments, et contrôle des droits **au moment de l'envoi** au cas où l'utilisateur
>   les aurait révoqués entre-temps.
>
> Tant qu'aucun des deux n'est vérifiable, la bonne réponse produit n'est pas une
> barrière de façade : c'est de **ne pas offrir la fonction**.

#### 7.14.6 Le badge pendant l'action

Le §7.13.5 a posé `ShowActivity` / `FlashActivity` / `ClearActivity` et laissé deux
manques à ce lot, qu'une opération de 10 à 40 s rend obligatoires :

- **`UpdateActivity(label)`** — le libellé suit l'étape (« Préparation… », « En attente de
  confirmation », « Exécution… ») sans repasser par `ShowActivity`.
- **Restauration après une dictée** — une dictée démarrée pendant l'attente rend le badge
  à la machine à états ; au retour à `Idle`, l'activité mémorisée **se réaffiche** au lieu
  de disparaître (limite assumée du §7.13.5).

Interdits inchangés : ni `Error`, ni `Processing`, ni élargissement du tableau du §4.3.

#### 7.14.7 Pièges

1. **`--strict-mcp-config` supprime les connecteurs du compte.** *Symptôme :* un montage
   « propre » et parfaitement déterministe… qui n'a plus accès à Linear. *Règle :* le
   déterminisme vient de l'allowlist, pas de la configuration des serveurs.
2. **Une liste blanche n'est pas une liste noire — mesuré, pas supposé.** *Symptôme :*
   `--allowedTools ToolSearch` laisse `Bash`, `Write` et `PowerShell` dans `init.tools`.
   *Règle :* le refus explicite est la barrière, l'autorisation ne l'est pas (§7.14.4).
3. **Une liste noire « disque » ne suffit pas.** *Symptôme :* `Bash`/`Write`/`Edit`
   refusés, mais `Artifact` publie une page web, `CronCreate` programme une exécution
   future et `Workflow`/`Task` délèguent à d'autres agents. *Règle :* tout est refusé
   sauf `ToolSearch`, et le reçu `init` le vérifie à chaque appel.
4. **Un serveur MCP local sans rapport fait échouer TOUS les appels.** *Symptôme :*
   « Action annulée par sécurité » à chaque fois, sans qu'aucun outil n'ait servi.
   *Cause :* un serveur stdio charge ses outils d'emblée, la denylist des intégrés ne le
   touche pas, et le reçu les voit comme inattendus. *Règle :* refuser nommément tout
   serveur du relevé qui ne fournit aucun outil autorisé (§7.14.4, règle 2).
5. **Refuser `ToolSearch` rend le lot inopérant.** *Symptôme :* aucun outil de connecteur
   n'est appelable, sans le moindre message — leurs schémas sont différés (§7.14.3) et
   n'entrent dans le contexte que par lui. *Règle :* il est autorisé, et lui seul parmi
   les intégrés.
6. **`Connected` ne veut pas dire « chargé ».** *Symptôme :* on cherche les outils de
   Linear dans `init.tools`, ils n'y sont pas, on conclut à une panne. *Règle :* les
   connecteurs y sont `pending` par construction ; l'énumération passe par un appel de
   découverte, mise en cache (§7.14.3).
7. **`claude` n'est pas un `.exe`.** Installé par npm, c'est `%APPDATA%\npm\claude.cmd` —
   un `ProcessStartInfo` avec `UseShellExecute = false` sur « claude » échoue. Résoudre
   par le PATH puis repli sur le dossier npm global, et refuser proprement si introuvable.
8. ~~**Claude Code n'a pas de sortie structurée garantie.**~~ **Faux depuis la v1.7** :
   `--json-schema <schéma>` existe (mesuré sur 2.1.218) et contraint la réponse aussi
   sûrement que l'`output_config` du §7.12. La proposition passe par lui. L'analyse
   tolérante (blocs de code retirés, premier objet équilibré) **reste** en second rideau,
   pour l'appel de découverte et pour une version du CLI qui ne connaîtrait pas le
   drapeau — mais elle n'est plus la ligne de front. *Corollaire à ne pas rater :* le
   drapeau ajoute `StructuredOutput` à `init.tools` (§7.14.4, règle 5).
9. **Ne jamais autoriser `mcp__voxlocal__*`.** VoxLocal s'interrogerait lui-même :
   `ask_user` ouvre une bulle et attend une réponse pendant que la bulle appelante attend
   l'action. Interblocage garanti.
10. **Un serveur `Pending approval` ou `Needs authentication` ne sert à rien** et ne se
   répare pas depuis VoxLocal — il faut une session interactive de Claude Code
   (`claude mcp login <nom>`). Le dire, avec la manœuvre.
11. **La découverte ne doit pas refuser le serveur qu'elle découvre** (v1.7). *Symptôme :*
   « Réponse inattendue — impossible de lister les outils », donc aucun outil, donc aucun
   droit accordable, donc **le bouton ⚡ Agir n'apparaît jamais** — une fonctionnalité
   entière invisible pour un refus de trop. *Cause :* l'allowlist d'une découverte est
   vide, et « refuser tout serveur sans outil autorisé » englobait alors la cible.
   *Règle :* le serveur cible est exempté, et lui seul (§7.14.3).
12. **Un refus l'emporte sur une pré-approbation, y compris celle de l'utilisateur**
   (v1.7). C'est ce qui sauve le montage : `--disallowedTools <outil>` bat un
   `permissions.allow` portant sur ce même outil, et l'outil disparaît jusque de
   `ToolSearch`. C'est aussi ce qui le casse si on l'oublie : refuser un outil qu'on
   voulait autoriser le rend introuvable et le modèle **invente** un nom voisin.
13. **`--json-schema` ajoute un outil intégré.** *Symptôme :* « Action annulée par
   sécurité » sur tous les appels de proposition, alors que l'appel de découverte passe.
   *Cause :* `init.tools` vaut `["StructuredOutput", "ToolSearch"]` dès que le drapeau est
   passé. *Règle :* le reçu attend `StructuredOutput` **si et seulement si** le schéma est
   passé — pas inconditionnellement, sans quoi on perd la détection d'un ajout futur.
14. **Le relevé des serveurs est un point de défaillance unique.** La liste noire par
   serveur est calculée sur `claude mcp list`. Si ce relevé échoue, plus rien n'est refusé,
   les outils d'un serveur stdio reviennent dans `init.tools`, et le reçu abandonne
   **tous** les appels — la panne d'Annexe D 92 par un autre chemin. *Règle :* un relevé
   indisponible est un **échec explicite et nommé**, jamais un relevé vide.
15. **Sans `--model`, le CLI emploie le modèle de SESSION.** *Symptôme :* une action
   prend deux minutes, et l'utilisateur dit — à raison — qu'il ferait plus vite à la main.
   *Cause :* le modèle de session est Opus. *Règle :* §7.14.8, et ne jamais laisser la
   latence d'une fonctionnalité dépendre d'un réglage qu'on ne passe pas.
16. **Le message d'abandon doit nommer le contrôle qui a déclenché** (v1.7, S5).
   *Symptôme :* « Action annulée par sécurité » après qu'un outil inattendu a réellement
   été appelé — l'utilisateur croit l'effet empêché alors qu'il peut être acquis.
   *Cause :* le reçu `init` (préventif) et la garde d'invocation (*a posteriori*)
   partageaient un seul libellé. *Règle :* la garde d'invocation dit « un outil inattendu
   a été appelé — le résultat est écarté ; l'opération a pu avoir lieu » ; le reçu `init`,
   qui agit avant le premier jeton, garde « annulée » (§7.14.4, règle 6).
17. **La découverte est le seul endroit où la règle 2 bis ne peut pas tout fermer**
   (v1.7, S5). *Symptôme :* pendant une découverte, un `permissions.allow` personnel sur
   un outil d'écriture du serveur découvert peut s'exécuter. *Cause :* l'allowlist d'une
   découverte est vide (son objet est d'apprendre les noms) et le serveur cible est
   exempté (piège 11). *Règle :* refuser nommément les outils d'écriture **déjà connus**
   du cache même pendant la découverte ; le résidu — première découverte, ou outil apparu
   depuis — n'est rattrapé que par la garde d'invocation, *a posteriori* (§7.14.4,
   règle 6).

#### 7.14.9 « Du texte rendu » n'est pas « l'opération a eu lieu »

Vécu le 27/07 (Annexe D 103) : un appel s'est terminé normalement — `Action : terminée
(112 caractères rendus)`, aucune alerte —, la bulle a affiché **ACTION EXÉCUTÉE**, et
aucun ticket n'existait dans Linear.

C'était prévisible, et c'est le prompt lui-même qui le rendait inévitable : il demande au
modèle *« si l'exécution a échoué, dis-le et explique pourquoi en une phrase »*. Un échec
produit donc **exactement le même code de sortie qu'un succès**, avec une phrase polie.
`AgentStatus.Ok` ne signifie que « le CLI a rendu du texte ».

> **Règle : le succès d'une opération ne se lit JAMAIS dans la prose du modèle.** Il se
> lit dans le flux, structurellement — l'outil confirmé a-t-il été appelé, et son
> `tool_result` porte-t-il `is_error` ? Mesuré : `is_error: true` est présent sur un
> résultat en échec, absent sinon. Deux cas valent « non exécutée », et tous deux
> produisent le statut `ToolFailed` :
>
> 1. **l'outil confirmé n'a jamais été appelé** — le modèle a raconté sans faire ;
> 2. **tous ses appels ont échoué** — le serveur a refusé.
>
> La bulle affiche alors « ACTION NON EXÉCUTÉE » en teinte d'erreur, garde le compte
> rendu (il explique le pourquoi) et **ne propose pas de refaire le même appel à
> l'identique**, qui échouerait pareil. `ToolFailed` est exclu du repli automatique pour
> la même raison.

C'est la troisième fois dans ce lot que l'interface affirme quelque chose que le code ne
sait pas : Annexe D 100 (« à confirmer » lu comme « c'est fait »), Annexe D 101 (« les
arguments diffèrent » sans dire lesquels), et celle-ci. La règle transverse tient en une
phrase : **ne jamais afficher une affirmation dont on n'a pas le signal.**

> **Révision (audit Astra, 11/09/2026) — constats AST-06 et AST-03 : la preuve
> d'exécution passe de DEUX états implicites à TROIS états explicites.** La règle
> ci-dessus était juste et son implémentation la trahissait : un appel d'outil naissait
> `Failed = false` et ne passait à `true` que si un `tool_result` portait
> `is_error: true`. Autrement dit, **l'absence de nouvelle valait bonne nouvelle**. Un
> `tool_use` émis puis un texte final, sans aucun `tool_result` — flux tronqué, processus
> tué, sortie bornée atteinte, résultat arrivé après la fin de lecture —, et
> `!Failed` déclarait l'action réussie. C'est le même défaut que celui du §7.14.9,
> déplacé d'un cran : on ne lisait plus la prose du modèle, on lisait un **défaut de
> champ**.
>
> **Contrat — l'issue d'un appel d'outil.**
>
> 1. Trois états au minimum, sans valeur par défaut optimiste : **`Pending`** (émis,
>    aucun résultat reçu — *indéterminé*, jamais « réussi »), **`Succeeded`**,
>    **`Failed`**. L'état initial est `Pending`.
> 2. L'**identifiant** de l'appel est conservé, et un résultat n'est rattaché qu'à
>    l'identifiant **exact** qu'il nomme. Un résultat portant un identifiant inconnu est
>    ignoré, pas appliqué au dernier appel vu.
> 3. **Résultats hors ordre et identifiants dupliqués** : un résultat peut arriver après
>    un autre appel (il est rattaché par identifiant, pas par rang) ; un second résultat
>    pour un identifiant déjà résolu **ne rétrograde pas** une issue terminale — le
>    premier résultat reçu fait foi, le suivant est journalisé (identifiant et statut
>    seulement) et ignoré.
> 4. Le **statut terminal du CLI et son code de sortie** sont retenus en plus des issues
>    d'outils. Un texte final non vide ne vaut plus `Ok` à lui seul.
> 5. **Un succès d'outil suivi d'une erreur CLI reste un effet ACQUIS.** On ne le
>    transforme jamais en « rien n'a eu lieu » : c'est précisément ce raisonnement qui
>    autoriserait un rejeu (AST-03) sur une opération déjà passée. **Le verdict d'outil
>    PRIME donc sur le verdict terminal**, et il s'applique à *toute* exécution portant un
>    appel à risque — pas seulement à celles que le CLI a terminées normalement. L'issue
>    rendue à la bulle est alors l'un des trois statuts qui **closent la proposition**
>    (`Ok`, `ToolFailed`, `ToolUnknown`) ; tout autre statut ramène le bouton
>    « Exécuter », c'est-à-dire propose de rejouer l'opération. Le message d'erreur du
>    CLI n'est pas perdu pour autant : il est **conservé** en avertissement à côté du
>    compte rendu, il ne décide simplement plus de l'issue. Quand rien n'est à risque —
>    aucun appel, ou tous en erreur —, la reprise reste légitimement offerte.
> 6. Les formes JSON sont **validées avant** lecture de propriété, et les bornes
>    numériques du terminal vérifiées. Un champ absent ou d'un autre type n'est pas une
>    valeur par défaut : c'est une forme inattendue, et elle laisse l'appel `Pending`.
> 7. **Deux appels dont un `Pending` ne produisent aucune conclusion globale.**
>    L'incertitude d'un seul appel suffit à rendre l'ensemble incertain ; l'interface le
>    dit, elle ne moyenne pas. Ce cas a son statut — `ToolUnknown` — et son bandeau,
>    **ISSUE INDÉTERMINÉE** en teinte d'erreur : il s'ajoute aux deux cas `ToolFailed`
>    ci-dessus sans les remplacer. Le compte rendu du modèle est conservé (il explique
>    ce qui a été tenté), la proposition est close, et **aucune reprise n'est offerte** :
>    contrairement à `ToolFailed`, l'effet a peut-être eu lieu.
> 8. **Un verdict qui ferme la proposition porte TOUJOURS un compte rendu non vide**
>    (Annexe D 182). Avant cette révision, la garantie tenait par accident : `Ok`
>    n'existait que si le texte final était non vide, et les trois statuts de clôture
>    impliquaient donc un corps à afficher. Le point 5 l'a rompue — un run que le CLI a
>    mal terminé, texte vide, peut désormais sortir en `Ok`, `ToolUnknown` ou
>    `ToolFailed`. Or la bulle ne remplace le corps que si le texte reçu est non vide :
>    elle laissait alors à l'écran le texte de la **proposition**, « ⏸ RIEN N'EST ENCORE
>    FAIT — à confirmer : … », sous le bandeau **ACTION EXÉCUTÉE**. C'est mot pour mot la
>    contradiction de l'Annexe D 100, et elle envoie refaire à la main une opération déjà
>    passée chez le tiers — le doublon qu'AST-03 nomme. Le verdict garantit donc lui-même
>    le compte rendu, en reprenant le message qu'il vient de composer (effet acquis /
>    issue indéterminée / action non exécutée) ; à défaut de message, la phrase du statut.
>    Un verdict qui **ne** ferme **pas** la proposition n'est pas touché : la bulle y
>    restaure la proposition, et c'est bien son texte qui doit rester à l'écran.
>
> **Contrat — le droit de retenter** (AST-03). Le rejeu générique de l'appel d'écriture
> est supprimé et remplacé par une **preuve d'exécution** à quatre valeurs :
> `NotStarted`, `StartedOutcomeUnknown`, `CompletedSucceeded`, `CompletedFailed`.
>
> - Une reprise autonome n'est permise que sur une preuve **précise d'absence de
>   session, établie AVANT tout lancement**. « Zéro appel observé dans un flux tronqué »
>   n'en est pas une : on n'a pas vu, ce n'est pas qu'il ne s'est rien passé.
> - Sur **expiration après départ** : le droit est **consommé**, et le résultat est
>   annoncé **indéterminé**. Une annulation utilisateur et un refus de sécurité
>   n'ouvrent **aucun** rejeu.
> - Un **redémarrage de l'application** après un résultat inconnu ne rejoue jamais
>   automatiquement.
> - `Failed = false` n'est donc plus, nulle part, une preuve de succès ni un droit à
>   retenter. Les tests qui le fabriquaient sont migrés vers une preuve de résultat
>   explicite — pas recréés sous un autre nom.
>
> *Note* : avec la révision du §7.14.5 ci-dessus (écriture MCP indisponible), ces
> contrats ne s'appliquent plus qu'aux outils de **lecture** et au statut terminal du
> CLI. Ils sont conservés en entier : ce sont eux, et non l'indisponibilité de
> l'écriture, qui empêchent l'interface d'affirmer ce qu'elle ne sait pas — et ce sont
> eux qu'il faudra si l'écriture rouvre un jour.

#### 7.14.8 Le modèle est LE facteur de latence

Mesuré le 27/07 après un test terrain où l'utilisateur a jugé la fonctionnalité
inutilisable (« c'était super lent, je le fais plus vite à la main ») :

| Configuration de l'appel 1 | Durée | Tours | Appels d'outil | Arguments rendus |
|---|---|---|---|---|
| Modèle de session (`claude-opus-4-8`), effort par défaut | **107 à 112 s** | 8 à 12 | 7 à 11 | identifiants résolus |
| `--model sonnet --effort low` | **36 s** | 11 | 10 | identifiants résolus, **identiques** |

Le point à retenir, parce qu'il est contre-intuitif : **le nombre d'appels d'outil est le
même**. Ce n'étaient donc ni le réseau, ni la taille de l'allowlist, ni les allers-retours
MCP — c'était le modèle. Trois fois plus rapide à travail et résultat rigoureusement
égaux (Annexe D 102).

Deux règles :

1. **`--model` et `--effort` sont toujours passés**, jamais laissés au défaut de session.
   Une fonctionnalité dont la latence dépend d'un réglage qu'on ne contrôle pas n'a pas de
   latence : elle a une loterie. Défauts : `sonnet` et `low`.
2. **Ces deux valeurs sont bornées à une liste close par `Sanitize`.** Elles partent en
   arguments de ligne de commande, et `settings.json` est un fichier en clair que
   l'utilisateur édite.

L'effort `low` est acceptable ici alors qu'il ne l'était pas au §7.12 (Annexe D, retouche
IA), et la différence mérite d'être dite : au §7.12 le modèle **rédige**, et un effort
faible produisait une compression au lieu d'une amélioration. Ici il **oriente des appels
d'outil**, tâche où l'effort compte peu — et surtout sa proposition passe sous les yeux de
l'utilisateur avant la moindre écriture. Le garde-fou n'est pas la puissance du modèle,
c'est la confirmation.
11. **Le résultat d'un outil est du texte tiers.** Il ne devient jamais une consigne : ni
    pour le modèle (délimitation), ni pour nous (aucun contenu de résultat au journal).
12. **Une bulle occupée par une action ne doit pas être fermée par `EnforceCap`** — même
    protection qu'au §7.12.5 piège 4, et c'est le défaut réel relevé à l'audit du plan
    (`?? _bubbles[0]` ferme une bulle occupée quand aucune n'est libre).

---

### 7.15 Correction IA automatique des dictées (lot 20)

> **Révision (plan 33, 24/09/2026).** À partir du lot A1, la correction passe par
> l'opération `correct` du serveur Vox2AI (§7.22), **hors molette** (`level` nul) : c'est
> le serveur qui choisit un modèle rapide, et `ModelForCorrection` disparaît avec les
> anciens prestataires. Le **fail-open silencieux** est inchangé : crédits épuisés, plafond
> du jour ou service indisponible livrent le texte brut, et le badge le dit une fois par
> session (§7.22.5). `ShouldAutoCorrect` teste la présence d'un jeton valide et la
> présence de `correct` dans `capabilities.operations`. Le consentement
> `ai.autoCorrectConsentGiven` est conservé et nomme Vox2AI ; il est **redemandé** au parc
> existant, puisque le destinataire change. Le délai dédié 5..30 s reste le plafond.

Les §7.12 et §7.13 attendent un geste : cliquer un bouton, presser un raccourci. Le
lot 20 supprime le geste — **chaque dictée, une fois transcrite localement, est relue par
Claude avant d'être livrée**. Orthographe, homophones, accords, pronoms, temps et noms
propres ; **aucune reformulation**.

Origine de la décision : la comparaison du 27/07/2026 avec Superwhisper et Wispr Flow.
Ils n'ont pas une meilleure *oreille* que Parakeet — les mesures 2026 donnent Parakeet v3
**devant** Whisper sur le français. Ils ont une **couche de correction par LLM au-dessus
de la transcription brute**, activée par défaut, et c'est elle qui absorbe les erreurs
vécues ici : « je vais manger une pizza » pour « j'ai mangé une pizza », « tu peux faire
la tâche » pour « je peux faire la tâche », « voit sur » pour « vois-tu ». Le vocabulaire
personnel (§9.6) traite les substitutions **stables** ; il ne peut rien contre des erreurs
grammaticales, contextuelles par nature. La littérature valide l'approche (« generative
error correction » post-ASR, arXiv 2307.04172 et 2505.17410 : 40 à 60 % de réduction du
taux d'erreur sur le vocabulaire spécialisé, sans réentraîner le modèle).

```
FinalizeSession → redécodage intégral → TranscriptPostProcessor (lot 16)
               → [CorrectAsync, borné par un délai dédié, fail-open]
               → HistoryService → TextInjector / bulle
```

> **Correction (plan 27, 28/08/2026) — « relue par Claude » devient « relue par le
> prestataire choisi », et le modèle rapide se choisit par prestataire.** La correction
> tourne à **chaque** dictée : elle a besoin d'un modèle petit et rapide, et le §7.16.1 la
> tient délibérément à l'écart de l'échelle de puissance. Cette exigence est portable,
> l'identifiant ne l'est pas. Le modèle employé est donc rendu par une **fonction pure**
> (`ModelForCorrection`), par prestataire :
>
> - `anthropic` : `ai.autoCorrectModel` — **inchangé**, Haiku par défaut, et la latence
>   médiane mesurée (1 229 ms, Annexe D 114) reste la référence ;
> - `openai-compat` : `ai.compat.fastModel` s'il est renseigné, **sinon repli sur**
>   `ai.compat.model`. Aucun identifiant tiers en dur (§7.18.6, §2.1.2 du plan) : les deux
>   champs sont saisis par l'utilisateur, et un prestataire compatible sans modèle n'est pas
>   *disponible* — donc ne corrige rien, plutôt que d'échouer en 404 à chaque dictée.
>
> Tout le reste de la section est inchangé : le prompt dédié (décision D2) et ses exemples
> négatifs, la liste des termes de l'utilisateur, le délai dédié borné 5..30 s, et surtout le
> **fail-open silencieux** — une correction qui échoue livre le texte brut, quel que soit le
> prestataire, et seule une clé refusée remonte, une fois par exécution. La garde
> `ShouldAutoCorrect` (§7.15.2) teste désormais la **disponibilité du prestataire courant**
> au lieu de la seule présence d'une clé : chez `anthropic`, c'est strictement la même
> condition. Le consentement `ai.autoCorrectConsentGiven` (§7.15.4) nomme le prestataire par
> son nom d'affichage et **n'est pas redemandé** au parc existant (§2.1.9 du plan).
> Annexe D 163.

#### 7.15.1 La rupture de promesse, dite en toutes lettres

C'est la **troisième** fonctionnalité réseau de VoxLocal, après la vérification de mises à
jour (§12.5) et la retouche IA (§7.12/§7.13) — et la seule qui envoie du texte **sans
qu'on le lui demande à chaque fois**. Le §1.1 est reformulé en conséquence.

Quatre règles, du même rang que celles du §7.12.1 :

1. **Désactivée par défaut** (`ai.autoCorrect = false`), et invisible sans clé API : le
   §7.12 doit être activé *et* une clé enregistrée, sinon l'interrupteur est grisé avec
   la raison dans sa propre légende (Annexe D 81).
2. **La transcription ne bouge pas.** Ce qui part est le texte **déjà transcrit**, jamais
   l'audio. La reconnaissance vocale reste intégralement locale — c'est la promesse du
   §1.1 et elle n'est pas entamée.
3. **Consentement propre** au moment de l'activation (§7.15.4). `ai.consentGiven` couvre
   un envoi déclenché par clic ; un envoi automatique est une autre promesse.
4. **Le journal reste muet** (§10.3) : longueurs, durée, statut, modèle, tokens. Jamais le
   texte, et **jamais le prompt assemblé** — il porte les termes du vocabulaire de
   l'utilisateur, qui sont déjà du contenu personnel.

Le point d'insertion est `FinalizeSession`, **entre le post-traitement (lot 16) et
l'historique** : le seul endroit du parcours où le texte définitif existe sans être encore
livré. Corriger *après* l'injection — remplacer le texte déjà collé, à la façon de Wispr
Flow — imposerait une seconde injection, un clignotement visible, et la gestion du cas
« l'utilisateur a déjà retouché à la main ». L'historique enregistre la version
**corrigée** : c'est celle qu'on voudra recoller.

L'appel est **synchrone sur le thread de finalisation**, et la machine à états reste à
`Processing` : les points animés du badge couvrent l'attente. **Aucun état neuf, aucune
transition ajoutée.**

#### 7.15.2 La garde de déclenchement

Cinq conditions, toutes nécessaires (`AiRewriteService.ShouldAutoCorrect`, fonction pure) :

| Condition | Pourquoi |
|---|---|
| `ai.enabled` | même service, même clé, même facture que le §7.12 |
| `ai.autoCorrect` | l'interrupteur propre à ce mode |
| une clé enregistrée | sans elle rien ne peut aboutir : ne pas même essayer |
| **`_addToHistory`** | LE discriminant : les dictées d'**instruction** ne sont pas des transcriptions |
| texte ≥ 15 caractères | « oui », « ok », « ferme la fenêtre » n'ont rien à gagner d'un aller-retour |

> **Amendement v1.8 (lot 22, §7.16).** La correction automatique **ne suit pas** la molette
> de puissance : elle garde `ai.autoCorrectModel` (Haiku 4.5) et son effort en dur. La
> raison est chiffrée — elle tourne à chaque dictée, et sa latence médiane mesurée
> (1 229 ms, Annexe D 114) tient précisément parce qu'elle est sur le modèle le moins cher.
> L'emporter avec le cran renchérirait et ralentirait **toutes** les dictées à l'insu de
> l'utilisateur, pour un mode dont le §7.15.6 dit que le risque est le modèle *zélé*, pas
> le modèle *faible*. La frontière est ancrée par un test (`AiPower.Apply` n'écrit que
> `Model` et `Effort`), pas par cette phrase.

La quatrième est la moins évidente et la plus importante. `DictationBroker` (lots
14/17/18/19) fait passer par la **même session** les instructions de retouche (« mets ça
au passé »), les instructions d'action et les réponses à un `ask_user`. Les corriger
doublerait les appels réseau et **déformerait des consignes**. Le drapeau existe déjà
depuis le §7.12.3 : « une consigne n'est pas une transcription ».

Elle est **pure et testée condition par condition** — c'est elle qui tient la promesse de
confidentialité, et la leçon du lot 19 (Annexe D 92/93) est qu'un calcul de barrière
enfoui dans du code d'appel ne se prend jamais en défaut avant l'utilisateur.

#### 7.15.3 L'appel

**Décision D2 — un prompt système DÉDIÉ, pas celui de la retouche.** Les deux tâches sont
opposées : le §7.12 demande un travail d'écriture sur instruction, la correction
l'**interdit**. Le risque est donc l'inverse de celui du lot 17 (§7.12.4, où un effort
trop bas compressait) : c'est un modèle **zélé** qui reformulerait un texte déjà correct.
D'où des exemples négatifs explicites (« ne raccourcis pas, ne réorganise pas, ne
complète pas »), la consigne « dans le doute, ne corrige pas », et l'instruction de rendre
un texte déjà correct **caractère pour caractère**.

Le prompt inclut la **liste des termes que l'utilisateur emploie** — cibles des règles de
vocabulaire (§9.6) puis termes techniques. C'est l'équivalent, au niveau du LLM, de
l'`initial_prompt` de Whisper dont se servent les concurrents. Les cibles des règles
passent **en premier** : une règle est un choix explicite, la liste technique est un seed
que nous avons livré ; si le plafond tranche, il doit sacrifier le seed.

Le texte et les termes sont des **données délimitées**, jamais des consignes (règle
§7.12.2) — le texte sort d'un micro, et les termes sortent d'un `settings.json` que
l'utilisateur édite. Un terme est nettoyé de ses chevrons et de ses retours à la ligne :
sans quoi un terme nommé `</termes>` refermerait le bloc et la suite se lirait comme une
instruction.

**Décision D3 — modèle dédié, défaut `claude-haiku-4-5`**, `thinking` désactivé,
`effort: low`. La retouche à la demande exige du jugement (§7.12.4) ; la correction est
mécanique et sa latence est payée à **chaque** dictée. L'interdiction de reformuler est
dans le prompt, pas dans la profondeur de raisonnement. Réglage `ai.autoCorrectModel`,
distinct de `ai.model`, mêmes choix. Sortie structurée `{ text }` réutilisée telle quelle,
`max_tokens = 4096` (sans raisonnement, la sortie ne fait guère plus que l'entrée, et une
dictée plafonne à 55 s de parole).

**Garde-fou de dernier recours contre la reformulation.** Le prompt l'interdit ; une
interdiction n'est pas une garantie. `IsPlausibleCorrection` écarte une réponse dont la
longueur tombe sous la moitié ou dépasse le double de l'original : ce n'est plus une
correction, c'est un résumé ou un développement. Bornes volontairement **larges** — elles
n'attrapent que les dérives grossières, la fidélité fine restant l'affaire du prompt et de
la recette terrain. Une réponse écartée suit le fail-open : le texte brut poursuit sa route.

> **Correction v1.7 (audit du 29/07/2026, S1) — le `<texte>` du correcteur était fixe, comme
> celui de la retouche.** Le paragraphe ci-dessus ne nettoyait que le **terme** ; le TEXTE,
> lui, était interpolé brut dans une balise `<texte>` **fixe** — un `</texte>` dicté refermait
> le bloc, et cette faille part à **chaque** dictée (le correcteur est automatique), pas
> seulement quand l'utilisateur ouvre une bulle. La correction est la même qu'au §7.12.2 : le
> texte reçoit un **délimiteur à marqueur aléatoire par appel** (`BuildCorrectorMessage` gagne
> le `nonce`), pendant que le **terme reste nettoyé façon `SanitizeTerm`** — c'était déjà juste
> pour lui, dont la fidélité n'importe pas. Le texte, lui, n'est jamais altéré (le correcteur
> doit rendre un texte déjà propre **caractère pour caractère**, D2/D3 ci-dessus). La
> construction reste une fonction pure testable (adaptation de `BuildCorrectorMessage` et de
> ses `AutoCorrectTests`, avec un texte contenant `</texte>`). Voir Annexe D 147.

#### 7.15.4 Le consentement

`ai.consentGiven` (§7.12) couvre un envoi **déclenché par un clic**. Un envoi
**automatique et systématique** est une promesse différente : elle se demande à part,
dans un `ai.autoCorrectConsentGiven` propre, par un dialogue de confirmation **au moment
où l'on coche l'interrupteur** dans les Paramètres — et **jamais en pleine dictée**, où il
serait une interruption et non un choix.

Le dialogue dit exactement trois choses : chaque dictée partira sans autre confirmation,
la transcription reste sur la machine, les appels sont facturés sur la clé de
l'utilisateur. Un refus **n'est pas un changement d'état** : ni sauvegarde, ni ligne de
journal (Annexe D 82).

#### 7.15.5 Le délai

Réglage **dédié**, `ai.autoCorrectTimeoutSeconds`, défaut **10 s**, borné **5..30** par
`Sanitize`. Les 30 s de `ai.timeoutSeconds` sont pensées pour quelqu'un qui attend devant
une bulle ; ici l'utilisateur attend son texte **au curseur** — au-delà d'une dizaine de
secondes, un texte brut immédiat vaut mieux qu'un texte parfait en retard.

Deux conséquences d'implémentation :

- le délai court est tenu par un `CancellationTokenSource` **lié au jeton d'annulation de
  la session**, pas par le client SDK : Échap pendant `Processing` doit abandonner l'appel
  et suivre le chemin d'annulation existant ;
- le client SDK étant partagé avec la retouche, son `Timeout` prend le **maximum** des deux
  réglages. Sans quoi régler la retouche à 5 s couperait aussi les corrections.

#### 7.15.6 Pièges

1. **Ne jamais bloquer `FinalizeSession` sans borne.** Le thread de finalisation tient la
   fin de session. L'appel est enveloppé d'un délai **et** lié à l'annulation de la
   session. Ne **jamais** passer par `Error` pour un échec réseau : fail-open, journal,
   c'est tout.
2. **Fail-open strict.** Tout statut ≠ `Ok` laisse le texte d'origine poursuivre sa route.
   Une dictée n'est jamais perdue ni bloquée par le réseau — c'est ce qui rend le mode
   supportable, puisqu'il s'interpose entre l'utilisateur et son texte à chaque fois.
3. **Le prompt correcteur doit interdire ce que le prompt de retouche encourage** (voir
   §7.15.3). La recette du §7.15.7 vérifie l'**identité** sur un texte déjà propre.
4. **Ordre de construction dans `App`** : le service de retouche est créé bien **après** la
   session. D'où `AttachAiCorrector`, jamais un paramètre de constructeur — et la session
   doit rester fonctionnelle sans (tests, `--transcribe`, fenêtre de debug).
5. **Les dictées d'instruction ne sont PAS corrigées** (§7.15.2, quatrième condition).
6. **Plafonner les termes injectés** : 200, premiers de la liste. Le seed en livre une
   soixantaine, un utilisateur enthousiaste peut en saisir cinq cents — et ce prompt part
   à **chaque** dictée.
7. **Pas de spam d'erreurs.** `Offline`, `TimedOut`, `RateLimited` sont **silencieux**
   (journal seul) : une notification à chaque dictée dans un train serait insupportable et
   l'utilisateur ne peut rien y faire. Seule une **clé refusée** est un échec réparable :
   on le dit, **une fois par exécution** — le répéter à chaque dictée serait le défaut
   d'Annexe D 82 à la cadence de la parole.
8. **La latence perçue se mesure, elle ne s'estime pas.** Chronométrer raccourci-relâché →
   texte au curseur, avec et sans le mode, sur les mêmes phrases. Si le défaut dépasse
   ~2,5 s en médiane, il doit être réexaminé avant publication : c'est le facteur
   d'adoption, comme l'a montré le lot 19 (Annexe D 102 — le modèle était LE facteur de
   latence). **Correction du 28/07/2026** : ce protocole ne peut pas mesurer ce qu'il vise
   — un temps de réaction humain (200-300 ms sur chaque borne) contre un seuil de 2 500,
   et « les mêmes phrases » est impossible puisque deux dictées produisent deux audios
   donc deux durées de décodage. L'appel étant **synchrone** dans le thread de
   finalisation, sa durée journalisée EST le surcoût : la mesure se lit dans le journal,
   le bras témoin disparaît (Annexe D 114).
9. **Tous les modèles proposables n'acceptent pas les mêmes réglages.** `effort` et le
   thinking adaptatif datent de la génération 4.6 ; `claude-haiku-4-5` lui est antérieur
   et l'API y **refuse** `effort` — 400 systématique. Or `AvailableModels` est **commune**
   aux trois réglages (retouche, correction, test de clé) et les trois points d'appel
   envoyaient `effort` sans condition. Le lot 20 ayant choisi Haiku par défaut (D3, pour
   la latence), la correction automatique **n'a jamais fonctionné une seule fois**. D'où
   `AiRewriteService.SupportsEffort`, fonction **pure** et testée — même leçon qu'au lot
   19 : ce qui décide de la forme d'un appel réseau ne vit pas au milieu de l'appel
   (Annexe D 113).

#### 7.15.7 Recette terrain

Sept vérifications, **de deux natures** — et la distinction commande le protocole
(Annexe D 114). Les points 1, 2 et 7 portent sur le **comportement du modèle** et ne
demandent qu'un texte en entrée : ils sont déroulés sans micro par
`VoxLocal.exe --selftest-correction <rapport.md>` (`Services/CorrectionSelfTest.cs`), en
une vingtaine de secondes, rejouables à chaque changement de modèle, de prompt ou de
liste de vocabulaire. Les points 3 à 6 portent sur la **plomberie du bureau** et exigent
un micro et des mains. Le protocole détaillé vit dans
`docs/RECETTE-20-CORRECTION-IA-DICTEE.md`.

1. *(harnais)* Des textes fautifs de longueurs variées → corrigés.
2. *(harnais)* Des textes déjà corrects, jusqu'à ~300 caractères → rendus **caractère
   pour caractère** (piège 3).
3. Réseau coupé → la dictée sort en moins d'une seconde de plus que d'habitude, texte
   brut, **zéro** notification.
4. Échap pendant `Processing` → abandon propre, aucun texte livré.
5. Bouton IA d'une bulle pendant que le mode est actif → l'instruction dictée n'est **pas**
   corrigée (piège 5), et la retouche fonctionne comme avant.
6. Mode Prompt (lot 16) : hésitations retirées **puis** correction — pas de résurrection.
7. *(harnais)* Surcoût médian, lu dans le journal et non au chronomètre (piège 8),
   consigné en Annexe D. **Mesuré le 28/07/2026 : 1 229 ms** sur onze appels avec
   `claude-haiku-4-5` — sous le seuil des 2 500 ms.

#### 7.15.8 Hors périmètre

- **Auto-apprentissage du dictionnaire** (Wispr Flow observe les corrections au clavier) :
  exige de surveiller le champ cible après injection — intrusif, incompatible avec la
  posture de confidentialité du projet.
- **Hotwords sherpa-onnx** (le vrai biais du décodeur) : toujours bloqués par
  l'hallucination de `modified_beam_search` (issue k2-fsa n° 3267).
- **LLM local** pour corriger hors ligne : un second modèle résident contredirait le budget
  mémoire (§3) ; à réexaminer si un modèle < 1 Go s'avère un jour suffisant.

---

### 7.16 Puissance de l'IA à la molette (lot 22)

> **Révision (plan 33, 24/09/2026) — la molette choisit un niveau de qualité.** À partir du
> lot A5, les cinq crans ne désignent plus un couple modèle + effort connu de
> l'application : ils envoient un **niveau de 1 à 5** au serveur Vox2AI, dont le routeur
> décide du modèle (§7.22.1). Plus de qualité consomme plus de crédits ; l'application ne
> le chiffre pas. Le cran n'est toujours **pas persisté**, et la correction automatique
> reste hors molette. Les identifiants de modèle des tableaux ci-dessous deviennent une
> référence historique, jamais une constante du binaire.

Jusqu'ici, arbitrer la qualité contre le coût et la latence demandait d'ouvrir les
Paramètres et de dérouler une liste de modèles — et l'**effort de raisonnement**, lui,
n'était pas réglable du tout : il était codé en dur par point d'appel (`Effort.Medium` +
thinking adaptatif pour la retouche, `Effort.Low` + thinking coupé pour la correction et le
test de clé). Le lot 22 met ce cadran **sous la main** : la molette, en survolant une bulle
de note ou le badge, monte ou descend une **échelle de puissance à cinq crans**, et un
indicateur dit en permanence où l'on se situe.

> **Correction (plan 27, 28/08/2026) — l'échelle de puissance appartient au prestataire
> `anthropic`.** Les cinq crans du §7.16.2 sont un **catalogue de modèles Claude** doublé
> d'un vocabulaire d'**effort** propre à l'API Anthropic (`SupportsEffort` ; Haiku 4.5 refuse
> `effort`, Annexe D 113). Ni l'un ni l'autre ne se traduit sur un prestataire compatible, où
> le modèle est un champ **saisi** (§7.18.6) et où il n'existe aucun réglage d'effort
> standard. Décision gelée du plan (§2.1.5) :
>
> - toute cette section — l'échelle, le geste `Ctrl` + `Alt` + molette, la bulle dédiée,
>   l'indicateur, la persistance et le plancher de délai — ne vaut que lorsque `ai.provider`
>   vaut `anthropic` ;
> - sur tout autre prestataire, **la molette est inactive** : le hook `WH_MOUSE_LL` ne
>   **consomme pas** l'événement, qui repart intact vers l'application dessous (le zoom du
>   navigateur, le défilement — ce que l'utilisateur attend d'une combinaison que VoxLocal
>   n'utilise pas), et le pas-à-pas de Paramètres → IA est **masqué** plutôt que grisé
>   (§9.8) : un cadran qui ne commande rien est un mensonge d'interface ;
> - le cran reste **déduit, jamais persisté** (§7.16.3), et rien n'est écrit au changement de
>   prestataire : revenir à `anthropic` retrouve exactement le cran d'avant.
>
> Une échelle générique, résolue par prestataire, est **reportée** (§5.5 du plan, hors
> campagne) : elle demande une correspondance modèle ↔ cran que seul l'utilisateur peut
> établir, faute de catalogue vérifiable. Annexe D 163.

#### 7.16.1 Un réglage GLOBAL, et pourquoi

Le cran vaut pour **les trois usages qui appellent `RewriteAsync`** : le bouton ✨ IA d'une
bulle (§7.12), la retouche de la sélection au raccourci (§7.13) et « Tester la clé ».

C'est délibéré, et c'est le §7.13 qui l'impose : ce chemin s'exerce depuis **n'importe
quelle application**, sans aucune interface où se régler. Un cran propre à chaque bulle
l'aurait laissé sur le réglage global, c'est-à-dire sur un réglage que rien n'exposait. Une
molette qui règle « cette bulle-ci » ne peut pas servir un raccourci global.

Il ne vaut **pas** pour la correction automatique des dictées (§7.15), qui garde
`ai.autoCorrectModel`. Elle tourne à **chaque** dictée : sa latence médiane mesurée
(1 229 ms, Annexe D 114) tient précisément parce qu'elle est sur Haiku, et l'emporter avec
la molette renchérirait et ralentirait toutes les dictées à l'insu de l'utilisateur. La
frontière est ancrée par un test, pas par cette phrase.

#### 7.16.2 L'échelle

| cran | modèle | effort envoyé | thinking | `max_tokens` | plancher de délai |
|---|---|---|---|---|---|
| 5 | `claude-opus-5` | `high` | adaptatif | 16384 | 90 s |
| 4 | `claude-opus-5` | `medium` | adaptatif | 8192 | 60 s |
| **3** | `claude-sonnet-5` | `medium` | adaptatif | 8192 | — |
| 2 | `claude-sonnet-5` | `low` | adaptatif | 8192 | — |
| 1 | `claude-haiku-4-5` | **aucun — champ omis** | aucun | 8192 | — |

**Le cran 3 est le comportement d'avant le lot 22, au bit près.** C'est la propriété
structurante, et elle est gratuite : un `settings.json` d'avant ce lot n'a pas de champ
`ai.effort`, il vaut donc `medium`, et la requête produite est identique. Une échelle qui
déplacerait silencieusement le comportement par défaut de tout le parc à la mise à jour
serait pire que pas d'échelle du tout.

**Le cran 1 est honnêtement dégradé, et son libellé le dit.** Sur `claude-haiku-4-5`, l'API
**refuse** `effort` (Annexe D 113) : ni effort, ni thinking adaptatif. Or le test terrain du
26/07 (§7.12.4) a mesuré qu'à effort *faible* — configuration **supérieure** à celle-ci —
« améliore mon message tel un senior prompt engineer » produisait une **compression, plus
floue que l'original**. Le cran existe parce que le bout bon marché de l'échelle a un usage
réel (corriger des fautes, traduire), mais il s'annonce « corrections mécaniques, pas de
réécriture » plutôt que « le plus rapide ». Le §7.16.10 le mesure avant publication.

> **Correction (plan 27, révision du 28/08/2026 au soir).** L'échelle n'est plus propre à
> Claude : le prestataire compatible OpenAI (§7.18.4) porte **sa propre échelle** dès que
> son préréglage est **OpenAI** — cinq crans sur la famille GPT-5.6, noms et tarifs
> **vérifiés sur la documentation d'OpenAI le 28/08/2026** (ce qui lève l'interdit du
> §7.18.6 : il visait les identifiants *non vérifiables*, pas les identifiants vérifiés) :
>
> | cran | modèle | `reasoning_effort` | tarif (entrée / sortie, par million de jetons) |
> |---|---|---|---|
> | 5 | `gpt-5.6-sol` | `high` | 4 $ / 20 $ |
> | 4 | `gpt-5.6-sol` | `medium` | 4 $ / 20 $ |
> | **3** | `gpt-5.6-terra` | `medium` | 2 $ / 12 $ |
> | 2 | `gpt-5.6-luna` | `medium` | 0,20 $ / 1,20 $ |
> | 1 | `gpt-5.6-luna` | `low` | 0,20 $ / 1,20 $ |
>
> Même geste, mêmes trois surfaces, même invariant (`CompatLevelOf(CompatRung(n)) == n`,
> cran jamais stocké — §7.16.3) : la paire vit dans `ai.compat.model` +
> `ai.compat.effort`, **distincte** de la paire Claude, si bien qu'un aller-retour entre
> prestataires n'écrase rien. Le budget suit l'effort comme chez Claude (`MaxTokensFor`),
> en `max_completion_tokens` (§7.18.4). Les autres préréglages (Mistral, Groq, OpenRouter,
> Ollama, Personnalisé) n'ont **pas** d'échelle : la molette y reste inactive et le modèle
> est celui du panneau « Avancé » (§9.8). Motif : la recette du 28/08 — l'utilisateur a
> collé sa clé dans le champ « Modèle », parce que pour lui « le modèle se choisit à la
> molette ». C'était la bonne attente, et l'objectif n° 1 du plan 27 (l'utilisateur non
> technique : **coller la clé, et rien d'autre**) l'exige. Annexe D 164.

#### 7.16.3 Le modèle de données : le cran est DÉDUIT, jamais stocké

`ai.model` et `ai.effort` restent la seule vérité ; le cran est une **dérivation pure**
(`Services/AiPower.cs`). Un champ `ai.powerLevel` aurait été une seconde source de vérité :
il se serait périmé dès qu'un autre chemin aurait touché le modèle, et `Sanitize` aurait dû
arbitrer entre deux champs décrivant la même chose — sans arbitrage correct possible
(Annexe D 122). L'invariant `LevelOf(Rung(n)) == n` est ce qui rend la déduction sûre.

**L'échelle est un CHEMIN, pas une CAGE.** `Sanitize` borne le *vocabulaire* de l'effort
(`low|medium|high` ; `xhigh`/`max` rabattus sur `high`) ; il ne ramène pas la paire sur un
cran. Une combinaison écrite à la main (`opus + low`) reste légitime et servie telle quelle.
L'indicateur montre alors le cran le plus **proche** — à égalité, le plus **bas**, on ne
surclasse jamais silencieusement la dépense sur la clé de l'utilisateur — et l'info-bulle
nomme la **paire réelle**, pas le libellé du cran.

`EffortFor(model, effort)` replie `SupportsEffort` : la garde du §7.15.6 devient impossible
à contourner, même avec un `settings.json` qui associerait Haiku à un effort élevé.

#### 7.16.4 Le geste

**Le geste est `Ctrl` + `Alt` + molette, et il vaut PARTOUT** — un hook souris bas niveau
(`Core/WheelHook.cs`, `WH_MOUSE_LL`) le capte quelle que soit l'application au premier plan.
Les fenêtres de VoxLocal gardent le même geste en `PreviewMouseWheel` (avant `NoteScroll`,
qui consomme la molette *même en butée*) : c'est le **repli** quand le hook est coupé.

> **Correction v1.8 (test terrain du 28/07/2026).** La première version ne branchait le
> geste que sur les fenêtres de VoxLocal, en écartant explicitement le hook global comme
> « hostile ». À l'usage, cela le rendait presque inatteignable : la molette n'atteint que
> les fenêtres de son propre processus, or le badge est masqué au repos (§7.16.5) et une
> bulle n'existe que si une dictée en a produit une. *« Ça s'active que quand je hover sur
> la bulle. »* Le hook est donc installé — mais le choix de la combinaison change avec lui.

**Pourquoi `Ctrl` + `Alt` et pas `Ctrl` seul.** Un hook qui capte la molette doit
**consommer** l'événement, sans quoi l'application dessous défile ou zoome pendant qu'on
règle la puissance. Or `Ctrl` + molette est le zoom dans à peu près tout — navigateurs,
éditeurs, Explorateur, lecteurs PDF : le confisquer globalement coûterait un geste
fondamental du système, en permanence, pour un réglage qu'on touche quelques fois par jour.
`Ctrl` + `Alt` n'est presque jamais lié, et appartient déjà à la famille des raccourcis du
projet (`Ctrl + ²` pour la dictée, `Ctrl + Alt + ²` pour la retouche de sélection, §6.7).

**Deux garde-fous, parce qu'un hook global reste une confiscation** :

- `ai.powerWheelGlobal` (Paramètres → IA, **actif par défaut** — ce geste n'envoie rien,
  contrairement aux réglages du §7.12). Décoché, seules les fenêtres de VoxLocal répondent.
- Le hook ne consomme l'événement **que si la retouche IA est réellement utilisable**
  (§7.12.1). Sur une installation sans clé, `Ctrl + Alt + molette` repart intact vers
  l'application dessous : rien n'est confisqué à qui n'a rien demandé.

**Le callback est appelé pour CHAQUE mouvement de souris du bureau**, pas seulement pour
les touches — c'est la différence avec le hook d'Échap (§6.6), et elle est structurante. Le
test le moins cher vient donc en premier (le message), le prédicat de disponibilité en
dernier, et le corps se réduit à un `PostMessage` vers la fenêtre message-only de
`HotkeyManager` (§6.6 : référence forte au délégué, `CallNextHookEx` sur tout le reste).
Contrairement au hook d'Échap, celui-ci vit toute la session : le geste doit valoir à tout
instant, pas seulement pendant une dictée.

> **Correction v1.8 (test terrain du 28/07/2026).** La première version arbitrait dans
> l'**espace**, sur la doctrine du §7.9.4 : le texte gardait la molette, le reste de la
> carte réglait la puissance. Elle fonctionnait, et elle a été rejetée à l'usage pour deux
> raisons liées. La même molette faisait **deux choses selon le pixel survolé** — un geste
> dont le sens dépend d'une frontière invisible. Et surtout, elle **exigeait un indicateur
> permanent** dans le bandeau de chaque bulle pour être devinable : c'est ce que
> l'arbitrage spatial coûte, une affordance résidente dans une fenêtre dont le contenu est
> un texte à lire. Le modificateur supprime les deux d'un coup — le geste est explicite,
> **identique sur les deux fenêtres**, la molette nue redevient partout le défilement, et
> l'indicateur peut quitter la bulle pour vivre le temps du geste (§7.16.5). L'argument
> « `Ctrl+molette` est indécouvrable » reste vrai, et c'est le pas-à-pas des Paramètres qui
> y répond : il est le contrôle canonique, la molette n'est qu'un accélérateur.

Trois décisions, dans l'ordre du code — et l'ordre est la conception :

1. **disponibilité d'abord**, avant toute consommation de l'événement — sans clé ni
   consentement, le geste est **muet et laisse passer** : la note défile comme avant, et
   rien n'annonce une fonctionnalité en ligne que l'installation n'a pas demandée (§7.12.1) ;
2. **les deux modificateurs ensuite**, avant tout effet ; le badge applique la même règle
   bien que rien n'y défile, et le hook global la même encore — un modificateur qui ne
   vaudrait qu'à un endroit ne serait pas un modificateur, ce serait un piège ;
3. **refus journalisé** quand la bulle travaille (`IsBusy`, édition, proposition d'action en
   attente) — même motif que `BeginEdit` : un geste sans effet est indiscernable d'une
   panne. Une ligne par **épisode** d'occupation, pas une par encoche.

**L'accumulation des deltas est une fonction pure** (`UI/Glass/WheelNotch.cs`). Une souris à
crans envoie ±120 par encoche, mais un pavé tactile de précision envoie une rafale de
deltas partiels (8 à 40) plus une traîne d'inertie : un `if (e.Delta > 0) cran++` ferait
traverser les cinq crans d'un seul geste — l'utilisateur croirait avoir monté d'un cran, la
facture verrait autre chose. Un reste vieux de plus de 500 ms est jeté (paramètre
`reprise`, décidé sur `e.Timestamp` pour que la fonction reste pure).

Tous les crans d'une rafale sont appliqués **d'un coup** : un toast, une écriture, une
ligne de journal.

#### 7.16.5 La bulle DÉDIÉE à la puissance

**L'indicateur ne vit dans aucune fenêtre existante — il a la sienne**, `PowerHudWindow` :
une capsule de verre qui apparaît **près du curseur** au premier cran, porte la jauge, le
`n/5` et le libellé du cran, et se retire 1,6 s après la dernière encoche. C'est l'idiome
de l'incrustation de volume.

> **Correction v1.8 (demande utilisateur du 28/07/2026).** La première version posait une
> jauge **permanente** dans le bandeau de métadonnées de chaque bulle de note. Elle était
> le prix de l'arbitrage spatial (§7.16.4) : sans elle, rien n'annonçait le geste. Verdict
> à l'usage : *« je ne suis pas fan de montrer la jauge des bulles de message »*. Le
> diagnostic tient en une phrase — **une bulle de note porte un texte à lire**, et un
> indicateur résident y ajoute du mobilier pour une valeur qui ne change qu'au moment où on
> la règle. Le passage à `Ctrl + molette` a supprimé le besoin d'affordance résidente ;
> l'indicateur a donc pu partir dans sa propre fenêtre, où il ne coûte plus rien au repos.

Trois propriétés structurantes :

- **Elle est SURVOLABLE, et le survol la retient** (demande utilisateur du 28/07). On lâche
  `Ctrl` + `Alt` pour lire ce qu'on vient de choisir, et jusque-là elle s'effaçait pendant
  qu'on la lisait. Corollaire non négociable : **elle prend alors la molette à son compte**
  (`OnWheel`). La première version portait `IsHitTestVisible="False"` pour qu'elle n'avale
  pas l'encoche suivante — ce qui la rendait du même coup insurvolable. Le correctif n'est
  pas de la rendre inerte mais de lui **apprendre le geste** : une surface qui répond à la
  molette ne peut pas l'avaler, et régler la puissance en pointant l'indicateur de
  puissance est d'ailleurs le geste le plus évident qui soit. Sans cela, une fenêtre
  survolable posée au-dessus de tout priverait de molette la bulle qu'elle recouvre, et le
  repli du §7.16.4 (hook global coupé) cesserait de fonctionner.
- **Elle naît SOUS le curseur, jamais dessous** — décalage de 26 unités. Née survolée, elle
  ne repartirait plus tant que la souris n'a pas bougé. Près du bas de l'écran, où le
  bornage la ramènerait sur le curseur, elle bascule **au-dessus** : l'invariant est
  préservé au lieu de dépendre de l'endroit du geste.
- **Une seule instance, partagée, créée à la demande.** En créer une par geste paierait un
  HWND, un échantillon GDI du fond et une pile optique à chaque encoche ; deux instances se
  superposeraient sur un geste rapide. Elle ne se **déplace pas** une fois visible — suivre
  le curseur la ferait papillonner et périmerait l'échantillon de fond à chaque cran.
- **Aucune aura.** Un halo est une horloge à 20 Hz ; cette fenêtre vit 1,6 s pour dire un
  nombre (règle 12.4 — rien ne s'anime hors action).

**Le badge n'affiche donc rien de plus**, et c'est ce qui rend le geste gratuit chez lui :
sa largeur ne change pas, or c'est le redimensionnement qui est le poste de coût nº 1 du
§7.5. Il ne fallait surtout pas passer par `ShowActivity` / `FlashActivity` — trois pièges
vérifiables dans `BadgeWindow` : `RenderActivity` vide `HeadRun`/`AccumRun` (il
**effacerait le transcript à l'écran**) ; `ShowActivity` mémorise `_activityLabel` même
sous dictée et `HandleState` le **restaure** au retour à `Idle` (un « Puissance 4/5 »
survivrait à la dictée et se rallumerait après) ; `ClearActivity` **masque le badge**.

`_hideTimer` se **prolonge**, jamais ne s'**arme** : il n'est démarré que dans la branche
`Idle` de `HandleState`, et le lancer ici masquerait le badge en pleine dictée.

Pendant une dictée le geste est **refusé et journalisé** : le badge appartient alors au
transcript.

> **Limite assumée.** Au repos, `HideBadge` pose `Visibility.Hidden`, et une fenêtre masquée
> ne reçoit aucune entrée souris. Le geste n'existe donc sur le badge que lorsqu'il est
> **déjà à l'écran** (dictée, appel en cours, message d'erreur, maintien après injection).
> Le rallumer exigerait un hook souris global, qui intercepterait toute molette du bureau —
> hors de question. Le badge est une surface de bonus ; **la bulle et les Paramètres sont
> les surfaces réelles.** Par construction, la molette ne passe pas non plus pendant un
> `DragMove()` ni un `DoDragDrop` : ce sont des boucles modales Windows et OLE.

#### 7.16.6 L'indicateur

`UI/Controls/PowerMeter.cs`, calqué sur `LevelMeter` : une **capsule qui se remplit** avec
le cran, pleine au cran 5. Aucune allocation au rendu (§7.5), brosses figées, capsule et non
rond (§7.10.3). Le dégradé violet → bleu est **partagé** avec le vumètre
(`GlassTheme.EnergyFill`) pour que les deux ne puissent pas diverger.

> **Correction v1.8 (choix utilisateur du 28/07/2026).** La première version dessinait
> **cinq barres** de hauteur croissante dont N allumées — l'idiome de la force d'un signal,
> retenu au motif que cinq crans sont cinq choses et non une fraction. À l'écran, l'escalier
> se lisait comme un objet composite là où le geste, lui, est continu. La lecture discrète
> n'est pas perdue : elle est portée par le « n/5 » et par le libellé du cran, qui
> accompagnent toujours la jauge — la règle 7.6 est tenue par le texte, pas par la forme.
> Le cran 1 remplit un cinquième et non zéro : l'échelle commence à 1, et un cran bas doit
> se voir comme *un peu* de puissance, pas comme une jauge éteinte.

**La teinte ne varie PAS avec le cran.** Une rampe vert → rouge lirait « danger » sur le
cran 5, qui est justement le bon quand on le demande ; la règle 7.6 veut que la couleur ne
porte jamais l'information seule, et le §7.10.11 veut le matériau achromatique — seule la
lumière derrière lui change. **Le signal est le REMPLISSAGE.**

**Une transition ponctuelle, jamais entretenue.** Le remplissage court en 220 ms sur un
changement de cran — c'est le geste qui le déclenche, donc c'est une action (règle 12.4), et
c'est ce qui fait que la jauge se remplit *sous la molette* au lieu de sauter. En mouvement
réduit elle est **supprimée**, pas remplacée par un créneau (règle 11.5). Rien ne tourne
entre deux gestes : sous une bulle au repos, deux horloges tournent déjà sans jamais
s'arrêter (Annexe D 116, constat non corrigé), et une troisième pour décrire une valeur qui
ne bouge pas serait indéfendable.

**Il n'apparaît que dans deux endroits** : la bulle dédiée du §7.16.5, le temps du geste, et
le pas-à-pas de Paramètres → IA, où il double la valeur numérique. **Jamais** dans une bulle
de note ni dans le badge — un test de fumée épingle cette absence, sans quoi un refactor
futur pourrait la réintroduire « pour la découvrabilité » sans voir qu'elle a été retirée
exprès.

#### 7.16.7 La persistance

L'ordre est structurant, et il est porté une seule fois par `Services/AiPowerController.cs`
pour les trois surfaces :

1. la **mémoire** change immédiatement — un clic ✨ IA 50 ms plus tard doit déjà voir le
   nouveau cran ; un réglage qui n'agit qu'après un délai n'est pas un réglage ;
2. le **client SDK** est invalidé immédiatement — le plancher de délai a pu changer ;
3. le **fichier** n'est écrit qu'après un anti-rebond de 600 ms. Chaque `Save()`
   re-sérialise l'objet entier (une trentaine de kilo-octets avec le vocabulaire et le cache
   d'outils MCP) : une écriture par encoche en ferait une trentaine par seconde.

`Flush()` est appelé à la fermeture : sans lui, un dernier cran suivi d'une fermeture rapide
est perdu, et « global et persistant » devient « global et parfois persistant ».

> **Divergence assumée avec le §9.7.** `SettingsWindow.Save()` était le « point de passage
> unique » des écritures. Le contrôleur devient un second écrivain, parce qu'il doit sauver
> depuis une bulle et depuis le badge, où cette fenêtre n'existe pas. `SettingsWindow`
> devient *abonnée* : elle suit le cran (`LevelChanged`) et joue l'accusé sur `Saved`, sans
> jamais rappeler `Save()` derrière — ce serait une seconde écriture pour rien.

Le pas-à-pas de Paramètres → IA **remplace** l'ancienne liste de modèles. Garder les deux
aurait déplacé la double source de vérité du modèle de données vers l'interface, et une
matrice modèle × effort proposerait deux cases **impossibles** (`haiku + effort`, 400
systématique) : rejouer l'Annexe D 113 mot pour mot. Ce pas-à-pas est aussi le **chemin
accessible** — la molette est un accélérateur, jamais le seul chemin.

#### 7.16.8 Le délai suit le cran, sans écraser le réglage

Le client SDK est **partagé** entre la retouche et la correction, et son délai était figé au
plus long des deux réglages, soit 30 s par défaut. Opus en effort élevé le dépasse : sans
plancher, **monter la molette rendrait un échec** — « La retouche a pris trop de temps » —,
facturé jusqu'à deux fois par `MaxRetries = 1` (Annexe D 123).

Le cran porte donc un **plancher** (`AiPower.ClientTimeoutSeconds`), jamais une écriture de
`ai.timeoutSeconds` : celui-ci appartient à l'utilisateur, et l'écraser ferait que le cran 3
ne serait plus le comportement d'avant pour qui l'a porté à 45 s. Un réglage plus long n'est
jamais raccourci. La correction automatique conserve sa borne courte par son propre jeton
d'annulation (§7.15.5).

#### 7.16.9 Journal

Le cran, l'identifiant du modèle, la chaîne d'effort et l'**origine** du geste (`bulle`,
`badge`, `paramètres`). Ce sont des **catégories**, pas du contenu — même argument que
`kind` au §7.13.4 : §13 l'autorise. **Jamais** le texte de la bulle, ni sa longueur, ni
l'instruction : un changement de réglage n'est pas une opération sur un texte.

Une ligne par valeur **stabilisée** (sur le tick d'anti-rebond), pas une par encoche. Les
deux lignes de `RewriteAsync` gagnent le cran et l'effort : sans eux, les crans 4 et 5 —
tous deux Opus — seraient indiscernables au journal, et une plainte « c'est lent » ou « ça a
coûté cher » resterait indiagnostiquable. C'est l'angle mort exact qui a rendu l'Annexe
D 113 invisible.

#### 7.16.10 Recette

`VoxLocal.exe --selftest-puissance rapport.md` (`Services/PowerSelfTest.cs`) déroule deux
textes témoins aux cinq crans et rapporte latence, longueur, statuts. **Appels réels,
facturés** : jamais déclenché depuis l'interface. Le cran est déplacé en mémoire puis
restauré ; rien n'est enregistré.

Deux questions bloquent la publication, et elles n'ont pas de réponse théorique :

1. **le cran 1 rend-il une correction ou une compression ?** Un ratio de longueur inférieur
   à 1 sur le cas « jugement » confirmerait qu'il rejoue le défaut du §7.12.4 ;
2. **le cran 5 se cogne-t-il au délai ou au plafond de jetons ?** Un `TimedOut` ou un
   `max_tokens` au cran 5 invalide les valeurs du §7.16.2.

Restent à la main, parce qu'elles exigent une souris : la molette elle-même sur une bulle
(le bandeau règle, le texte défile), sur le badge pendant une dictée (refus), la
synchronisation du pas-à-pas avec une fenêtre de paramètres ouverte, et la survie du cran à
un redémarrage.

#### 7.16.11 Hors périmètre

- **L'agent d'actions (§7.14)** garde ses propres `actions.model` / `actions.effort` : il
  parle au CLI Claude Code, avec son propre vocabulaire d'alias et cinq niveaux d'effort.
  Une échelle commune mélangerait deux surfaces d'autorisation disjointes (décision D1′).
- **Le cache de prompt** (`cache_control`) sur le bloc système : c'est la seule optimisation
  qui rendrait vraie une promesse chiffrée sur le coût, et elle est **indépendante du cran**.
  À traiter séparément ; d'ici là l'interface reste qualitative.
- **Une surcharge par bulle** (« cette note-ci mérite Opus ») : elle laisserait le §7.13 sur
  un réglage que rien n'exposerait, et ajouterait une règle à expliquer.

---

### 7.17 Palette de favoris au double-appui sur Ctrl (lot 23)

Une bulle de note (§7.9) meurt avec sa session : on l'insère, on la copie, on la ferme, et
son texte finit dans l'historique (§10.2) — un tampon tournant que « Effacer l'historique »
vide. Or certaines formules servent **tous les jours** : une signature, une relance, une
réponse type, un bloc de code. Les redicter à chaque fois est un travail que la machine
devrait faire.

Le lot 23 leur donne un endroit : on **épingle** un texte d'un clic sur ★, et **deux appuis
brefs sur Contrôle** rappellent, depuis n'importe quelle application, une grille de tout ce
qui a été épinglé — cherchable, et où un clic **insère** dans la fenêtre qu'on venait de
quitter.

#### 7.17.1 Le geste : pourquoi un DOUBLE-appui, et pourquoi un hook

`RegisterHotKey` ne sait pas enregistrer un raccourci qui n'est **qu'un modificateur** :
Windows n'émet de `WM_HOTKEY` que pour une combinaison modificateur + touche. Le §6.2 ne
peut donc rien pour ce geste — il vient d'un **hook clavier bas niveau** (`WH_KEYBOARD_LL`,
`CtrlTapHook`), le troisième du projet après celui d'Échap (§6.6) et celui de la molette
(§7.16.4).

**Ce hook ne consomme RIEN, jamais.** C'est la différence essentielle avec `WheelHook`, qui
avale délibérément la molette pendant un réglage : ici, avaler quoi que ce soit reviendrait
à casser `Ctrl+C` dans toutes les applications de la machine. `CallNextHookEx` est appelé
sur tous les chemins, et le Ctrl part intact vers l'application dessous, où il ne fait rien
de son côté. C'est ce qui rend le geste **sans effet de bord**.

**Un appui SIMPLE est exclu**, et ce n'est pas de la prudence de principe : Ctrl relâché
seul arrive à longueur de journée — un `Ctrl+C` abandonné, un Ctrl tenu pour un clic, un
raccourci commencé puis annulé. Une palette qui s'ouvrirait là-dessus serait insupportable
au bout de dix minutes.

La décision est une **fonction pure**, `CtrlTap.Feed` (même règle que `WheelNotch`, §7.16.4)
— un tapotement est un appui **relâché en moins de 250 ms sans qu'aucune autre touche ne
soit tombée entre-temps**, et deux tapotements comptent s'ils sont séparés de **400 ms au
plus**. Chacune de ces trois conditions écarte un faux positif réel, et chacune a son test :

| Ce qui passe | Ce qui ne passe pas | Pourquoi |
|---|---|---|
| Ctrl, Ctrl (bref, bref) | Ctrl seul | l'appui simple est le bruit de fond du clavier |
| Ctrl gauche puis Ctrl droit | Ctrl tenu 1 s ×2 | sélection multiple à la souris — le hook ne voit pas les clics, seule la durée tranche |
| — | Ctrl+C, Ctrl+C | une autre touche est tombée entre les deux |
| — | AltGr, AltGr | sur clavier français, AltGr = Ctrl gauche synthétique + **Alt droit**, qui salit l'appui |

**Limite assumée** : le hook ne voit pas la souris. « Ctrl enfoncé, clic, relâché » deux
fois en moins de 400 ms est indiscernable d'un double tapotement. Le cas est rare (une
sélection multiple garde Ctrl **enfoncé**, ce que la durée écarte déjà), la conséquence est
une fenêtre qu'Échap referme, et l'interrupteur du §7.17.5 reste la porte de sortie.

#### 7.17.2 Le stock : `favorites.json`, distinct de l'historique

Les messages épinglés vivent dans `%APPDATA%\VoxLocal\favorites.json`, **pas** dans
`history.json` et **pas** dans `settings.json`. Trois durées de vie différentes :

- l'**historique** est un tampon tournant (`History.MaxEntries`, 25 à 1 000) que
  l'utilisateur vide d'un bouton (§9.5) ;
- les **réglages** peuvent être réinitialisés sans que l'utilisateur s'attende à perdre ses
  textes ;
- un **favori** est choisi à la main pour être réemployé : il doit survivre aux deux.

Une entrée porte un identifiant stable, le texte **intégral et jamais retouché**, un titre
dérivé, la date de création, le compteur d'usages et la date du dernier emploi. Écriture
atomique (`.tmp` + `File.Replace`, avec le repli `File.Move` de la première écriture) ; un
fichier illisible est mis de côté en `.bak` et le service repart vide (§13) — jamais
d'exception au démarrage à cause d'un fichier de données. Plafond **200 entrées** : une
palette est un lanceur, pas une archive.

L'engagement du §10.2 vaut ici aussi : **seul du texte est écrit, jamais d'audio.**

#### 7.17.3 Le plateau : des cartes posées sur le bureau

Le plateau est une fenêtre **plein écran, sans cadre**, posée sur le bureau **réel** :
l'Acrylic « blur-behind » (`SetWindowCompositionAttribute`,
`ACCENT_ENABLE_ACRYLICBLURBEHIND`) floute ce qu'il y a derrière, et un **scrim sombre
très léger** — le dégradé radial de la maquette de référence **« Notes Board »** passé à
~10-16 %, plus ses trois lueurs colorées — laisse le bureau dominer (~15-20 %
d'assombrissement au total, teinte de l'accent comprise) : le flou et les surfaces des
cartes assurent à eux seuls le contraste. Si
le système refuse (transparence coupée, contraste élevé, GPU faible — `AllowMaterial`),
repli sur le même dégradé **opaque** — règle 11.7, le mode dégradé doit rester beau.
C'est le **troisième jet** de la transparence, et un aller-retour instructif : les deux
premiers ont produit le même défaut, et le troisième a exigé le bon diagnostic **et** la
bonne API (Annexe D 157).

> **Le « film blanc », et pourquoi il a coûté deux tours de recette.** Une fenêtre WPF dont
> personne ne peint le fond garde celui du **système : blanc**. Tant que le plateau posait
> un voile SEMI-transparent par-dessus — fenêtre à couches (`AllowsTransparency`) au
> premier jet, voile sombre sur backdrop DWM au second — ce blanc transparaissait, et
> l'écran entier virait au **gris uniforme**.
>
> Ce qui a fait perdre les deux tours n'est pas le défaut, c'est l'**outil de diagnostic** :
> aucune capture GDI (`BitBlt` de l'écran, `RenderTargetBitmap` du visuel) ne le montrait —
> elles ne composent pas ce que le système compose. Seul le plateau réel, à l'écran, le
> rendait visible. Enseignement transposable : **quand la mesure et l'œil se contredisent,
> c'est la mesure qu'il faut changer**, pas l'œil qu'il faut convaincre.
>
> Conclusion d'alors — « le plateau peint son fond, opaque, comme la maquette » —
> **révisée** (Annexe D 157), en deux temps. Le voile d'abord : le défaut n'était pas la
> transparence, c'était le fond de composition laissé au système ; rendu transparent
> **avant** tout voile (`HwndTarget.BackgroundColor`, la mécanique du §7.10.7), le voile
> compose proprement. Le flou ensuite, et c'est le piège du troisième jet : le backdrop
> DWM du §7.10.7 est **accepté** (`S_OK`) sur cette fenêtre sans cadre plein écran, mais
> composé en **aplat opaque** — aucun flou, mesuré à la sonde sur cinq variantes, captures
> composées à l'appui. Le flou passe donc par l'Acrylic « blur-behind »
> (`SetWindowCompositionAttribute`), le seul des deux mécanismes qui rende réellement le
> bureau flouté sous une fenêtre de ce type — non documenté mais stable depuis
> Windows 10 1803, et sa faiblesse connue (le flou traîne quand la fenêtre **bouge**) est
> sans objet sur un plateau immobile. Deux précautions l'accompagnent : un **redessin
> complet forcé** après la première présentation — l'accent perd le premier rendu de toute
> fenêtre du processus après la première (Annexe D 157) — et le repli opaque **journalisé** :
> un refus est un signal (§10.3).

**C'est une GRILLE DE COULOIRS, pas une liste** — et c'est la distinction qui fait tout
l'objet. Cinq **couloirs nommés** (étiquette, pastille de couleur, sous-titre, compteur
`n / 4`), quatre cases chacun, exactement comme la maquette. Chaque favori porte un `slot`,
index dans cette grille ; les cases libres sont dessinées en **pointillés**, et on **range**
une carte en la faisant glisser sur l'une d'elles.

Les noms de couloirs sont ceux de la maquette (*Écriture, Développement, Réunions, Perso,
Brouillons*) et ce sont des **étiquettes, pas un classement** : rien dans VoxLocal ne sait
de quoi parle un favori, et deviner produirait des rangements faux. L'utilisateur les
remplit en y déposant ce qu'il veut. Au-delà du cinquième, les couloirs supplémentaires
sont numérotés.

> **Le plateau n'emploie AUCUN `ListBox`, et c'est un correctif.** Le style implicite
> `ListBox` du dépôt (`Theme.xaml`) peint `Glass.Fill.Subtle` **en dur** dans son template :
> il n'honore pas le `Background` de l'instance. En thème clair, le plateau se couvrait donc
> d'un **aplat gris** — le « film blanc » signalé deux fois en recette. Et le piège dans le
> piège : un rendu hors écran ne le montrait PAS, parce qu'un harnais de test ne fait pas
> `GlassTheme.Initialize()` et que tout `DynamicResource` y reste vide. **Un rendu qui n'a
> pas les jetons de couleur de la production ne prouve rien** — il faut les initialiser, ou
> regarder l'application. Déposer sur une case occupée **échange** les deux cartes :
jamais d'écrasement, jamais de décalage en cascade — on doit pouvoir défaire son geste en
refaisant l'inverse. Le nombre de colonnes est **fixe et non déduit de la largeur** : sinon
tout le plateau se réorganiserait au moindre changement d'écran, et la promesse « ma carte
est là où je l'ai posée » tomberait.

Le plateau garde **toujours un couloir libre après la dernière carte**, et au moins les
cinq de la maquette : un plateau sans place libre n'est plus un plateau.

**Le geste se voit**, et ce n'est pas de la décoration — sans cela on glisse une carte
invisible vers une destination qui ne se signale pas. Trois états, repris de la maquette
(`bubbleOpacity`, `emptyOpacity`/`hintOpacity`, `ringOpacity`) :

| Pendant un glisser | Ce qui se passe | Pourquoi |
|---|---|---|
| **Une carte suit le curseur** | portrait de la carte saisie, incliné, avec son ombre | WPF ne dessine **rien** pendant un `DoDragDrop` — il ne change que le curseur |
| **La carte d'origine s'efface** (0,32) | elle reste à sa place, pâle | c'est ce qui fait comprendre que ce qui suit le curseur est bien elle |
| **Toutes les places libres se dessinent** (0,45 → 0,75), affichent « Déposer ici » et une aura discrète (0,3) | pointillés plus francs + aura conique floutée | montrer où l'on PEUT déposer, pas seulement où l'on est |
| **La case visée s'allume** : l'aura conique aux cinq teintes de la maquette, franche (0,85), et elle grossit — jamais sur la case d'origine | roue `ConicWheel` (§7.11.4), floutée, fondue par un masque radial + `SlotMargin` négative | la destination doit être sans ambiguïté |

> **L'anneau est une AURA, pas une bordure** (révision, Annexe D 158). Le premier jet posait
> un trait dégradé de 2 px doublé d'une lueur ; la maquette peint autre chose — la roue
> conique floutée (`blur(11px)`), fondue aux bords par un masque radial, débordant de la
> case. Le dépôt avait déjà la brique (`ConicWheel`, §7.11.4). Deux écarts assumés avec la
> maquette : l'aura ne **tourne pas** (§7.11.3 — et un transform de template est figé,
> §7.10.5), et elle **sort de l'arbre visuel** hors geste (`Visibility`, pas seulement
> l'opacité) — vingt effets de flou invisibles ne seraient pas gratuits.

Le portrait du fantôme est une **image figée**, jamais un `VisualBrush` de la carte : un
VisualBrush est vivant, il refléterait l'effacement à 32 % posé juste après sur la carte
d'origine — le fantôme s'effacerait avec elle et le geste redeviendrait aveugle. Il est
rendu à l'échelle réelle de l'écran, sinon il est flou en forte densité.

Ces états vivent sur la case (`BoardSlot`, observable) et **non** dans une reconstruction du
plateau : redessiner cinq couloirs à chaque mouvement de souris serait hors de question.
Le nettoyage passe par un `finally` — un glisser peut aussi finir par Échap ou hors de la
fenêtre, et le plateau resterait sinon figé en « geste en cours ».

Deux portes de sortie, la fenêtre étant plein écran et devant tout : **Échap** et le bouton
**Fermer**. Elle se ferme aussi en perdant le premier plan.

Elle **prend le focus**, contrairement au badge et aux bulles (`WS_EX_NOACTIVATE` +
`Focusable=False`, §7.2, §7.9.3) : une barre de recherche sans focus clavier n'en est pas
une — c'est ce qui avait imposé au §7.9.3 de faire **dicter** l'instruction IA au lieu de
la saisir. Conséquence directe, et c'est tout l'ordre des opérations : le plateau **vole le
premier plan**. La cible d'insertion est donc lue **avant** son ouverture (§8.6 — une fois
le plateau au premier plan, la fenêtre de l'utilisateur est irrécupérable), et l'insertion
a lieu **après `Close()`**, quand Windows a rendu le premier plan à qui l'avait.
`TextInjector` sait de toute façon réactiver une cible qui l'aurait perdu.

Le plateau s'ouvre sur l'écran **qui porte le curseur**, positionné en pixels physiques
(`MoveWindow` sur le rectangle rendu par `EnumDisplayMonitors`) : ni `Maximized`, qui
dépend de l'écran où WPF a posé la fenêtre avant qu'elle n'existe, ni `Left`/`Top`, faux
dès que deux écrans n'ont pas la même mise à l'échelle.

**Les cartes** sont du verre **clair** (§7.10.11) — c'est ce qui les rend lisibles sur
n'importe quel fond d'écran — avec, de la maquette : une pastille de teinte, le titre, le
compteur d'usages, trois lignes de texte, une étiquette et deux boutons ronds (copier,
retirer), plus le filet clair du haut et la brillance en biais (**fixe** : les seize
balayages en boucle de la maquette coûteraient le prix que le §7.11.3 refuse de payer).

Le titre d'une carte est la **première ligne** du texte, et il **disparaît** quand le
favori tient sur une seule ligne : l'afficher au-dessus du texte en répétait mot pour mot
les soixante premiers caractères (vu au rendu). Le corps porte alors tout le texte, et la
rangée du haut ne garde que la pastille et le compteur. La **teinte** est l'une des cinq de la maquette, dérivée de l'identifiant par un
hachage **FNV explicite** : `string.GetHashCode()` est randomisé par processus depuis .NET
Core, l'employer ici donnerait des couleurs différentes à chaque lancement — le repère
visuel qu'on vient de créer serait détruit par le premier redémarrage, sans que rien ne
casse ni ne se voie en développement. VoxLocal n'ayant pas de catégories, l'étiquette porte
la **date d'épinglage** : inventer une taxonomie serait une fonctionnalité entière déguisée
en décoration.

- **Aucun classement automatique** : sur un plateau, c'est l'utilisateur qui range. Un
  nouveau favori prend la **première case libre** ; ensuite il ne bouge plus que si on le
  déplace. (`FavoritesService.Rank` reste, pure et testée, pour les usages qui ont besoin
  d'un ordre — pas pour le plateau.)
- **Recherche** insensible à la casse **et aux accents** (`IgnoreNonSpace`) : on tape
  « reponse », on trouve « réponse ». Sans cela, la barre punirait exactement les textes
  français qu'elle sert à retrouver. Tous les mots doivent correspondre, dans n'importe
  quel ordre. Elle **estompe** les cartes non trouvées **au lieu de les retirer** (maquette) :
  sur un plateau, filtrer déplacerait tout le reste — on perdrait la place où l'on avait
  rangé, c'est-à-dire précisément ce qu'on est venu chercher.
- **Clavier** : la frappe va à la recherche, la sélection retombe sur le premier résultat à
  chaque frappe (donc **Entrée insère le meilleur candidat** sans toucher aux flèches),
  ↓ passe la main à la grille, **Échap ferme**.
- **Souris** : un clic sur une carte insère ; « Copier » et « ✕ » ne consomment pas la
  carte et laissent le plateau ouvert (même règle qu'au §7.9.5).
- Le plateau **se ferme quand il perd le premier plan** — comportement de calque, et
  garantie qu'aucune fenêtre orpheline ne garde une cible mémorisée devenue fausse.
- **État vide** : il **enseigne le geste** (« épinglez avec ★ »). Une grille vide et muette
  passerait pour une fonction en panne.

#### 7.17.4 Épingler : deux portes, et pourquoi il en faut deux

**Depuis la palette** — « ★ Épingler le presse-papiers ». C'est la porte **principale** à
l'usage, et l'oublier rendrait la fonctionnalité à moitié inutilisable : une bulle de note
n'apparaît que lorsque la dictée n'a trouvé **aucun champ de saisie** (§7.9.1) ; une dictée
ordinaire s'insère au curseur et ne laisse rien derrière elle. Sans cette porte, une
formule dictée dans un traitement de texte ne serait épinglable par aucun geste. Lecture
directe du presse-papiers (le fil d'interface WPF est déjà STA), avec la boucle de réessai
du §8.3 — c'est une ressource partagée.

**Depuis une bulle** — le bouton ★, là où le texte est déjà sous les yeux (§7.9.5), à
gauche de l'action primaire comme « IA » et « Agir », en style neutre (règle 7.3 : un seul
élément teinté par bulle, et c'est « Insérer »).

Le bouton ne dépend d'**aucun** réglage : couper le geste du §7.17.5 ne le retire pas —
l'entrée de menu ouvre toujours la palette, donc épingler garde son sens.

Il épingle le texte **courant** de la bulle, donc la version **retouchée** si une retouche a
eu lieu (§7.12) : c'est celle qu'on voit et celle qu'insèrent les autres boutons. Épingler
n'est pas consommer — la bulle reste ouverte, comme après « Copier ». Un doublon exact est
**refusé** avec un message plutôt qu'ajouté : épingler deux fois la même formule est le
geste de quelqu'un qui croit que le premier clic n'a pas pris.

#### 7.17.5 Réglage, découverte

Un seul réglage, `favorites.paletteEnabled`, dans l'onglet **Avancé** à côté de
l'historique. Défaut **vrai**, comme le geste du §7.16.4 et contrairement aux réglages
réseau du §7.12 : rien ne sort de la machine, et le hook n'intercepte aucune frappe. Il
reste réglable pour une raison qui suffit : un hook global s'installe sur **toutes** les
frappes du bureau, et qui n'en veut pas doit pouvoir le retirer. Le réglage est relu **à
chaque frappe** — le décocher coupe le geste immédiatement, sans redémarrage.

L'entrée **« Favoris… »** du menu de la zone de notification (annotée « Ctrl Ctrl ») reste
disponible même geste coupé : c'est aussi ce qui fait **découvrir** la fonctionnalité. Elle
est différée de 300 ms comme le déclenchement de dictée par le menu (§11.2), sans quoi la
cible mémorisée serait la barre des tâches.

#### 7.17.6 Pièges vérifiés

1. **`Close()` désactive la fenêtre.** Sans drapeau de fermeture, la fermeture sur
   `Deactivated` rappelle `Close()` et WPF lève « objet Window en cours de fermeture » —
   c'est-à-dire un **plantage à chaque insertion**. Relevé par le test de fumée avant toute
   recette humaine.
2. **La cible se lit avant l'ouverture**, jamais après (§7.9.3, §8.6).
3. **La répétition automatique** du clavier envoie des `WM_KEYDOWN` en rafale : seul le
   premier date l'appui, sinon un maintien de deux secondes passerait pour un tapotement.
4. **`WM_SYSKEYDOWN` / `WM_SYSKEYUP` comptent** : sans eux, l'Alt droit d'AltGr serait
   invisible au reconnaisseur et le geste partirait sur un `@`.
5. **Le geste est ignoré hors état `Idle`** : pendant une dictée, ouvrir une fenêtre
   activable volerait le premier plan à la cible mémorisée (§8.6), et Échap servirait à
   deux choses à la fois (§6.6).
6. **`Show()` + `Activate()` ne donnent PAS le premier plan à une fenêtre ouverte par un
   hook global.** Windows ne l'accorde qu'au processus ayant reçu la **dernière entrée
   utilisateur** — et cette entrée est allée à l'application que regarde l'utilisateur, pas
   à nous. Le plateau s'affichait donc (il est `Topmost`) **sans focus clavier** : la
   recherche n'écrivait nulle part, **Échap ne fermait rien**, et il restait planté à
   l'écran jusqu'au premier clic ; chaque nouveau double-appui ne faisait que ré-activer en
   vain la même fenêtre. Corrigé par la ruse du §8.6, déjà employée par `TextInjector` :
   une entrée **synthétique** émise par notre processus (un relâchement d'Alt) fait de nous
   le dernier émetteur d'entrée, la restriction tombe, `SetForegroundWindow` aboutit — puis
   le focus clavier est posé explicitement sur la recherche, l'activation ne le donnant pas
   d'office. **Invisible en test de fumée** : une fenêtre montrée par un test n'a de toute
   façon jamais le premier plan. Ne se voit qu'en pilotant l'application réelle (vérifié en
   lisant `GetForegroundWindow` après un double-appui simulé).

#### 7.17.7 Recette

Automatisée (37 tests) : le reconnaisseur cas par cas (les quatre lignes du tableau
ci-dessus), le classement, la recherche accentuée, le stock (doublon, retrait, compteur
survivant au rechargement, fichier corrompu), la **stabilité des teintes** entre deux
exécutions, et le chargement réel du XAML du plateau.

À la main, au clavier réel :

1. Épingler deux textes, l'un depuis une bulle (★), l'autre depuis le presse-papiers, dont
   un multi-lignes → titre = première ligne.
2. Depuis un traitement de texte, double-appui sur Ctrl → la palette s'ouvre ; cliquer une
   carte → le texte se colle **au curseur**, dans la bonne fenêtre.
3. Taper une recherche sans accent → la bonne carte reste.
4. `Ctrl+C` deux fois de suite, AltGr deux fois de suite, Ctrl tenu → **rien ne s'ouvre**.
5. Décocher le réglage → le geste ne fait plus rien, l'entrée de menu marche toujours.
6. Plateau ouvert, cliquer dans une autre application → il se referme sans rien insérer ;
   un clic dans le vide du bureau le referme aussi.
7. Sur un fond d'écran clair **et** sur un fond sombre : les cartes et les deux bandeaux
   restent lisibles (c'est la contrepartie du fond transparent).

---

### 7.18 Prestataire d'IA enfichable (plan 27)

> **Révision (plan 33, 24/09/2026) — le contrat enfichable reste, le choix disparaît.**
> `IAiProvider`, les capacités et la façade `AiRewriteService` sont conservés : c'est grâce à
> eux que `Vox2AiProvider` s'ajoute sans toucher les consommateurs (§7.22.1). En revanche,
> au lot A3, `AnthropicApiProvider`, `OpenAiCompatProvider`, le sélecteur de prestataire,
> les préréglages, la saisie de clé et de modèle (§7.18.4 à §7.18.7, §7.18.11) sont
> **retirés du produit**, et les fichiers de clé effacés (§7.22.6). Les règles de transport
> du §7.18.4.1 et du §7.18.4.2 restent. La règle du §7.18.6 (aucun identifiant de modèle non
> vérifié en dur) s'applique désormais à la table du routeur, sur le serveur.

> **Correction (plan 27, 28/08/2026).** Les trois chemins de texte de l'IA — retouche
> d'une bulle (§7.12), retouche et question sur la sélection (§7.13), correction
> automatique des dictées (§7.15) — étaient câblés en dur sur **un seul** prestataire :
> le SDK `Anthropic` et ses exceptions typées, sa sortie structurée `output_config`, son
> vocabulaire d'effort, son catalogue de trois modèles Claude et sa clé unique. Rien dans
> le produit n'exige cette exclusivité. Ce qui a de la valeur — les trois prompts
> systèmes, la délimitation du texte utilisateur par nonce (§7.12.2), les gardes de
> lecture (`TryReadOutput`, `IsPlausibleCorrection`), la garde de déclenchement
> (`ShouldAutoCorrect`) et l'enum `AiRewriteStatus` que le badge, les bulles et le
> fail-open du §7.15 consomment — est **portable tel quel** ; seul le transport est
> propre au fournisseur. Un utilisateur qui a déjà une clé OpenAI, Mistral, Groq ou
> OpenRouter, ou qui fait tourner un modèle en local avec Ollama, devait ouvrir un compte
> Anthropic pour trois fonctionnalités dont l'API n'est qu'un tuyau — et Ollama en local
> est exactement le positionnement de VoxLocal. La présente section pose le point
> d'enfichage. **Anthropic reste le défaut et le comportement de référence** : un
> `settings.json` d'avant ce plan se charge en prestataire `anthropic` et produit
> exactement les mêmes requêtes qu'avant, sans assistant de migration, sans renommage de
> fichier et sans re-consentement. Annexe D 162.

#### 7.18.1 Le contrat — ce que le reste de l'application voit

`IAiProvider` (`Services/AiProvider.cs`) porte ce dont les trois usages ont besoin, et
rien d'autre :

| Membre | Rôle |
|---|---|
| `RewriteAsync(text, instruction, ct)` | retouche d'un texte selon une instruction (§7.12, §7.13) |
| `AskAsync(question, imageJpeg, ct)` | question sans texte d'entrée (§7.13) ; `imageJpeg` est la pièce jointe du §7.13.9, ou `null` — c'est l'**appelant** qui a vérifié la capacité, le réglage et le consentement, si bien que des octets valent ici autorisation d'envoi (plan 28, 31/08/2026) |
| `CorrectAsync(text, ct)` | relecture mécanique d'une dictée (§7.15) |
| `TestKeyAsync(apiKey, model, ct)` | « Tester la clé » des Paramètres (§9.8) — n'utilise pas la clé enregistrée |
| `IsAvailable` | le prestataire est-il utilisable **maintenant** (activé et configuré) |
| `Capabilities` | ce qu'il sait faire — `AiProviderCapabilities` |

**Le type de retour ne change pas** : `AiRewriteResult` (statut, texte, message français
prêt à afficher, `AiOutputKind`), avec l'enum `AiRewriteStatus` inchangé — `Ok`, `NoKey`,
`Disabled`, `Refused`, `RateLimited`, `Offline`, `TimedOut`, `Cancelled`, `Failed`. C'est
l'invariant de la section : **aucun consommateur n'apprend jamais quel prestataire a
répondu**. Le badge (§7.13.5), les toasts des bulles (§7.9.7) et le fail-open silencieux
du §7.15 continuent de ne connaître que ces neuf issues.

> **Révision (01/09/2026) — l'invariant porte sur le COMPORTEMENT, pas sur l'affichage.**
> Le §7.18.11 ajoute une **identité visuelle** montrée à l'utilisateur (« savoir avec qui
> je parle et qui me répond »). Elle ne relâche rien de ce qui précède : aucun consommateur
> ne **branche** sur le prestataire, les neuf statuts restent la seule chose dont dépend le
> code, et un appelant qui ignore la marque fonctionne à l'identique. La forme de la
> fonction l'impose — `ProviderBrand.Of` rend une valeur **affichable**, jamais un
> identifiant à tester.

`AiProviderCapabilities` remplace les tests par identifiant de prestataire : le code
appelant demande une **capacité**, jamais « est-ce Anthropic ? ». Elle déclare au moins
le nom d'affichage (celui qui apparaît dans les consentements, §7.18.8), la prise en
charge de l'effort de raisonnement (§7.16), l'existence d'une sortie structurée
**garantie** par l'API, celle d'un catalogue de modèles fixe, et le caractère obligatoire
ou non de la clé.

> **Ajout (plan 28, 31/08/2026) — la capacité `SupportsImages`.** Elle déclare si le
> prestataire accepte une **image jointe à la question** (§7.13.9), et rejoint la liste
> ci-dessus : le code appelant demande la **capacité**, jamais « est-ce Anthropic ? ».
> Valeurs : `anthropic` → **vrai** ; `openai-compat` → **vrai sur le seul préréglage
> OpenAI** (images en Chat Completions par `image_url`, URL ou data-URL base64 — vérifié
> sur la documentation du fournisseur le 31/08/2026, §7.18.6), **faux sur tous les autres
> préréglages**, où seule une **attestation** explicite de l'utilisateur (case à cocher de
> l'onglet IA, §9.8) peut la porter à vrai. Cette attestation est **révoquée** à toute
> écriture de `ai.compat.preset` ou `ai.compat.model` : attachée au mauvais modèle, elle se
> périmerait en silence. Capacité fausse ⇒ **aucun pixel ne quitte la machine** : la
> question part en texte seul et la remise porte le bandeau « image non envoyée »
> (§7.13.9). Comme les autres capacités, elle ne remonte jamais au consommateur : les neuf
> statuts d'`AiRewriteStatus` et la nature `AiOutputKind` ne bougent pas. Annexe D 165.
>
> **Précision du lot R (plan 28, 01/09/2026).** `AiRewriteResult` gagne malgré tout un champ
> **additif** `ImageOmitted` (faux par défaut), ce que la phrase ci-dessus interdisait à la
> lettre — d'où cette correction, écrite avant le code. Ce champ ne rapporte PAS la capacité :
> il rapporte un FAIT, « l'image n'est pas partie », quelle qu'en soit la cause (capacité
> fausse, ou repli sur `400` du §7.13.9). Sans lui, la remise n'aurait aucun signal pour
> choisir son bandeau et devrait deviner ce que le prestataire vient de faire — soit
> exactement le défaut de l'Annexe D 103 : afficher une affirmation dont on n'a pas le signal.

> **Ajout (lot 30, 02/09/2026) — la capacité `SupportsSpeech`.** Elle déclare si le
> prestataire sait **lire une réponse à voix haute** (§7.20), et suit la même règle que
> `SupportsImages` : **sans valeur par défaut**, un prestataire ajouté demain doit
> trancher. Valeurs : `anthropic` → **faux** (aucune API de synthèse vocale publiée —
> un fait, pas une prudence) ; `openai-compat` → **vrai au seul préréglage OpenAI**
> (`POST /v1/audio/speech`, modèle `gpt-4o-mini-tts`, vérifié sur la documentation du
> fournisseur le 02/09/2026, §7.18.6), **faux partout ailleurs** et sans attestation
> possible — contrairement aux images, rien ici ne dépend d'un catalogue de compte :
> l'endpoint existe ou n'existe pas. Elle se lit sur le **couple** `ai.provider` +
> `ai.compat.preset`, jamais sur la seule présence d'une clé : les cinq préréglages
> partagent UN fichier de clé (§7.18.7), et « une clé existe » enverrait la clé d'un
> autre fournisseur à OpenAI. Annexe D 177.

#### 7.18.2 La façade — `AiRewriteService` ne change pas de signature

`AiRewriteService` reste le point d'entrée unique et garde ses signatures publiques :
ses porteurs (bulles, retouche de sélection, session de transcription, Paramètres) ne
sont pas touchés. Elle **route** vers le prestataire et garde ce qui est commun :

- les trois prompts systèmes, les schémas de sortie et `NewNonce()` ;
- les fonctions pures `BuildRewriteMessage`, `BuildCorrectorMessage`,
  `CollectVocabularyTerms`, `TryReadOutput`, `IsPlausibleCorrection`,
  `ShouldAutoCorrect` — une seule implémentation, une seule suite de tests, quel que
  soit le prestataire (doctrine « ce qui décide d'un envoi réseau est une fonction pure
  testée », Annexe D 92-93).

Un prestataire ne porte donc que trois choses : le transport, le mapping des erreurs
(§7.18.5) et l'extraction du texte de la réponse.

**Le routage** se fait sur `AiSettings.Provider`, chaîne bornée par `Sanitize` à
`anthropic` | `openai-compat`, **défaut `anthropic`**. Absente, vide, inconnue ou d'une
casse inattendue ⇒ `anthropic`. C'est la règle de non-régression écrite une fois : un
`settings.json` qui ignore ce champ est une installation Anthropic.

#### 7.18.3 `anthropic` — le prestataire de référence

`AnthropicApiProvider` est l'existant **déplacé, pas réécrit** : SDK `Anthropic`,
`output_config.format` + schéma JSON, `Classify()` sur les exceptions typées, thinking
adaptatif et `SupportsEffort` (Haiku 4.5 refuse `effort` — Annexe D 113), catalogue des
trois modèles Claude, clé lue dans `credentials.dat`. `IsAvailable` reste « IA activée
ET clé présente ». Capacités : effort **oui**, sortie structurée garantie **oui**,
catalogue fixe **oui**, clé **obligatoire**.

**L'échelle de puissance et la molette (§7.16)** : propres à ce prestataire dans la
première version du plan, elles valent aussi, depuis la révision du 28/08/2026 au soir,
pour le préréglage **OpenAI** du prestataire compatible (§7.16.2, encadré). Sur les autres
préréglages le geste reste inactif — le hook global ne consomme pas l'événement, il
repart intact vers l'application dessous — et le modèle employé est celui du panneau
« Avancé ». La question se pose toujours en **capacité** (`SupportsPowerScale`), jamais en
identifiant : c'est le prestataire qui la déclare, d'après son préréglage.

#### 7.18.4 `openai-compat` — un transport, beaucoup de fournisseurs

`OpenAiCompatProvider` poste sur `{baseUrl}/chat/completions` en `HttpClient` nu :
**aucune dépendance NuGet nouvelle**. Un seul transport couvre OpenAI, Mistral, Groq,
OpenRouter — et Ollama en local.

1. **Préréglages : base URL et modèles par défaut** (révision du 28/08/2026). OpenAI
   `https://api.openai.com/v1`, Mistral `https://api.mistral.ai/v1`, Groq
   `https://api.groq.com/openai/v1`, OpenRouter `https://openrouter.ai/api/v1`, Ollama
   local `http://localhost:11434/v1`, plus « Personnalisé ». Choisir un préréglage remplit
   l'URL **et pré-remplit le modèle et le modèle rapide** quand le fournisseur en a de
   vérifiés (§7.18.6) — OpenAI `gpt-5.6-terra` / `gpt-5.6-luna` (et l'échelle du §7.16.2
   commande alors le modèle), Mistral `mistral-small-latest` pour les deux, Groq
   `openai/gpt-oss-120b` / `openai/gpt-oss-20b` ; OpenRouter et Ollama n'en ont pas (le
   catalogue dépend du compte ou de ce qui est installé) : le panneau « Avancé » s'ouvre
   de lui-même. Ni clé, ni réglage caché. **Sur OpenAI, l'utilisateur ne fait qu'une
   chose : coller sa clé.**
2. **La clé est facultative** — Ollama n'en a pas. L'en-tête `Authorization: Bearer …`
   n'est ajouté **que** si une clé existe. D'où la disponibilité : `IsAvailable` = IA
   activée **ET** modèle non vide **ET** (clé présente **OU** base URL en boucle locale).
3. **Jamais de `response_format`.** Son support est inégal et certains fournisseurs
   répondent 400. La consigne JSON passe dans le **prompt système** ; la lecture extrait
   le premier objet `{…}` équilibré (le motif éprouvé d'`ActionService.TryReadJson`) puis
   passe par `TryReadOutput`. Les gardes existantes restent le dernier filet : elles ont
   été écrites pour ne pas croire le schéma **même quand il est garanti** (§7.13.4) —
   `kind` vaut « retouche » par défaut, une correction invraisemblable est refusée.
4. **Budget : `max_completion_tokens` sur le préréglage OpenAI, `max_tokens` partout
   ailleurs** (révision du 28/08/2026). Les modèles à raisonnement d'OpenAI refusent
   `max_tokens` ; les autres implémentations compatibles comprennent le nom historique,
   le plus largement accepté. `reasoning_effort` n'est envoyé **que** sur OpenAI — la
   valeur du cran (§7.16.2), `low` pour la correction automatique — et jamais ailleurs
   (un 400 chez qui ne le connaît pas). Le plafond suit l'effort comme chez Claude
   (`AiPower.MaxTokensFor`) ; 4096 sans effort. **Pas de `temperature`** : un défaut de
   fournisseur bien réglé vaut mieux qu'une valeur choisie à l'aveugle pour cinq API
   différentes.
5. `finish_reason = "length"` ⇒ réponse **tronquée** ⇒ échec : un JSON coupé n'est pas
   une retouche, et le rendre à l'utilisateur serait pire que ne rien rendre.

Capacités : échelle de puissance **oui sur le préréglage OpenAI, non ailleurs** (déclarée
par le prestataire d'après son préréglage — révision du 28/08/2026), sortie structurée
garantie **non**, catalogue fixe **non**, clé **facultative**.

#### 7.18.4.1 L'adresse du prestataire compatible — HTTPS, sauf boucle locale

> **Révision (audit Astra, 11/09/2026) — constat AST-11.** `IsAbsoluteHttpUrl` (`Sanitize`)
> acceptait `http` et `https` **sans distinction**, l'onglet IA enregistrait l'adresse telle
> que saisie, et `PostAsync` composait l'URL puis ajoutait `Authorization: Bearer …` dès
> qu'une clé existe. Une adresse HTTP **distante** envoyait donc en clair sur le réseau la
> **clé API** *et* le **texte de l'utilisateur** — sélection retouchée, question dictée,
> dictée à corriger. C'est la frontière du §13 franchie par une faute de frappe, un
> copier-coller de documentation, ou un `settings.json` édité à la main.

**Contrat — ce qui est accepté.**

1. `https` toujours. `http` **uniquement** si `uri.IsLoopback` est vrai : `127.0.0.1`,
   `[::1]`, `localhost`. Ollama et les serveurs locaux (§7.18.4, préréglage Ollama)
   continuent de fonctionner **sans clé**, comme aujourd'hui.
2. Un nom qui *ressemble* à la boucle locale n'en est pas une : `localhost.exemple.tld`,
   `127.0.0.1.exemple.tld`, un enregistrement DNS privé, une IP de LAN (`192.168.…`,
   `10.…`, `172.16.…`) ou de tout autre hôte. La décision se prend sur `uri.IsLoopback`,
   **jamais** sur une comparaison de chaînes, un préfixe ou un suffixe.
3. Aucune **userinfo** dans l'adresse (`https://secret@hôte/…`) : un identifiant glissé dans
   une URL finit persisté, journalisé et transmis. Refus net.
4. Schéma exotique (`file`, `ftp`, `ws`, `data`…), URL relative, URL vide : refus.

**Contrat — où c'est vérifié. Trois endroits, et les trois sont nécessaires.**

- `Sanitize` de `SettingsService`, **au chargement** : un fichier édité à la main ou hérité
  d'une version antérieure ne réarme pas une adresse dangereuse.
- L'**UI** (`UI/SettingsWindow.Ai.cs`), à la saisie : refus visible, message qui ne répète
  ni la clé ni un secret.
- Le **transport** (`Services/OpenAiCompatProvider.cs`), **immédiatement avant l'envoi** :
  c'est le seul contrôle qui protège d'un objet de réglages **muté en mémoire** après le
  chargement, et le seul qu'un chemin d'appel oublié ne contourne pas.
- **Précision d'exécution (11/09/2026)** : le transport de la **voix** (§7.20,
  `Services/SpeechService.cs`) lit la **même** base URL et son appel emporte la clé *et* le
  texte de la réponse. Il porte donc le même contrôle, au même endroit — juste avant
  l'envoi — et le même handler sans redirection. Corriger le seul transport de la retouche
  aurait laissé une porte ouverte à côté ; l'invariant vaut pour **tout** transport qui
  réutilise ce champ d'adresse.

Le prédicat qui décide est une **fonction pure testée**, au même titre que `BuildInvocation`
(doctrine §7.15, Annexe D 92-93) : un refus d'envoi se prouve sans handler HTTP.

**Les redirections sont refusées** (`AllowAutoRedirect = false`). Une adresse sûre au départ
ne garantit pas la destination : un `301`, `302`, `307` ou `308` rejouerait la requête —
clé et corps compris — vers une **autre origine**, éventuellement en clair. Aucune
redirection n'est suivie ; une réponse `3xx` est une erreur de configuration, rendue comme
telle par le mapping du §7.18.5. La politique est **la nôtre** : on ne prête au runtime ni
faille ni garantie qu'on n'a pas vérifiée sur la version réellement utilisée.

**Snapshot d'appel.** Adresse de base, clé, identifiant de modèle et capacités sont capturés
**ensemble** au début de l'appel et ne sont plus relus ensuite. Un changement de prestataire
pendant la préparation d'une requête ne peut donc pas envoyer la clé de l'un à l'adresse de
l'autre — le défaut déjà vécu en sens inverse (une clé d'un fournisseur partie vers
l'adresse d'un autre, §7.20).

**Ce qui ne change pas** : la vérification TLS n'est **jamais** désactivée et aucun
certificat n'est ignoré ; la clé reste hors de `settings.json` (DPAPI, §7.18.7, §10.4) et
n'apparaît ni au journal, ni dans un message d'erreur (§13).

#### 7.18.4.2 La réponse du prestataire compatible est plafonnée en OCTETS

> **Révision (audit Astra, 11/09/2026) — constat AST-12.** `PostAsync` lit en
> `HttpCompletionOption.ResponseContentRead` puis appelle `ReadAsStringAsync` : le corps est
> **entièrement matérialisé en mémoire** avant tout examen, et le client partagé de
> `Client()` ne porte aucun plafond. Le budget envoyé (`max_tokens` /
> `max_completion_tokens`, §7.18.4 point 4) est une **demande adressée à un tiers**, pas une
> limite locale : un serveur compatible mal réglé, en panne ou hostile — et l'adresse est
> **saisie par l'utilisateur** — peut répondre un corps sans aucun rapport avec ce budget.
> Les corps d'**erreur** HTTP empruntent le même chemin et échappaient au même contrôle.

**Plafond : 4 MiB, soit 4 194 304 octets**, pour **toute** réponse du transport compatible,
succès comme erreur. Justification, parce qu'un plafond non justifié est un nombre rond
choisi au hasard : le plus haut budget de jetons que le produit demande est celui du cran
maximal (`AiPower.MaxTokensFor`, §7.16.2) — quelques milliers de jetons de sortie, soit au
pire quelques centaines de kilo-octets d'UTF-8 ; l'enveloppe JSON, les échappements et les
champs de métadonnées n'en font pas plus de quelques fois cela. 4 MiB laisse donc plus d'un
ordre de grandeur au-dessus de toute réponse légitime, tout en gardant la mémoire du
processus hors de portée d'une réponse-piège.

Mise en œuvre :

- `MaxResponseContentBufferSize` est posé dans `Client()` **avant le premier envoi**. La
  propriété se verrouille dès la première requête : la poser après n'a aucun effet, et ne
  lève rien qui le signalerait.
- Le plafond couvre les **corps d'erreur** et les handlers employés par les tests : une
  limite qui ne vaut que sur le chemin nominal ne protège de rien.
- Un dépassement est un **échec contrôlé** : la réponse est libérée, aucun corps tronqué
  n'est analysé (une troncature n'est jamais un succès — même règle que
  `finish_reason = "length"`, §7.18.4 point 5), et le §7.18.5 rend un statut, pas une
  exception brute.
- Conséquence produit : la **correction automatique** reste fail-open (§7.15) — le texte
  d'origine est rendu intact, et l'utilisateur n'est pas averti d'un incident qui ne lui
  coûte rien.
- La **reprise sans image** (§7.13.9 : une seule, sans lire le corps du premier refus) ne
  double pas le budget : le plafond vaut **par tentative**, et la première réponse est
  libérée avant la seconde.
- `Content-Length` n'est pas une preuve : absent en `chunked`, il peut aussi être faux.
  Seul compte le nombre d'octets **réellement reçus**.

#### 7.18.5 Les erreurs — un mapping PUR, le même enum à l'arrivée

| Ce qui arrive | `AiRewriteStatus` |
|---|---|
| 401, 403 | `NoKey` — clé absente, invalide ou refusée |
| 429 | `RateLimited` |
| 404 | `Failed` — modèle inconnu du fournisseur, ou base URL erronée |
| 5xx | `Failed` |
| Corps au-delà du plafond d'octets (§7.18.4.2) | `Failed` — rien de la part reçue n'est analysé |
| Échec réseau (DNS, connexion refusée, TLS) | `Offline` |
| Délai dépassé | `TimedOut` |
| Jeton d'annulation déclenché | `Cancelled` |
| `finish_reason = "length"` | `Failed` |

Le mapping est une **fonction pure testée**, comme `Classify()` l'est pour Anthropic : la
suite de tests n'atteint jamais le réseau (faux `HttpMessageHandler`). Les messages sont
en français et sans jargon HTTP (§13) ; **jamais le corps de la réponse, jamais la clé,
jamais une URL portant une clé** — ni à l'écran, ni au journal (§10.3, §13).

**Le modèle journalisé est borné** (révision du 28/08/2026, `MaskModelForLog`) : sur ce
prestataire le modèle est une saisie libre, et le 28/08 une clé collée dans ce champ a
fui dans le journal du jour. Un identifiant qui a la **forme d'une clé** — préfixe `sk-`
`gsk_` ou `AIza`, ou 32 caractères et plus sans aucun séparateur (`-`, `/`, `.`, `_`, `:` —
une clé Mistral est une suite nue de 32 caractères) — s'écrit « (modèle masqué) », et `Sanitize` le vide
du fichier avant même le premier appel (§7.18.6).

#### 7.18.6 Aucun identifiant de modèle tiers **non vérifié** en dur

> **Correction (plan 27, révision du 28/08/2026 au soir).** La première rédaction
> interdisait *tout* identifiant tiers dans le binaire, parce que l'agent de la campagne
> n'avait pas le réseau et ne pouvait rien vérifier — une décision d'outillage, pas de
> produit. Elle imposait à l'utilisateur de *taper* un nom de modèle, ce qui contredit
> l'objectif n° 1 du plan (l'utilisateur non technique) : à la recette, l'utilisateur a
> collé sa clé dans ce champ. L'interdit vise désormais ce qu'il visait vraiment.

Un identifiant de modèle tiers ne s'écrit dans le binaire que **vérifié sur la
documentation du fournisseur au moment de l'écriture**, avec la date et, s'il en a, ses
tarifs consignés dans la spec (§7.16.2 pour OpenAI, §7.18.4 pour les autres). Il sert de
**défaut** — pré-rempli par le préréglage, jamais imposé : le champ reste éditable dans le
panneau « Avancé » (§9.8), pour qui a un modèle personnalisé ou un catalogue qui a bougé.
Un catalogue vieillit ; un défaut périmé échoue alors *visiblement* (404 → « Modèle
indisponible — vérifiez le modèle… »), l'utilisateur le corrige dans « Avancé » ou met
VoxLocal à jour. C'est le même contrat que pour les trois modèles Claude.

**Une saisie qui a la forme d'une clé n'est pas un modèle.** `Sanitize` la **vide** (puis
remet le défaut du préréglage), le panneau « Avancé » la **refuse** avant toute écriture,
et le journal la **masque** (§7.18.5). Sans cela, la clé finit en clair dans
`settings.json` — ce que le §10.4 interdit — et au journal.

Corollaire : un préréglage sans défaut (OpenRouter, Ollama, Personnalisé) et sans modèle
saisi **n'est pas disponible**. Les Paramètres le disent, et aucun appel n'est tenté.

Un bouton « Actualiser » qui interrogerait `GET {baseUrl}/models` à l'exécution reste
possible plus tard : c'est une commodité, pas une condition.

#### 7.18.7 Les clés — un fichier par prestataire

Voir §10.4. `anthropic` — et tout appel qui ne nomme aucun prestataire — continue de lire
et d'écrire `credentials.dat` avec l'entropie `VoxLocal.ClaudeApiKey.v1` **inchangée**.
Les autres identifiants (`[a-z0-9-]{1,32}`) vont dans `credentials-{id}.dat`, entropie
`VoxLocal.{id}.ApiKey.v1`. **Aucune migration, aucun renommage** : un retour à une
version antérieure doit retrouver sa clé exactement là où il l'a laissée.

#### 7.18.8 Consentements, auto-tests

- Les consentements des §7.12.4 et §7.15.4 nomment le prestataire choisi par son **nom
  d'affichage** (`Capabilities`) : ce qui sort, vers qui, et ce que ça change. En
  revanche **aucun re-consentement n'est demandé au parc existant** — prestataire
  implicite `anthropic`, mêmes destinataires qu'avant. La promesse du §1.1 ne change
  pas : ce sont toujours **trois** fonctionnalités réseau, toujours du texte **déjà
  transcrit**, jamais l'audio ; seul le choix du destinataire s'élargit.
- Les auto-tests facturés `--selftest-correction` (§7.15.7) et `--selftest-puissance`
  (§7.16.10) restent **Anthropic**. Sur un autre prestataire ils s'arrêtent avec un
  message d'une ligne et un code de sortie non nul, **sans aucun appel réseau** : ils
  mesurent des crans et des modèles Claude, leurs seuils n'ont aucun sens ailleurs.

#### 7.18.9 Ce qui ne change pas

1. **Les actions dictées (§7.14) et le serveur MCP `ask_user` (lot 14) sont intouchés.**
   Autre transport (CLI `claude -p`, tube nommé), autre besoin : la valeur des actions
   EST le compte et les connecteurs de l'utilisateur. Elles ne se portent pas sur une API
   à périmètre égal.
2. **La discipline de prompt** (§7.13, Annexe D 108) : le texte utilisateur est une
   donnée délimitée, jamais une consigne ; un prompt dédié par usage ; une rédaction ne
   remplace jamais la sélection. Le prestataire change, la règle non.
3. Le fail-open **silencieux** de la correction automatique (§7.15), sa garde
   `ShouldAutoCorrect` et son délai borné 5-30 s.
4. Le badge pendant un appel réseau : `ShowActivity`/`FlashActivity`, jamais `Error` ni
   `Processing` (§7.13.5).

#### 7.18.10 Hors périmètre

- L'échelle de puissance pour les préréglages **autres qu'OpenAI** (Mistral, Groq…) :
  la molette y reste inactive (§7.16.2, révision du 28/08/2026).
- Le streaming des réponses.
- Un service VoxLocal qui porterait la clé à la place de l'utilisateur.
- Le bouton « Actualiser » du catalogue de modèles (§7.18.6).

#### 7.18.11 L'identité visuelle du prestataire (révision du 01/09/2026)

Demande utilisateur du 01/09 : « l'idée, c'est de savoir avec qui je parle et qui me
répond ». Jusqu'ici l'application ne le disait **qu'en toutes lettres**, et seulement là
où l'on configure (§9.8) ou là où l'on consent (§7.18.8). Les trois surfaces où l'on est
effectivement en train de parler à l'IA — le bandeau d'une bulle, l'incrustation de
puissance, la liste des modèles — ne portaient aucun repère. Sur une installation qui a
deux prestataires configurés, rien ne distinguait une réponse de l'autre.

**La marque ne se déduit pas du seul prestataire, et c'est tout le sujet.**
`openai-compat` couvre six préréglages (§7.18.4.1) : poser la fleur d'OpenAI sur un
Mistral serait un mensonge — l'inverse exact du besoin. La marque se décide donc sur le
**couple** (`ai.provider`, `ai.compat.preset`), par une fonction **pure** :

| `ai.provider` | `ai.compat.preset` | Marque |
|---|---|---|
| `anthropic` | — (sans objet) | **Claude** — l'astérisque, `#D97757` |
| `openai-compat` | `openai` | **OpenAI** — la fleur, monochrome, à l'encre du texte |
| `openai-compat` | `mistral`, `groq`, `openrouter`, `ollama`, `custom` | **repli neutre** — l'initiale du préréglage sur une pastille de verre |

Le repli n'est **pas un manque à combler** : c'est le comportement correct. Un fournisseur
dont le logo n'a pas été vérifié n'en reçoit pas un approchant, exactement comme un modèle
non vérifié n'entre pas en dur (§7.18.6). Ajouter une marque plus tard = **ajouter une
ligne à la table**, sans toucher à aucune des quatre surfaces.

**Les deux tracés sont des `Geometry`, jamais des images.** Trois raisons, dans l'ordre :
la marque est peinte de 14 px (un bandeau) à 150 px (une capture), et un bitmap y baverait
sur un écran à 150 % ; le tracé OpenAI doit prendre l'**encre du texte** selon la surface,
ce qu'un PNG ne sait pas faire ; et un vectoriel ne pèse rien dans le binaire ni dans
l'arborescence (§4.1). Le tracé OpenAI vient du SVG officiel, en `F1` — **nonzero**, car
WPF est en `EvenOdd` par défaut là où SVG est en `nonzero`, et l'entrelacement des anneaux
se remplirait à l'envers. Le tracé Claude a été **vectorisé** depuis le PNG fourni (le
« SVG » officiel n'encapsulait qu'un bitmap) : contour par arêtes orientées puis
Douglas-Peucker, 100 sommets, la couleur relevée sur les pixels eux-mêmes.

**Où la marque apparaît — cinq points, et pas un de plus :**

1. **Paramètres (§9.8)** : la liste des prestataires, la liste des préréglages, et le titre
   de la section « Puissance de l'IA » — c'est là qu'on choisit, donc là qu'il faut voir.
2. **Bandeau d'une bulle (§7.9.7)** : **à la place** de la pastille d'état, quand le texte
   de la bulle **arrive** d'un service en ligne (« RÉPONSE DE L'IA », « RETOUCHÉ PAR IA »,
   « RÉDIGÉ PAR IA »). Sans marque — une transcription locale — la pastille reste, avec sa
   couleur d'état (§7.12.4).

   > **Révision, recette du 01/09/2026.** La première rédaction posait l'inverse : « la
   > marque accompagne la pastille, elle ne la remplace pas », au motif qu'on échangerait
   > « qui a répondu » contre « par où c'est passé ». À l'écran, l'utilisateur : « ça fait
   > doublon ». Il a raison, et le raisonnement était faux d'un cran : quand une marque est
   > là, la pastille ne dit RIEN de plus qu'elle. Les deux signes portaient la même
   > information — « ce texte est sorti de la machine » — et la marque la porte **mieux**,
   > puisqu'elle nomme le destinataire. La règle 7.6 (la couleur ne porte jamais
   > l'information seule) reste tenue : le libellé du bandeau la double, comme avant.
3. **Incrustation de puissance (§7.16.5)** : à gauche de la jauge. Cas le plus simple des
   cinq — l'échelle n'existe que là où `SupportsPowerScale` est vraie (§7.18.1), donc la
   marque n'y est jamais celle du repli.
4. **Bandeau d'une dictée corrigée (§7.15)** : « TRANSCRIPTION PRÊTE » porte la marque
   **si et seulement si** la correction automatique était active sur cette dictée. C'est la
   seule fonctionnalité qui envoie du texte sans que l'utilisateur ait rien cliqué, et rien
   ne le disait après coup.
5. **La pastille (§7.2, §7.13.5)**, à la place de son point d'état — ajouté à la recette du
   01/09/2026, et c'est le point qui manquait le plus. Deux moments, les deux où l'on
   ATTEND l'IA : la dictée d'une **instruction** (`TranscriptionSession.IsInstruction`,
   « Dites l'instruction… ») et l'**activité** en cours (« Question… », « Retouche… »,
   « Exécution… »). C'est là que se joue l'Annexe D 166 : pendant ces secondes-là, l'œil ne
   quitte pas la pastille — mettre la marque partout ailleurs et pas ici, c'était la mettre
   partout sauf là où on regarde.

   Trois bornes. La pastille d'une **dictée ordinaire** ne porte jamais de marque : rien ne
   part, et la promesse du 100 % hors ligne doit rester lisible à l'œil. Un **refus**
   (`FlashActivity`, état d'erreur) non plus : « aucun texte sélectionné » n'a envoyé nulle
   part, et signer un refus du nom d'un prestataire laisserait croire qu'il a répondu.
   Enfin la marque y est **relue au moment de l'affichage**, comme pour l'incrustation de
   puissance et pour la même raison : la pastille parle du présent, elle ne témoigne pas
   d'un appel passé.

**La marque est FIGÉE à l'appel, jamais relue à la peinture.** Elle voyage avec le bandeau,
comme lui (`SelectionDelivery.Banner`, §7.13.9). Une bulle épinglée hier doit montrer qui a
répondu **hier** : relire `ai.provider` au moment de peindre ferait changer la marque d'une
bulle ouverte quand on change de prestataire dans les Paramètres — un faux témoignage, et
d'autant plus trompeur qu'il serait silencieux.

**Ce que la marque ne fait pas.** Elle n'est jamais posée là où rien n'est parti chez un
tiers : une dictée sans correction automatique garde son bandeau nu, et la promesse du
100 % hors ligne reste lisible à l'œil. Elle n'est jamais seule non plus — toujours à côté
d'un nom ou d'un libellé, `AutomationProperties.Name` conservé sur chaque contrôle. Et
jamais en position d'endossement : l'usage est **nominatif** (dire quel service répond),
pas une revendication de partenariat.

### 7.19 Dictée continue (lot 29)

> **Ajout lot 29 (02/09/2026)** — demande utilisateur : « VoxLocal actif : je parle, un champ
> a le focus, ça s'écrit dedans — sans refaire Ctrl+² à chaque phrase. » Deux besoins
> distincts : se réveiller **au son** plutôt qu'au raccourci, et livrer **au fil de l'eau**
> plutôt qu'en un seul collage final.

#### 7.19.1 Ce que font les autres, et ce qu'on en retient

Relevé du 02/09/2026 : Wispr Flow (« hands-free », plafond 20 min) et Superwhisper collent
TOUT à la fin ; hyprwhspr est le seul relevé à émettre PAR BLOC (mode `continuous_silence` :
2 s de silence par défaut, l'écoute reprend après chaque émission) — exactement le schéma
VAD + modèle hors ligne recommandé par sherpa-onnx, celui de VoxLocal ; Dragon, Voice Access
et Talon, les outils « toujours à l'écoute », n'existent JAMAIS sans garde-fou : états
veille/écoute et geste ou mot de réveil (Dragon documente qu'un micro éveillé transcrit les
conversations téléphoniques) ; Windows Voice Typing et Aqua Voice écrivent mot à mot dans la
cible, ce qui exige de réécrire du texte déjà posé — impossible proprement par
presse-papiers + Ctrl+V (§8.1). Retenu : l'émission par phrase de hyprwhspr, la veille
armée/désarmée par un geste explicite à la Dragon, et le mot à mot confiné au badge — la
boucle partielle (§5.5) le fait déjà, l'application cible ne reçoit que la phrase propre.

#### 7.19.2 Principe

> **Révision du jour même (recette du 02/09/2026)** : le premier jet faisait de `Ctrl + ²`
> un geste à double sens — dictée simple ou armement, selon le réglage. « Plus simple »
> a tranché : un raccourci **dédié** arme et désarme, et `Ctrl + ²` garde partout son
> sens historique.

Un réglage, `transcription.continuousEnabled` (défaut **désactivé**, §9.3), et un
raccourci dédié, `transcription.continuousHotkey` (défaut **`Ctrl + é`** — VK `0x32`,
Annexe B ; affiché `Ctrl + 2` hors AZERTY). Règle du §6.7 : réglage décoché ⇒ le
raccourci n'est **pas enregistré du tout**, la combinaison reste libre pour les autres
applications. L'enregistreur du §6.5 n'est pas encore posé sur ce raccourci (TODO) : la
valeur se change dans `settings.json`.
- **`Ctrl + é` ARME le mode** (depuis `Idle`) et le **DÉSARME** depuis n'importe quel
  état — en veille : annulation silencieuse ; en phrase : la phrase est livrée puis le
  mode s'éteint ; pendant la finalisation d'une phrase : le drapeau tombe et la relance
  s'abstient. Pendant une dictée SIMPLE, `Ctrl + é` est ignoré (journalisé).
- **Des sons par phrase** (seconde révision de recette, 02/09) : l'armement et le
  désarmement jouent les sons de début et de fin (§7.8), et chaque phrase a les siens —
  début à la **parole détectée**, fin à la **clôture**. Le premier jet rendait les
  frontières de phrase muettes ; au micro, sans repère sonore, on ne sait ni quand la
  phrase part ni quand elle est close. Seules les **relances de veille** restent muettes.
- **Tout autre geste vocal COUPE la veille** (seconde révision de recette) : `Ctrl + ²`
  garde son sens de dictée simple depuis `Idle` — le mode continu ne s'y arme jamais —
  et, mode armé, il **désarme** : en phrase, la phrase est livrée puis le mode s'éteint ;
  en veille, extinction silencieuse. Le raccourci de **retouche/question** (§7.13) coupe
  la veille et **enchaîne** sur son parcours normal — une phrase en cours est JETÉE :
  qui presse ce raccourci a changé d'intention. Après l'un ou l'autre, plus rien
  n'écoute sans un nouveau `Ctrl + é`. (Premier jet : « clôt sans désarmer » pour
  `Ctrl + ²` et refus pour la retouche — la recette a tranché l'inverse.)
- Armé, VoxLocal est en **veille** : capture + VAD seulement (les deux reconnaisseurs ne
  travaillent pas), aucun délai d'abandon. Le VAD est le détecteur de réveil — pas de mot
  de réveil vocal en v1 (§7.19.8).
- La parole détectée déroule la session ordinaire (§5) ; le silence de `AutoStopSilenceMs`
  clôt la **phrase**, qui est livrée sur-le-champ — redécodage intégral (§5.6),
  post-traitement (lot 16), correction IA éventuelle (§7.15, en série), historique,
  injection — puis App **relance** une veille neuve.
- **Échap jette la phrase ET désarme** — fail-safe : après Échap, l'utilisateur doit
  pouvoir tenir pour acquis que plus rien n'écoute.
#### 7.19.3 La veille est l'état `Listening` — pas un état neuf

Aucune valeur nouvelle dans `AppState`, aucune transition nouvelle au §4.3 : le mode est un
CYCLE de sessions ordinaires (`Idle → Listening → Speaking → Processing → Injecting → Idle`),
relancé par App (`ShouldRearmContinuous`, fonction pure, §7.19.7) à chaque `SessionEnded`
non annulé. La relance attend qu'`IsActive` retombe — la finalisation (compaction LOH
comprise, §5.5.1-P3) peut déborder l'événement de quelques dizaines de ms — par une courte
reprise sur le Dispatcher, bornée à ~2 s.

Trois aménagements, parce qu'une veille peut durer des HEURES là où `Listening` durait 15 s :

- **Badge calme en veille — mais pas triste** (révisé à la recette du 02/09) : ni
  liquide, ni impulsion, ni aura — aucune horloge (leçon Annexe D 116, règle §7.10.1).
  Pastille `Listening` statique, libellé « Veille », et un **habit de veille** posé en
  propriétés statiques : capsule **ajustée exactement au libellé** (le `MinWidth` de 204
  de la fenêtre est levé — c'était lui, l'espace perdu à droite du premier jet), padding
  et corps de texte **réduits** (14/7 et 12,5 contre 18/11 et 14), une teinte ambrée
  d'un souffle (alpha `0x16`, très sous le plafond achromatique de `0x2E` du §7.11.4)
  et une **lueur figée** près de la pastille (`Glow`/`GlowOrigin` du matériau, rendu
  une fois). Tout s'anime à nouveau — et reprend sa taille pleine — dès `Speaking`.
  Entre deux phrases, le badge suit les états comme aujourd'hui (bref passage par
  `Idle`) : le clignement est une contrepartie assumée v1.
  Au survol, la capsule de veille révèle une **croix** (troisième retouche de recette,
  02/09) — présente en filigrane (opacité 0,35) pour que la taille ne bouge pas d'un
  pixel au survol — qui **désarme** le mode d'un clic : même chemin que `Ctrl + é`
  (annulation silencieuse de la veille, son de fin). Bouton `ChipClose` réduit à 20 px,
  `Focusable=False` comme tout le badge (§7.2) ; le clic est avalé par le bouton, le
  glisser de la capsule ne le voit pas (précédent §7.13.9).
- **Hook Échap posé pendant `Speaking` seulement** : le hook (§6.6) ne consomme rien, mais
  un Échap de veille — fermer une boîte de dialogue, un menu — désarmerait le mode par
  accident, des heures après l'avoir armé. En veille, Échap redevient une touche
  ordinaire ; le raccourci désarme.
- **Des sons par phrase, pas par relance** (voir §7.19.2) : début à la parole détectée
  (`Listening → Speaking`), fin à la clôture (`Speaking → Processing`) ; la relance de
  veille après chaque livraison, elle, reste muette.

#### 7.19.4 Horloges du mode continu

Voir la révision du §4.4 : pas de délai initial (la veille attend indéfiniment), arrêt sur
silence FORCÉ même si `AutoStopEnabled` est décoché — il est la définition de la frontière
de phrase, et c'est le mécanisme `forceAutoStop` du lot 14, réutilisé tel quel — et
`MaxSessionDuration` compté depuis la **première parole** de la phrase, non depuis le début
de la session. Son échéance ne dit plus « Dictée trop longue » pour s'arrêter : elle livre
ce qui existe, l'avis s'affiche, et la relance poursuit — un monologue de trois minutes
sort en tranches de 55 s.

#### 7.19.5 Rognage de veille : la mémoire ne dépend pas de la durée d'écoute

`_sessionAudio` (§5.6) est un tampon LINÉAIRE de 57 s — pas l'anneau du §5.3 — et tout le
comptage de session (indices VAD, bornes de segments, délais) est GLOBAL et monotone. En
veille, l'audio s'accumulerait sans parole et déborderait en une minute. Tant qu'**aucune
parole n'est vue**, on ne conserve donc que la **queue de 1,5 s** : toutes les ~30 s
d'audio accumulé, la queue est recopiée en tête du tampon et `_audioBase` — l'indice
global du premier échantillon conservé — avance d'autant (`ApplyStandbyTrim`, fonction
interne pure, testée sans micro ni modèle). Tous les accès au tampon deviennent
`indice global − _audioBase` ; en mode normal `_audioBase` reste 0 et rien ne change
(non-régression à l'identique).

1,5 s suffit par construction : la latence de détection du VAD (~300 ms) plus l'amont de
0,5 s que se réserve le redécodage intégral (§5.6) restent sous la queue conservée, et le
rognage CESSE à la première parole — la phrase tient ensuite dans le plafond de 55 s
compté depuis cette première parole, soit au plus ~56,5 s de tampon pour 57 de capacité.

#### 7.19.6 La cible est résolue au début de CHAQUE phrase

La cible d'injection du mode continu n'est ni la fenêtre de l'armement (on arme le matin,
on travaille ailleurs l'après-midi) ni celle de la fin de phrase (le regard part dès la
dernière syllabe) : c'est la fenêtre au premier plan **au moment où la parole commence** —
transition `Listening → Speaking`, observée par App sur le thread UI, qui applique alors
les mêmes règles qu'au déclenchement manuel : `GetForegroundWindow`, filtre `IsShellWindow`
(§8.6), sonde `FocusProbe` (§7.9.2). `TranscriptionSession.Retarget` fixe la cible de la
session en cours ; la livraison n'arrivant jamais moins d'`AutoStopSilenceMs` plus tard, la
course avec la finalisation est théorique. Sans champ de saisie : bulle de note (§7.9.1) ;
sans cible : presse-papiers — comme aujourd'hui, phrase par phrase.

#### 7.19.7 Ce qui arrête la relance

`ShouldRearmContinuous(armé, réglage coché, session annulée)` — pure : la relance exige
les deux premiers et l'absence d'annulation. Concrètement, arrêtent le mode : le
**raccourci** (la phrase en cours est livrée), **Échap** (phrase jetée), la **suspension
système** (§5.1.8 annule déjà la session ; le mode est désarmé explicitement — au réveil,
rien n'écoute sans un geste), **décocher le réglage** (appliqué à la fermeture des
Paramètres — la relance relit aussi le réglage, mais une veille en cours n'aurait sinon
aucune fin), et tout **échec de relance** (`TryStart` en échec : micro disparu, état
`Error`) — notification « Dictée continue interrompue », jamais un silence. Un micro
débranché EN COURS de phrase livre l'audio déjà capturé (§5.1.5), puis la relance retombe
d'elle-même sur le nouveau périphérique par défaut (résolution §5.1.3) : l'auto-guérison
est un sous-produit du cycle, pas un mécanisme.

#### 7.19.8 Exclusions v1 et frontière de confidentialité

- **Le geste de retouche/question coupe la veille et enchaîne** (§7.19.2, seconde
  révision de recette — le refus du premier jet obligeait à désarmer d'abord, à
  contre-sens du geste) ; une phrase en cours est jetée. Les dictées MCP (`ask_user`)
  reçoivent toujours `Busy` pendant le mode ; suspendre puis reprendre la veille autour
  d'elles est l'évolution naturelle, pas le socle.
- **Pas de mot de réveil vocal** (« VoxLocal, dors ») ni de **mot d'envoi** (« envoie » →
  collage + Entrée) en v1 — notés au TODO. Le badge et le raccourci tiennent le rôle.
- **Une phrase vide est muette** : en mode continu, « Aucun texte n'a été transcrit »
  (§7.9.1) n'est PAS notifié — une toux qui réveille le VAD produirait une notification
  par quinte. Le journal garde la trace. Hors mode continu, le retour du §7.9.1 est
  inchangé.
- **Le micro est ouvert tant que le mode est armé**, et tout ce qui ressemble à de la
  parole — la vôtre, un collègue, une vidéo — sera transcrit et ÉCRIT dans la fenêtre
  active : c'est la nature du mode (Dragon documente le même travers), et la raison du
  défaut « désactivé », du geste d'armement explicite et du badge visible en veille.
  L'indicateur micro de Windows le montre en permanence. La frontière du §13 ne bouge pas
  d'un pouce : audio jamais écrit sur disque, journal sans texte transcrit, veille 100 %
  locale ; la correction IA (§7.15), si elle est active, s'applique par phrase, en série,
  exactement comme à une dictée ordinaire.
---

### 7.20 Réponse lue à voix haute (lot 30)

> **Révision (plan 33, 24/09/2026).** À partir du lot A6, `SpeechService` ne lit plus la
> clé OpenAI et n'appelle plus le prestataire lui-même : il passe par l'opération `speak` du
> serveur Vox2AI (§7.22.1). La voix n'est donc plus réservée au préréglage OpenAI :
> `SupportsSpeech` suit la présence de `speak` dans `capabilities.operations`. La promesse
> « même prestataire que la réponse, aucun nouveau destinataire » devient « la voix vient
> de Vox2AI », dont le routeur choisit le prestataire de synthèse. **V1 sans diffusion en
> continu** : le serveur rend l'audio entier, le premier son arrive donc plus tard qu'avec la
> diffusion décrite ci-dessous ; recul assumé pour simplifier. Le demi-duplex, l'audio en
> mémoire seulement et l'arrêt de la voix sont inchangés. Crédits épuisés : la lecture ne
> démarre pas (§7.22.5).

*Ajouté le 02/09/2026 (demande utilisateur : « que quand je parle à l'IA, elle me réponde en vocal »).*

Le §7.13.7 fait du geste sans sélection une **question**, et sa réponse arrive en bulle.
Cette section la fait **lire à voix haute**, et elle seule.

Rien d'autre n'est jamais lu, et chacune de ces exclusions a sa raison : une **retouche**
(§7.12, §7.13) remplace un texte qu'on a précisément sous les yeux ; une **correction
automatique** (§7.15) tourne à chaque dictée et parlerait sans arrêt ; une **dictée**
(§7.11) est ce que l'utilisateur vient de dire. La réponse à une question est le seul
texte de l'application que l'on **attend sans le regarder** — c'est ce qui justifie qu'on
la porte à l'oreille, et rien de plus.

#### 7.20.1 Une capacité, jamais un prestataire

`SupportsSpeech` rejoint `AiProviderCapabilities` (§7.18.1). **Sans valeur par défaut**,
pour la raison exacte de `SupportsImages` : un prestataire ajouté demain DOIT trancher.

- `anthropic` : **faux**. Anthropic ne publie aucune API de synthèse vocale — un fait
  vérifiable, pas une prudence.
- `openai-compat` : vrai au **seul préréglage OpenAI**, vérifié sur la documentation du
  fournisseur le **02/09/2026** (`POST /v1/audio/speech`, modèle `gpt-4o-mini-tts`), selon
  la règle du §7.18.6. Faux sur Mistral, Groq, OpenRouter, Ollama et « Personnalisé ».

**La capacité se lit sur le COUPLE** `ai.provider` + `ai.compat.preset`, comme
`ProviderBrand.Of` (§7.18.11) — jamais sur le prestataire seul, et surtout jamais sur
« une clé existe-t-elle ». C'est la leçon 167 de l'Annexe D, avec un enjeu d'un cran
supérieur : `credentials-openai-compat.dat` est **le même fichier pour les cinq
préréglages** (§7.18.7), si bien qu'une règle fondée sur la présence d'une clé enverrait
une clé **Mistral** dans un en-tête `Authorization` vers `api.openai.com`. Là où la leçon
167 posait un mauvais logo, la même erreur ferait ici **fuiter un secret chez un tiers**.

#### 7.20.2 Le réglage vit dans le panneau du prestataire compatible

`ai.compat.speakAnswer`, **décoché par défaut**.

Il est déclaré dans `CompatProviderSettings` et non dans `AiSettings`, pour la raison du
§7.18.4 : les réglages d'un prestataire vivent chez lui, sans quoi un aller-retour entre
prestataires écrase ceux de l'autre.

Dans l'onglet IA (§9.8) il se pose **dans `CompatPanel`**, et visible au **seul préréglage
OpenAI**. La sous-condition est nécessaire, pas décorative : `CompatPanel` s'affiche pour
les cinq préréglages, et sans elle un utilisateur Mistral verrait une case qui ne peut
rien faire. La forme est celle d'`AiPowerSection`, masquée hors échelle de puissance
(§7.16.4) : une capacité absente fait **disparaître** la section, jamais un contrôle grisé
que personne ne sait expliquer.

Défaut FAUX pour deux raisons qui se cumulent : le geste **envoie sur le réseau**, et il
**fait du bruit dans une pièce**.

#### 7.20.3 `ShouldSpeak` — la décision est une fonction PURE

Masquer un réglage ne le remet pas à zéro. Coché sous OpenAI puis bascule vers Mistral :
`settings.json` garde `true`, et la case n'est plus à l'écran pour le démentir. **La
décision de parler ne lit donc jamais le réglage seul.**

```
ShouldSpeak(ai, hasKey) =
       ai.Enabled                                        // §7.12.1 — l'interrupteur maître
    && ai.Provider          == "openai-compat"           // le couple, §7.20.1
    && CompatPresetSupportsSpeech(ai.Compat.Preset)      // …vérifié, §7.18.6
    && ai.Compat.SpeakAnswer                             // le consentement, §7.20.2
    && hasKey                                            // un booléen, JAMAIS la clé
```

Cinq termes, tous nécessaires. C'est la doctrine du §7.15 et de l'Annexe D 92-93 : ce qui
déclenche un envoi réseau se décide en **fonction pure**, testable sans clé, sans magasin
et sans réseau. L'affichage de la case est une **conséquence** de la même fonction, jamais
une règle parallèle qui divergerait au premier ajout.

Pas d'exception « boucle locale » ici, contrairement à `IsUsable` (§7.18.4.2) : le
préréglage OpenAI fixe la base URL à `api.openai.com`, où une requête sans clé n'est
jamais un choix.

#### 7.20.4 Le transport — un POST de plus, le même client

`POST {base}/audio/speech`, corps `{model, input, voice, response_format}`.
`BuildSpeechEndpoint` normalise la barre finale exactement comme `BuildEndpoint`
(§7.18.4), et pour le même piège.

Trois valeurs sont **en dur**, chacune argumentée :

- **modèle `gpt-4o-mini-tts`.** Exception assumée au §7.18.6, et elle tient à ce que la
  règle protégeait : le §7.18.6 vise les **catalogues de conversation**, qui bougent et que
  l'utilisateur arbitre à la molette. Ici il n'y a rien à arbitrer — c'est le modèle de
  synthèse du fournisseur, vérifié sur sa documentation le 02/09/2026. S'il disparaît,
  l'appel échoue et la voix se tait, ce qui est le comportement voulu de toute façon.
- **voix `alloy`.** La voix historique de l'endpoint. Aucun réglage : l'utilisateur a
  demandé une voix, pas un studio.
- **`response_format: "pcm"`** — du PCM **brut**, ni `wav` ni `mp3`, et les deux refus
  sont argumentés. Pas de MP3 : il dépend d'un ACM installé sur la machine. **Pas de WAV**,
  et c'est du vécu (Annexe D 178) : l'endpoint écrit son audio **en flux**, donc l'en-tête
  RIFF porte une taille de bloc `data` provisoire — la vraie n'est pas connue quand
  l'en-tête part. `WaveFileReader` en tire une longueur invalide et lève
  `ArgumentOutOfRangeException`, que le fail-open ci-dessous avale : la fonctionnalité était
  **totalement muette** avec un journal d'apparence normale. Le PCM brut supprime la classe
  entière de défauts — **il n'y a pas d'en-tête, donc rien à mal lire** —, et le format
  n'est plus deviné mais **porté** : 24 kHz, 16 bits signés, mono, vérifié sur la
  documentation du fournisseur le 02/09/2026. Le prix ne change pas : ~48 Ko par seconde de
  parole, **de l'ordre du méga-octet** pour une réponse de trente secondes — le MP3 en
  ferait le dixième. Ce coût est de la BANDE PASSANTE, pas de l'attente : la latence, elle,
  se traite par la diffusion continue du §7.20.9, et non par le format (Annexe D 179).

**Un plafond de longueur**, `MaxCharacters` = 4 000. Au-delà, on ne lit **rien** — ni un
extrait, ni un début. L'endpoint refuse de toute façon les entrées trop longues, mais la
raison de ne pas tronquer est celle du §7.13.3 : une réponse coupée au milieu d'une phrase
est pire que le silence, et le texte entier est déjà dans la bulle, où l'œil le reprend
sans effort. Le journal en garde la trace (une longueur, jamais le texte).

**Fail-open silencieux**, la règle du §7.15 : la voix est un confort. Un 401, un 429, un
délai dépassé, un périphérique audio absent, un corps illisible — on **journalise et on se
tait**. La réponse est déjà dans la bulle : elle n'est jamais perdue, et l'échec de la
lecture ne doit jamais ressembler à un échec de la question.

**Aucune diffusion en continu.** L'audio est reçu **en entier** avant que la lecture ne
commence : la voix démarre donc une à trois secondes après la réponse, selon sa longueur
et la liaison. C'est assumé pour ce lot — le texte, lui, est déjà lisible dans la bulle
pendant ce temps — et c'est le second levier de latence après le format.

#### 7.20.5 Demi-duplex — la voix se tait dès qu'on dicte

C'est le seul point de cette section qui peut casser autre chose que lui-même, et il n'est
donc pas négociable.

La capture tourne avec un **AGC ×15** (§5.3) et un **VAD** (§5.4). Un haut-parleur qui
récite pendant que le micro est ouvert fait transcrire à VoxLocal **sa propre voix** —
larsen logiciel, phrases fantômes, et une session qui ne se termine plus puisque le
silence de 2 s (§5.4) n'arrive jamais.

Donc, deux règles :

1. **Toute transition vers `Listening`** (§4.3) coupe la lecture en cours, immédiatement.
   L'abonnement se pose à côté du retour sonore du §7.8 et se marshale comme lui sur le
   Dispatcher — `StateChanged` est levé **sous le verrou** de `StateMachine`, et un appel
   audio synchrone y retarderait le callback WASAPI (C6, Annexe D 149).
2. **La lecture ne démarre jamais hors `Idle`.** La remise du §7.13.7 a lieu à `Idle`
   (§7.13.5), donc le cas nominal est déjà satisfait ; la règle existe pour la dictée
   continue (§7.19), qui peut réarmer le micro pendant qu'une réponse arrive.

#### 7.20.6 Frontière de confidentialité

**Ce qui sort** : le **texte de la réponse**, vers le fournisseur qui vient de l'écrire,
avec la même clé et sur le même compte. Aucun destinataire nouveau — et c'est ce qui
distingue cette option des autres du §1.1 : elle n'élargit pas le cercle, elle rallonge
d'un aller-retour une conversation déjà consentie.

**Ce qui ne sort jamais** : l'audio du micro (inchangé, §1.1), le texte d'une dictée
ordinaire, celui d'une retouche, celui d'une correction automatique.

**Ce qui n'est jamais écrit** : l'audio de synthèse ne touche **pas le disque** — il vit en
mémoire le temps de la lecture, puis disparaît. Le journal porte la **longueur** du texte
envoyé et l'issue de l'appel, jamais le texte (§10.4).

#### 7.20.7 Ce qui ne bouge pas

Écrit noir sur blanc pour que personne ne le « simplifie » :

- **Le parcours du §7.13.7 à l'octet près.** La réponse va en bulle, le bandeau ne change
  pas, `AiOutputKind.Draft` non plus. La lecture est un **épiphénomène** de la remise, posé
  après elle ; jamais une remise concurrente, jamais une condition de la remise.
- **Aucun autre texte n'est lu** : ni retouche (§7.12, §7.13), ni correction (§7.15), ni
  dictée (§7.11), ni note ouverte à la main.
- **Les autres options réseau**, leurs consentements et leurs défauts.
- **`anthropic`** : strictement rien à faire. La capacité est fausse, la section n'existe
  pas dans les Paramètres, et le parcours est identique à celui d'avant ce lot.

**Hors périmètre, explicitement** : le choix de la voix, la vitesse de lecture, un bouton
« relire » sur la bulle, et la **synthèse locale**. Cette dernière a été étudiée le
02/09/2026 et écartée *pour ce lot seulement* : `sherpa-onnx`, déjà référencé pour la
transcription, expose `OfflineTts` et sait charger une voix Piper française
(`vits-piper-fr_FR-tom-medium-int8`, 20 Mo) — donc zéro dépendance nouvelle, zéro coût,
zéro réseau. Ce qu'elle demande en revanche : un modèle à télécharger, un chemin de
téléchargement à câbler et une section à elle. Elle reste **la** voie du jour où la voix
devra fonctionner sur `anthropic`, c'est-à-dire sur la configuration par défaut.

#### 7.20.8 Arrêter la lecture — Échap, et le badge qui le dit

*Ajouté le 02/09/2026, à la relecture « est-ce production ready ? ».*

Le §7.20.7 laissait un trou que la première version n'avait pas nommé : **rien n'arrêtait
la voix.** Le seul moyen était d'ouvrir une dictée (§7.20.5). Sur une réponse de trente
secondes partie sur un malentendu, l'utilisateur la subissait. Subir n'est pas une
commande, et une fonctionnalité de confort qu'on ne peut pas interrompre cesse d'en être
une.

**C'est `Échap`**, et pas un bouton neuf. Trois raisons, dans cet ordre :

1. C'est déjà le vocabulaire d'interruption de l'application — Échap annule une dictée
   (§6.6), une retouche (§7.13.4), une phrase en dictée continue (§7.19.2). Un utilisateur
   qui veut que ça s'arrête l'a déjà sous les doigts.
2. Une bulle ne prend **jamais** le focus clavier (§7.9.3) : un contrôle posé dessus ne
   répondrait qu'à la souris, ce qui est le geste le plus lent quand on veut du silence.
3. Le geste ne coûte rien à câbler et ne peut pas se tromper de cible : `Stop` ne fait rien
   quand rien ne joue. Il est donc appelé **en premier** dans le gestionnaire, sans
   condition — ce que la suite de tests épingle (aucun événement parasite).

**Le hook ne vit que pendant la lecture.** `EscapeHook` (§6.6) est posé à l'entrée dans la
lecture et retiré à sa sortie, quelle que soit la cause. C'est la leçon du §7.19.3, à
l'échelle inverse : là un hook Échap posé pendant des heures désarmait le mode continu sur
une fermeture de menu ; ici la fenêtre est de quelques secondes, et c'est ce qui la rend
acceptable. Une subtilité qui vaut d'être écrite : **la lecture se déroule à `Idle`**,
c'est-à-dire l'état même dont la transition retire le hook — d'où le drapeau
`_speechSpeaking`, qui empêche la machine à états de déposer sous la lecture ce que la
lecture vient de poser.

**Le badge le dit** — « Lecture… (Échap pour arrêter) », sur le canal `ShowActivity` du
§7.13.5. C'est la leçon 166 appliquée d'emblée plutôt qu'après coup : pendant que l'IA
travaille, l'œil est sur la pastille, et une commande que personne ne découvre n'existe
pas.

**Badge désactivé ⇒ pas d'incrustation, mais Échap fonctionne quand même.** Différence
assumée avec le §7.13.9, où l'absence de surface supprime la fonctionnalité : là il y
avait un **consentement** à donner (des pixels partaient), et sans surface il n'y avait ni
regard ni croix ; ici il n'y a rien à consentir — la commande existe, seule son annonce
dépend du badge.

**Un seul point de vérité** : l'événement `SpeechService.SpeakingChanged`, levé **hors du
verrou** de lecture. Le service ne connaît ni les hooks ni les fenêtres ; l'application ne
sonde rien. L'événement est levé hors verrou délibérément — un abonné qui rappellerait
`Stop` depuis son gestionnaire ré-entrerait sinon dans la section critique au pire moment.

**À l'extinction**, `Dispose` pose sa garde **avant** d'arrêter : un appel en vol ne peut
plus ni rouvrir un client HTTP que plus personne ne libérerait, ni rendre la parole à un
périphérique qu'on vient de fermer.

#### 7.20.9 Diffusion continue — la voix démarre sur les premiers octets

*Ajouté le 02/09/2026, sur une mesure de recette : « il y a un décalage entre l'affichage
de la bulle et la réponse audio, c'est normal ? »*

Oui, ça l'était. Le journal donnait le chiffre exact :

```
21:52:34.024  Bulle de note affichée (6 caractères)
21:52:34.030  §7.20 : lecture de la réponse demandée      ← 6 ms après la bulle
21:52:35.380  §7.20 : lecture de 105 Ko de synthèse       ← la voix démarrait ici
```

**1,35 s** (0,75 s et 1,62 s sur les deux essais précédents). Le décalage n'est pas dans la
lecture, il est dans la **fabrication** : ce sont deux appels réseau, et le second doit
aboutir avant la première syllabe.

**La première rédaction du §7.20.4 s'était trompée de levier.** Elle nommait le passage au
MP3 — dix fois moins de données. Mais 105 Ko sur une liaison domestique se transfèrent en
une fraction de seconde : l'essentiel des 1,35 s est du **temps de génération** chez le
fournisseur, pas du transfert. Le MP3 aurait économisé de la bande passante, pas de
l'attente. Le vrai levier est de **ne pas attendre la fin**.

**L'audio est donc joué au fil de l'eau.** La réponse est lue en `ResponseHeadersRead`, les
octets alimentent un `BufferedWaveProvider`, et la carte son démarre dès que
`PreRoll` = **300 ms** d'audio sont en tampon. Ce pré-remplissage est le seul réglage de la
section, et il arbitre entre deux défauts opposés : trop court, un à-coup de liaison fait un
blanc au milieu d'un mot ; trop long, on rend au décalage ce qu'on venait de lui prendre.

Le PCM brut du §7.20.4 — choisi contre un défaut — se trouve être la **condition** de tout
ceci : il n'y a rien à décoder, donc les octets qui arrivent sont déjà des échantillons
jouables. Un MP3 aurait demandé un décodeur incrémental.

**Deux délais distincts, et c'est le point à ne jamais simplifier.** Le délai configuré
(§7.12) couvre l'établissement de la réponse — **jusqu'aux en-têtes** — et surtout pas la
diffusion, qui dure aussi longtemps que la parole. Les confondre couperait toute réponse
plus longue que le délai, en plein milieu d'une phrase.

Trois précautions accompagnent la boucle :

- **Étranglement.** La synthèse arrive plus vite que le temps réel ; sans plafond, une
  réponse de quatre minutes tiendrait entièrement en mémoire. Le tampon vaut 10 s et la
  réception attend quand il est plein.
- **`ReadFully`.** Le tampon rend du silence quand il se vide, plutôt que d'arrêter la
  lecture : un à-coup ne doit pas terminer la voix. En contrepartie NAudio ne s'arrêtera
  jamais de lui-même — **c'est nous qui constatons la fin**, tampon vide et flux épuisé.
- **`Stop` coupe aussi la réception** (§7.20.8). Arrêter la carte son sans arrêter le
  téléchargement laisserait une requête vivante alimenter un tampon que plus personne
  n'écoute.

##### Pourquoi le TEXTE, lui, n'est pas diffusé en continu

La question s'est posée dans le même souffle, et la réponse est **non** — pour une raison
d'abord contre-intuitive : **cela aggraverait le décalage au lieu de le réduire.** La bulle
apparaîtrait plus tôt, alors que la voix attendrait toujours sa synthèse : l'écart que
l'utilisateur a remarqué s'élargirait.

Trois raisons techniques s'y ajoutent, chacune suffisante :

1. **La remise dépend d'une sortie structurée.** Le prestataire rend un objet
   `{text, kind}` que `TryReadOutput` lit (§7.18.4), et `AiOutputKind` décide du bandeau
   (§7.13.4). Un objet JSON **partiel** ne se lit pas de façon fiable — on afficherait des
   fragments d'accolades, ou l'on devinerait.
2. **Les gardes portent sur le texte complet** : `IsPlausibleCorrection`, la délimitation
   anti-injection du §7.13. Aucune ne se prononce sur un début de réponse.
3. **La bulle est dimensionnée par son contenu** et vit dans un empilement à reflux
   (§7.9.6). La faire grandir mot à mot relaierait tout l'empilement à chaque jeton, pour
   un gain que la lecture à voix haute rend justement inutile.

Ce qui **reste ouvert**, et se mesurera à l'usage : si l'attente résiduelle gêne encore,
c'est le pré-remplissage qu'on baisse, pas le texte qu'on diffuse.

### 7.22 L'IA incluse : compte Vox2AI et crédits (plan 33)

*Ajouté le 24/09/2026 (décisions de l'utilisateur, `docs/PLAN-33-IA-INCLUSE-CREDITS.md`,
gelé). Le §7.21 est réservé au tuteur du plan 32.*

> **Statut : contrat normatif en avance sur le code.** Cette section décrit la cible des
> lots A1 à A6 du plan 33. Tant qu'un lot n'est pas livré, le code suit les sections qu'il
> révise (§7.12, §7.13, §7.15, §7.16, §7.18, §7.20, §9.8, §10.4, §17.4), dont chacune porte
> un encadré « Révision (plan 33) » qui renvoie ici. Annexe D 195.

**Ce qui change, en une phrase : l'utilisateur ne fournit plus de clé.** Toute l'IA passe
par le serveur Vox2AI, qui détient les clés des prestataires, choisit le modèle et décompte
un abonnement en crédits. La transcription reste 100 % locale, gratuite et sans compte ;
une panne du serveur ne la touche jamais.

Le **format de tout ce qui traverse le réseau** (routes, champs, plafonds, statuts, délais)
est fixé par `../docs/CONTRAT-API-IA.md` à la racine du dépôt, qui **fait foi** sur ce
point. Cette section ne fixe que ce qui est propre à l'application.

#### 7.22.1 Un seul prestataire : `Vox2AiProvider`

- `Vox2AiProvider` implémente `IAiProvider` (§7.18.1) en appelant les opérations `correct`,
  `rewrite`, `ask` et `tutor-step` du serveur. Ses **capacités** viennent de `GET /me`
  (`capabilities`), jamais d'une constante : c'est le serveur qui sait ce que son routeur sert.
  `SupportsPowerScale` devient vrai (niveaux 1 à 5, §7.22.5) ; `SupportsImages` suit
  `capabilities.images` ; `SupportsSpeech` suit la présence de `speak`.
- `AnthropicApiProvider` et `OpenAiCompatProvider` sont **retirés du produit** (lot A3),
  ainsi que le sélecteur de prestataire de l'onglet IA. Plus de clé, plus de base URL, plus
  de modèle saisi.
- **Les consignes (prompts système) vivent sur le serveur.** L'application envoie les
  données de l'utilisateur telles quelles ; le serveur ajoute ses consignes, choisit le
  modèle et fixe les plafonds, pour qu'une application modifiée ne puisse pas faire du
  serveur un relais vers le modèle le plus cher. Les **fonctions pures de lecture et de
  garde** (`TryReadOutput`, `IsPlausibleCorrection`, et celles du plan 32) **restent dans
  l'application** : elle ne fait pas confiance à ce qu'elle reçoit.
- Les **règles de transport** du §7.18.4.1 et du §7.18.4.2 restent en vigueur : HTTPS,
  redirections refusées, réponse plafonnée à 4 MiB.
- **La voix** (§7.20) passe par l'opération `speak` du même serveur (lot A6), sans
  diffusion en continu en v1.
- **Exception unique : les actions via Claude Code (§7.14)**, qui utilisent le compte Claude
  de l'utilisateur. Elles restent inchangées, hors forfait, hors des gardes de connexion et
  de quota de cette section.

#### 7.22.2 L'activation de l'IA : le seul point d'entrée

Le compte ne se crée **que** lorsque l'utilisateur active l'IA. La modale « Activer
l'IA » est proposée à trois endroits : l'écran ⑤ du premier lancement (§17.4), l'onglet IA
des Paramètres (§9.8), et **tout geste IA tenté sans compte** (bouton IA d'une bulle,
raccourci de retouche ou de question, tuteur). Ce dernier point remplace la règle actuelle,
où un geste IA sans prestataire disponible est invisible ou refusé.

Parcours de la modale : ce qui sort (« Vos textes, et pour le tuteur une capture de la
fenêtre, sont envoyés à Vox2AI et à ses prestataires. La dictée reste 100 % locale. ») ;
les conditions à accepter (CGU, confidentialité, liste des prestataires) ; puis la
connexion d'appareil par le navigateur (contrat §3). À la réussite : « IA activée. »

Les **consentements par fonction** (§7.12.1, §7.15.4, §7.13.9, plan 32) sont **conservés** :
se connecter n'active ni la correction automatique ni le tuteur. Leur texte nomme désormais
« Vox2AI » comme destinataire.

#### 7.22.3 Le jeton d'appareil

- Stocké par **DPAPI** (portée `CurrentUser`) dans `%APPDATA%\VoxLocal\vox2ai-session.dat`,
  écriture atomique comme au §10.4. Ce nom est **distinct** des anciens fichiers de clé :
  aucun motif d'effacement de la migration (§7.22.6) ne peut l'atteindre.
- Jamais dans `settings.json`, jamais au journal ; ni le `device_code`, ni le `user_code`
  (§13).
- Un déchiffrement raté vaut « pas de jeton » (même règle qu'au §7.12.2), jamais une
  exception.
- « Se déconnecter » appelle `POST /device/logout` puis efface le fichier, **même si
  l'appel échoue**.

#### 7.22.4 Le quota : une barre, rien d'autre

L'utilisateur ne voit **ni le prix d'une demande, ni le modèle**. Il voit :

- dans l'onglet IA : une barre « Crédits » (consommé sur enveloppe de la période), la date
  de renouvellement, le palier, et « Gérer mon compte » qui ouvre le site ;
- dans le menu de la zone de notification : « Crédits : 64 % restants » ;
- à **20 %** puis à **5 %** restants, un message **sur le badge** (§7.13.5), une seule fois
  par seuil et par période. Jamais une notification Windows.

La barre se met à jour avec l'objet `quota` de chaque réponse, et par `GET /me/quota` à
l'ouverture de l'onglet. Un `quota` dont la `revision` n'est pas plus récente que celle
affichée est **ignoré**. `used` peut dépasser `limit` du montant de la dernière demande :
la barre plafonne à 100 %. La décision d'affichage est une **fonction pure** testée.

#### 7.22.5 Crédits épuisés : une information, pas une erreur

Les refus du serveur se traduisent en statuts de l'application : `NotSignedIn`,
`SessionExpired`, `QuotaExhausted`, `DailyCapReached`, `RateLimited`, `AccountBlocked`,
`OperationDisabled`, `ServiceUnavailable`. Ils remplacent `NoKey`, qui ne décrit plus
rien. Chacun a son texte FR/EN (§18), rendu par l'application, jamais par le serveur.

| Fonction | Crédits épuisés ou plafond du jour |
|---|---|
| Correction automatique (§7.15) | texte brut livré (fail-open inchangé) ; le badge l'indique **une fois par session** : « Crédits épuisés — correction en pause jusqu'au {date} » ou « … jusqu'à demain » |
| Retouche, question (§7.12, §7.13) | pas d'envoi ; même message sur le badge |
| Voix (§7.20) | la lecture ne démarre pas, sans message |
| Tuteur (plan 32) | l'étape en cours se termine, puis « Vous pourrez relancer le tuteur le {date} » |

`NotSignedIn` et `SessionExpired` ouvrent la modale d'activation (§7.22.2) au lieu d'un
refus. `OperationDisabled` masque la fonction concernée. La molette de puissance (§7.16)
choisit désormais un **niveau de qualité** de 1 à 5, envoyé tel quel au serveur ; la
correction automatique reste **hors molette** (`level` nul).

#### 7.22.6 La migration des installations existantes

À la première exécution de la version qui livre le lot A3 :

- les fichiers `credentials.dat` et `credentials-*.dat` de `%APPDATA%\VoxLocal\` sont
  **effacés** ; les réglages de prestataire deviennent sans effet ;
- le marqueur `ai.migratedToVox2Ai` (vrai) empêche de rejouer la migration ; un effacement
  qui échoue est retenté au lancement suivant et consigné au journal, sans contenu ;
- **aucun transfert silencieux** : les fonctions IA sont suspendues jusqu'au passage par la
  modale d'activation ;
- une notification unique : « L'IA de Vox2AI remplace votre clé personnelle. Activez-la
  pour continuer. »

Un retour à une version antérieure ne trouve plus de clé et en redemande une : c'est
accepté, on ne garde pas un secret devenu inutile.

## 8. Injection du texte

### 8.1 Méthode : presse-papiers + Ctrl+V

Méthode la plus fiable. La saisie caractère par caractère via `SendInput` est lente sur les textes longs et échoue avec de nombreuses applications sur les caractères accentués — rédhibitoire en français.

### 8.2 Séquence

```
1. Mémoriser le contenu texte actuel du presse-papiers
2. Placer le texte transcrit dans le presse-papiers
3. Attendre 40 ms   (propagation du presse-papiers)
4. Envoyer Ctrl+V via SendInput
5. Attendre 120 ms  (traitement du collage par l'application cible)
6. Restaurer le contenu initial
```

### 8.3 Accès résilient au presse-papiers

Le presse-papiers est une ressource partagée dont l'accès échoue régulièrement (verrouillé par une autre application). Toute opération est encapsulée dans une boucle de réessai :

```csharp
static bool TryClipboard(Action action, int attempts = 5, int delayMs = 20)
{
    for (int i = 0; i < attempts; i++)
    {
        try { action(); return true; }
        catch (COMException) { Thread.Sleep(delayMs); }
        catch (ExternalException) { Thread.Sleep(delayMs); }
    }
    return false;
}
```

En cas d'échec définitif : afficher l'erreur sur le badge, conserver le texte dans l'historique, ne pas planter.

### 8.4 Préservation du presse-papiers

Ne restaurer que si le contenu initial était **du texte**. Le contenu binaire (images, fichiers) n'est pas restaurable de façon fiable.

> **Correction v1.2 (test terrain du 22/07/2026)** : la rédaction initiale renonçait à l'injection quand le presse-papiers contenait un contenu non textuel et que `PreserveClipboard` était actif. Résultat au premier essai réel : dictée transcrite mais rien d'inséré — la fonction principale semblait en panne parce qu'une image avait été copiée plus tôt. Comportement retenu : **l'injection a toujours lieu**. Le contenu non textuel est écrasé et une notification prévient qu'il n'a pas pu être préservé. `PreserveClipboard` ne gouverne que la restauration d'un contenu **textuel**.

**Gestionnaires de presse-papiers** — Ditto, Windows+V et équivalents captureront le texte injecté. C'est inhérent à la méthode ; à mentionner dans la documentation utilisateur.

> **Correction v1.3 (audit du 29/07/2026, constat S6)** : « inhérent à la méthode » était faux. Windows documente trois formats de presse-papiers par lesquels une application déclare un contenu sensible, et le dépôt n'en utilisait aucun (grep exhaustif). Or l'historique Windows (Win+V) **et sa synchronisation entre appareils** conservent tout ce qui transite — y compris après que VoxLocal a « restauré » le presse-papiers, ce qui donne à l'utilisateur l'illusion inverse. C'était **le seul chemin par lequel une transcription pouvait quitter la machine sans aucun consentement** (§7.12, §7.15), et il contredisait la promesse du §1.1.

Toute écriture de **texte issu de VoxLocal** dans le presse-papiers passe désormais par un `DataObject` portant, en plus du texte, les trois formats d'exclusion documentés par Microsoft, chacun avec une valeur DWORD `0` :

| Format | Effet |
|---|---|
| `ExcludeClipboardContentFromMonitorProcessing` | exclut des gestionnaires de presse-papiers tiers |
| `CanIncludeInClipboardHistory` | exclut de l'historique Win+V |
| `CanUploadToCloudClipboard` | exclut de la synchronisation entre appareils |

**Sans réglage : l'exclusion est inconditionnelle.** L'audit proposait de la placer derrière `behavior.excludeFromClipboardHistory` (défaut vrai) ; décision produit tranchée en sens inverse, parce qu'un réglage n'aurait offert que le choix d'affaiblir une garantie de confidentialité, pour un bénéfice déjà couvert : l'historique interne (§10.2) permet de retrouver n'importe quelle dictée, et c'est lui — pas Win+V — le filet de récupération du produit. Un réglage de moins, une promesse qui ne dépend d'aucune case cochée.

Trois limites, énoncées plutôt que masquées :

1. **La restauration n'est pas exclue.** Quand VoxLocal remet en place le contenu textuel qui précédait (§8.4 ci-dessus), ce contenu appartient à l'utilisateur et n'a rien à voir avec une transcription : l'exclure le retirerait de son propre historique. La restauration écrit donc en clair, comme n'importe quelle application.
2. **La sélection capturée (§7.13.3) échappe à la mesure.** La copie y est faite par l'application *cible*, à laquelle VoxLocal envoie Ctrl+C ; c'est elle qui écrit dans le presse-papiers, et aucun format ne peut lui être attaché de l'extérieur. Le texte sélectionné entre donc dans l'historique — mais c'est du texte que l'utilisateur avait déjà sous les yeux et pouvait copier lui-même, pas une transcription produite par VoxLocal.
3. **La sentinelle du §7.13.3 doit continuer de voir le changement.** `GetClipboardSequenceNumber` s'incrémente à toute écriture, `SetDataObject` comprise — la détection « rien n'était sélectionné » reste valide. À revérifier au banc à chaque retouche de ce chemin.

### 8.5 Séquence SendInput

```csharp
const ushort VK_CONTROL = 0x11;
const ushort VK_V       = 0x56;
// Ordre strict : Ctrl↓, V↓, V↑, Ctrl↑
```

Utiliser la structure `INPUT` avec `KEYEVENTF_KEYUP` pour les relâchements. Ne pas utiliser `keybd_event`, obsolète.

**Nettoyage des modificateurs** — si l'utilisateur maintient encore une touche du raccourci au moment de l'injection, le collage peut être altéré. Avant d'envoyer Ctrl+V, vérifier via `GetAsyncKeyState` que Shift, Alt et Win ne sont pas enfoncés ; si c'est le cas, attendre jusqu'à 200 ms leur relâchement.

### 8.6 Cible de l'injection

Le texte est injecté dans la fenêtre qui avait le focus **au moment du déclenchement du raccourci**.

- Mémoriser `GetForegroundWindow()` à l'entrée dans `Listening`
- Avant injection, vérifier `IsWindow(hwnd)` **et** que la fenêtre est toujours au premier plan
- Si elle ne l'est plus : ne pas injecter, placer le texte dans le presse-papiers et l'historique, l'indiquer sur le badge (« Fenêtre cible perdue — texte copié »)

> **Correction v1.2 (test terrain du 22/07/2026)** : appliqué à la lettre, ce repli se déclenchait dès que l'utilisateur cliquait ailleurs pendant la dictée — premier réflexe naturel — et l'application semblait ne rien écrire. Comportement retenu :
>
> 1. Cible disparue (`IsWindow` faux) → repli « texte copié », inchangé.
> 2. Cible existante mais plus au premier plan → **la réactiver** : entrée synthétique neutre (levée de la restriction `SetForegroundWindow`), `ShowWindow(SW_RESTORE)` si minimisée, `SetForegroundWindow`, attendre 150 ms. Si elle n'est toujours pas au premier plan → repli « texte copié ».
> 3. Déclenchement depuis l'icône de notification : la fenêtre au premier plan est alors la barre des tâches (`Shell_TrayWnd` et variantes) — ce n'est pas une cible. Le texte est copié dans le presse-papiers avec la notification « aucune fenêtre cible ».

> **Ajout v1.3 (24/07/2026)** : quatrième cas — la fenêtre est une cible valide mais **aucun champ de saisie n'y a le focus** (Explorateur, PDF, lecteur multimédia). Détecté par `FocusProbe` (§7.9.2) au démarrage de la session, avec biais systématique en faveur de l'injection. La cible est alors annulée en amont (`IntPtr.Zero`), comme pour la barre des tâches. Dans ce cas et dans les cas 1 et 3, le texte est remis via une **bulle de notes** (§7.9) en plus de la copie presse-papiers.

**Applications élevées** — si l'application cible tourne en administrateur et pas VoxLocal, `SendInput` est bloqué par l'UIPI. Le texte reste disponible dans le presse-papiers et l'historique. À documenter.

### 8.7 L'injection n'attend jamais sur le fil UI (révision audit Astra, 11/09/2026)

> **Constat AST-07.** `TextInjector` crée un thread STA dédié — c'est nécessaire, le
> presse-papiers l'exige (§8.3) — puis l'appelant fait `thread.Join()` **sans borne**. Un
> STA interne ne rend pas une méthode asynchrone si celui qui l'appelle l'attend. Or cet
> appelant est le **fil UI**, et c'est lui qui héberge les hooks bas niveau : la molette
> (§7.16), le double-Ctrl (§7.17), Échap (§7.8). Pendant l'attente, le dispatcher ne traite
> plus rien ; une opération presse-papiers verrouillée par une autre application peut
> prolonger fortement cette indisponibilité (§8.3 : cinq réessais, et rien ne garantit que
> le verrou tombe). Windows **retire silencieusement** un hook bas niveau qui dépasse son
> délai (`LowLevelHooksTimeout`) : l'application perd alors sa molette ou son double-Ctrl
> sans aucune notification, aucune exception, aucune ligne de journal. Chemins recensés :
> `StartSelectionRewrite`, `DeliverSelectionRewrite` et `HandOffSelectionRewrite`
> (`App.xaml.cs`), plus tout appelant de bulle ou de favori (§7.17).

**Contrat.**

1. `TextInjector` offre `InjectAsync` et `CopyToClipboardAsync`. **Le thread STA interne
   reste** : ce qui disparaît, c'est le `Join()` non borné de l'appelant. Le fil UI confie
   le travail et retourne à sa boucle de messages.
2. **Tous** les appelants recensés passent à l'asynchrone. Un seul appelant synchrone
   restant laisse le défaut entier : c'est lui qui bloquera le jour où le presse-papiers
   sera verrouillé.
3. **Les transactions presse-papiers sont sérialisées.** Rendre l'injection asynchrone sans
   cela serait *pire* que la laisser synchrone : deux remises simultanées entrelaceraient
   leurs mémorisation / écriture / Ctrl+V / restauration, et l'une restaurerait le contenu
   de l'autre. Une transaction à la fois, dans l'ordre d'arrivée. Les gardes de fraîcheur
   existantes gardent leur sens **à l'intérieur** de la transaction (numéro de séquence du
   §7.13.3, restauration du seul contenu textuel du §8.4) : on ne restaure jamais par-dessus
   un presse-papiers que l'utilisateur vient de modifier.
4. **La cible est revalidée dans le worker, immédiatement avant l'effet**, jamais seulement
   au moment de l'appel — entre les deux il y a maintenant une attente.
5. **Deux politiques de réactivation, explicites et jamais fondues.** La dictée ordinaire
   réactive sa cible si elle a perdu le premier plan (§8.6) ; la retouche de sélection ne le
   fait pas (§7.13.6) et dégrade en bulle. Le mode est porté par l'appel, pas déduit d'un
   état global : c'est exactement la confusion que l'audit désigne comme l'erreur tentante.
6. **Une attente abandonnée n'annule pas un `SendInput` futur.** Le worker consulte son
   jeton d'annulation avant l'écriture du presse-papiers **et** avant `SendInput`. Une
   fermeture, une expiration ou un Échap pendant l'attente ne doivent pas produire un
   collage deux secondes plus tard dans la fenêtre qui est alors au premier plan.
7. L'issue est un **résultat explicite** — injecté, cible non conforme, presse-papiers
   inaccessible, annulé — jamais une exception ni un `false` muet : la cascade de dégradation
   du §7.13.6 (injection, sinon bulle, sinon presse-papiers) a besoin de savoir **laquelle**
   des trois pannes elle traite, et le §13 exige un message honnête.
8. Inchangé : le texte n'est jamais perdu, `HistoryService` écrit toujours **avant**
   l'injection (§7.9.1), et l'injection a toujours lieu même si le presse-papiers contenait
   du non-texte (§8.4).

**Ce qui ne ferme PAS ce constat** : envelopper l'appel dans `await Task.Run(Inject)`. Cela
libère le fil UI — et ouvre des entrelacements neufs tant que le presse-papiers n'est pas
sérialisé (point 3) et la cible pas revalidée dans le worker (point 4).

---

## 9. Interface de paramètres

### 9.1 Accès

Clic droit sur l'icône de notification → « Paramètres ». Fenêtre normale (bordure, focusable, dans la barre des tâches). Contrairement au badge, cette fenêtre **peut** prendre le focus.

> **Refonte v1.6 (26/07/2026)** — mise en page reprise d'une maquette fournie par l'utilisateur. Le vocabulaire de contrôles est décrit au §9.7 ; les listes de réglages ci-dessous sont inchangées **sauf mention explicite**. Fenêtre portée à **960 × 756** (elle en tenait 620 : deux colonnes y étaient impossibles et chaque onglet défilait).

> **Correction (audit des Paramètres du 31/07/2026, constat C-8)** — la hauteur de la
> fenêtre est **bornée à la zone de travail** : `MaxHeight = SystemParameters.WorkArea.Height`,
> posé à la construction. La fenêtre n'est pas redimensionnable (`ResizeMode="CanMinimize"`)
> et mesure 756 de haut ; sur un portable 1366 × 768, ou à un zoom d'affichage élevé, la
> zone de travail est plus basse et la **barre d'état** — l'état du moteur et l'accusé
> « Modifications enregistrées » (§9.7) — sortait de l'écran sans recours. Les onglets
> défilant déjà, abaisser la hauteur ne coûte que du défilement ; sur un écran plus haut, la
> borne est sans effet. Annexe D 200.

### 9.2 Onglet « Général »

- Raccourci d'activation (`HotkeyRecorder`), dans une carte, champ de 250 × 52 en corps 16
- Démarrer avec Windows (clé `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`)
- Sons de début et de fin de dictée (§7.8)
- Vérifier les mises à jour au démarrage (§12.5)
- **Périphérique d'entrée** — liste déroulante avec « Périphérique par défaut de Windows » en tête, rafraîchie automatiquement au branchement/débranchement (§5.1.5), désactivée pendant une dictée (§5.1.6)
- **Tester le micro** — vumètre 5 secondes (§5.1.7), **en ligne avec son bouton** : la mesure se lit dans le même mouvement que l'action qui la déclenche

### 9.3 Onglet « Transcription »

- Durée de silence avant fin de segment — 200 à 1500 ms, défaut **400 ms**
  - Aide : « Une pause de cette durée termine une phrase, sans arrêter la dictée. »
- **Arrêt automatique après silence** (défaut activé) — mode mains libres (§4.4)
- Durée de silence avant arrêt automatique — 1000 à 5000 ms, défaut **2000 ms**, toujours supérieure à la durée de fin de segment (l'UI l'impose)
  - Aide : « Restez silencieux aussi longtemps et la dictée se termine toute seule. Le raccourci reste utilisable pour terminer immédiatement. »
- **Dictée continue** (défaut désactivé) — arme le raccourci dédié `Ctrl + é` (§7.19.2) : ce geste arme et désarme une veille ; chaque phrase est livrée après la durée de silence ci-dessus, puis l'écoute reprend (§7.19)
  - Aide : « Armée, VoxLocal écrit chaque phrase dès que vous marquez une pause, puis se remet à écouter — chaque phrase sonne à son début et à sa fin. Le même raccourci, celui de la dictée, celui de la retouche ou Échap arrêtent l'écoute. »
- Intervalle des aperçus — 200 à 1000 ms, défaut **400 ms**
- Threads du décodage final — 1 à 8, défaut `ProcessorCount / 2`
- Afficher le texte provisoire (défaut activé)
- **Mode mémoire réduite** (défaut désactivé) — une seule instance, pas d'aperçus (§5.5.3)

### 9.4 Onglet « Apparence »

> **Renommé en v1.4** (ex-« Badge ») : l'onglet couvre désormais le matériau de toute
> l'interface, pas seulement le badge.

- **Thème** — Système (défaut) / Clair / Sombre. **Ajout v1.6** : Windows ne sait pas
  régler le thème par application, et le choix système est souvent dicté par autre chose
  que VoxLocal. N'affecte que les **fenêtres classiques** : le badge et les bulles gardent
  leur matériau clair quel que soit ce réglage (§7.10.11). La barre de titre suit, elle
  aussi (`DWMWA_USE_IMMERSIVE_DARK_MODE`, réappliqué à chaud).
- **Effets de verre** — Automatique (défaut, suit Windows) / Toujours activés / Désactivés
  (§7.10.6). Un libellé sous la liste indique l'état effectif et, le cas échéant, que les
  effets de transparence sont coupés au niveau de Windows.
- **Aura d'énergie** (défaut activé, §7.11.5) — halo coloré autour du badge et des bulles.
  Réglage distinct des effets de verre : on peut vouloir le matériau sans la couleur qui
  bouge. Décocher rétablit exactement l'apparence 1.1.0.
- **Aperçu vivant** (ajout v1.6) — à droite du réglage d'aura, une reproduction du badge
  sur fond sombre, avec son halo qui tourne. Elle reflète en direct l'opacité du matériau
  et la taille du texte. C'est la **seule GlassSurface d'une fenêtre classique** ; sans
  échantillonnage de fond elle rend son mode dépoli, ce qui est exactement le rendu voulu
  ici. Elle ne tourne que pendant que l'onglet est affiché.
- Afficher le badge (défaut activé)
- Réinitialiser la position
- **Opacité du matériau** — **60** à 100 %, défaut **72 %** (règle 11.6). S'applique au
  badge et aux bulles ; à 100 % la surface devient dépolie et opaque.
- Taille du texte — Petite / Normale / Grande

> **Migration v1.4** (`settings.version` 1 → 2) : l'ancien défaut d'opacité (92 %) rendait
> le matériau quasi opaque, donc le verre invisible. Il est ramené à 72 % **uniquement**
> s'il vaut exactement l'ancien défaut — un réglage choisi par l'utilisateur est conservé.

> **Correction v1.6** : le curseur d'opacité descendait à **40 %** alors que le badge
> borne son matériau à **60 %** (`BadgeWindow.ApplyAppearanceSettings`). Le premier tiers
> de la course ne produisait donc aucun effet — un curseur mort. La borne basse de l'UI
> est alignée sur celle du rendu ; la persistance, elle, accepte toujours 0,40 (§10.1),
> une valeur plus basse déjà écrite reste lue sans erreur et s'affiche à 60 %.

> **Correction (audit des Paramètres du 31/07/2026, constat C-1).** La légende ci-dessus
> (« S'applique au badge et aux bulles ») et le doc-comment de `BadgeSettings.Opacity`
> promettaient le badge **et** les bulles depuis la v1.4 — mais seul `BadgeWindow` (et
> l'aperçu vivant) poussait la valeur vers son `GlassSurface`. Les bulles de notes
> (`NoteBubbleWindow`) et le HUD de puissance (`PowerHudWindow`) restaient au défaut 0,72
> de `GlassSurface.MaterialOpacity` : régler 100 % laissait les bulles translucides. La SPEC
> étant normative, **le code se corrige** : `badge.opacity` est poussé vers les bulles ET le
> HUD, avec le même clamp bas à 0,60 que le badge, à la création et à chaud (la racine de
> composition relaie le changement : la fenêtre ne connaît ni les bulles ni le HUD). Aucun
> nouveau réglage (§7.10.4). Annexe D 196.

**Groupe « Bulles de notes » (v1.3, §7.9.7)**

- Afficher une bulle quand aucun champ de saisie n'a le focus (défaut activé)
- Nombre maximum de bulles affichées — 1 à 12, défaut 5
- Fermer la bulle après insertion ou dépôt (défaut activé)

### 9.5 Onglet « Avancé »

- Préserver le presse-papiers (défaut activé)
- Dossier du modèle (lecture seule, en chasse fixe + bouton « Ouvrir »)
- Historique : nombre d'entrées (défaut 100, **pas-à-pas de 25**, 25 à 1000), bouton
  « Effacer » en style destructif
- **Modèle de reconnaissance** — nom, **poids sur le disque et date d'installation**
  (ajout v1.6, calculés sur un thread de travail : la fenêtre n'attend jamais un disque)
- **Retélécharger le modèle** — déclenche le téléchargeur de secours (§3.4)
- Ouvrir le dossier des journaux

### 9.6 Onglet « Vocabulaire »

> **Ajout v1.2 (23/07/2026)** — réponse pragmatique à la limite de code-switching du modèle (§3.1), tant que les hotwords sherpa-onnx restent inutilisables sur Parakeet v3 (issue k2-fsa/sherpa-onnx n°3267 : ~20 % d'hallucinations en `modified_beam_search`).

Dictionnaire personnel de remplacements, appliqué au **texte final uniquement** (jamais aux aperçus), juste avant l'historique et l'injection :

- Règles « mot entendu → mot voulu » (ex. « marge » → « merge »), mots ou expressions entiers, insensibles à la casse, majuscule initiale préservée
- Une seule règle par mot source ; ajout, remplacement et suppression immédiats
- Déterministe et sans coût mesurable ; le journal ne consigne que le **nombre** de remplacements
- Limite assumée : c'est du remplacement textuel — une règle « marge → merge » s'applique aussi au sens français de « marge ». L'utilisateur ne crée que les règles sans ambiguïté pour son propre usage.

> **Correction v1.3 (passe d'hygiène du 30/07/2026)** : « insensible à la casse » et
> « déterministe » se contredisaient. L'appariement employait `RegexOptions.IgnoreCase`
> **seul**, donc suivait la culture de la machine : sous une locale turque ou azérie,
> « I » correspond à « ı » (sans point) et non à « i » pointé, si bien qu'une règle
> « ix → … » ne voyait pas « Ix ». Le remplacement dépendait des paramètres régionaux —
> exactement ce que « déterministe » exclut. `RegexOptions.CultureInvariant` est ajouté :
> c'est le pendant, côté **appariement**, du CA1304 déjà traité côté casse de sortie.
> Aucun analyseur ne le signale — il n'existe pas de règle CA sur `Regex.IgnoreCase`.
> Voir Annexe D 156.

> **Refonte v1.6** — l'onglet suivait l'ordre d'implantation des lots plutôt que l'usage.
> Il présente désormais, de haut en bas : le **mode de post-traitement** (carte, sélecteur
> segmenté + interrupteur des hésitations), les **mots et noms propres** (termes techniques
> du fuzzy, en jetons cliquables), puis les **remplacements automatiques** (corrections
> exactes, en tableau « Dicté → Inséré »).
>
> Deux corrections d'usage, l'une et l'autre constatées sur les données réelles :
> - la liste de termes livrée par défaut compte une **soixantaine d'entrées** (seed du lot
>   16) ; déroulée en entier, elle repoussait le tableau des corrections deux écrans plus
>   bas. Elle est bornée à ~196 unités de haut et défile. La zone défilante imbriquée
>   **relaie la molette** à la page dès qu'elle atteint sa butée, sans quoi le défilement
>   paraît bloqué ;
> - la suppression se fait **au clic sur le jeton**, qui passe au rouge au survol. Les deux
>   listes précédentes exigeaient de sélectionner une ligne puis de viser un bouton
>   « Supprimer l'élément sélectionné » placé en dessous.

### 9.7 Vocabulaire de contrôles de la fenêtre (v1.6)

Repris d'une maquette de référence fournie par l'utilisateur, et appliqué aux cinq onglets
sans exception — c'est la cohérence qui fait la lisibilité, pas les contrôles pris un à un.
Tout vit dans `UI/Glass/Theme.xaml` ; aucun style n'est déclaré dans la fenêtre.

| Besoin | Contrôle | Pourquoi celui-là |
|---|---|---|
| Réglage booléen | **Interrupteur** (`Glass.Switch`) | L'état se lit à la **position** ET à la couleur, de loin, sans lire le libellé. Toute la ligne est cliquable et se surligne au survol (cible ≫ 32, règle 9.2). |
| Choix parmi 2-3 valeurs courtes | **Sélecteur segmenté** (`Glass.Segment`) | Les options sont visibles sans clic. Même grammaire que les onglets — rail creux, option active en relief — mais en rectangle arrondi : un onglet navigue, un segment choisit. |
| Choix parmi 3 phrases | Liste déroulante | Au-delà de trois mots, le segment ne tient plus sur une ligne (effets de verre, périphériques). |
| Nombre borné à petit pas | **Pas-à-pas** `− n +` | Plus rien à valider ni à re-borner : l'ancien champ de saisie acceptait « 0 » puis le remplaçait sous les doigts de l'utilisateur. |
| Valeur continue | Curseur, **valeur alignée à droite du libellé**, en chiffres tabulaires | Elle change en continu pendant le glissement ; des chiffres proportionnels feraient danser la ligne. La portion parcourue porte le dégradé violet → bleu de l'aura et du vumètre. |
| Élément d'une liste ouverte | **Jeton** (`Glass.Chip`) | Le survol le passe au rouge parce que le clic le supprime : le seul endroit où la couleur annonce l'action **avant** le clic. |
| Groupement | **Carte** (`Glass.Card`, rayon 16) | Couche contenu, jamais de matériau (règle 1.2). |
| Action destructrice | `Glass.Button.Danger` | Règle 7.6 : le libellé porte le sens, le rouge ne fait que le confirmer. |

**Barre d'état** (bas de fenêtre, 40 unités). Deux informations, et deux seulement : ce que
fait le moteur — pastille d'état + libellé, alimentés par `StateChanged` (§4.3) — et le
rappel permanent que **tout est traité localement**, promesse centrale du produit (§1.1)
qui mérite mieux qu'une ligne dans un « À propos ». À droite, « Modifications
enregistrées » apparaît 2,4 s puis s'efface : la fenêtre n'a **aucun bouton
« Enregistrer »** (§9 : application immédiate), donc quelque chose doit dire que c'est
écrit. Toute écriture **déclenchée depuis la fenêtre** passe par un point unique,
`SettingsWindow.Save()`, jamais `_settings.Save()` en direct.

> **Révision (audit Astra, 11/09/2026) — constat AST-10.** « Modifications enregistrées »
> était affiché **inconditionnellement** par `Save()`, que l'écriture ait réussi ou non.
> Désormais l'accusé n'apparaît que sur une **preuve** de persistance ; sinon la barre
> d'état porte un état « non enregistré » nommant la cause, et le réglage reste appliqué en
> mémoire sans qu'on promette qu'il survivra au redémarrage. Contrat complet au **§10.1**.

> **Correction (audit des Paramètres du 31/07/2026, constat C-3) — les écrivains hors de la
> fenêtre.** « Tout passe par `SettingsWindow.Save()` » souffre des exceptions **légitimes**,
> énumérées ici plutôt que tues : chacune écrit `settings.json` à un instant où la fenêtre
> peut ne pas exister, et ne joue donc pas son accusé.
> 1. **Le cran de puissance de l'IA** (`AiPowerController`, §7.16.7) : réglable à la molette
>    depuis une bulle ou le badge. Fenêtre ouverte, celle-ci s'abonne (`Saved`, `SaveFailed`)
>    et annonce le résultat sans réécrire.
> 2. **La position du badge au glisser** (`BadgeWindow`, §7.4) : écrite depuis le badge,
>    hors de tout écran de réglages. La **remise à zéro** de la position, elle, est
>    déclenchée DEPUIS la fenêtre et s'y annonce — ce n'est pas une exception.
> 3. **La persistance résiliente du périphérique** (`App` au démarrage,
>    `TranscriptionSession` au début d'une dictée, §5.1.3) : hors interface.
> 4. **Le parcours de premier lancement** (§17) : chaque écran écrit son propre réglage et
>    lit lui-même son `PersistResult` (§17.7) — il a sa surface, pas celle de cette fenêtre.
>
> La règle ne porte donc que sur les écritures **déclenchées depuis la fenêtre**. Annexe D 197.

**Ce qui n'a délibérément pas été repris de la maquette** : sa barre de titre dessinée en
HTML. Celle de Windows porte le backdrop DWM (§7.10.7), les gestes système (Snap Layouts,
double-clic, menu système) et l'accessibilité ; la redessiner coûterait ces trois choses
pour gagner 6 unités de hauteur.

**Champs de saisie** : texte indicatif à l'intérieur du champ (`DataTrigger` sur `Text`
vide) plutôt qu'en info-bulle — une info-bulle ne se lit qu'après avoir hésité.

### 9.8 Onglet « IA » (lot 17)

> **Révision (plan 33, 24/09/2026) — l'onglet devient celui du compte.** À partir du lot
> A3 : sans compte, l'onglet présente la modale « Activer l'IA » (§7.22.2) ; avec un
> compte, il montre la barre « Crédits », la date de renouvellement, le palier, « Gérer mon
> compte » (ouvre le site) et « Se déconnecter » (§7.22.3, §7.22.4), puis les réglages
> par fonction (correction, voix, tuteur) avec leurs consentements. Le sélecteur de
> prestataire, les préréglages, la clé, la base URL et les modèles saisis disparaissent
> (§7.18). L'onglet continue de s'ouvrir sur ce qui sort et vers qui : « Vox2AI et ses
> prestataires ».

Réglages de la retouche IA (§7.12). L'onglet **s'ouvre sur ce qui sort et vers qui**,
avant tout réglage : c'est le seul endroit de VoxLocal où quelque chose part sur le
> **Correction (plan 27, 28/08/2026) — l'onglet nomme d'abord le DESTINATAIRE.** « Ce qui
> sort et vers qui » : depuis le plan 27, le « vers qui » est un **choix** (§7.18). Un
> sélecteur ouvre donc l'onglet, avant la clé et avant tout autre réglage. Les contrôles
> suivants s'ajoutent aux tableaux de cette section :
>
> | Contrôle | Comportement |
> |---|---|
> | **Prestataire** | `ai.provider`, liste fermée **Claude (Anthropic)** / **Compatible OpenAI**, défaut **Claude**. Premier contrôle de l'onglet. Valeur absente ou inconnue dans `settings.json` ⇒ `anthropic` (§7.18.2) : le parc existant, qui ignore ce champ, est inchangé. Changer de prestataire ne redemande **aucun consentement** (§2.1.9 du plan) — il porte sur « du texte part sur le réseau », et le nom du destinataire est ici sous les yeux. |
> | **Préréglage** *(compatible)* | `ai.compat.preset` : OpenAI, Mistral, Groq, OpenRouter, Ollama local, **Personnalisé**. Remplit la base URL **et pré-remplit les deux modèles** quand le fournisseur en a de vérifiés (§7.18.4, révision du 28/08/2026) ; ni clé, ni réglage caché. |
> | **Base URL** *(compatible)* | `ai.compat.baseUrl`, **en lecture seule** tant que le préréglage n'est pas « Personnalisé » : sinon deux sources de vérité pour une même valeur, et un utilisateur qui édite une URL que le prochain `Sanitize` réécrira sous lui. |
> | **Avancé : modèles** *(compatible)* | Un panneau **replié** (bouton « Avancé »), ouvert d'office seulement quand le préréglage n'a pas de défaut (OpenRouter, Ollama, Personnalisé). `ai.compat.model`, champ texte **pré-rempli** par le préréglage (§7.18.6) ; sur OpenAI il est **commandé par l'échelle de puissance** (§7.16.2). Une saisie qui a la **forme d'une clé** (préfixe `sk-`, `gsk_` ou `AIza`, ou 32 caractères et plus sans séparateur) est **refusée** avec un message qui renvoie au champ « Clé API » — vécu à la recette du 28/08. Vide ⇒ le prestataire **n'est pas disponible**, et la légende le dit. |
> | **Modèle rapide** *(compatible, dans « Avancé »)* | `ai.compat.fastModel`, **pré-rempli** par le préréglage (OpenAI `gpt-5.6-luna`) : le modèle de la correction automatique (§7.15). Vide ⇒ repli sur **Modèle**. Même refus des saisies à forme de clé. |
> | **Clé API** | **Une clé par prestataire** (§10.4) : le champ, son masque, « Modifier » et « Effacer la clé » portent sur le prestataire **sélectionné**, jamais sur l'autre — passer de l'un à l'autre n'efface ni ne révèle rien. Sur le prestataire compatible elle est **facultative** (Ollama en local n'en a pas) et la légende le dit. |
> | **Tester la clé** | Route par la façade, donc **teste le prestataire sélectionné**, avec sa base URL et son modèle — pas Claude. C'est le seul moyen de distinguer une base URL fautive, un modèle inconnu (404) et une clé refusée (401) **avant** le premier usage réel. |
> | **Puissance de l'IA** | Visible sur Claude **et sur le préréglage OpenAI** du prestataire compatible (§7.16.2, révision du 28/08/2026), où elle commande `ai.compat.model` + `ai.compat.effort` ; sa légende décrit l'échelle du prestataire affiché. **Masquée** sur les autres préréglages : elle ne commanderait rien. |
>
> Le panneau des quatre réglages « compatible » n'apparaît **que** si ce prestataire est
> sélectionné : l'utilisateur par défaut, sur Claude, ne doit pas voir un champ « base URL »
> dont il n'a que faire. Tout passe par `SettingsWindow.Save()` (§9.7). Annexe D 163.

réseau au nom de l'utilisateur, il ne doit pas l'apprendre après coup.

| Contrôle | Comportement |
|---|---|
| **Activer la retouche IA** | `ai.enabled`, défaut **décoché**. **Cocher ouvre un dialogue de consentement** (§7.12.1) — accepter pose `ai.consentGiven` et enregistre ; un refus laisse la case décochée sans rien écrire ni journaliser (Annexe D 82). Décoché ⇒ le bouton IA n'apparaît dans aucune bulle. |
| **Clé API** | Chiffrée à l'enregistrement (§10.4). Une fois posée, le champ affiche un **masque** (`sk-ant-…7f2a`) en lecture seule : une clé enregistrée n'est jamais réaffichée en clair. « Modifier » vide le champ et rend la main. |
| **Tester la clé** | Appel minimal (`max_tokens = 16`). Seul moyen de distinguer une clé fausse d'un problème réseau **avant** le premier usage réel. Teste la clé saisie si l'utilisateur est en train d'en entrer une, sinon celle qui est enregistrée. |
| **Effacer la clé** | Supprime `credentials.dat`. |
| **Puissance de l'IA** | *Amendé au lot 22 (§7.16)* — pas-à-pas `− n +` de 1 à 5 avec indicateur, remplaçant la liste de modèles. Le cran fixe le **modèle ET l'effort** ; défaut **3/5** (Sonnet 5, effort moyen), qui est le comportement d'avant le lot. Réglable aussi **à la molette** en survolant une bulle ou le badge. Un modèle inconnu dans `settings.json` retombe sur le défaut (§10.1) — sinon chaque retouche échouerait sur un 404 incompréhensible. |
| **Abandonner la retouche au bout de** | *Ajouté à l'audit des Paramètres (encadré ci-dessous)* — pas-à-pas `− n +` réglant `ai.timeoutSeconds`, **par pas de 5 s**, borné **5..120** (défaut **30 s**), placé **sous la puissance de l'IA** et visible quel que soit le prestataire. Jumeau du délai de la correction automatique (§7.15.5) : au changement, `InvalidateClient()` est appelé ; le clic **en butée ne fait rien** (ni écriture, ni accusé, Annexe D 82). |

> **Pourquoi le pas-à-pas remplace la liste, et ne s'y ajoute pas** (§7.16.7). Garder les
> deux aurait déplacé la double source de vérité du modèle de données vers l'interface, et
> une matrice modèle × effort proposerait deux cases **impossibles** (`haiku + effort` =
> 400 systématique, Annexe D 113). Ce contrôle est aussi le **chemin accessible** : une
> bulle porte `WS_EX_NOACTIVATE` et ne prend jamais le focus (§7.9.3), donc un réglage qui
> n'existerait qu'à la molette serait inatteignable au clavier et pour un lecteur d'écran.
> La légende énonce que le cran vaut pour les trois usages — bouton ✨ IA, retouche de la
> sélection, test de la clé — et **pas** pour la correction automatique (§7.15).

> **Correction (audit des Paramètres du 31/07/2026, constat C-2) — le délai de la retouche
> était réglé, borné, consommé… et invisible.** `ai.timeoutSeconds` (défaut 30 s, borné
> 5..120 par `Sanitize`) est lu par les prestataires (§7.18), mais n'avait **aucun
> contrôle**, contrairement à son jumeau `ai.autoCorrectTimeoutSeconds` (§7.15.5). Modifié à
> la main, il n'était pris en compte qu'au redémarrage : le client Anthropic, construit une
> fois, fige son `Timeout` (`AiPower.ClientTimeoutSeconds`, le plus long des deux délais plus
> le plancher du cran). Le délai **devient réglable** (ligne ci-dessus), avec les deux
> exigences du §7.15.5 : `InvalidateClient()` au changement — sans quoi un client déjà
> construit garderait l'ancienne borne — et le **no-op en butée** : une valeur inchangée
> n'est pas une sauvegarde (Annexe D 82). Annexe D 198.

Il n'existe pas de style de verre pour `PasswordBox` (§7.10) ; le champ est donc un
`TextBox` ordinaire dont le contenu est masqué **par affichage**. Le résultat est
identique pour l'utilisateur et cohérent avec le reste de la fenêtre.

**Retouche de la sélection (lot 18, §7.13)** — dans le **même onglet**, sous les
réglages ci-dessus : c'est le même service, la même clé et la même facture ; un onglet
de plus laisserait croire à une seconde intégration.

| Contrôle | Comportement |
|---|---|
| **Retoucher la sélection au raccourci** | `selectionRewrite.enabled`, défaut **décoché**. Décoché ⇒ le raccourci n'est **pas enregistré** (§6.7) et la combinaison reste libre pour les autres applications. |
| **Raccourci** | `HotkeyRecorder` (§6.5), défaut `Ctrl + Alt + ²`. Testé par `RegisterHotKey` **avant** d'être enregistré ; en cas de conflit, l'ancien est restauré et le message le dit (§6.4). |
| **Longueur maximale** | `selectionRewrite.maxCharacters`, défaut **20 000**, borné 200..100 000. Au-delà, la retouche est refusée avec un message — jamais tronquée (§7.13.3). |

L'interrupteur reste actionnable quand la retouche IA est désactivée, mais la légende
dit alors qu'il faut activer la retouche IA et enregistrer une clé : masquer le réglage
laisserait l'utilisateur chercher une fonctionnalité annoncée qu'il ne trouve pas.

### 9.9 Onglet « Actions » (lot 19)

Réglages des actions (§7.14). **Septième onglet**, distinct de « IA » — et c'est le
seul endroit du lot où la séparation se justifie : la retouche de sélection partageait
service, clé et facture avec la retouche de bulle (§9.8), alors qu'une action met en jeu
des **comptes tiers**, un autre exécutable, une autre facture et des effets de bord
irréversibles.

> **Refonte D1′** — l'onglet ne gère plus ni serveurs, ni URL, ni jetons : rien de tout
> cela n'appartient à VoxLocal depuis la délégation (§7.14.1). Il **rend** ce que voit
> Claude Code et laisse choisir les droits, rien de plus.

| Contrôle | Comportement |
|---|---|
| **Activer les actions** | `actions.enabled`, défaut **décoché**. Grisé — avec la raison dans sa propre légende, jamais dans un panneau replié (Annexe D 81) — tant que Claude Code est introuvable, qu'aucun serveur n'est connecté, ou que les bulles sont désactivées (§7.9 : la confirmation n'a aucune autre surface possible, une fenêtre `WS_EX_NOACTIVATE` ne prend jamais le focus clavier). |
| **Claude Code** | État de la détection : le **chemin résolu** (`ClaudeCodeAgent.Executable`), dans l'info-bulle du libellé, ou l'invitation à l'installer. Aucun réglage — c'est un constat. La **version** n'y figure pas (correction ci-dessous). |
| **Connecteurs** | Le rendu **fidèle** de `claude mcp list` (§7.14.3) : nom, état, et pour un serveur inutilisable la manœuvre exacte à faire **dans Claude Code**. Bouton « Actualiser ». Aucun ajout, aucune suppression : ce registre n'est pas le nôtre. |
| **Outils** | Par serveur connecté, un sélecteur segmenté par outil : **Aucun** (défaut) / **Lecture** / **Écriture**. « Aucun » n'entre dans aucune allowlist ; « Lecture » entre dans l'appel 1 ; « Écriture » rend l'outil *proposable*, et il n'est réellement passé qu'à l'appel 2, seul, après le clic (§7.14.5). |

> **Révision (audit Astra, 11/09/2026) — constat AST-02, l'onglet.** Le cran **Écriture**
> ne rend plus rien proposable : l'écriture MCP est INDISPONIBLE (§7.14.5). Il reste
> **visible et grisé**, jamais masqué — un droit déjà accordé doit pouvoir être RETIRÉ, et
> le faire disparaître laisserait croire qu'il n'a jamais existé. Son infobulle porte
> l'explication produit. Un droit d'écriture **seul** ne rend plus la fonctionnalité
> disponible (`ActionService.HasUsableTools`, §7.14.1) : sans lecture, le bouton « Agir »
> ne pourrait rien produire. Le droit conserve **un** effet, interne : le nom de l'outil
> reste refusé NOMMÉMENT pendant la découverte (§7.14.4, règle 2 bis).

La barre d'état de la fenêtre (§9.7) reste vraie : « tout est traité localement »
concerne la **transcription**. L'onglet, lui, s'ouvre sur les quatre points du §7.14.2 —
ce qui sort, ce qui est exécuté au nom de l'utilisateur, la rétention, et le fait qu'un
processus tiers est lancé sur la machine.

> **Correction (audit des Paramètres du 31/07/2026, constats C-4 et C-7b).** La ligne
> « Claude Code » promettait « chemin résolu **et version** ». Le chemin existait
> (`ClaudeCodeAgent.Executable`) sans être montré ; la version n'était collectée nulle part,
> et l'obtenir coûterait un processus `claude --version` **à chaque ouverture** pour une
> information décorative. La version est **retirée de l'exigence** ; le chemin résolu est
> porté par l'info-bulle du libellé. Au passage, une **panne** de `claude mcp list` (délai,
> plantage du CLI) ne se lit plus comme une absence : « Actualiser » dit alors qu'il est
> impossible d'interroger Claude Code et renvoie au journal, distinctement de « aucun
> connecteur n'est configuré ». Annexe D 199.

> **Réglages « fichier seulement » (décision D4 du même audit).** Trois réglages des actions
> n'ont **aucun** contrôle, et c'est délibéré : `actions.timeoutSeconds` (défaut **240 s**,
> borné 20..600, Annexe D 99), `actions.model` (défaut **`sonnet`**) et `actions.effort`
> (défaut **`low`**, Annexe D 102) sont des réglages d'expert mesurés, que les exposer
> inviterait à défaire. `Sanitize` les borne à une liste close (`settings.json` est éditable,
> §7.14.8) : `model` admet `sonnet | opus | fable | haiku`, `effort` admet
> `low | medium | high | xhigh | max`. **`fable`** y est donc accepté sans qu'aucune UI ne
> le propose — l'assainissement protège la ligne de commande, il ne calque pas le catalogue
> de l'interface.

---

## 10. Persistance

### 10.1 Fichier de paramètres

`%APPDATA%\VoxLocal\settings.json`

```json
{
  "version": 2,
  "hotkey": { "modifiers": 2, "virtualKey": 222, "display": "Ctrl + ²" },
  "audio": {
    "deviceId": null,
    "deviceName": null,
    "silenceDurationMs": 400
  },
  "transcription": {
    "partialIntervalMs": 400,
    "finalThreads": 4,
    "showPartialText": true,
    "lowMemoryMode": false,
    "autoStopEnabled": true,
    "autoStopSilenceMs": 2000,
    "continuousEnabled": false,
    "continuousHotkey": { "modifiers": 2, "virtualKey": 50, "display": "Ctrl + é" }
  },
  "badge": {
    "enabled": true,
    "left": 760.0,
    "top": 880.0,
    "opacity": 0.72,
    "textSize": "Normal"
  },
  "bubble": {
    "enabled": true,
    "maxVisible": 5,
    "closeAfterUse": true
  },
  "appearance": { "glassEffects": "Auto", "aura": true, "theme": "Auto", "language": "fr" },
  "ai": { "enabled": false, "model": "claude-sonnet-5", "effort": "medium", "consentGiven": false, "timeoutSeconds": 30 },
  "selectionRewrite": {
    "enabled": false,
    "hotkey": { "modifiers": 3, "virtualKey": 222, "display": "Ctrl + Alt + ²" },
    "maxCharacters": 20000
  },
  "behavior": { "startWithWindows": false, "preserveClipboard": true, "soundFeedback": true },
  "history": { "maxEntries": 100 },
  "favorites": { "paletteEnabled": true },
  "vocabulary": { "rules": [ { "from": "marge", "to": "merge" } ] },
  "onboarding": { "completed": false, "step": 0 }
}
```

**Écriture atomique** : écrire dans un fichier temporaire puis `File.Replace`. Cas particulier de la première écriture : `File.Replace` exige que la destination existe déjà — si `settings.json` n'existe pas encore, utiliser `File.Move`. Un fichier corrompu ne doit **jamais** empêcher le démarrage — en cas d'échec de désérialisation, repartir des valeurs par défaut et renommer le fichier fautif en `.bak`.

Le champ `version` permet la migration des schémas futurs.

> **Révision (audit Astra, 11/09/2026) — constat AST-10 : une écriture qui échoue doit se
> VOIR.** `SaveLocked` attrapait l'exception et rendait `void` ; `SettingsWindow.Save()`
> appelait `AnnounceSaved()` juste après, sans rien demander (§9.7). Disque plein, fichier
> tenu par un antivirus, profil en lecture seule : l'utilisateur lit « enregistré » et son
> réglage a disparu au redémarrage suivant. Le même patron valait pour `HistoryService` — y
> compris `Clear`, qui vide la mémoire puis écrit sans regarder le résultat : une
> suppression d'historique annoncée, et un historique intact au prochain démarrage — et
> pour `FavoritesService`.

**Contrat — un résultat de persistance explicite.**

1. Toute écriture rend un **résultat** : réussi, ou échoué avec une **cause contrôlée**
   (destination inaccessible, disque plein, accès refusé, sérialisation). Jamais un `void`,
   jamais une exception système brute remontée à l'UI : la cause est une valeur du domaine,
   pas un message d'exception affiché tel quel (§13).
2. **`Clear` persiste avant de publier.** Une suppression écrit d'abord le candidat vide ; si
   l'écriture échoue, l'état mémoire précédent est **restauré** et rien n'est annoncé
   supprimé. Pas de faux accusé de suppression.
3. **`Add` d'historique a la politique INVERSE, et c'est délibéré.** Si le disque échoue, le
   texte **reste en mémoire**, sa remise à l'utilisateur se poursuit (injection, bulle,
   presse-papiers) et la non-persistance est signalée. On ne jette jamais une dictée :
   `HistoryService` est le filet, et il écrit **avant** l'injection (§7.9.1). Une suppression
   qu'on n'a pas pu écrire s'annule ; une dictée qu'on n'a pas pu écrire se rend quand même.
4. **La propagation fait partie du contrat**, elle n'en est pas la suite facultative :
   `SettingsWindow.Save()` n'annonce plus rien sans preuve et expose un état « non
   enregistré » (§9.7) ; la sauvegarde différée du cran de puissance (`AiPowerController`,
   §7.16.7) n'émet **aucun** événement de succès sur échec ; `FavoritesService` reflète la
   persistance réelle dans le résultat d'épinglage et de suppression (§7.17.2). Un `TrySave`
   disponible mais non employé partout laisse le défaut entier.
5. **Ce qui ne change pas** : l'écriture atomique (temporaire puis `File.Replace`, `File.Move`
   à la première écriture), le verrou unique d'écrivain, le repli `.bak` sur fichier
   corrompu. **Ne pas** ajouter `FileShare.ReadWrite` pour masquer une concurrence
   d'écrivains — même leçon qu'au §10.3 pour le journal, où un refus d'ouverture est un
   *signal*. **Ne pas** ajouter de réessai automatique agressif : un réessai différé
   écraserait un changement plus récent. Si réessai un jour, instantané versionné et durée
   bornée.
6. **Pour les tests** : `HistoryService` reçoit un stockage **injectable** et un répertoire
   optionnel, comme `SettingsService` en a déjà un. Le vrai historique de l'utilisateur n'est
   jamais touché pour éprouver une erreur d'écriture (§13).

> **Révision (audit Astra, 11/09/2026) — constat AST-14 : un `null` dans un JSON VALIDE ne
> doit pas tout remettre à zéro.** `Load` désérialise puis appelle `Sanitize`, qui accède
> directement à `s.Audio`, `s.Ai`, `s.Ai.Compat`… Les propriétés de `Models/Settings.cs` sont
> initialisées et non-nullables **à la compilation**, ce qui n'empêche pas
> `System.Text.Json` d'y écrire `null` quand le fichier le porte. Un `"audio": null` — édition
> à la main, outil tiers, fichier réparé — fait donc jeter `Sanitize` ; le `catch` global
> l'assimile à un **fichier corrompu**, sauvegarde en `.bak` et repart de
> `Settings.CreateDefault()`. Tous les autres réglages de l'utilisateur sont perdus alors
> qu'un seul nœud manquait, et l'accusé de suppression du §10.1 ci-dessus n'a rien à voir
> là-dedans : celui-ci se produit **au démarrage**, en silence.

**Contrat — réparation nœud par nœud.**

1. `Sanitize` **normalise chaque nœud avant** d'appliquer la moindre borne : `Audio`,
   `Transcription`, `Ai`, `Ai.Compat`, `SelectionRewrite` et son `Hotkey`, `Actions` et ses
   `Servers`, `Vocabulary` et ses `Rules`, `TechnicalTerms`, `Badge`, `Bubble`, `Behavior`,
   `History`, `Favorites`, `Appearance`.
2. Chaque défaut vient de **sa** fabrique, pas d'un `new()` indistinct : un raccourci a des
   valeurs précises (§4.2, §7.19.2), un nombre de fils dépend de la machine (§5.7). Un nœud
   réparé avec les mauvaises valeurs est un défaut plus discret que l'exception qu'il
   remplace.
3. Une **collection** perd ses éléments nuls et ses chaînes invalides, **jamais** ses entrées
   valides. Les droits `Actions` d'un serveur réparé sont les **plus restrictifs**, jamais
   les plus permissifs (§7.14.4).
4. **Une réparation n'invente jamais un consentement** ni n'arme une fonction qui parle au
   réseau : consentement IA (§7.12), consentement image (§7.13.9), correction automatique
   (§7.15), voix (§7.20), vérification des mises à jour (§12.5) restent à leur défaut
   **désactivé**. Réparer, ce n'est pas armer.
5. `Settings.CreateDefault()` injecte un **vocabulaire de démonstration** réservé aux
   installations neuves (§9.6) : il n'est **jamais** réintroduit dans le fichier d'un
   utilisateur existant dont on répare un nœud.
6. **Deux causes distinctes, deux traitements.** Un JSON syntaxiquement **corrompu** garde le
   repli documenté plus haut : `.bak` récupérable puis valeurs par défaut. Un JSON **valide**
   dont un nœud est nul ou absent est **réparé sur place**, sans `.bak` et sans perte. Les
   migrations explicites déjà présentes dans `Sanitize` sont conservées, sans élargir leur
   champ.
7. `Sanitize` est **idempotente** : deux appels donnent le même résultat, et un réglage
   voisin non-défaut survit à toutes les réparations.

> **Ajout (plan 31, 13/09/2026) — le nœud `onboarding`, et `appearance.language`.** Le
> parcours de premier lancement (§17) a besoin de retenir deux choses, et deux seulement :

```json
  "appearance": { "glassEffects": "Auto", "aura": true, "theme": "Auto", "language": "fr" },
  "onboarding": { "completed": false, "step": 0 }
```

**Contrat.**

1. **`completed`** dit si le parcours est terminé — par l'écran ⑦ ou par « Passer » (§17.6).
   Il n'est **jamais** écrit sans un `PersistResult` réussi (§9.7) : une écriture ratée ne
   s'annonce pas « c'est prêt », sinon le parcours se rejouerait à chaque démarrage sur un
   disque plein — panne invisible sur toute machine saine (même patron qu'AST-10,
   Annexe D 181).
2. **`step`** est l'écran atteint, écrit à chaque changement d'écran : tuer l'application au
   troisième écran ne renvoie pas au premier (§17.7). Une valeur **hors bornes** est bornée,
   jamais une exception — **en dessous de 0 comme au-dessus de 6, elle ramène au PREMIER
   écran** (§17.10 point 14, révision du 14/09/2026) : au-delà de la borne haute, la valeur
   ne veut pas dire « presque la fin », elle veut dire « écrite par une version que
   celle-ci ne sait pas lire », et la saturer à 6 ferait sauter tout le parcours en
   silence. Cette précision lève la contradiction avec le §17.3.
3. **`appearance.language`** vaut `"fr"` ou `"en"` (§18.4). Défaut : la culture de Windows si
   c'est `fr`, sinon `en`. Une valeur inconnue est ramenée au défaut par la fabrique du nœud.
4. **Réparer n'est pas armer, et ici cela se lit à l'envers.** Un nœud `onboarding` **nul ou
   absent** dans un JSON par ailleurs valide appartient forcément à une installation
   **existante** — le parcours n'existait pas quand ce fichier a été écrit. Sa fabrique de
   réparation rend donc `completed = true` : considérer le parcours comme **terminé**. La
   règle générale du point 4 d'AST-14 (« une réparation n'invente jamais un consentement ni
   n'arme une fonction ») est respectée, pas contredite — armer, ici, ce serait **rejouer**
   l'installation à tout le parc au premier redémarrage après la mise à jour. Une
   installation neuve, elle, part de `Settings.CreateDefault()`, où `completed` vaut `false`.
5. Comme tous les autres, ce nœud est normalisé **nœud par nœud** par `Sanitize`, par sa
   propre fabrique, jamais par une remise à zéro globale (points 1, 2 et 6 d'AST-14), et
   `Sanitize` reste **idempotente**.

### 10.2 Historique

`%APPDATA%\VoxLocal\history.json` — N dernières transcriptions avec horodatage, texte et durée. Accessible via le menu de l'icône (« Historique récent » → 10 dernières, clic pour recopier).

**L'audio n'est jamais écrit sur disque.** Il reste exclusivement en mémoire et est libéré à la fin de chaque session. Engagement de confidentialité sans exception.

**`%APPDATA%\VoxLocal\favorites.json`** (§7.17.2) est un fichier **distinct**, et
délibérément : l'historique tourne et s'efface d'un bouton, un message épinglé doit
survivre aux deux. Mêmes règles d'écriture atomique et de repli sur fichier corrompu,
même engagement — du texte, jamais d'audio.

> **Révision (audit Astra, 11/09/2026) — constat AST-10, la propagation aux favoris.** Les
> deux gestes des favoris n'ont **pas** la même politique devant un disque qui refuse
> d'écrire, et la répartition est celle du §10.1 contrats 2 et 3 :
>
> - **Épingler** suit l'`Add` d'historique. La carte reste dans la palette de la session —
>   on ne jette pas un geste de l'utilisateur parce qu'un fichier n'a pas pu s'écrire —
>   mais l'issue le dit (`PinnedNotSaved`), et la pastille de retour annonce « épinglé pour
>   cette session », jamais un épinglage durable.
> - **Retirer** suit le `Clear` : la liste sans la carte est **écrite d'abord**, publiée en
>   mémoire ensuite. Écriture ratée ⇒ rien ne bouge, rien n'est annoncé retiré (`NotRemoved`)
>   — sans quoi la carte réapparaîtrait au démarrage suivant après un accusé de suppression.
>
> Le compteur d'usage (`MarkUsed`) et le rangement (`Move`) ne se disent pas à
> l'utilisateur : ils ne coûtent, non écrits, qu'un classement démodé. Leur résultat est
> tout de même retenu (`LastSave`), qui porte la cause affichée par les deux surfaces
> d'épinglage. Le service reçoit un **stockage injectable** comme `SettingsService` et
> `HistoryService` : les favoris RÉELS ne sont jamais touchés pour éprouver une panne.

### 10.3 Journalisation

`%LOCALAPPDATA%\VoxLocal\logs\voxlocal-{yyyy-MM-dd}.log`

- Rotation : suppression des fichiers de plus de 7 jours au démarrage (motif `voxlocal-*.log`)
- **Aucune donnée transcrite dans les journaux** — uniquement les transitions d'état, les erreurs et les métriques de durée
- Écriture asynchrone, non bloquante

> **Correction du 28/07/2026 (Annexe D 135) — un second processus journalisait dans le
> vide.** Le fichier du jour était ouvert en `append` avec le partage par défaut, qui
> **refuse un second écrivain**. Or le §2.5 autorise explicitement `--transcribe` et les
> deux auto-tests à tourner pendant que l'application est ouverte : leur `StreamWriter`
> levait donc une `IOException`, attrapée **hors** de la boucle d'écriture — le thread
> sortait, et le processus restait muet pour le restant de sa vie. Mesuré : le même
> `--transcribe` écrit toutes ses lignes application arrêtée, et **zéro** application
> lancée. Les outils qui ont le plus besoin d'un journal — les harnais d'auto-test, dont
> celui du lot 20 qui a découvert que le lot ne fonctionnait pas (Annexe D 113) —
> tournaient précisément à l'aveugle.
>
> Deux corrections, et une non-correction :
>
> 1. **Un fichier par écrivain, pas un partage élargi.** `FileShare.ReadWrite` aurait
>    laissé entrer le second écrivain, pour un résultat pire : deux `FileStream` en
>    `Append` tiennent chacun leur propre position et s'**écrasent** l'un l'autre (le
>    mode `Append` de .NET se positionne à l'ouverture, il ne réclame pas la sémantique
>    atomique `FILE_APPEND_DATA` du système). Le refus est donc **conservé**, et c'est
>    lui qui sert de signal : un processus qui ne peut pas ouvrir `voxlocal-{date}.log`
>    bascule sur `voxlocal-{date}-pid{n}.log`, dans le même dossier, couvert par la même
>    rotation. L'ordre des candidats est une **fonction pure**, `Logger.CandidatePaths`.
> 2. **Une ouverture ratée ne tue plus le journal.** L'ouverture est réessayée à chaque
>    ligne et l'écriture est gardée séparément : une ligne peut être perdue, jamais le
>    journal entier. C'est le même parti que la file bornée — dégrader, pas mourir.
> 3. **Le pont `--mcp-stdio` reste sans journal**, délibérément (§2.5) : stderr est le
>    canal que le client MCP capture, et un fichier par session de Claude Code n'aurait
>    pas de lecteur.

> **Correction v1.7 (audit du 29/07/2026, C7) — journaliser après `Dispose` ne doit
> jamais faire échouer une fin de session.** À « Quitter » pendant une dictée,
> `FinalizeSession` tourne sur un fil de pool et peut journaliser **après** qu'`ExitApplication`
> a disposé le journal : `BlockingCollection.TryAdd` **lève** après `CompleteAdding`
> (comportement .NET documenté), le `catch` de `FinalizeSession` rappelle alors `_log.Error`,
> qui relève à son tour — `SessionEnded` n'est jamais émis, le buffer audio n'est pas effacé
> par le chemin nominal, et rien n'apparaît nulle part. `Logger.Enqueue` teste donc
> `IsAddingCompleted` et abandonne silencieusement, un `try/catch` couvrant la course
> résiduelle : une ligne peut être perdue à la fermeture, **jamais** la fin de session.
> C'est le même parti que la file bornée et l'ouverture ratée (points 1 et 2 ci-dessus) —
> le principe « dégrader, pas mourir » vaut **aussi à la fermeture**. Voir Annexe D 144.

> **Lot 17** : la retouche IA (§7.12) journalise le modèle, les longueurs, la durée, les
> tokens et le code d'erreur. **Jamais** le texte, **jamais** l'instruction dictée,
> **jamais** la clé API — y compris dans les messages d'exception, qui ne sont donc
> jamais relayés bruts vers l'utilisateur ni vers le journal.
>
> **Lot 20** : la correction automatique (§7.15) journalise une ligne par dictée corrigée
> — `Correction IA : 142 → 138 caractères en 1 240 ms (Ok, modèle …, N termes, tokens)`.
> Longueurs, durée, statut, modèle, nombre de termes. **Jamais le texte, ni avant ni
> après**, et **jamais le prompt assemblé** : il porte les termes du vocabulaire de
> l'utilisateur, qui sont déjà du contenu personnel.

> **Correction v1.7 (audit du 29/07/2026, S2) — la promesse « jamais brut » devient
> structurelle.** La règle des lots 17 et 20 ci-dessus (« jamais le texte… y compris dans
> les messages d'exception ») n'était tenue par **aucun code** : elle reposait sur la seule
> nature des exceptions qui atteignent aujourd'hui `Logger.Error`, lequel concaténait sans
> filtre `{message} — {Type}: {ex.Message}` **et la pile** pour n'importe quelle exception.
> Or plusieurs attrape-tout s'exécutent alors que le texte ou l'instruction de l'utilisateur
> est en vol — la branche `default` de `Classify` (`AiRewriteService`),
> `TranscriptionSession`, les trois gestionnaires globaux d'`App`, les toasts de
> `NoteBubbleWindow` — et ni le SDK Anthropic ni `System.Text.Json` n'évoluent sous notre
> contrôle : un `JsonException` sur `history.json` peut citer un fragment de transcription.
> `Logger.Error` n'inclut donc désormais `ex.Message` que pour une **liste close de familles
> sûres** — `IOException`, `UnauthorizedAccessException`, `COMException`, `Win32Exception`
> (matériel, système, réseau : aucun contenu personnel) ; pour **tout le reste**,
> `ex.GetType().Name` **et la pile**, jamais le message. Le motif existe déjà dans le dépôt :
> `CredentialStore` ne journalise que le type, exprès. La pile est **conservée** — principal
> outil de diagnostic, elle ne porte pas de contenu. La promesse tient alors *par
> construction* et non plus par la forme des exceptions à venir. Voir Annexe D 146.

> **Correction v1.8 (passe d'hygiène du 30/07/2026)** : « par construction » ne valait
> en réalité que pour `Logger.Error`. `Warn` n'avait **pas** de surcharge acceptant une
> exception — une quinzaine de sites écrivaient donc `Warn($"… {ex.Message}")`, où le
> message est baigné dans la chaîne **avant** d'atteindre le logger, donc hors de portée
> du filtre. Le point de décision est extrait en `Logger.SafeDetail(ex)` (fonction pure,
> testée), `FormatError` s'appuie dessus, et une surcharge `Warn(message, ex)` la
> partage ; tous les sites préformatés du journal y passent, ainsi que le pont MCP —
> qui écrit sur `stderr`, sans logger, et réinventait son propre formatage. Différence
> assumée avec `Error` : **pas de pile** sur un avertissement, qui n'est pas un plantage
> et se répète (un son introuvable, à chaque lecture). Voir Annexe D 156.

### 10.4 Clé API Claude (lot 17)

> **Révision (plan 33, 24/09/2026).** Au lot A3, `credentials.dat` et
> `credentials-{id}.dat` sont **effacés** par la migration (§7.22.6) et plus jamais lus. Le
> seul secret que l'application garde est le **jeton d'appareil** Vox2AI, dans
> `vox2ai-session.dat`, avec le même chiffrement DPAPI et la même écriture atomique que
> ci-dessous (§7.22.3).

`%APPDATA%\VoxLocal\credentials.dat` — clé API Anthropic chiffrée par **DPAPI**
(`ProtectedData`, portée `CurrentUser`), stockée en Base64. Écriture atomique, même
schéma que §10.1 (`File.Replace`, `File.Move` à la première écriture).

**Fichier séparé de `settings.json`, délibérément.** `settings.json` est en clair et
doit le rester : on demande régulièrement à l'utilisateur de le lire ou de l'envoyer
pour diagnostic. Une clé facturée sur son compte n'a rien à faire dans un fichier
destiné à être partagé.

**Portée `CurrentUser`** : la clé ne se déchiffre que sous le compte Windows qui l'a
saisie, sur cette machine. Copier `credentials.dat` ailleurs ne donne rien. C'est le
comportement voulu, mais il doit être **dit dans l'interface** (§9.8) — sinon la
première restauration de sauvegarde passe pour une panne.

Une entropie supplémentaire (`VoxLocal.ClaudeApiKey.v1`) lie le blob à l'application.
Ce n'est pas un secret — elle est dans le binaire — mais une barrière contre le
déchiffrement accidentel par un autre programme du même compte, pas contre un
attaquant qui a déjà la session.

**Un déchiffrement qui échoue équivaut à « pas de clé »** : profil Windows différent,
fichier restauré d'une autre machine, corruption. L'application repart proprement et
l'onglet IA invite à ressaisir la clé, plutôt que de jeter une exception au démarrage.

> **Correction (plan 27, 28/08/2026) — une clé par prestataire, sans migration.** Le
> magasin était mono-clé : un fichier, une entropie, un fournisseur. Le §7.18 en ouvre
> plusieurs. `CredentialStore` prend désormais un **identifiant de prestataire** :
>
> - `anthropic` — et tout appel qui n'en nomme aucun — continue de lire et d'écrire
>   `credentials.dat`, entropie `VoxLocal.ClaudeApiKey.v1` : rien ne bouge pour le parc
>   existant, et c'est la condition de la non-régression du §7.18 ;
> - tout autre identifiant, borné à `[a-z0-9-]{1,32}`, va dans `credentials-{id}.dat`,
>   entropie `VoxLocal.{id}.ApiKey.v1`. L'entropie est versée par prestataire pour la
>   même raison qu'elle l'est par application : un blob ne se déchiffre pas par erreur
>   dans le mauvais contexte.
>
> **Aucune migration, aucun renommage de fichier.** Un retour à une version antérieure de
> VoxLocal doit retrouver sa clé Anthropic exactement là où il l'a laissée ; déplacer
> `credentials.dat` la lui prendrait sans qu'il puisse le savoir. Tout le reste du §10.4
> vaut inchangé pour chaque fichier : DPAPI `CurrentUser`, écriture atomique, un
> déchiffrement raté équivaut à « pas de clé », jamais de clé dans `settings.json` ni au
> journal (§13). Annexe D 162.

### 10.5 Aucun secret tiers côté VoxLocal (lot 19)

> **Révision (plan 33, 24/09/2026).** Le principe se renforce : après le lot A3,
> l'application ne détient **plus aucune clé de prestataire d'IA** non plus. Les clés
> vivent sur le serveur Vox2AI ; l'application ne garde que son jeton d'appareil (§7.22.3),
> révocable depuis la page du compte.

**VoxLocal ne détient aucun identifiant de service tiers.** C'est la conséquence la plus
nette de la décision D1′ (§7.14.1) : les autorisations des connecteurs MCP tiers vivent
dans le magasin d'identifiants de Claude Code, qui les a obtenues par OAuth et les
rafraîchit lui-même. Nous ne les lisons pas, ne les copions pas, ne les stockons pas.

L'étape 1 du lot avait livré un `mcp-credentials.dat` (jumeau DPAPI de `credentials.dat`,
entropie `VoxLocal.McpTokens.v1`, JSON `{ serveur: jeton }`). Il est **supprimé avec son
code** — il n'a jamais été peuplé sur une machine utilisateur, aucune migration n'est due,
et un fichier résiduel d'une version de développement est simplement ignoré.

Reste donc un seul secret local : `credentials.dat`, la clé API du §10.4, qui sert la
retouche IA (§7.12, §7.13) et **pas** les actions. Corollaire à ne pas perdre de vue :
retirer la clé API n'éteint pas les actions, et les actions ne consomment pas la facture
de l'API.

---

## 11. Icône de zone de notification

### 11.1 États de l'icône

Grise au repos, bleue pendant le chargement, ambre à l'écoute, rouge pendant la parole, bleue pendant le traitement, rouge sombre en erreur.

> **Précision v1.2** : aucun fichier `.ico` n'est livré dans le dépôt. Les icônes d'état sont **générées à l'exécution** — pastille circulaire dessinée via **`System.Drawing`** (fourni transitivement par `H.NotifyIcon.Wpf`) et affectée à la propriété `Icon` du `TaskbarIcon`. **Ne pas passer par `IconSource`** : le convertisseur de H.NotifyIcon 2.1.3 n'accepte que des images adossées à une URI et rejette `RenderTargetBitmap` avec une `NotImplementedException` (constaté à l'implémentation). L'exécutable conserve l'icône par défaut en v1 ; un `.ico` dédié pourra être ajouté plus tard sans impact sur le code.

### 11.2 Menu contextuel

```
VoxLocal
─────────────────────
Démarrer la dictée        Ctrl + ²
─────────────────────
Historique récent         ▸
Paramètres…
─────────────────────
À propos
Quitter
```

Double-clic sur l'icône = déclencher une dictée.

### 11.3 Icône de l'application

L'exécutable porte l'icône de marque **Vox2AI** (`Assets/Vox2AI.ico`, conteneur ICO 16, 24, 32, 48, 64, 128 et 256 px, 32 bits avec transparence), déclarée par `ApplicationIcon` dans le csproj : explorateur, barre des tâches, raccourcis, entrée « Programmes et fonctionnalités », et fenêtres WPF qui ne fixent pas d'`Icon` propre. Le même fichier est l'icône du Setup Inno (`SetupIconFile`) et du `Setup.exe` Velopack (`vpk pack --icon`). Il provient du pack de marque du 23/09/2026, copié tel quel (empreinte SHA-256 identique à celle du pack) : ne pas le régénérer ni le retoucher dans le dépôt.

Les **icônes d'état** de la zone de notification ne changent pas : elles restent les pastilles générées à l'exécution du §11.1, parce que la couleur de l'état y porte l'information.

### 11.4 Nom de marque et identité technique

Le nom présenté à l'utilisateur est **Vox2AI** partout : infobulle et menu de la zone de
notification, titres de fenêtres, dialogues, premier lancement, textes d'aide, notifications,
raccourcis et nom affiché par l'installeur. Le français et l'anglais emploient la même casse
`Vox2AI` ; c'est un nom propre, jamais traduit.

Les identifiants techniques déjà distribués restent **VoxLocal** pour préserver les mises à
jour et les données existantes : assembly et `VoxLocal.exe`, espace de noms, `packId`
Velopack, dossier `%LOCALAPPDATA%\VoxLocal`, dossier `%APPDATA%\VoxLocal`, mutex, clés de
registre et noms des paquets du flux. Les renommer créerait une seconde application, un
second profil et romprait le chemin 1.4.1 ⇒ version suivante. `packTitle`, lui, vaut
**Vox2AI** : il est purement visible et ne porte pas l'identité du paquet.

---

## 12. Installeur

> **Section entièrement nouvelle en v1.1.**

### 12.1 Choix : Inno Setup, installeur léger (modèle téléchargé)

**Inno Setup 6.x** (gratuit, licence propre à l'usage commercial et personnel). Le modèle **n'est plus inclus** dans le setup : il est téléchargé au premier lancement (§3.2). Le setup ne contient que l'exécutable (~77 Mo).

> **Changement v1.2 (commercialisation).** Le choix initial « modèle embarqué » (fiabilité, aucun état intermédiaire) est abandonné au profit d'un installeur léger, prérequis de l'auto-update. **Migration planifiée** : Inno Setup sera à terme remplacé par **Velopack** pour les mises à jour silencieuses (`docs/PLAN-AUTOUPDATE.md`, Phase 2). Tant que Velopack n'est pas en place, Inno Setup reste l'installeur.

### 12.2 Script

```pascal
[Setup]
AppName=Vox2AI
AppVersion=1.0.0
AppPublisher=Vox2AI
DefaultDirName={autopf}\VoxLocal  ; identité technique conservée (§11.4)
DefaultGroupName=Vox2AI
UninstallDisplayIcon={app}\VoxLocal.exe
OutputBaseFilename=VoxLocal-Setup-1.0.0
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DisableProgramGroupPage=yes
WizardStyle=modern

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Files]
Source: "..\bin\Release\net8.0-windows\win-x64\publish\VoxLocal.exe"; \
  DestDir: "{app}"; Flags: ignoreversion

; Le modèle n'est plus embarqué : téléchargé au premier lancement (§3.2, §3.4).

[Icons]
Name: "{group}\VoxLocal"; Filename: "{app}\VoxLocal.exe"
Name: "{group}\Désinstaller VoxLocal"; Filename: "{uninstallexe}"
Name: "{autodesktop}\VoxLocal"; Filename: "{app}\VoxLocal.exe"; \
  Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; \
  Flags: unchecked
Name: "startup"; Description: "Lancer VoxLocal au démarrage de Windows"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
  ValueType: string; ValueName: "VoxLocal"; \
  ValueData: """{app}\VoxLocal.exe"""; \
  Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\VoxLocal.exe"; \
  Description: "Lancer VoxLocal"; \
  Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\VoxLocal"
```

### 12.3 Vérification du Visual C++ Redistributable

ONNX Runtime nécessite VC++ 2015-2022 x64. Vérification en `[Code]` :

```pascal
function VCRedistInstalled: Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(HKLM,
    'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64',
    'Version', Version);
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if not VCRedistInstalled then
    if MsgBox('Le composant Microsoft Visual C++ Redistributable est requis '
            + 'et ne semble pas installé.' + #13#10#13#10
            + 'Voulez-vous ouvrir la page de téléchargement ?',
            mbConfirmation, MB_YESNO) = IDYES then
    begin
      ShellExec('open',
        'https://aka.ms/vs/17/release/vc_redist.x64.exe',
        '', '', SW_SHOW, ewNoWait, ErrorCode);
      Result := False;
    end;
end;
```

### 12.4 Points de vigilance

- **`PrivilegesRequired=lowest`** — l'installation se fait par utilisateur, sans UAC. Cohérent avec `asInvoker` (§2.3) et avec le stockage du modèle dans `%LOCALAPPDATA%`.
- **Désinstallation** — `[UninstallDelete]` supprime le modèle et les données. Proposer une confirmation avant, le modèle représentant 650 Mo à retélécharger.
- **Compilation** — l'installeur ne contenant plus le modèle (~77 Mo d'exécutable seul), la compression `lzma2/max` est désormais rapide.
- **Mise à jour** — réinstaller le setup léger par-dessus met à jour l'exécutable ; le modèle déjà téléchargé dans `%LOCALAPPDATA%` est conservé. L'auto-update silencieux (Velopack) est décrit au §12.5.

### 12.5 Mises à jour automatiques (Velopack) — Phase 2

> **⚠️ Correction v1.7 (29/07/2026) — LE FLUX EST HORS SERVICE, et aucune ligne de code n'a changé.** Le dépôt `MicheHak/SpeachToText` est passé **public → privé** le 26/07/2026. Or `UpdateFeedUrl` (`App.xaml.cs`) pointe `https://github.com/MicheHak/SpeachToText/releases/latest/download` et `new UpdateManager(string)` émet une requête **anonyme** — par construction, puisque le flux doit être lisible par des machines sans identité GitHub. Mesuré : `releases.win.json` et l'API des releases répondent **404**. Toute install déployée (1.0.0 → 1.1.0) cesse de voir les mises à jour, **sans aucun signal** : le fail-open de `UpdateService` (§13) réduit la panne à une ligne de journal « Mises à jour indisponibles ». Non touchés : le téléchargement du modèle au 1ᵉʳ lancement (dépôt **tiers public** k2-fsa, §3.2), `git push`, et `vpk upload github` (jeton `gh`). **Piège de migration** : une install existante ne peut *jamais* apprendre une nouvelle URL de flux, puisqu'elle ne peut plus rien télécharger. Décision d'hébergement en attente, options chiffrées et recette de bascule dans `docs/PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md`. Voir Annexe D 141. **Règle qui en découle : la visibilité du dépôt est une dépendance de production**, au même titre qu'une URL ou un certificat — et rien dans le code ne la déclare.

> **Décision du 23/09/2026 — Laravel Object Storage est le flux public.** Le bucket
> `vox2ai_downloads`, hébergé par Laravel Cloud sur Cloudflare R2, possède une URL HTTPS
> publique sans identité utilisateur. Le flux Velopack stable vit sous `/velopack/`, les
> installateurs immuables sous `/{version}/VoxLocal-win-Setup.exe`, et la route de
> téléchargement du site préfère `/latest/VoxLocal-win-Setup.exe` avec repli sur le
> candidat 1.2.0 tant que ce pointeur n'existe pas. Une GitHub Action déclenchée par un tag strict
> `vX.Y.Z` vérifie que ce tag égale `<Version>` du projet, exécute les tests, récupère
> l'historique Velopack du bucket avant le packaging, exige une signature Authenticode
> valide pour toute diffusion publique, publie le dossier de flux sans suppression, écrit la version immuable, puis
> remplace le pointeur `latest`. Les identifiants S3 et le certificat PFX vivent uniquement
> dans les secrets de l'environnement GitHub `windows-release`. Une exception de transition
> autorise un build non signé si `WINDOWS_ALLOW_UNSIGNED_RELEASES=true` **et** si la CI
> constate elle-même que `https://www.vox2ai.com/fr` répond 401. Une publication échoue avant
> tout envoi si un secret de stockage manque, si la signature publique est absente, si la
> prépublication n'est plus protégée ou si la version dérive.
> Cette décision prépare les prochaines releases ; elle ne vaut pas recette N ⇒ N+1 et ne
> transforme pas rétroactivement le candidat 1.2.0 non signé en release publique validée.

> **Ajout v1.2 (commercialisation).** Intégration de **Velopack** (paquet NuGet `Velopack` 1.2.0) pour des mises à jour assistées. Statut : **intégration applicative faite** ; le packaging `vpk` (qui remplacera Inno Setup) et la publication automatisée vers Laravel Object Storage sont finalisés à l'étape de packaging (`docs/PLAN-AUTOUPDATE.md`, Phase 2).

> **Décision du 24/09/2026 — la mise à jour demande l'accord de l'utilisateur.** Une
> disponibilité ne déclenche plus un téléchargement invisible. Lorsque l'application est
> au repos, une fenêtre nomme la version et propose **Plus tard** ou **Mettre à jour**.
> « Plus tard » ne modifie rien et reporte la proposition au prochain démarrage. « Mettre à
> jour » télécharge le paquet dans cette fenêtre, avec une progression de 0 à 100 % et une
> annulation possible ; une réussite ferme proprement VoxLocal, applique le paquet puis
> relance l'application. La proposition attend l'état `Idle` : elle ne vole jamais le focus
> pendant une dictée, une transcription, une insertion ou un appel IA. Les échecs restent
> fail-open et la version installée continue de fonctionner. Cette interaction remplace la
> notification « installée à la fermeture » et ne change ni le réglage réseau désactivable,
> ni l'application d'un paquet déjà prêt lors de l'arrêt de Windows.

**Comportement :**
- `VelopackApp.Build().Run()` est la **première instruction** de `Program.Main` (gère les hooks d'installation/mise à jour puis rend la main ; no-op au lancement normal).
- Au démarrage, une fois le moteur prêt, si `Behavior.CheckForUpdates` est actif (défaut **oui**, désactivable dans les Paramètres), `UpdateService` vérifie seulement la disponibilité (`CheckForUpdatesAsync`).
- Une version trouvée est mémorisée sans être téléchargée. `App` ouvre la fenêtre de proposition une seule fois dans l'exécution, dès que l'état est `Idle` ; tout état occupé diffère son affichage.
- **Mettre à jour** appelle `DownloadUpdatesAsync` avec sa progression et son jeton d'annulation. Une fois le paquet prêt, `WaitExitThenApplyUpdates(..., restart: true)` est programmé, puis le démontage normal s'exécute avant la fermeture. **Plus tard**, la croix ou une annulation ne ferment pas l'application et ne modifient pas la version installée.
- Un paquet déjà prêt reste appliqué sur toute fermeture propre. Le redémarrage automatique n'est demandé que par le bouton **Mettre à jour** ; une extinction Windows conserve le comportement sans relance forcée.
- **Garde-fou** : `UpdateManager.IsInstalled` est faux sur un build de développement ou installé par Inno Setup → la vérification est un **no-op**. Toute erreur réseau est avalée (une MAJ ne bloque jamais l'app, §13).

> **Correction v1.7 (audit du 29/07/2026, C3) — « appliquée à la fermeture » doit couvrir
> l'arrêt de Windows, pas seulement le « Quitter » du menu.** `ShutdownMode="OnExplicitShutdown"`
> ne protège pas de la fin de session Windows : à l'extinction, `OnExit` ne rejouait rien du
> démontage — la MAJ téléchargée n'était **pas** appliquée (`WaitExitThenApplyUpdates` jamais
> atteint) et le cran de puissance réglé dans les dernières 600 ms était perdu faute de
> `Flush()`. Le corps de démontage est extrait en `TeardownOnce()`, gardé par un booléen et
> appelé depuis `ExitApplication`, `OnExit` **et** l'événement `SessionEnding` (tous les `?.`
> conservés — `OnExit` peut courir sur un état partiellement construit) : une mise à jour
> prête s'installe donc que l'utilisateur quitte par le menu ou éteigne sa machine. Touche
> aussi §7.16.7 (le cran de puissance). Voir Annexe D 144.

**Confidentialité :** un contrôle de mise à jour est une requête réseau, mais **aucune donnée utilisateur n'est envoyée** ; d'où le réglage désactivable et la formulation « votre voix ne quitte jamais votre PC » (§3.2).

> **Révision (audit Astra, 11/09/2026) — constat AST-13, la part CODE seulement.** La panne
> décrite en tête de section dure depuis juillet et **aucune ligne de code n'a bougé** :
> l'adresse du flux est une constante d'`App.xaml.cs`, `UpdateService` la consomme sans
> pouvoir en recevoir une autre, l'échec se réduit à une ligne de journal, et rien dans
> l'application ne dit à l'utilisateur qu'elle ne se met plus à jour. Ce qui suit est ce que
> le code **peut** tenir ; le reste est humain et nommé au point 5.
>
> 1. **L'adresse du flux est une configuration, pas une constante** : elle dépend du build et
>    du canal, et elle est **injectable** — `UpdateService` la reçoit, il ne la fabrique pas.
>    C'est ce qui rend la vérification éprouvable **sans réseau** (un faux vérificateur
>    suffit) et une bascule d'hébergement possible sans toucher au code.
> 2. **Aucun PAT GitHub, aucun secret, ni dans le binaire ni dans `settings.json`** — jamais,
>    quelle que soit la commodité. Un flux de mise à jour doit être lisible par une machine
>    sans identité ; si ce n'est pas le cas, ce n'est pas le code qu'il faut corriger, c'est
>    l'hébergement.
>    *Précision d'implémentation (lot [C1], 11/09/2026)* : la règle est **opposable**, pas
>    seulement écrite — le résolveur d'adresse REFUSE le flux plutôt que d'embarquer un
>    secret, qu'il se présente en identifiant d'URL (`https://jeton@…`) ou en paramètre
>    (`?access_token=…`), et son refus ne répète **jamais** l'adresse refusée : elle porte
>    justement ce qu'on vient d'écarter (§13).
> 3. **Un état de vérification observable** est exposé dans les Paramètres : date du dernier
>    essai, issue (à jour / mise à jour prête / vérification impossible) et version prête le
>    cas échéant. Une information **persistante et consultable** plutôt qu'une alerte à
>    chaque démarrage hors ligne : un utilisateur sans réseau n'a rien à réparer, et le
>    §7.13.5 vaut ici aussi — un refus s'affiche, il ne notifie pas.
>    *Précision d'implémentation (lot [C1], 11/09/2026)* : l'issue compte **sept** valeurs
>    et non trois. Aux trois ci-dessus s'ajoutent « pas encore vérifiée », « aucun flux
>    configuré pour ce build » (adresse refusée : rien n'est contacté), « installation non
>    gérée par Velopack » — le no-op du garde-fou, qui n'est pas une panne — et surtout
>    **« paquet inutilisable »**, tenu DISTINCT de « vérification impossible » : ne plus
>    voir les mises à jour et en voir une qui ne s'installe pas n'appellent pas la même
>    action, et l'installation courante reste entière dans les deux cas. L'état vit le
>    temps de l'exécution : il se consulte dans les Paramètres, il ne se persiste pas —
>    une date de la veille n'apprendrait rien que le journal ne dise déjà.
> 4. **Fail-open strict, inchangé (§13)** : aucune dictée n'est bloquée, retardée ni dégradée
>    par la mise à jour ; une erreur reste un état et une ligne de journal, jamais une
>    modale. `IsInstalled` faux (build de développement, install Inno) reste un no-op.
> 5. **Ce que le code ne peut PAS fermer — donc le constat reste « préparé », jamais
>    « corrigé »** : l'hébergement réel, le choix du canal, la recette N ⇒ N+1 (installation,
>    découverte, téléchargement, fermeture, démarrage en N+1), le rollback, et la migration
>    des installations qui **ne peuvent plus apprendre** la nouvelle adresse puisqu'elles ne
>    peuvent plus rien télécharger (piège déjà noté en tête de section). Un canal configurable
>    et un état affiché ne rétablissent pas une distribution inaccessible.
> 6. Les API de la version **épinglée** de Velopack font foi : ne rien extrapoler d'une
>    version plus récente (délai, signature, rollback). Même règle qu'au §7.18.6 pour les
>    identifiants de modèle — ce qu'on ne peut pas vérifier ne s'écrit pas.

---

## 13. Gestion des erreurs

> **Révision (plan 33, 24/09/2026).** Les refus du serveur Vox2AI et leur présentation sont
> fixés au §7.22.5 et au contrat racine (`docs/CONTRAT-API-IA.md`, §6) : ce ne sont pas des
> erreurs, et aucun ne passe par une notification Windows. Le journal n'écrit jamais le
> jeton d'appareil, le `device_code`, le `user_code` ni le contenu d'une requête ; seuls
> `request_id`, l'opération, le niveau, les tailles, les durées et le statut y figurent.

| Situation | Comportement attendu |
|---|---|
| Modèle absent au premier lancement | Parcours de premier lancement (§17) : il télécharge derrière ses écrans et attend au besoin (§17.4) ; en cas d'échec, la cause telle quelle (§3.4) + réessai possible |
| Modèle absent alors que le parcours est terminé | Écran de téléchargement du modèle (§3.4, §11), **inchangé** — une réparation, pas un accueil (§17.8) |
| Modèle corrompu | Idem, avec bouton « Retélécharger » |
| VC++ Redistributable manquant | Message explicite au premier échec de chargement natif |
| Aucun périphérique d'entrée | `Error` : « Aucun micro détecté » |
| Périphérique sauvegardé introuvable | Bascule sur le défaut + notification, config préservée (§5.1.3) |
| Périphérique retiré pendant la dictée | Arrêt propre, transcription de l'audio capturé, notification |
| Sortie de veille | Réénumération après 2 s (§5.1.8) |
| Raccourci déjà pris au démarrage | Notification + ouverture des paramètres ; pendant le parcours de premier lancement, l'écran de conflit (§17.5) prend la place de l'écran ③ |
| Presse-papiers inaccessible | 5 réessais, puis message, texte conservé dans l'historique |
| Fenêtre cible perdue | Pas d'injection, texte dans presse-papiers + historique, badge informe |
| Dictée dépassant `MaxSessionDuration` | Arrêt forcé, transcription de l'existant, badge « Dictée trop longue » |
| Segment dépassant `MaxSpeechDuration` | Segment clos, session poursuivie (§5.6) |
| Exception non gérée | Journaliser, `Error`, retour à `Idle` — **ne jamais planter** |
| Image du presse-papiers illisible, hors bornes ou trop lourde | Aucune pièce jointe, question envoyée en texte seul, dégradation annoncée sur l'aperçu **avant** l'envoi (§7.13.9) |
| Séquence du presse-papiers changée pendant la lecture des pixels | Image abandonnée — on ne joint jamais une autre image que celle annoncée (§7.13.9) |
| Refus `400` du prestataire alors qu'une image était jointe | **Une seule** reprise, sans image, **sans lire le corps** de la réponse ; puis bandeau « image non envoyée ». Second échec ⇒ l'erreur normale du prestataire (§7.13.9) |

Un `AppDomain.CurrentDomain.UnhandledException` et un `DispatcherUnhandledException` doivent être installés : journaliser, afficher une notification, et tenter de poursuivre.

> **Correction v1.7 (audit du 29/07/2026, S3) — les messages d'erreur montrés à
> l'utilisateur sont des libellés français fixes, jamais un `ex.Message` brut.** Six
> surfaces relayaient directement le message d'une exception vers l'interface : la
> notification « Impossible d'ouvrir le micro : … » (dont le texte était construit dans
> `TranscriptionSession` puis transporté par le champ `Error` de fin de session), les deux
> toasts de bulle, le test de connexion et deux écrans de téléchargement (dont un exposait
> l'URL d'un `HttpRequestException`). Le contenu était matériel ou réseau — pas de donnée
> personnelle, gravité cosmétique — mais c'est exactement la pratique que le §7.12.4 et le
> §10.3 proscrivent, quand le chemin IA montre l'inverse (neuf messages français typés,
> zéro brut). Chacune de ces surfaces affiche désormais un **libellé français fixe** ; le
> détail technique part au **journal**, où le filtre S2 (§10.3) décide seul de ce qui peut y
> figurer. En particulier, le champ `Error` de fin de session n'embarque plus `ex.Message` :
> le message destiné à l'utilisateur est construit côté session, et seul le **type** de
> l'exception est journalisé. Voir Annexe D 146.

> **Correction v1.8 (passe d'hygiène du 30/07/2026)** : il y avait une **septième**
> surface, absente de l'énumération du constat — `SpeechEngine.LoadFailureMessage`,
> construit avec `ex.Message` puis affiché en notification (échec de chargement, échec
> de `TryStart`) et repris dans le rapport de `--transcribe`. Elle porte désormais le
> libellé fixe « Échec du chargement du modèle de transcription. » ; le détail part au
> journal, filtré par S2. Enseignement retenu : une énumération de surfaces vaut ce que
> vaut le grep qui l'a produite — celui du constat cherchait les sites d'affichage, pas
> les **champs** qui les alimentent. Voir Annexe D 156.

> **Ajout (plan 28, 31/08/2026) — la pièce jointe image : ce qui sort, ce qui n'est jamais
> écrit.** Le §7.13.9 fait sortir des **pixels**, ce qu'aucune des trois options réseau ne
> faisait jusqu'ici — toutes ne transportaient que du texte déjà transcrit. La frontière est
> donc énoncée ici, une fois, et les gardes du code s'y réfèrent. **Ce qui sort** : une
> image, une seule, ré-encodée en JPEG, dans le corps de la requête au prestataire d'IA
> choisi (§7.18) — et seulement si les trois conditions sont réunies : réglage
> `ai.attachImages` activé (faux par défaut, comme les trois autres options réseau),
> consentement image donné (distinct de celui de la retouche, qui promet mot pour mot « Rien
> d'autre ne sort jamais » et ne peut donc pas couvrir des pixels), capacité
> `SupportsImages` vraie (§7.18.1). Aucun autre chemin ne voit jamais d'image : ni la dictée
> `Ctrl+²`, ni la correction automatique (§7.15), ni la retouche de sélection (§7.13.4).
> **Ce qui n'est jamais écrit** : l'image n'atteint **ni le disque, ni l'historique de
> VoxLocal (§10.2), ni le journal (§10.3)** — elle ne vit qu'en mémoire, le temps de
> l'appel. Le journal ne porte que **dimensions, poids et âge** ; jamais de pixels, jamais
> d'empreinte, jamais de nom de fenêtre source — même règle qu'au §10.4, et pour la raison
> apprise en Annexe D 164 : un champ qui atteint le journal est une fuite en attente. Le
> presse-papiers reste en **lecture seule**, et l'écouteur de fraîcheur ne mémorise que le
> couple (numéro de séquence, `TickCount64`) — jamais le contenu, jamais un format, jamais
> une taille. **Limite honnête**, écrite ici pour ne pas être promise ailleurs : l'image est
> déjà dans l'**historique du presse-papiers de Windows** (`Win+V`), posée par l'application
> qui l'a copiée. VoxLocal ne l'y a pas mise, ne peut pas l'en retirer, et ne prétendra pas
> le contraire. Annexe D 165.

---

## 14. Performance attendue

### 14.1 Latence

Entre le dernier mot prononcé et l'apparition du texte, pour un énoncé de 5 secondes.

**Arrêt par raccourci** — le segment en cours est clos immédiatement par `vad.Flush()`, aucune attente de silence :

| Configuration | Décodage final | Injection | **Total** |
|---|---|---|---|
| i5 milieu de gamme | ~1000 ms | ~160 ms | **~1,16 s** |
| i7 / Ryzen 7 récent | ~400 ms | ~160 ms | **~0,56 s** |

**Arrêt automatique sur silence** (mains libres) — ajouter `AutoStopSilenceMs` (2 s par défaut). Le dernier segment ayant généralement été clos et décodé dès 400 ms après la dernière parole (§5.6), il ne reste presque rien à décoder à l'arrêt : total typique **~2,2 s** après le dernier mot.

> **Correction v1.1** : la v1.0 comptait 50 ms pour l'injection, en omettant les délais de 40 ms et 120 ms de la séquence presse-papiers (§8.2).
>
> **Correction v1.2** : la table v1.1 comptait 400 ms de « Silence VAD » y compris pour l'arrêt par raccourci ; les deux scénarios sont désormais distingués.

La latence **perçue** est bien inférieure : les aperçus affichent l'essentiel du texte avant même la fin de la phrase.

### 14.2 Empreinte

| Métrique | Cible |
|---|---|
| Mémoire, mode normal (2 instances) | **1,1 – 1,4 Go** |
| Mémoire, mode mémoire réduite (1 instance) | 600 – 800 Mo |
| CPU au repos | < 1 % |
| CPU pendant la dictée, 4 cœurs | < 55 % |
| Démarrage à froid (2 instances séquentielles) | < 10 s |
| Exécutable publié | < 80 Mo |
| Setup complet | ~700 Mo |
| RAM minimale recommandée | 8 Go (16 Go confortable) |

> **Correction v1.1** : la v1.0 annonçait « < 800 Mo » avec deux instances, ce qui était irréaliste.

---

## 15. Critères d'acceptation

1. L'installeur pose l'application et le modèle sans intervention réseau.
2. L'installeur détecte l'absence du Visual C++ Redistributable et le signale.
3. L'application démarre sans fenêtre visible, seule l'icône de notification apparaît.
4. Le modèle se charge en moins de 10 s ; l'état `Loading` est visible pendant ce temps.
5. `Ctrl + ²` démarre la capture ; le badge apparaît avec une pastille ambre.
6. Dès les premiers mots, le badge affiche du texte gris qui se met à jour et se corrige.
7. Un second appui finalise et injecte le texte dans l'application active.
8. La ponctuation et les majuscules sont présentes sans post-traitement.
9. Le français est reconnu sans sélection de langue.
10. Le badge se déplace au glisser-déposer et retrouve sa position après redémarrage.
11. Le badge ne prend jamais le focus : l'injection atteint toujours la cible.
12. Le raccourci est modifiable, avec détection des conflits.
13. Un double-appui rapide sur le raccourci ne produit pas de dictée vide.
14. `Échap` annule proprement une dictée en cours.
15. Le presse-papiers est restauré après injection.
16. La liste des micros se rafraîchit au branchement d'un périphérique USB.
17. Changer de micro dans les paramètres prend effet sans redémarrer.
18. Débrancher le micro actif pendant une dictée ne provoque pas de plantage.
19. Après une veille prolongée, la première dictée fonctionne.
20. Une dictée de 45 s comportant des pauses courtes est transcrite intégralement, en **une seule** injection.
21. Une dictée de 45 s ne sature pas le CPU (aperçus dégradés puis désactivés).
22. L'application fonctionne en mode avion.
23. Aucun fichier audio n'est écrit sur disque.
24. Un `settings.json` corrompu n'empêche pas le démarrage.
25. La désinstallation retire l'application, le modèle et les données.
26. Une pause de moins de 2 s n'interrompt pas la dictée ; un silence de 2 s la termine et injecte le texte (arrêt automatique, activé par défaut, désactivable).
27. Lancer l'exécutable alors que l'application tourne déjà ne crée pas de seconde instance.

---

## 16. Recommandations d'implémentation

### 16.1 Ordre de développement

1. **Socle** — projet, icône de notification, paramètres JSON atomiques, machine à états à vide, journalisation
2. **Périphériques** — énumération, résolution résiliente, `IMMNotificationClient`
3. **Audio** — capture WASAPI, mono par moyenne, rééchantillonnage, anneau, RMS
4. **Moteur** — résolution des chemins (§3.5), chargement, décodage d'un WAV de test
5. **VAD** — blocs de 512, segmentation, décodage final d'un segment
6. **Raccourci** — `RegisterHotKey`, fenêtre message-only, debounce, bascule
7. **Injection** — presse-papiers résilient, `SendInput`, sauvegarde/restauration
8. **Badge** — fenêtre, `WS_EX_NOACTIVATE`, états, déplacement, position multi-écrans
9. **Pseudo-streaming** — deux instances, boucle partielle, garde-fous, transition visuelle
10. **Multi-segments** — accumulateur, concaténation, injection unique
11. **Paramètres** — fenêtre complète, `HotkeyRecorder`, test micro
12. **Robustesse** — veille, hook Échap, gestionnaires d'exception globaux
13. **Installeur** — script Inno Setup, vérification VC++, test d'installation propre

Les étapes 1 à 7 constituent déjà un produit utilisable.

### 16.2 Pièges à éviter

**Bloquants à la compilation**
- `System.Windows.Forms.Screen` n'existe pas en WPF pur → utiliser `EnumDisplayMonitors` (§7.4)
- .NET 8 ne décompresse pas bzip2 nativement → `SharpZipLib` (§2.2)
- Sans `IncludeNativeLibrariesForSelfExtract`, les DLL ONNX ne sont pas extraites (§2.3)

**Bloquants à l'exécution**
- Ne pas valider `tokens.txt` → erreur native incompréhensible (§3.5)
- Ne pas coder en dur les noms de fichiers `.onnx` (§3.5)
- Oublier `WS_EX_NOACTIVATE` → le texte atterrit dans le badge (§7.2)
- Perdre la référence au délégué du hook clavier → plantage au GC (§6.6)
- Écouter `WM_POWERBROADCAST` sur la fenêtre message-only sans `RegisterSuspendResumeNotification` → reprise après veille inopérante (§5.1.8)
- Coder en dur le nom du **dossier** du modèle → « modèle absent » si le dossier n'a pas été renommé (§3.5)

**Dégradations silencieuses**
- Oublier `MOD_NOREPEAT` → rafale de bascules (§6.2)
- Oublier le debounce → dictées vides sur double-appui (§6.3)
- Partager une instance `OfflineRecognizer` entre partiels et final (§5.5.3)
- Appliquer le même `NumThreads` aux deux instances → saturation (§5.7)
- Alimenter Silero avec des blocs ≠ 512 échantillons (§5.4)
- Prendre le canal gauche seul en conversion mono (§5.2)
- Utiliser le mode exclusif WASAPI (§5.2)
- Laisser la boucle partielle sans borne de durée (§5.5.1)
- Rafraîchir le vumètre en priorité normale (§7.5)
- Ne pas gérer les segments multiples → collages fragmentés (§5.6)
- Recharger le modèle à chaque dictée (§5.8)
- Faire du silence de 400 ms la fin de session → dictée coupée à chaque pause de réflexion (§4.4)

### 16.3 Alternative à considérer avant de coder

Le projet open source **Handy** (`github.com/cjpais/Handy`, MIT, Rust + Tauri) implémente déjà environ 70 % de cette spécification : Parakeet v3 via ONNX, VAD Silero, raccourci global, injection dans l'application active, post-traitement LLM optionnel. Il lui manque principalement le badge flottant déplaçable et l'affichage provisoire qui se corrige.

Forker Handy et y ajouter ces deux éléments est probablement plus rapide que de repartir de zéro. Cette spécification reste valable comme cahier des charges d'une implémentation .NET native, qui offre un meilleur contrôle sur l'intégration Windows et sur le rendu du badge.

---

## 17. Parcours de premier lancement

> **Ajout (plan 31, 13/09/2026).** Justification : jusqu'ici le premier lancement se
> résumait à `ModelDownloadWindow` (§3.4, §11) — une barre de progression, puis une icône
> dans la zone de notification et rien d'autre. Personne n'apprenait le raccourci, personne
> ne vérifiait son micro, personne n'apprenait ce qui sort de la machine et ce qui n'en sort
> jamais. Cette section est écrite **avant** la première ligne de code (règle n° 1 du dépôt).
> Les décisions sont gelées dans `docs/PLAN-31-ONBOARDING.md` §2 ; les maquettes font foi
> sur le rendu : `docs/maquettes/onboarding/` (fichiers `.dc.html`). Détail : Annexe D 185.

> **Révision (relecture de production, 14/09/2026).** Une relecture indépendante de
> `60203bf..f58c706` a montré que les classes du parcours étaient justes une par une, mais
> mal **raccordées** : le raccourci n'avançait pas l'écran ③, l'essai empruntait le chemin
> d'injection ordinaire, la reprise ne relançait pas le téléchargement, et terminer
> l'accueil l'annulait. Ce ne sont pas de nouvelles décisions produit : ce sont les
> contrats déjà écrits ci-dessous, que le code ne tenait pas. Le **§17.10** les énonce
> point par point, sous une forme citable depuis le code et opposable à un test ; chaque
> sous-section ci-dessous reste vraie et le §17.10 la précise. Détail : Annexe D 186.

### 17.1 Une seule fenêtre, sept écrans, un sujet par écran

`UI/OnboardingWindow.xaml` est **une** fenêtre qui change de page — jamais sept fenêtres :
sept fenêtres, c'est sept fois le risque de focus du §7.17.6 et aucune transition possible.

Sept écrans nominaux, plus un écran d'attente **conditionnel** :

| # | Écran | Ce qui tourne derrière | Sortie |
|---|---|---|---|
| ① | Bonjour, langue | rien | le choix de la langue ⇒ **le téléchargement démarre** |
| ② | Micro | capture ouverte, RMS échantillonné | `MicCheck.Verdict` ⇒ `Heard`, ou l'écran de panne micro |
| ③ | Touche | `TryRegister` déjà joué au démarrage (§6.2) | appui réel, ou « Continuer », ou l'écran de conflit |
| ⟳ | Attente | le téléchargement du modèle, **s'il n'est pas fini** | fin du téléchargement, ou l'écran de panne réseau |
| ④ | Première dictée | une session réelle : raccourci, badge, VAD, décodage | `TrialVerdict` ⇒ `Conclusive`, ou « Continuer » |
| ⑤ | IA | `CredentialStore.Save` **si** une clé est saisie | prestataire retenu, ou « Plus tard » |
| ⑥ | Gestes | rien | lecture seule |
| ⑦ | C'est prêt | `onboarding.completed` écrit, `PersistResult` vérifié | la zone de notification (§11) |

Trois écrans de **panne** (§17.5) complètent la carte ; aucun n'est sur le chemin nominal.

### 17.2 Le gabarit ne bouge pas d'un écran à l'autre

Bandeau d'identité, titre, **une** ligne de sous-titre, le contenu, un bouton, les points de
progression. Rien d'autre. Ce qui a été coupé de la maquette l'a été volontairement
(`PLAN-31` §4) : ni vidéo, ni bloc-notes bac à sable, ni étape « restaurer depuis une autre
machine », ni télémétrie — y compris anonyme.

Le fond est **sombre, sans chrome, avec un dégradé animé** de quatre masses aux mêmes places
sur tous les écrans, dans la palette d'aura du §7.11 (`#7C5CFF #2EA6FF #F0447A #FF7A3D`).
C'est une **exception assumée et bornée** au langage Glass du §7.10, écrite comme telle au
§7.10.1 : le parcours de premier lancement, et lui seul. Le badge, lui, reste **clair**
(§7.10.11) — il apparaît à l'écran ④, par-dessus le parcours, et ne change pas d'identité.

### 17.3 La navigation est une fonction pure

`OnboardingFlow.NextStep(étape, état) → étape` est une **fonction pure**, testée sans
fenêtre : c'est elle, et rien d'autre, qui décide de l'écran suivant. Elle porte les trois
sauts conditionnels du parcours :

1. **L'écran d'attente est sauté** si le modèle est déjà prêt quand la première dictée est
   atteinte (§17.4, ⟳). Sur une connexion correcte, il ne se montre jamais.
2. **L'écran de conflit est inséré** à la place de l'écran ③ si `TryRegister` a échoué au
   démarrage (§6.2).
3. **« Retoucher » est retiré** de l'écran ⑥ si aucune IA n'a été configurée à l'écran ⑤ —
   retiré, jamais grisé (§17.4, ⑥).

La même fonction traite « Passer » (§17.6), la reprise à l'étape (§17.7) et une étape hors
bornes (bornée au premier écran, jamais une exception).

### 17.4 Les écrans, un par un

**① Bonjour et langue.** Le choix s'écrit dans `appearance.language` (§18.4) par un chemin
qui rend un `PersistResult` (§9.7) : une écriture ratée n'annonce pas la langue comme
retenue. L'interface bascule aussitôt — c'est le seul moment où la langue change sans
redémarrage, parce qu'aucune autre fenêtre n'existe encore (§18.3). **Le téléchargement du
modèle démarre à la sortie de cet écran**, exactement **une fois** même si l'écran est
revisité, et sans bloquer la navigation : c'est le cœur du plan — aujourd'hui l'attente
**est** l'installation, désormais elle court derrière elle.

**② Micro.** L'écran ouvre la capture et montre l'onde en direct. Il réutilise
`AudioDeviceManager` (résolution du §5.1.3, rôle `Console` du §5.1.4), `AudioCapture` et
`LevelMeter`, dans la continuité du test du micro des paramètres (§5.1.7) :
aucun nouveau chemin audio, et **aucun octet audio écrit sur disque** (§13, non négociable).
Le bouton « Continuer » s'arme quand on a été **entendu**, pas au bout d'un délai. La
décision est la fonction **pure** `MicCheck.Verdict(fenêtre de RMS) → Silent | TooQuiet
| Heard`, testée sans micro : ses seuils tiennent compte de l'AGC ×15 du §5.3, le micro de
référence sortant 1 à 3 % de l'amplitude utile (Annexe D).

**③ Touche.** Deux capuchons de touche, et l'**appui réel** fait avancer. Le libellé vient de
`HotkeySettings.CreateDefault()`, qui connaît déjà la disposition clavier (§6.1) — jamais un
« Ctrl + ² » codé en dur dans la vue : sur une disposition non française, le capuchon dirait
faux. « Continuer » reste disponible à côté de l'appui, pour n'enfermer personne dont la
touche est captée par une autre application.

**⟳ Attente (conditionnel).** L'écran n'existe que si la première dictée est atteinte avant
la fin du téléchargement. Il affiche la progression **réelle** rendue par
`DownloadAndInstallAsync` (§3.4) et, en cas d'échec, la **cause telle quelle** — le libellé
fixe de `Describe`, jamais un message deviné (§3.4, révision AST-09a). Le verrou
`models\install.lock` reste la **seule** autorité sur la concurrence : le parcours l'observe,
il ne le contourne pas — `AlreadyRunning` ne lance jamais une seconde tentative.

**④ Première dictée — par écoute de la session, sans injection.** L'écran s'abonne au texte
de la session et l'affiche **lui-même** : `TextInjector` (§8), le presse-papiers et
`FocusProbe` (§7.9) ne sont **pas** sur ce chemin, et l'abonnement est retiré quand l'écran
est quitté. Tout le reste est le vrai pipeline — raccourci global, badge, VAD, décodage,
post-traitement : ce qui est démontré est réel, seule la dernière marche (l'arrivée du texte
dans l'application d'à côté) est racontée plutôt que jouée. Justification : l'injection
réelle aurait été plus convaincante, mais sa preuve serait une recette humaine, alors que
tout le reste du parcours se prouve par des tests (`PLAN-31` §2.8 et §4). Le verdict est la
fonction **pure** `TrialVerdict(texte) → Pending | Conclusive` ; « Continuer » reste
disponible — un micro capricieux ne retient personne en otage à l'avant-dernier écran.

Pendant cet écran, `OnboardingWindow` est activable et au premier plan. Rien de neuf n'est
nécessaire, et rien de ceci ne doit être « simplifié » : `RegisterHotKey` est global et part
quand même (§6.2), le badge est `WS_EX_NOACTIVATE` et ne vole pas le focus (§7.2), et le hook
Échap n'est posé que pendant `Speaking` (§7.19).

> **Révision (plan 33, 24/09/2026) — l'écran ⑤ propose d'activer l'IA, sans clé.** À
> partir du lot A3, les deux cartes de prestataires et la saisie de clé disparaissent.
> L'écran présente l'IA de Vox2AI et deux choix aussi visibles l'un que l'autre :
> **« Activer l'IA »**, qui ouvre la modale du §7.22.2 (conditions, puis compte ou connexion
> dans le navigateur), et **« Plus tard »**, qui reste le défaut. Seule l'activation déclenche
> un appel réseau, puisque l'utilisateur la demande explicitement ; la règle « aucun appel
> réseau depuis le parcours » ci-dessous vaut pour tout le reste. La phrase de frontière
> devient : « Du texte déjà transcrit peut sortir, vers Vox2AI et ses prestataires. Votre
> voix, jamais. » « Retoucher » disparaît de l'écran ⑥ si l'IA n'a pas été activée.

**⑤ IA et saisie de la clé.** Deux cartes — Claude (`anthropic`) et ChatGPT
(`openai-compat` + préréglage `openai`) — dont la marque est peinte par
`UI/Controls/BrandBadge.cs` d'après `ProviderBrand.Of(provider, preset)`, c'est-à-dire sur le
**couple**, jamais sur le seul prestataire (§7.18.11, Annexe D 167). « Plus tard » est le
choix **par défaut** et n'est pas un second rôle : il est aussi visible que les deux autres.

Une clé saisie part dans `CredentialStore.Save(providerId, cle)` — DPAPI, un fichier par
prestataire (§7.18.7) — **jamais** dans `settings.json`, jamais dans le journal
(`CredentialStore.Mask`, §13). Une saisie à **forme de clé** n'est jamais un modèle : l'écran
réutilise les gardes existantes (§7.18.6, Annexe D 164), il ne les réécrit pas.
**`ai.enabled` ne passe à vrai que si une clé a réellement été saisie** ; le défaut reste
**faux** (§7.12.1, non négociable) et « Plus tard » laisse l'état d'origine intact.

**Aucun appel réseau depuis le parcours**, donc **aucun bouton « Vérifier la clé »**. Deux
raisons, chacune suffisante : la promesse produit est que rien ne sort sans que l'utilisateur
l'ait voulu, et une installation n'est pas le moment de le lui demander ; et une clé invalide
se signale déjà, en français, au premier usage réel (§7.12.4).

La frontière de confidentialité se dit sur cet écran, en une phrase et **au mot près** :
« Du texte déjà transcrit peut sortir. Votre voix, jamais. » C'est exact (§7.12, §7.13.9,
§7.20) et c'est la seule formulation autorisée à cet endroit.

**⑥ Gestes.** **Deux** raccourcis, pas quatre : **Dicter** et **Retoucher**. La dictée
continue (§7.19) et la palette de favoris (§7.17) sont **nommées en une ligne**, avec
l'endroit où les activer. Quatre gestes à retenir le jour de l'installation, personne ne les
retient. Si « Plus tard » a été choisi à l'écran ⑤, **« Retoucher » disparaît** de la liste
rendue : jamais un contrôle grisé que personne ne sait expliquer.

**⑦ C'est prêt.** `onboarding.completed` s'écrit par un chemin qui rend un **`PersistResult`**
(§9.7, §10.1) : une écriture ratée ne s'annonce **jamais** « c'est prêt » — l'écran le dit et
propose de réessayer, et `completed` reste faux. Le point n'est pas de la ceinture-bretelle :
c'est exactement le patron du constat AST-10 (Annexe D 181), et le réintroduire ici coûterait
un parcours de sept écrans **à chaque démarrage** sur un disque plein, panne invisible sur
toute machine saine.

### 17.5 Les trois écrans de panne

Aucun n'est sur le chemin nominal ; chacun dit la vérité et donne une sortie.

1. **« On ne vous entend pas »** (micro) : sélecteur de périphérique, un bouton qui ouvre
   **`ms-settings:privacy-microphone`** par `Process.Start` avec `UseShellExecute` — jamais
   un chemin en dur —, et « Continuer quand même ». Le refus de confidentialité de Windows
   est la panne micro la plus fréquente **et la plus muette** : Windows ne dit rien, le flux
   est simplement silencieux.
2. **« Cette touche est déjà prise »** (conflit) : inséré par `NextStep` quand `TryRegister`
   a échoué. `UI/Controls/HotkeyRecorder.cs` choisit le remplaçant, et le message d'erreur
   est celui **rendu par `HotkeyManager`** (§6.2) — jamais un texte inventé. Le remplaçant
   est persisté par le chemin du §9.7 (`SettingsWindow.Save()`, jamais `_settings.Save()`) :
   un échec d'enregistrement ne s'annonce pas comme réussi.
3. **« La connexion s'est interrompue »** (réseau) : la cause est celle de `Describe` (§3.4),
   affichée telle quelle. Deux issues — « Continuer » (le reste se configure ; seule la
   première dictée attend) et « Réessayer » (relance la tentative, sous le même verrou).

### 17.6 « Passer »

« Passer » est présent sur **tous les écrans sauf le dernier**. Il marque le parcours
**terminé** (§17.7) et pose l'application dans la zone de notification. Ce qu'il ne fait
**pas** : annuler le téléchargement du modèle, sans lequel l'application ne transcrit rien.

### 17.7 Le parcours se reprend où il s'est arrêté

Le nœud `onboarding` de `settings.json` retient `completed` et `step` (§10.1) : tuer
l'application au troisième écran ne renvoie pas au premier. `step` est écrit à chaque
changement d'écran ; `completed` ne l'est qu'à l'écran ⑦ ou par « Passer », et jamais sans un
`PersistResult` réussi.

### 17.8 Le branchement au démarrage — deux chemins, jamais fondus

Le choix est une **fonction pure**, `StartupRoute(onboarding, modèlePrésent) → Parcours |
Téléchargement | Normal`, et l'état reste `Loading` pendant l'opération, comme aujourd'hui
(§4.3) :

- **Premier lancement** (`!onboarding.completed`) ⇒ `OnboardingWindow`, qui pilote elle-même
  le téléchargement (§17.4, ①).
- **Parcours terminé mais modèle absent** (§3.5 échoue : dossier supprimé, installation
  corrompue) ⇒ le chemin actuel, `ModelDownloadWindow` (§3.4, §11), **inchangé**.

**Ces deux chemins ne se fondent pas.** Le second est une réparation : il doit rester court
et sans cérémonie. Le premier est un accueil. Les mélanger produirait un parcours de sept
écrans devant quelqu'un qui utilise l'application depuis six mois — et c'est précisément ce
que le critère d'acceptation 8 de la campagne interdit.

### 17.9 Ce que le parcours ne fait jamais

1. **Aucun appel réseau** autre que le téléchargement du modèle (§3.3) : ni validation de
   clé, ni vérification de mise à jour, ni télémétrie, y compris anonyme.
2. **Aucun octet audio sur disque** (§13), y compris pendant la vérification du micro.
3. **Aucune clé dans `settings.json`** ni dans le journal (§10.4, §7.18.7).
4. **Aucune injection de texte** ni accès au presse-papiers (§17.4, ④).
5. **Aucun consentement inventé** : `ai.enabled`, le consentement image (§7.13.9), la
   correction automatique (§7.15), la voix (§7.20) et la vérification des mises à jour
   (§12.5) restent à leur défaut **désactivé** tant que l'utilisateur ne les arme pas
   lui-même. Traverser une installation, ce n'est pas armer.

### 17.10 Les raccordements — ce que le parcours doit BRANCHER

> **Ajout (relecture de production, 14/09/2026).** Les sous-sections précédentes disent ce
> que le parcours fait ; celle-ci dit par quels **branchements**, parce que c'est là que la
> première implémentation a cédé. Un test de fonction pure ne prouve pas que la fenêtre
> l'appelle : chacun des points ci-dessous se prouve par un test qui éprouve le
> **raccordement** — la vue, `App`, ou les deux — avec des dépendances simulées.

1. **La session d'essai n'a pas de cible et pas de repli presse-papiers** (§17.4 ④,
   §17.9 point 4). Pendant l'écran ④, le raccourci de dictée n'ouvre pas la session
   ordinaire : il ouvre une session d'essai, démarrée **sans fenêtre cible**, **sans
   `FocusProbe`** (§7.9) et **sans repli presse-papiers** — le texte ne sort pas du
   processus. L'historique (§10.2), lui, reste servi : une dictée réussie n'est pas jetée
   parce qu'elle a servi de démonstration. La garde ne se contente pas de vérifier que
   l'écran n'appelle pas l'injecteur : elle vérifie les **arguments** avec lesquels la
   session est démarrée, puisque c'est eux, et rien d'autre, qui décident de la remise.
2. **Aucune vérification de mise à jour tant que le parcours n'est pas terminé**
   (§17.9 point 1, §12.5). `behavior.checkForUpdates` vaut vrai sur une installation neuve ;
   le chargement du moteur, lui, a lieu **pendant** le parcours. Le départ de
   `CheckAndDownloadAsync` est donc conditionné à `onboarding.completed` **en plus** du
   réglage. Un 404 de dépôt privé est une requête réseau **partie**, pas une requête
   absente : la phrase « tout reste hors ligne » ne peut pas coexister avec elle.
3. **Le routage de l'appui réel** (§17.4 ③). Pendant le parcours, `HotkeyPressed` est
   remis **au parcours** et n'ouvre pas `ToggleDictation` — sauf à l'écran ④, où il ouvre
   la session d'essai du point 1. L'écran ③ annonce « rien ne sera transcrit » : il doit
   dire vrai.
4. **Le micro choisi à l'écran ② est celui de la première dictée** (§17.4 ②). Le
   périphérique retenu par le sélecteur s'écrit dans `audio.deviceId`/`audio.deviceName`
   par le chemin du §9.7 — un échec d'écriture se dit à l'écran et ne s'annonce pas retenu.
   Sans cela, le micro validé à l'écran ② n'est pas celui que `Resolve` (§5.1.3) ouvre à
   l'écran ④, et la démonstration se fait sur un autre appareil que le test.
5. **Le verdict du micro suit une capture VIVANTE** (§17.4 ②). Une capture qui s'arrête
   toute seule (périphérique débranché, pilote en erreur) **invalide** les mesures : le
   verdict retombe, « on vous entend » disparaît, l'écran de panne prend la place. Une
   mesure n'est retenue que si la capture est en cours au moment où elle est lue — sans
   quoi la dernière valeur mesurée reste affichée indéfiniment.
6. **Un micro durablement trop faible a une issue** (§17.5 point 1). L'écran de panne ne
   s'affiche pas seulement sur `Silent` : une fenêtre d'observation **complète** qui ne
   dépasse jamais le seuil de parole (`TooQuiet`) donne la même issue — « Continuer quand
   même », le sélecteur, les réglages Windows. « Passer » n'est pas une issue : il abandonne
   tout le reste de l'apprentissage.
7. **La capture appartient à l'écran ②** (§17.4 ②, §5.6.1). Quitter un écran n'arrête
   **que** la capture ouverte par le test du micro. Une session d'essai en cours se termine
   par son **orchestrateur** (`RequestStop` / `Cancel`), jamais en coupant le flux sous
   elle : `AudioCapture.Stop` détache l'événement d'arrêt, et la session resterait
   `Listening` sans jamais recevoir l'échantillon qui la terminerait.
8. **Un geste enseigné fonctionne** (§17.4 ⑥). « Retoucher » n'apparaît à l'écran ⑥ que si
   son raccourci est **réellement enregistré** sur cette machine. Une clé retenue à
   l'écran ⑤ arme donc `selectionRewrite.enabled` **dans la même écriture** que `ai.enabled`
   — même geste de l'utilisateur, même transaction, même retour arrière en cas d'échec — et
   le raccourci du §7.13 est enregistré dans la foulée. Si `RegisterHotKey` refuse, la ligne
   est **retirée** (§17.3, troisième saut) : jamais un raccourci promis qui ne part pas.
   Ceci ne contredit pas le §17.9 point 5 : ce qui arme, c'est la **saisie d'une clé**, un
   acte explicite, exactement comme pour `ai.enabled` (§17.4 ⑤).
9. **Le titre de l'écran ⑦ suit l'état réel** (§17.4 ⑦). « C'est prêt » ne s'affiche
   **qu'après** un `PersistResult` réussi. Avant la validation, l'écran annonce ce qu'il
   reste à faire ; après un échec, il dit l'échec — titre compris. Un titre qui promet
   pendant que le message dessous dément est le mensonge d'écran que le §17.4 ⑦ refuse.
10. **« Passer » termine, et une fin volontaire n'annule pas l'installation** (§17.6). Le
    bouton « Passer » écrit lui-même `onboarding.completed` par le chemin du §9.7 et ferme
    le parcours ; il ne dépose pas l'utilisateur sur l'écran ⑦ en lui demandant un clic de
    plus. Et la **fermeture** du parcours n'annule la tentative d'installation que lorsque
    c'est un **abandon** : une fin volontaire — écran ⑦ validé ou « Passer » — la laisse
    courir, puisque sans modèle l'application ne transcrit rien.
11. **« Continuer » sur l'attente ou sur la panne réseau saute l'essai** (§17.5 point 3).
    Sans modèle, l'écran ④ ne peut rien démontrer : la navigation va directement à
    l'écran ⑤. C'est le pendant du premier saut du §17.3 — l'attente est sautée quand le
    modèle est prêt, l'essai est sauté quand il ne l'est pas.
12. **L'écran ④ distingue quatre états** (§17.4 ④). « Écoute en cours » ne s'affiche que
    pendant une écoute réelle. Avant tout appui, l'écran invite à appuyer ; pendant le
    chargement du moteur, il le dit ; après, il rend le verdict. Un abonnement posé n'est
    pas une capture ouverte, et un modèle téléchargé n'est pas un moteur chargé : c'est
    `SpeechEngine.IsLoaded` qui tranche, pas la fin du téléchargement (§3.4 point 6).
13. **La reprise reconstruit ses prérequis** (§17.7). Reprendre à l'écran ② ou ③ relance le
    téléchargement s'il n'a pas eu lieu — l'écran ① ne sera pas revisité — et réévalue les
    écrans conditionnels (conflit de raccourci, attente). Une reprise qui laisse
    l'installation à « pas démarré » attend quelque chose qui n'arrivera jamais.
14. **Une étape hors bornes ramène au PREMIER écran** (§17.3, §10.1 point 2). La borne
    basse sature à 0 ; au-dessus de la borne haute, la valeur n'est pas « presque la fin »,
    c'est une valeur que cette version ne sait pas lire — la saturer à 6 ferait sauter tout
    le parcours en silence. Cette précision lève la contradiction entre le §17.3 (« bornée
    au premier écran ») et la formulation générale du §10.1 point 2.
15. **Le rendu ne se coupe pas** (§17.2). Le texte de l'essai est **borné** en hauteur et
    défile : les instructions, le bouton du gabarit et « Passer » restent visibles quelle
    que soit la longueur de la dictée autorisée. Aucune sortie du parcours ne peut être
    poussée hors de la fenêtre par un contenu.
16. **Un texte ne décrit que ce qui est affiché** (§17.2). L'écran de conflit ne dit pas
    que des combinaisons sont « libres » s'il n'en propose aucune ; l'écran ⑥ n'annonce pas
    « deux raccourcis » quand il en montre un ; une fonctionnalité déjà active n'est pas
    présentée comme « à activer plus tard ». La règle vaut dans les deux cultures (§18).
17. **Les maquettes font foi sur le rendu, le §17.2 fait foi sur la structure.** Là où les
    deux divergent, la divergence est **arbitrée ici**, jamais laissée à l'implémentation.
    Arbitrages du 14/09/2026, après relecture :
    - **Reprises des maquettes** : l'onde multibarre de l'écran ② (440 × 96, et non un rail
      de 420 × 10 — ce qui convainc quelqu'un qui parle pour la première fois est de voir
      sa voix bouger) ; les deux gabarits de capuchon de l'écran ③ (136 px pour un
      modificateur nommé, 88 px pour la touche) ; le pourcentage de l'écran ⟳ à 46 px ; le
      texte dicté de l'écran ④ à 38 px, qui redevient le sujet de sa page ; la frontière de
      confidentialité de l'écran ⑤ **au bas de la page** et non glissée au-dessus du
      bouton ; la capsule **claire** « Prêt à écouter » de l'écran ⑦ — qui n'apparaît que
      si le modèle est là (point 9), et qui se pose dans le CONTENU, donc sous le titre,
      là où la maquette la met au-dessus : le gabarit ne se réordonne pas pour un écran.
    - **Non reprises, et pourquoi** : les **flèches de retour** des maquettes, parce que la
      navigation gelée du §17.3 ne définit aucun retour ; le **ruban animé** de l'écran ⟳ et
      la **bande de progression** de l'écran ②, qui n'indiquent rien de mesuré (§17.4, ⟳ :
      jamais une barre décorative) ; le choix **« Démarrer avec Windows »** de `Fin.dc.html`,
      qui n'est pas dans cette spécification ; les **pictogrammes** de `Ia.dc.html`, que le
      plan désigne comme des placeholders. Le titre du gabarit reste à 52 px partout, même
      là où la maquette d'un écran en met 40 ou 58 : c'est le §17.2, et un gabarit qui
      bouge d'un écran à l'autre n'est plus un gabarit.
    - **Maquettes à corriger, pas le code** : `PanneReseau.dc.html` nie la reprise `Range`,
      qui existe depuis le §3.4 ; `Fin.dc.html` montre le choix ci-dessus. Elles sont
      restées telles quelles : une maquette retouchée pour masquer un écart ne fait plus
      foi sur rien.

---

## 18. Langues de l'interface

> **Ajout (plan 31, 13/09/2026).** Justification : le sélecteur de langue de l'écran ①
> promettait une traduction qui n'existait pas. Trois issues étaient possibles — le retirer,
> en faire une langue de dictée, ou localiser pour de bon. **Arbitrage utilisateur du
> 13/09/2026 : localiser pour de bon.** La surface a été **mesurée** ce jour-là, pas estimée
> (§18.6). Détail : Annexe D 185.

### 18.1 Deux cultures, le français en neutre

| Culture | Fichier | Rôle |
|---|---|---|
| **neutre** (français) | `Resources/Strings.resx` | la référence ; une clé non traduite y retombe |
| `en` | `Resources/Strings.en.resx` | l'anglais |

Le français est la culture **neutre**, et non `fr` explicite : une clé absente de l'anglais
retombe alors sur du **français lisible** plutôt que sur une chaîne vide. Un écran amputé de
la moitié de ses libellés est une panne ; un écran en français sur une machine anglaise est
une gêne.

Aucune troisième culture n'est prévue. En ajouter une, ce sera un fichier `Strings.<lang>.resx`
et rien d'autre : le test de parité du §18.5 la prendra en compte sans être réécrit.

### 18.2 Ce qui NE se localise PAS — contractuel

La convention « tout en français » du `CLAUDE.md` reste vraie **partout sauf pour les chaînes
visibles**. Ne se localisent donc jamais, et les traduire serait une régression, pas un
oubli :

1. **Les journaux** (§10.3) : ils ne sont jamais sous les yeux de l'utilisateur et servent au
   diagnostic, en français.
2. **Les commentaires du code** et les messages de commit.
3. **Les noms de tests.**
4. **Les rapports des auto-tests** `--selftest-correction` et `--selftest-puissance` : ce
   sont des artefacts de développement, pas de l'interface.

### 18.3 Résolution à la construction, pas de rechargement à chaud

L'accès se fait par une extension de balisage `{loc:T Cle}` en XAML et par l'accès statique
`Loc.T("Cle")` côté C#. La culture est appliquée **au démarrage**, avant la construction de
la première fenêtre.

Il n'y a **pas de rechargement à chaud**, et aujourd'hui la question ne se pose pas : la
langue ne se choisit qu'à l'écran ① du parcours (§17.4), *avant* qu'aucune autre fenêtre
n'existe. Payer une infrastructure de notification sur toutes les liaisons pour un cas qui
n'arrive jamais serait du coût sans usage. Le jour où un second chemin de modification
serait posé — décision produit, §18.4 —, son contrat est déjà écrit : il **annonce un
redémarrage**, en clair, à l'écran.

Deux garanties de robustesse, testées : une **culture inconnue** retombe sur le neutre, et
`Loc.T` d'une **clé inexistante** ne jette jamais — elle rend la clé telle quelle, visible à
l'œil en recette et inoffensive en production.

> **Révision (06/12/2026) — les formats suivent la langue de l'interface.** Dates, heures et
> nombres s'écrivent dans la culture **courante**, et `Loc.Apply` la pose avec la culture
> d'interface, par la même double affectation (`DefaultThreadCurrentCulture` et
> `CurrentCulture`). Règle, fonction pure `LocalizationCatalog.FormatCulture` : le **format
> régional** de Windows est gardé s'il parle la langue de l'interface (fr-CA reste fr-CA,
> en-GB reste en-GB), sinon la **culture d'interface** l'emporte. Un nom de mois est un mot
> de l'interface : « 28 août » sur un écran anglais, c'était la langue qui fuyait. Le
> format régional est relevé **une fois**, avant le premier `Apply`, puisque l'écran ① le
> rappelle. Les journaux et les rapports gardent la culture invariante (§10.3). Détail :
> Annexe D 203.

### 18.4 `appearance.language`

Le réglage vit dans le nœud `appearance` de `settings.json` (§10.1). Valeurs : `"fr"` ou
`"en"`. **Défaut** : la culture de Windows si c'est `fr`, sinon `en`. Il est écrit par
l'écran ① du parcours (§17.4) — **le seul chemin qui le change**, par une écriture qui rend
un `PersistResult` (§9.7) — puis relu au démarrage, avant la première fenêtre (§18.3, §17.8).
L'onglet Apparence (§9.4) **n'expose pas la langue**. Une valeur inconnue est **réparée par
sa fabrique**, jamais par une remise à zéro globale (§10.1).

> **Révision (relecture de production, 14/09/2026) — le défaut vaut aussi pour un profil
> NEUF.** `Settings.CreateDefault()` pose une langue **vide** — « pas encore choisie » —, et
> c'est `Sanitize` qui la ramène au défaut du poste. Mais `Load()` ne passait pas par
> `Sanitize` sur ses deux chemins de création : fichier **absent** (première installation)
> et fichier **illisible** (récupération après corruption). Le vrai premier lancement
> partait donc en français sur un Windows anglais, et la ligne « English » de l'écran ①
> n'était même pas montrée comme retenue, `ChosenLanguage` étant vide. Contrat : **tout
> chemin qui produit des réglages neufs les normalise AVANT la première écriture et avant
> le premier affichage**, ces deux-là compris. Détail : Annexe D 186.

> **Révision (plan 31, 13/09/2026) — la phrase de tête corrigée, pas nuancée.** La rédaction
> d'origine donnait l'onglet Apparence pour un second chemin de modification ; aucun
> sélecteur de langue n'y a jamais été posé, et le plan 31 n'en pose pas. Une section
> normative ne se rattrape pas en note : la phrase de tête dit désormais ce que le code
> fait, ici comme au §18.3. Garder ce choix dans les Paramètres ou le réserver au premier
> lancement reste une décision **produit**, laissée à l'humain après la recette (reste
> humain, `harness/BUGS.md`) ; le jour où le sélecteur sera posé, son contrat est déjà
> écrit — même chemin à `PersistResult` (§9.7), redémarrage annoncé en clair (§18.3). La
> garde de `Tests/DocumentationTests.cs` échoue tant que §18.3 ou §18.4 promet ce sélecteur
> alors que `SettingsWindow` ne l'expose pas. Journal : Annexe D 185, déjà ouverte par [S1].

### 18.5 Les tests-gardes — c'est eux qui font la valeur

1. **Parité du catalogue** : toute clé présente dans une culture l'est dans l'autre, aucune
   valeur vide, aucune clé orpheline.
2. **Aucun littéral visible en dur** : un balayage de `UI/*.xaml` (attributs `Text`,
   `Content`, `Header`, `ToolTip`, `Title`) et des appels d'interface recensés côté C#, qui
   **échoue** si une chaîne visible est réintroduite en dur — liste blanche explicite pour
   les nombres, les symboles et les noms propres.

Sans le second, la localisation se défait toute seule au premier lot suivant : c'est le seul
mécanisme qui empêche la dette de revenir sans que personne ne la voie.

> **Révision (06/12/2026) — le nom accessible est une chaîne d'interface.** Le balayage du
> garde 2 couvre aussi `AutomationProperties.Name`. Ce nom ne s'affiche pas, mais un lecteur
> d'écran le prononce : c'est l'interface de qui ne voit pas l'écran, et la correction n° 72
> (§9.7) l'a posé sur la plupart des contrôles des Paramètres. Les 49 noms restés en dur
> étaient tous français, donc annoncés en français sous une interface anglaise. Un nom
> identique au libellé visible du contrôle réutilise sa clé : si le libellé change, le nom
> suit. Détail : Annexe D 202.
>
> **Révision (06/12/2026, suite) — un nom pour tout ce qu'on annonce, et des listes qui ne
> se balaient plus à la main.** Trois règles, chacune tenue par un test :
>
> 1. **Un bouton à signe porte un nom.** Un bouton dont le contenu n'est qu'un signe (« ✕ »,
>    « ⧉ », « ★ », « − ») est annoncé par ce signe. Le garde 2 laisse passer ces valeurs, à
>    raison : un signe ne se traduit pas. Un garde dédié (`XamlAccessibleNameTests`) exige donc,
>    dans tout XAML de l'interface, sous-dossiers compris, un `AutomationProperties.Name` sur un
>    bouton au contenu littéral sans lettre.
> 2. **Un élément de liste se nomme.** Faute de nom, UI Automation annonce l'élément d'une
>    liste par son `ToString()`, donc par le nom de sa classe (« VoxLocal.UI.BoardSlot »). Les
>    types affichés en liste rendent un texte lisible : le titre du couloir ou du favori,
>    « source → remplacement », le libellé du prestataire. Une fenêtre construite en C# (le
>    parcours) pose ses noms par `AutomationProperties.SetName`. Le badge, construit avant le
>    choix de la langue, les repose dans `ApplyLabels`, comme ses libellés.
> 3. **Le badge en erreur n'affiche pas la raison de transition.** La raison reste un fragment
>    de diagnostic, français par le §18.2. L'écran lit « Erreur », du catalogue, et chaque cause
>    est déjà dite à l'utilisateur ailleurs : notification, parcours, onglet Avancé. Une
>    dictée demandée par un agent (§2.5) qui ne démarre pas renvoie sa cause à l'agent ET la
>    notifie à l'écran : sans cela, l'humain ne verrait que « Erreur ».
>
> Les listes de fichiers des gardes de code s'allongent des fichiers où des phrases visibles
> naissaient sans en avoir l'air : badge, bandeaux de la bulle, moteur, agent Claude Code,
> tables des réglages. Les Paramètres reçoivent leur propre balayage des littéraux.
> Détail : Annexe D 205 à 207.

> **Révision (plan 31, 13/09/2026) — un troisième garde, ajouté avec la traduction.**
> Les deux premiers laissaient passer le cas le plus probable d'un catalogue traduit à la
> main : une valeur **recopiée du français**. Elle est présente, non vide, à parité — donc
> verte —, et pourtant l'écran reste en français. D'où le garde 3.
>
> 3. **Aucune valeur anglaise identique au français**, hors une **liste blanche NOMMÉE** de
>    noms propres du produit et de termes qui ne se traduisent pas. La liste est écrite
>    clé par clé dans le test, avec sa justification ; elle n'est jamais déduite d'un motif,
>    sinon elle couvrirait précisément ce qu'elle doit dénoncer. Un second test refuse toute
>    entrée de cette liste qui ne serait plus réellement identique : une liste blanche qui
>    grossit en silence finit par absorber une vraie traduction oubliée. S'y ajoute la
>    **parité des trous de format** (`{0}`, `{1}`…) entre les deux cultures — un trou perdu
>    à la traduction est une `FormatException` au premier affichage, pas une faute de style.
>
> Ce qu'aucun des trois ne garantit reste inchangé : la **justesse** de l'anglais (§18.6).

### 18.6 La surface, mesurée le 13/09/2026

**207 littéraux uniques** dans les `UI/*.xaml`, et de l'ordre de **500 chaînes visibles**
côté C# une fois les journaux écartés (812 littéraux accentués hors commentaires, dont 284
lignes de journalisation). Le chiffre est écrit ici pour qu'aucune reprise du chantier ne le
redécouvre au milieu du gué : ce n'est pas « pas beaucoup de texte », c'est un lot à part
entière.

La **qualité** de la traduction anglaise est une relecture humaine : les tests du §18.5
garantissent la parité, l'absence de valeur vide, l'absence de valeur restée en français et
la survie des trous de format — pas la justesse de l'anglais. Une phrase anglaise fausse ou
maladroite passe les trois gardes ; les ~528 chaînes restent à relire par un humain.

---

## Annexe A — Références

| Ressource | URL |
|---|---|
| sherpa-onnx (dépôt) | https://github.com/k2-fsa/sherpa-onnx |
| Documentation API C# | https://k2-fsa.github.io/sherpa/onnx/csharp-api/index.html |
| Exemples .NET | https://github.com/k2-fsa/sherpa-onnx/tree/master/dotnet-examples |
| Paquet NuGet | https://www.nuget.org/packages/org.k2fsa.sherpa.onnx |
| Modèle Parakeet v3 (NVIDIA) | https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3 |
| Handy (référence) | https://github.com/cjpais/Handy |
| Inno Setup | https://jrsoftware.org/isinfo.php |

## Annexe B — Codes de touches virtuelles

| Touche | Code | Note |
|---|---|---|
| `²` (AZERTY) | `0xDE` | `VK_OEM_7` — défaut recommandé |
| `é` (AZERTY) | `0x32` | touche « 2 » du rang supérieur — défaut du raccourci de dictée continue (§7.19.2) |
| `` ` `` (QWERTY) | `0xC0` | `VK_OEM_3` — défaut sur QWERTY |
| `Espace` | `0x20` | conflit IME probable |
| `F13`–`F24` | `0x7C`–`0x87` | inaccessibles sans clavier programmable |

La disposition influence le code virtuel. `HotkeyRecorder` capturant le code réellement émis, ce point est transparent à l'usage. La valeur **par défaut** est choisie selon `GetKeyboardLayout` au premier lancement.

## Annexe C — Journal des corrections v1.0 → v1.1

**Erreurs bloquant la compilation**

| # | Correction | Section |
|---|---|---|
| 1 | `tokens.txt` désormais validé au même titre que les `.onnx` | §3.5 |
| 2 | `Screen.AllScreens` (WinForms) remplacé par `EnumDisplayMonitors` | §7.4 |
| 3 | `SharpZipLib` ajouté — .NET 8 ne gère pas bzip2 | §2.2 |
| 4 | `IncludeNativeLibrariesForSelfExtract` ajouté | §2.3 |

**Manques fonctionnels**

| # | Correction | Section |
|---|---|---|
| 5 | Comportement des segments multiples défini (accumulation + injection unique) | §5.6 |
| 6 | Debounce de 250 ms sur le raccourci | §6.3 |
| 7 | Hiérarchie des trois limites de durée clarifiée | §4.4 |
| 8 | Reprise après veille via `WM_POWERBROADCAST` | §5.1.8 |
| 9 | Gestion complète des périphériques audio (7 sous-sections) | §5.1 |
| 10 | Installeur Inno Setup avec modèle embarqué | §12 |
| 11 | Vérification du Visual C++ Redistributable | §12.3 |
| 12 | Contraintes du hook clavier (durée, référence GC) | §6.6 |
| 13 | Nettoyage des modificateurs avant injection | §8.5 |

**Corrections de performance**

| # | Correction | Section |
|---|---|---|
| 14 | Empreinte mémoire corrigée : 1,1–1,4 Go au lieu de « < 800 Mo » | §14.2 |
| 15 | Threads différenciés entre instance partielle et finale | §5.7 |
| 16 | Vumètre en 15 Hz priorité `Background` au lieu de 20 Hz | §7.5 |
| 17 | Latence d'injection corrigée : 160 ms au lieu de 50 ms | §14.1 |
| 18 | Mode mémoire réduite ajouté comme repli | §5.5.3 |
| 19 | Chargement séquentiel des deux instances | §5.8 |
| 20 | Priorité `BelowNormal` sur le thread des aperçus | §5.5.1 |

## Annexe D — Journal des corrections v1.1 → v1.2

Corrections issues de la revue d'implémentation du 22/07/2026, avec vérifications sur les sources en ligne (NuGet, dépôt k2-fsa/sherpa-onnx, documentation Microsoft, superwhisper.com).

**Erreurs corrigées**

| # | Correction | Section |
|---|---|---|
| 1 | Reprise après veille : une fenêtre message-only ne reçoit pas les broadcasts, donc jamais `WM_POWERBROADCAST` ; passage à `RegisterSuspendResumeNotification` | §5.1.8 |
| 2 | Résolution du **dossier** du modèle par motif — l'archive officielle se décompresse en `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8`, pas sous le nom attendu par §3.2 | §3.5 |
| 3 | Suivi du périphérique par défaut sur `Role.Console` (le rôle que règlent les Paramètres son de Windows), au lieu de `Communications` | §5.1.4 |
| 4 | `File.Replace` échoue si la destination n'existe pas : `File.Move` pour la première écriture | §10.1 |
| 5 | Latence : distinction arrêt-raccourci / arrêt automatique (la v1.1 comptait 400 ms de silence VAD dans tous les cas) | §14.1 |

**Changement de comportement**

| # | Changement | Section |
|---|---|---|
| 6 | Silence à deux niveaux : `SilenceDurationMs` (400 ms) clôt un segment et la session continue ; `AutoStopSilenceMs` (2 s, désactivable) termine la session. Résout la contradiction entre §4.3 v1.1 (silence de 400 ms = fin de dictée) et le critère d'acceptation 20 (dictée de 45 s en une injection), et aligne le mode « mains libres » sur Superwhisper | §4.3, §4.4, §5.6, §9.3, §10.1 |

**Ajouts**

| # | Ajout | Section |
|---|---|---|
| 7 | Instance unique par mutex nommé | §2.5 |
| 8 | Icônes de zone de notification générées à l'exécution — aucun binaire dans le dépôt | §11.1 |
| 9 | Esquisse de consommation des segments VAD (`IsEmpty`/`Front`/`Pop`/`Flush`) | §5.4 |
| 10 | Sérialisation FIFO des décodages de segments clos | §5.6 |
| 11 | Critères d'acceptation 26 et 27 | §15 |
| 12 | Annexe E — positionnement face à Superwhisper | Annexe E |

**Vérifications en ligne (22/07/2026)**

- `org.k2fsa.sherpa.onnx` **1.13.4** : existe sur NuGet, dernière version publiée — épinglage inchangé.
- `H.NotifyIcon.Wpf` **2.1.3** : existe (dernière stable 2.3.2) — inchangé.
- `NAudio` **2.2.1** : existe (dernière stable 2.3.0) — inchangé.
- Archive `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2` : URL et contenu confirmés — `encoder.int8.onnx` (622 Mo), `decoder.int8.onnx` (12 Mo), `joiner.int8.onnx` (6,1 Mo), `tokens.txt` (92 Ko), dossier `test_wavs` (superflu, ignoré par la résolution §3.5).
- `RegisterSuspendResumeNotification` : API documentée par Microsoft pour la livraison ciblée de `WM_POWERBROADCAST` à un handle donné.
- Bug « mots manquants » du décodage TDT (issue k2-fsa/sherpa-onnx n°2605) : corrigé par la PR n°2606 (« Fix TDT decoding for NeMo TDT transducers »), fusionnée le 18/09/2025. La version épinglée 1.13.4 (publiée le 08/07/2026) inclut le correctif. **Ne pas épingler de version antérieure à septembre 2025.**
- API C# vérifiée sur les exemples officiels `dotnet-examples` : `OfflineRecognizer`/`OfflineRecognizerConfig` (§5.7) et `VoiceActivityDetector` (§5.4) conformes.

**Retours d'implémentation (lot 1-3, 22/07/2026)**

- `H.NotifyIcon.Wpf` 2.1.3 : `IconSource` rejette les images générées en mémoire (`RenderTargetBitmap`) — utiliser la propriété `Icon` avec une icône `System.Drawing` (§11.1).
- Exécutable publié : 176 Mo sans compression, 77 Mo avec `EnableCompressionInSingleFile` — réglage ajouté au csproj de référence (§2.3).
- Le chemin de sortie `bin\Release\net8.0-windows\win-x64\publish\` attendu par build.ps1 et l'installeur est confirmé avec `<Platforms>x64</Platforms>`.

**Corrections et ajouts issus des tests terrain (lots 4-13, 22-23/07/2026)**

| # | Changement | Section |
|---|---|---|
| 13 | Seuil VAD abaissé à 0,4 ; RMS max et gain journalisés à chaque session | §5.4 |
| 14 | Contrôle automatique de gain — micro de test à 1-3 % de l'amplitude utile | §5.2 |
| 15 | Injection systématique, même si le presse-papiers contenait du non-texte | §8.4 |
| 16 | Réactivation de la fenêtre cible avant collage ; barre des tâches exclue des cibles | §8.6 |
| 17 | Rembourrage des segments (250/150 ms) et redécodage intégral ≤ 20 s de parole | §5.6 |
| 18 | Retour sonore de début et de fin de dictée (WAV utilisateur embarqués) | §7.8 |
| 19 | Vocabulaire personnel — dictionnaire de remplacements du texte final | §9.6 |
| 20 | Transition `Idle → Loading` autorisée pour le retéléchargement du modèle | §4.3, §3.4 |

**Préparation à la commercialisation (23/07/2026) — voir `docs/PLAN-AUTOUPDATE.md` et les notes de commercialisation (hors dépôt)**

| # | Changement | Section |
|---|---|---|
| 21 | Installeur allégé : le modèle n'est plus embarqué (~505 Mo → ~77 Mo) mais **téléchargé au premier lancement** via un écran dédié (`ModelDownloadWindow`). Prérequis de l'auto-update et de la MAJ de modèle à distance. **Contrepartie** : attente au premier lancement, connexion réseau requise à ce moment | §3.2, §3.3, §3.4, §5.8, §12, §13 |
| 22 | **Auto-update Velopack — intégration applicative faite** (paquet `Velopack` 1.2.0, hook `Program.Main`, `UpdateService`, réglage `CheckForUpdates`, application à la fermeture). Reste : packaging `vpk` (remplace Inno Setup) + publication GitHub Releases ; Phase 3 (modèle à distance) | §12.5, `docs/PLAN-AUTOUPDATE.md` |
| 23 | **Auto-update RÉEL (23/07/2026)** : flux Velopack publié sur GitHub Releases (`v1.0.0` + `v1.0.1`, `vpk upload github`) ; boucle complète prouvée de bout en bout sur cette machine (1.0.0 → détecte 1.0.1 → télécharge le delta de 160 Ko → applique → rouvre en 1.0.1). **Emplacement du modèle déplacé** hors de la racine Velopack (`%LOCALAPPDATA%\VoxLocal` → `%LOCALAPPDATA%\VoxLocalData\models`) pour survivre à install/update/désinstall ; migration auto (`SpeechEngine.MigrateLegacyModelIfNeeded`). Reste : retirer l'install Inno (uninstaller devenu dangereux — `DelTree` de la racine Velopack), migrer « démarrer avec Windows » / VC++, signer | §3.2, §12.5, `docs/PLAN-AUTOUPDATE.md` |

**Bulles de notes (24/07/2026, demande utilisateur) — v1.2 → v1.3**

| # | Ajout | Section |
|---|---|---|
| 24 | Une dictée sans champ de saisie ne se contente plus d'une copie presse-papiers : le texte apparaît dans une **bulle flottante persistante**, glissable-déposable dans n'importe quel champ ou insérable d'un clic. Plusieurs dictées successives = **plusieurs bulles empilées** (plafond 5, la plus ancienne cède). Nouveaux fichiers : `Core/FocusProbe.cs`, `UI/NoteBubbleWindow.xaml`, `UI/NoteBubbleManager.cs` | §7.9 |
| 25 | Quatrième cas de cible invalide : fenêtre valide mais **sans champ de saisie focalisé**, détecté par UI Automation. **Biais systématique en faveur de l'injection** — doute, timeout ou exception ⇒ « il y a un champ » : un faux négatif casserait la fonction principale, un faux positif ne fait que reproduire la v1.2 | §7.9.2, §8.6 |
| 26 | Réglages `bubble.enabled` / `maxVisible` / `closeAfterUse`. Décocher `enabled` rétablit exactement le comportement v1.2 | §9.4, §10.1 |
| 27 | **Correction du 25/07/2026 (test terrain, la fonctionnalité était morte)** — les deux règles fourre-tout de la sonde (`Document ⇒ vrai`, `TextPattern ⇒ vrai`) rendaient le verdict toujours positif : Chromium/Electron exposent `TextPattern` jusque sur des `Group`. Journal utilisateur à l'appui, aucune bulle n'est jamais apparue en une journée d'usage. `ValuePattern` devient le signal décisif **dans les deux sens** — `IsReadOnly` vrai sur le corps d'une page web tranche le cas que la spec déclarait à tort indécidable. `TextPattern` n'est plus consulté que sur `Document`/`Text`. Le biais sûr ne s'applique plus qu'aux **échecs** (timeout, exception), pas à un verdict lisible. Journal enrichi : processus + règle appliquée. Vérifié sur Bloc-notes / VS Code / Windows Terminal (vrai) et Calculatrice / corps de page Chrome (faux) | §7.9.2 |

**Langage visuel « Liquid Glass » (26/07/2026, demande utilisateur) — v1.3 → v1.4**

| # | Ajout | Section |
|---|---|---|
| 28 | Refonte visuelle complète sur les règles Apple de `docs/liquid-glass-regles.md` : coins continus partout (`Border.CornerRadius` proscrit), matériau à réfraction de bord sur le badge et les bulles, backdrop DWM Acrylic sur les fenêtres classiques, ressorts à la place des easings, grille 8 pt, échelle typographique. Nouveau dossier `UI/Glass/` | §7.10, §4.1 |
| 29 | **Le flou est réel, pas simulé.** Deux niveaux distincts, imposés par WPF : les fenêtres classiques passent par DWM (`DWMWA_SYSTEMBACKDROP_TYPE`), les fenêtres à couches (badge, bulles) — que DWM refuse de flouter — échantillonnent elles-mêmes le fond via GDI, en mémoire uniquement, pendant qu'elles sont encore à opacité 0 | §7.10.7, §7.10.8 |
| 30 | **Acrylic et non Mica** pour les fenêtres classiques : Mica ne floute que le fond d'écran, donc au-dessus d'une autre fenêtre il ne produit qu'une dalle grise uniforme — le matériau était invisible | §7.10.7 |
| 31 | **Piège vécu** : les anneaux de réfraction dessinés *après* le givre affichent le décor brut sur le bord — la surface se lit comme un cadre sombre autour d'une carte claire, pas comme du verre. L'ordre fond → réfraction → givre est structurant | §7.10.4 |
| 32 | **Piège WPF** : les `Freezable` d'un `ControlTemplate` sont figés ; animer un `ScaleTransform` déclaré en template lève « Cannot animate on an immutable object instance ». Le retour d'appui passe par `PressEffect`, qui pose la transformation sur l'élément | §7.10.5 |
| 33 | Réglage `appearance.glassEffects` (Auto / Toujours / Jamais) : sans lui, une machine dont les effets de transparence Windows sont coupés — cas fréquent — n'affiche jamais que le mode dégradé opaque, sans que rien ne l'explique. Le contraste élevé reste prioritaire | §7.10.6, §9.4 |
| 34 | Migration `settings.version` 1 → 2 : opacité du badge 92 % → 72 % **seulement** si elle vaut exactement l'ancien défaut. À 92 %, le nouveau matériau reste quasi opaque et tout le travail optique est invisible | §9.4, §10.1 |
| 35 | Onglet « Badge » renommé « Apparence » — il couvre désormais le matériau de toute l'interface | §9.4 |

**Aura d'énergie (26/07/2026, demande utilisateur) — v1.4 → v1.5**

| # | Ajout | Section |
|---|---|---|
| 36 | Seconde couche visuelle, empruntée au langage « Neural Expressive » de Gemini : halo coloré qui respire, tourne et pulse autour du badge et des bulles. **Articulation avec Liquid Glass** : le verre reste achromatique, seule la lumière derrière lui change. Toute autre articulation — teinter le matériau — donne un aplat coloré et détruit la lecture du fond réfracté | §7.11 |
| 37 | **Contrainte de rendu découverte à l'implémentation** : l'aura vit dans la marge transparente autour du verre, et le bord de la fenêtre coupe net tout ce qui dépasse. Un halo par blobs radiaux libres montrait une arête droite. Reconstruit par anneaux concentriques dont l'alpha atteint zéro avant la limite | §7.11.4 |
| 38 | **Piège de performance** : agrandir la silhouette anneau par anneau insérait une entrée par image dans le cache de `Squircle`, partagé par toute l'interface et vidé quand il déborde. Les anneaux viennent d'une **mise à l'échelle** de l'unique géométrie du verre | §7.11.4 |
| 39 | **Valeurs mesurées, pas choisies à l'œil** : l'ombre portée du verre est dessinée *par-dessus* l'aura (le verre est au-dessus dans l'arbre visuel) et lui mange sa saturation. Aux alphas initiaux, le halo ne décalait le bleu que de 12/255 sur fond blanc — indiscernable d'une ombre légèrement froide. Doublés : ~59/255 au ras du verre, ~14 en bordure | §7.11.4 |
| 40 | Lissage **asymétrique** du niveau audio (attaque 0,42, relâchement 0,09). Sans cette asymétrie, l'aura clignote au rythme des syllabes | §7.11.3 |
| 41 | Réglage `appearance.aura`, distinct de `glassEffects` : on peut vouloir le matériau sans la couleur qui bouge. Décocher rétablit exactement l'apparence 1.1.0. Repos vérifié à `0 ms` de CPU sur 3 s, badge caché | §7.11.5, §9.4 |

**Aura — passe de finition sur maquette de référence (26/07/2026, maquette fournie par l'utilisateur)**

| # | Correction | Section |
|---|---|---|
| 42 | **Le halo doit être une roue CONIQUE, pas un dégradé radial à point chaud.** WPF n'en a pas : la roue est peinte une fois en 128 × 128 (`ConicWheel`), mise en cache par palette, et animée par la seule `RelativeTransform` de l'`ImageBrush` | §7.11.4 |
| 43 | **Les anneaux empilés produisent des CERNES visibles** — c'est structurel, ce sont des marches. Constaté à l'écran par l'utilisateur. Remplacés par deux silhouettes nettes et un vrai `BlurEffect` sur `AuraLayer` (règle 13.3 : un Effect **par élément**, celui du verre est ailleurs) | §7.11.4 |
| 44 | **Deux roues contra-rotatives de même poids se moyennent vers le gris** (teintes complémentaires superposées en permanence). La seconde descend à 0,42 et sert de sous-couche, comme l'`opacity:.3` du modèle | §7.11.4 |
| 45 | **Dilater largement, sinon la bande visible tombe dans la queue du flou** (~0,10 d'alpha, un gris à peine teinté). C'est le plateau de couleur qui doit couvrir la bande | §7.11.4 |
| 46 | **L'ombre portée du verre se compose PAR-DESSUS l'aura.** L'avoir agrandie pour imiter `0 22px 44px -16px` a fait perdre les deux tiers de la saturation du halo — le `-16px` du modèle est un *spread négatif*, que `DropShadowEffect` n'a pas. Ombre resserrée ; c'est l'aura qui porte le décollement | §7.11.4 |
| 47 | Horloge de l'aura à **20 Hz** (et non 30) avec incrément de phase compensé : le flou se paie, la cadence ne se voit pas sur un dégradé | §7.11.3 |
| 48 | Palettes reprises du modèle : roue plein spectre violet → bleu → vert → orange → rose. L'état reste porté par la **vitesse** et l'**intensité**, pas par la teinte | §7.11.2 |
| 49 | Verre : brillance diagonale **animée** (~5 s le passage, uniquement sur surface active), vumètre en dégradé violet → bleu de la famille de l'aura, caret clignotant pendant la dictée | §7.5, §7.10.4 |
| 50 | Bulles : bandeau « TRANSCRIPTION PRÊTE » + durée de la dictée d'origine, et retour d'action en **toast superposé**. L'ancien libellé en ligne changeait la hauteur de la bulle à chaque clic et faisait refluer toute la pile | §7.9.7 |

**Aura — seconde passe de fidélité (26/07/2026, arbitrages utilisateur)**

| # | Correction | Section |
|---|---|---|
| 51 | **La roue tournait 5,5 fois trop lentement** : 50 s le tour au lieu des 9 s de la maquette, alors que la doc annonçait « ~12 s ». Erreur de calcul entre l'incrément de phase, la cadence de l'horloge et le coefficient. Recalé sur 9 s / 14 s, rapport de contra-rotation −9/14 | §7.11.4 |
| 52 | **Matériau toujours clair** (arbitrage utilisateur) ⇒ jetons `Glass.OnMaterial.*` et styles de boutons dédiés, indépendants du thème, sinon texte clair sur carte blanche en thème sombre | §7.10.11 |
| 53 | **Givre porté de ~0,33 à 0,76-0,92.** Au-dessus d'une interface dense on lisait le décor à travers la carte. Le seuil 4,5:1 était pourtant tenu : il se mesure sur une luminance moyenne et ne dit rien du détail haute fréquence qui transparaît | §7.10.11 |
| 54 | Lueur interne **blanche** en pied de plaque et non ombre noire — `0 -14px 26px rgba(255,255,255,.22) inset` dans la maquette. Le dégradé de givre assombrit déjà le pied | §7.10.11 |
| 55 | Bulles : aura **entretenue** et non impulsion, mais réservée à la **plus récente** — cinq bulles ouvertes feraient sinon tourner cinq flous en continu | §7.11.3 |
| 56 | Bulles : actions à gauche, fermeture isolée à droite ; durée poussée à l'extrême droite du bandeau. Tout aligner à droite donnait trois boutons de même poids, alors que fermer n'est pas de même nature | §7.9.7 |
| 57 | Badge : **égaliseur 4 barres** pendant l'écoute (retards 0/160/340/500 ms — en phase c'est un accordéon, décalées c'est une onde). Il ne mesure rien : il dit « le canal est ouvert » là où un vumètre à zéro dirait « ça ne marche pas » | §7.5 |
| 58 | Badge : légende rognée **par la tête** (`… ` devant, 46 caractères de queue, coupe reportée au premier espace). L'ellipse de fin gardait le début d'une phrase déjà dite et masquait les mots qu'on venait de prononcer | §7.5 |
| 59 | Badge : largeur minimale **animée** au démarrage de la parole (rapport 1,65 de la maquette), au lieu de sauter à la taille du texte au premier mot | §7.5 |
| 60 | Boutons de l'application en **rectangle arrondi** (rayon 13, hauteur 36) au lieu de capsules ; seule la fermeture de bulle reste ronde (28 × 28) | §7.10.3 |

**Saccades et arête dans la capsule (26/07/2026, signalé à l'usage) — même cause**

| # | Correction | Section |
|---|---|---|
| 61 | **Le badge se redimensionnait à chaque mot.** `SizeToContent="WidthAndHeight"` laissait la fenêtre suivre le texte partiel ; chaque redimensionnement reconstruisait toute la pile optique, refaisait le flou de l'aura et invalidait le rendu. **Mesuré : 562 ms de CPU sur 6 s.** | §7.5 |
| 61 bis | Première correction **trop brutale** : largeur figée pour toute la session. Elle supprimait bien les saccades, mais donnait une capsule pleine largeur avec trois mots dedans dès la première syllabe — la croissance ne se lisait plus. Version retenue : la cible est la largeur RÉELLE du texte, arrondie au **palier supérieur de 20 unités**, et l'on n'anime qu'au changement de palier. Une dizaine de transitions par dictée au lieu d'une par mot, croissance continue à l'œil | §7.5 |
| 62 | **L'arête verticale dans la capsule** : passé la largeur qu'avait le badge lors de l'échantillonnage, l'`ImageBrush` du fond (`TileMode.None`) ne peignait plus rien, d'où une marche nette. `BackdropCapture` retient la taille de la surface au moment de la capture, et le cadrage est ramené à l'échelle de la surface courante | §7.10.8 |
| 62 bis | **Première correction FAUSSE, et instructive.** Elle se contentait de gonfler le facteur de zoom. Or le zoom est appliqué autour du centre COURANT, alors que le cadrage enregistré est centré sur l'ANCIEN centre : agrandir un rectangle centré en 93 autour du point 184 le déporte vers la gauche, il couvre toujours aussi mal la moitié droite. L'arête est restée **exactement au même pixel**. Diagnostic par dérivée horizontale sur trois lignes sans texte : saut net à x = 221, soit 187 unités dans le verre — la largeur exacte à la capture. Correction : mettre le cadrage à l'échelle **axe par axe** (`v × k`), pas le zoom. Marge de 10 unités pour couvrir la quantification du cache de couches | §7.10.8 |
| 63 | Clé du cache de couches **quantifiée à 8 unités** : elle incluait la largeur au pixel près, si bien qu'un badge s'élargissant mot après mot reconstruisait givre, voile, biseau et les trois `ImageBrush` de réfraction à chaque image | §7.10.4 |
| 64 | Horloge du matériau à **24 Hz** (et non 30) : chaque rendu bâtit **huit** silhouettes ondulantes point par point, c'est le poste le plus lourd. Incrément de phase compensé. **Total : 562 → 156 ms sur 6 s**, soit 9,4 % → 2,6 % d'un cœur | §7.10.9 |

**Fenêtre de paramètres — refonte UI/UX sur maquette (26/07/2026, maquette fournie par l'utilisateur) — v1.5 → v1.6**

| # | Ajout / correction | Section |
|---|---|---|
| 61 | **Vocabulaire de contrôles unifié** : un booléen est un interrupteur, un choix court un sélecteur segmenté, un nombre borné un pas-à-pas, un élément de liste un jeton cliquable. Les cases à cocher, les champs numériques et les couples « liste + bouton Supprimer l'élément sélectionné » disparaissent. Tout est déclaré dans `Theme.xaml`, rien dans la fenêtre | §9.7 |
| 62 | **Barre d'état permanente** : pastille + état du moteur à gauche, « tout est traité localement » (promesse §1.1), accusé de sauvegarde à droite. La fenêtre n'a aucun bouton « Enregistrer » — sans cet accusé, rien ne disait que l'écriture avait eu lieu. Point de passage unique `SettingsWindow.Save()` | §9.7 |
| 63 | **Réglage de thème par application** (`appearance.theme` : Auto / Clair / Sombre). Windows ne sait pas le faire par application. N'affecte que les fenêtres classiques — badge et bulles gardent leur matériau clair (§7.10.11) — et repeint la barre de titre à chaud. Vérifié par mesure : luminance moyenne du contenu 178 en clair contre 27 en sombre, sur la même machine et le même fond | §9.4, §9.7 |
| 64 | **Aperçu vivant du badge** dans l'onglet Apparence : reflète l'opacité et la taille du texte en direct, halo compris. Seule `GlassSurface` d'une fenêtre classique — sans échantillonnage de fond elle rend son mode dépoli, exactement le rendu voulu au-dessus du panneau sombre. L'horloge de l'aura ne tourne que pendant que l'onglet est affiché, et est coupée explicitement à la fermeture | §9.4, §7.11.4 |
| 65 | **Curseur d'opacité mort sur son premier tiers** : l'UI descendait à 40 % alors que `BadgeWindow` borne le matériau à 60 %. Borne basse alignée sur le rendu | §9.4 |
| 66 | **La liste de termes techniques livrée par défaut compte ~60 entrées** : déroulée en entier, elle repoussait le tableau des corrections deux écrans plus bas. Bornée et défilante — et la zone défilante **relaie la molette** à la page en butée, sans quoi le défilement paraît bloqué (piège WPF classique : un `ScrollViewer` imbriqué ne fait pas remonter l'événement) | §9.6 |
| 67 | **Piège WPF évité** : la pastille de l'interrupteur coulisse par `ThicknessAnimation` sur `Margin`, jamais par un `ScaleTransform`/`TranslateTransform` déclaré en template (Freezable figé — voir correction n° 32). Chaque animation est **doublée d'un Setter** portant l'état statique : à l'ouverture, la case est déjà cochée et aucune transition n'a lieu | §9.7, §7.10.5 |
| 68 | Portion parcourue des curseurs et interrupteurs allumés : dégradé violet → bleu (`Glass.Accent.Gradient`), la famille du vumètre et de l'aura. L'aplat d'accent précédent se distinguait à peine du rail vide sur les deux thèmes | §9.7 |
| 69 | Barre de titre **native conservée**, contrairement à la maquette qui la redessine : elle porte le backdrop DWM, les gestes système et l'accessibilité — trois choses perdues pour 6 unités de hauteur gagnées | §9.7 |
| 70 | **« C'est très gris » (jugement utilisateur sur la première version)** — les cinq fills étaient bâtis sur une seule variable (`v = dark ? 0xFF : 0x00`), donc **tout** était un voile noir en thème clair : chaque niveau d'empilement descendait d'un cran vers le même gris. Séparés en **relief** (blanc : carte, champ, bouton, onglet actif) et **creux** (bleu-nuit : rails, pistes, survols). Corollaire : le survol d'une surface en relief la REMPLACE — d'où `Glass.Surface.Hover/Press`, sans quoi un bouton blanc vire au gris foncé sous la souris. Invisible en thème sombre, où les deux familles sont du blanc | §7.10.12 |
| 71 | **Scrim porté de 72-85 % à 97-99 %** : au-dessus d'un bureau sombre, 72 % de blanc sur du noir donne un gris à 220, pas du blanc. Le backdrop DWM ne fait plus que teinter la fenêtre — la lisibilité d'une fenêtre de réglages prime sur la démonstration d'optique. Vérifié au pixel : fond 236 (maquette 242), carte 249 (250), champ 254 (253), rail 229 (231) | §7.10.12, §7.10.7 |
| 72 | **Accessibilité** : un interrupteur dont le libellé tient sur deux lignes a un `Content` qui est un `StackPanel`, plus une chaîne — UI Automation n'expose alors **aucun nom**. Relevé par un inventaire automatisé des contrôles, corrigé par `AutomationProperties.Name` sur les cinq interrupteurs concernés, les cinq curseurs, les deux listes déroulantes, les champs de saisie et les pas-à-pas | §9.7 |
| 73 | Recette rejouable : 46 vérifications par UI Automation (bascule de chaque contrôle → relecture de `settings.json`), dont le garde-fou §4.4 et la restauration à l'identique de tous les réglages touchés | §9.7 |

**Retouche de la sélection au raccourci (lot 18, 26/07/2026)**

| # | Correction | Section |
|---|---|---|
| 74 | **Le plan posait deux gardes d'entrée qui s'excluent** : refuser la capture quand `FocusProbe` ne voit pas de champ éditable, *et* livrer en bulle le résultat d'une sélection en lecture seule (une page web). La première rend la seconde inatteignable. `FocusProbe` ne garde donc pas l'entrée — il choisit la **remise** (champ ⇒ injection, lecture seule ⇒ bulle) ; seule la console reste une garde d'entrée. Le cas « rien n'était sélectionné » n'a besoin d'aucune sonde : la sentinelle du presse-papiers le détecte positivement | §7.13.2 |
| 75 | **Les modificateurs du raccourci sont encore enfoncés au moment de la capture.** Le raccourci se déclenche sur l'appui ; avec le défaut `Ctrl + Alt + ²`, un `Ctrl+C` synthétisé aussitôt arrive en **`Ctrl+Alt+C`** dans l'application cible. Attente du relâchement de Maj/Alt/Win (§8.5) avant `SendInput` — la même que celle qui précède le `Ctrl+V` de l'injection, pour la même raison | §7.13.3 |
| 76 | **Un debounce global rendrait le second raccourci muet** pendant 250 ms après un appui sur le premier — précisément quand on enchaîne dictée et retouche. Debounce **par identifiant** de raccourci, comme `MOD_NOREPEAT` | §6.7 |
| 77 | **Deux raccourcis ne peuvent pas partager une combinaison** : `RegisterHotKey` échoue, mais avec le message du §6.4 (« déjà utilisée par une autre application »), faux et trompeur. Conflit interne détecté avant l'appel, message nommant le raccourci de VoxLocal en cause | §6.7 |

**Actions dictées (lot 19, 26/07/2026)** — les corrections 79 et 80 portent sur la voie
connector, abandonnée en 83 ; elles restent journalisées, elles ne sont plus applicables.

| # | Correction | Section |
|---|---|---|
| 78 | **`Glass.Chip` n'est pas un jeton de sélection, c'est un bouton de suppression** : son gabarit porte une croix, l'info-bulle « Cliquer pour retirer ce terme », et il vire au rouge au survol. Le plan prévoyait d'y lister les serveurs MCP — un clic pour *sélectionner* aurait donc annoncé une *destruction*. Les serveurs passent au **sélecteur segmenté** (§9.7 : choix court = segment), la suppression à un bouton `Glass.Button.Danger` explicite | §9.9 |
| 79 | **Le connector n'expose aucun `tools/list`** : les définitions d'outils sont chargées dans le contexte du modèle, jamais rendues à l'appelant. « Tester la connexion » est donc une requête ordinaire dont l'**allowlist est vide** (`default_config.enabled = false`) — le modèle voit les outils et peut les nommer, mais aucun n'est appelable, donc le test est sans effet de bord **par construction** et non par consigne | §7.14.3 |
| 80 | **Deux types de configuration d'allowlist, pas un** : `BetaMcpToolset.DefaultConfig` attend un `BetaMcpToolDefaultConfig`, les entrées par outil un `BetaMcpToolConfig`. Les intervertir ne compile pas — noté ici parce que la doc ne distingue que `default_config` et `configs` | §7.14.3 |
| 81 | **L'onglet paraissait mort (test terrain, 26/07)** — deux causes cumulées. (a) Dans l'état vide, la seule action était un bouton `Glass.Button.Ghost` : fond transparent, aucun contour, indistinguable d'une étiquette tant qu'on ne le survole pas. (b) L'interrupteur « Activer » était **cliquable puis refusé** faute de serveur, et son message d'explication était écrit dans l'éditeur de serveur — **replié tant qu'aucun serveur n'existe**, donc invisible au moment précis où il servait. Sept bascules en trois minutes, aucun retour à l'écran. Corrigé : bouton au style standard, état vide annoncé, interrupteur **grisé** tant qu'il ne peut rien produire, avec la raison dans sa propre légende | §9.9 |
| 82 | **Une bascule refusée réécrivait `settings.json` et journalisait « Actions MCP désactivées »** — sept fois pour sept clics, alors que rien n'avait jamais été activé. Un changement d'état qui n'en est pas un ne sauvegarde plus et ne journalise plus | §9.9 |
| 83 | **Décision D1′ — la voie connector est abandonnée après test terrain.** Le test de connexion rendait « aucun outil visible » sur Linear, et la mesure l'a expliqué : **467 jetons d'entrée**, soit le prompt nu — le serveur n'avait rien attaché faute de jeton valable. Le vrai défaut n'était pas là : le connector impose que **VoxLocal** détienne un identifiant par service, alors que l'utilisateur avait **déjà** autorisé des connecteurs MCP tiers dans son compte Claude. Deux surfaces d'autorisation disjointes, un lot OAuth complet à écrire, et une seconde autorisation à demander par service. La délégation au CLI Claude Code réutilise l'autorisation existante (`claude mcp list` → `✔ Connected`). **Retirés** : `McpCredentialStore` et ses tests, le registre de serveurs de `settings.json`, l'appel connector, `mcp-credentials.dat` | §7.14.1, §10.5 |
| 84 | **La liste des connecteurs de claude.ai n'est pas celle de Claude Code** : GitHub est connecté côté compte et **absent** de `claude mcp list` ; Gmail y figure en `Needs authentication`. Un onglet qui promettrait « vos connecteurs Claude » mentirait. Seul le rendu de `claude mcp list` fait foi, états compris | §7.14.3, §9.9 |
| 85 | **Une liste blanche n'est pas une barrière de sécurité.** Le connector faisait appliquer l'allowlist **par le serveur d'Anthropic** ; un processus local, lui, expose `Bash`, `Write` et `Edit` d'emblée, et un `permissions.allow` dans les réglages personnels de l'utilisateur — hors de notre contrôle — peut élargir ses droits. Ce qui tient, c'est le **refus explicite** : `--disallowedTools` nommant tout ce qui touche le disque, le réseau hors MCP ou délègue à un sous-agent, un refus l'emportant sur toute autorisation quelle qu'en soit la source. Plus un répertoire de travail fixe et vide, et aucun mode permissif | §7.14.4 |
| 86 | **`--strict-mcp-config` détruirait la fonctionnalité qu'il prétend sécuriser** : il ne garde que les serveurs passés par `--mcp-config`, donc supprime exactement les connecteurs du compte qui sont la raison d'être du lot. Le déterminisme vient de l'allowlist, pas du jeu de serveurs | §7.14.4 |
| 87 | **`claude` n'est pas un exécutable** : installé par npm, c'est `%APPDATA%\npm\claude.cmd`. Un `ProcessStartInfo` avec `UseShellExecute = false` sur « claude » échoue avec « fichier introuvable » et non « Claude Code n'est pas installé » — deux diagnostics très différents pour l'utilisateur | §7.14.7 |
| 88 | **Un refus silencieux se lit comme une panne (test terrain, 26/07)** : `Ctrl+Alt+²` sur une sélection vide rendait « Aucun texte sélectionné » **dans une notification de la zone de notification**, hors du regard. Trois appuis de suite, trois captures propres au journal, et la conclusion de l'utilisateur : « le raccourci n'ouvre pas la commande vocale ». D'où `FlashActivity` — le refus s'affiche 2,2 s sur le badge, là où l'utilisateur regarde déjà, sans points animés puisqu'un refus ne travaille pas | §7.13.5 |
| 89 | **`--allowedTools` n'est pas une liste blanche — mesuré.** `claude -p "ok" --output-format stream-json --allowedTools ToolSearch` rend un `init.tools` contenant toujours `Bash`, `PowerShell`, `Write`, `Edit`, `Read`… La même commande avec `--disallowedTools` les fait disparaître. L'allowlist **pré-approuve** (pas de demande de confirmation), la denylist **retire**. Toute la conception de la barrière reposait sur l'inverse | §7.14.4 |
| 90 | **Une denylist « disque » laisse la porte ouverte** : `Artifact` publie une page web, `CronCreate` programme une exécution future, `Workflow`/`Task`/`SendMessage` délèguent à d'autres agents, `RemoteTrigger` et `PushNotification` sortent de la machine. La règle devient « tout refusé sauf `ToolSearch` », **vérifiée à chaque appel** par le reçu `init` — seul contrôle qui survive à une version future du CLI ou à un `permissions.allow` personnel | §7.14.4 |
| 91 | **Les outils d'un connecteur de compte ne sont pas énumérables** : `claude mcp list` rend `✔ Connected` mais aucun outil ; l'événement `init` rend ces mêmes serveurs en `pending`, avec **zéro** de leurs outils dans `tools` — ils sont chargés à la demande via `ToolSearch`. L'onglet ne peut donc pas se remplir tout seul : la liste s'obtient par un **appel de découverte** conduit par le modèle, mise en cache dans `settings.json` et rafraîchie par bouton. « Connected » = joignable, pas chargé | §7.14.3 |
| 92 | **Le reçu `init` abandonnait TOUS les appels (trouvé avant l'utilisateur, 27/07)** : la denylist des outils intégrés ne touche pas les serveurs MCP, et un serveur **stdio charge ses outils d'emblée** (contrairement aux connecteurs de compte, différés). Les trois outils de `keyword-planner` restaient donc dans `init.tools`, où le reçu les voyait comme inattendus — « Action annulée par sécurité », à chaque appel, sans qu'aucun outil n'ait servi. Correction : refuser **nommément** tout serveur du relevé qui ne fournit aucun outil autorisé. Mesuré après correction : `init.tools` vaut exactement `["ToolSearch"]` | §7.14.4 |
| 93 | **La découverte refusait le serveur qu'elle découvrait (audit du 27/07)** : la correction 92 refuse nommément tout serveur du relevé « qui ne fournit aucun outil autorisé » ; l'appel de découverte ayant par construction une allowlist **vide**, elle les refusait **tous**, cible comprise. Mesuré : `ToolSearch` → « No matching deferred tools found », aucun texte produit, `result` vide → `Unreadable` → « Réponse inattendue ». Sans ce refus : **52 outils Linear en 62 s**. La correction 92 avait réparé les appels 1 et 2 et cassé la découverte dans le même geste — et comme la découverte les précède obligatoirement, la fonctionnalité entière était morte, bouton ⚡ Agir jamais affiché | §7.14.3, §7.14.7 |
| 94 | **Le reçu `init` est aveugle aux outils MCP — la règle 5 promettait ce qu'elle ne pouvait pas tenir** : avec `--settings '{"permissions":{"allow":["mcp__claude_ai_Linear__list_teams"]}}'` et `--allowedTools ToolSearch`, l'outil **s'exécute**, `permission_denials` est vide, et `init.tools` vaut toujours `["ToolSearch"]`. Les schémas MCP sont différés : ils n'entrent jamais dans `init.tools`. La garantie « l'appel 1 ne peut rien écrire » dépendait donc des réglages personnels de Claude Code. Le reçu couvre les outils **intégrés**, et rien d'autre | §7.14.4 |
| 95 | **Le refus nominal ferme ce que le reçu ne voyait pas** : `--disallowedTools mcp__claude_ai_Linear__save_issue` bat un `permissions.allow` portant sur ce même outil — il disparaît jusque des résultats de `ToolSearch`. Mesuré sur 52 outils connus dont 3 autorisés : 49 refusés, **1 917 caractères** de ligne de commande, aucune écriture malgré l'`allow` hostile. Effet de bord instructif : privé de `save_issue`, le modèle a proposé `create_issue`, **qui n'existe pas** — d'où l'obligation de donner les outils d'écriture par leur **nom dans le prompt** et de vérifier la proposition contre le cache | §7.14.4, §7.14.5 |
| 96 | **Le repli « appel autonome » de l'appel 2 était du code mort** : `--resume` sur une session inconnue rend un code 1, **aucun** événement `init`, et un `result` de sous-type `error_during_execution` **sans champ `result`** → texte vide → `Unreadable`. Or le repli n'était armé que sur `Failed`. L'utilisateur perdait l'action qu'il venait de confirmer, avec « Réponse inattendue de l'agent. » | §7.14.5 |
| 97 | **`--json-schema` existe (2.1.218) et périme le piège 8** : la proposition est contrainte comme au §7.12, `arguments` compris. Corollaire mesuré : le drapeau **ajoute `StructuredOutput`** à `init.tools` — l'attendre inconditionnellement perdrait la détection d'un ajout futur, ne pas l'attendre du tout ferait abandonner tous les appels de proposition | §7.14.4, §7.14.7 |
| 103 | **« ACTION EXÉCUTÉE » sur une action qui n'a pas eu lieu (test terrain du 27/07)** : `Action : terminée (112 caractères rendus)`, aucune alerte, bandeau vert — et aucune issue créée ni modifiée dans Linear. `AgentStatus.Ok` ne veut dire que « le CLI a rendu du texte », et le prompt demande lui-même au modèle de *raconter* un échec en une phrase : un échec sort donc avec le même code qu'un succès. Le succès d'une opération ne se lit pas dans la prose — il se lit dans le flux : l'outil confirmé a-t-il été appelé, et son `tool_result` porte-t-il `is_error` ? Nouveau statut `ToolFailed`, bandeau « ACTION NON EXÉCUTÉE », exclu du repli automatique. Troisième cas du même lot où l'interface affirmait ce que le code ne savait pas (cf. 100 et 101) — d'où la règle transverse : **ne jamais afficher une affirmation dont on n'a pas le signal** | §7.14.9 |
| 102 | **« C'était super lent, je le fais plus vite à la main » — et le coupable n'était pas celui qu'on croyait.** Sans `--model`, le CLI emploie le modèle de SESSION : ici `claude-opus-4-8`. Mesuré, même prompt, même allowlist de 38 outils, même refus nominal : **107-112 s** en Opus contre **36 s** en `sonnet` + `effort low` — avec le **même nombre d'appels d'outil** (10-11) et les **mêmes identifiants résolus**. Ce n'étaient donc ni le réseau, ni les allers-retours MCP, ni la largeur de l'allowlist : c'était le modèle, et il n'avait jamais été choisi. Une fonctionnalité dont la latence dépend d'un réglage qu'on ne passe pas n'a pas de latence, elle a une loterie | §7.14.8 |
| 101 | **La garde de divergence a sauté au PREMIER passage réel, et son message était inexploitable** : « les arguments réellement passés diffèrent de ceux confirmés » ne dit pas *sur quoi*, donc ne se vérifie pas. Le journal porte désormais les **noms** des champs divergents (`state`, `description`…) — et eux seuls. Un nom de champ est de la structure, pas de la donnée : il ne révèle rien de ce que l'utilisateur a dicté, et §13 interdit les valeurs, pas la forme | §7.14.5, §13 |
| 100 | **« J'ai eu une confirmation que le ticket allait être créé, mais je ne l'ai jamais retrouvé » (test terrain du 27/07)** — et le ticket n'existait pas, à raison : le journal montre `proposition en attente de confirmation` sans reprise de session, donc « Exécuter » n'a jamais été cliqué. Le code a fait exactement ce qu'il devait ; c'est l'INTERFACE qui a menti, pour trois raisons cumulées : le résumé était rédigé par le modèle à la première personne au futur (« Je vais créer une issue… »), qui se lit comme un compte rendu ; le corps de la bulle ne portait aucune marque d'attente ; et un bandeau « CONFIRMER · save_issue » ne l'emporte pas sur quatre lignes de prose affirmative. Corrigé sur les trois plans — résumé exigé à l'**infinitif**, ligne « ⏸ RIEN N'EST ENCORE FAIT » en tête du texte, et bouton libellé « **Exécuter maintenant** ». Second enseignement du même test : l'appel 1 a duré **107 s** et l'utilisateur a conclu à une panne — d'où le **compteur de secondes** dans la bulle et sur le badge. Une attente muette est indiscernable d'un plantage, et des points animés ne prouvent rien | §7.14.5, §7.14.6 |
| 99 | **Le parcours complet, mesuré de bout en bout (27/07, ticket réel créé)** : découverte **67 s** / 52 outils ; appel 1 **112,6 s**, 12 tours, 11 appels d'outil ; appel 2 **28,4 s**. Trois enseignements : (a) le défaut de 120 s laissait **7 s** de marge à l'appel 1 — porté à 240 ; (b) l'appel 1 est de loin le plus long, parce qu'il **résout les identifiants** (équipe, cycle en cours, assigné, statut) avant de proposer — c'est précisément ce qui rend les arguments épinglables ; (c) les arguments réellement passés étaient **identiques** aux arguments confirmés, la garde de divergence n'a rien signalé | §7.14.4, §7.14.6 |
| 98 | **La confirmation portait sur un nom d'outil, pas sur une opération** : `save_issue` étant un *upsert*, confirmer « crée un ticket » autorisait aussi « réécris ou ferme un ticket existant », et les arguments — jamais montrés, jamais figés — étaient recomposés librement à l'appel 2, dans une session contenant du contenu tiers lu à l'appel 1. Les arguments sont désormais épinglés à l'appel 1, **affichés**, réinjectés verbatim, et l'appel réellement passé est **relu dans le flux** : une divergence devient visible. Visible, pas impossible — la parade préventive (`PreToolUse`) est hors périmètre et notée comme telle | §7.14.5 |

**Correction IA automatique des dictées (lot 20, 27/07/2026)** — écarts entre le plan
(`docs/PLAN-20-CORRECTION-IA-DICTEE.md`) et ce que l'implémentation a révélé.

| # | Correction | Section |
|---|---|---|
| 104 | **La session n'avait aucun jeton d'annulation — le piège 1 du plan promettait donc quelque chose d'inapplicable.** « L'appel réseau est lié au token d'annulation de la session » supposait qu'il en existât un : `Cancel()` se contentait de poser `_cancelled` puis d'appeler un `EndSession` déjà neutralisé par son `Interlocked`. Échap pendant `Processing` aurait laissé l'appel courir jusqu'au bout de son délai, et la fin de session avec lui — exactement la vérification n° 4 de la recette. D'où `_sessionCts`, créé à chaque `TryStart`, annulé par `Cancel()`, lié à celui du délai. Un jeton libéré en fin de session peut encore être annulé par un Échap tardif : le `Cancel()` est donc protégé de l'`ObjectDisposedException` | §7.15.5, §7.15.6 |
| 105 | **Le « délai dédié » du plan ne l'était qu'à moitié** : `GetClient` met un client SDK en cache, dont le `Timeout` était calculé sur `ai.timeoutSeconds` — celui de la RETOUCHE. Deux réglages nominalement indépendants, un seul client : régler la retouche à 5 s aurait coupé toutes les corrections à 5 s, et le réglage de correction n'aurait servi qu'à raccourcir. Le client prend désormais le **maximum** des deux, et le délai court est tenu par le jeton de chaque appel — le seul endroit où un délai *par appel* peut vivre. Corollaire : le pas-à-pas du délai invalide le client, sinon un client déjà construit garde l'ancienne borne | §7.15.5 |
| 106 | **Le prompt interdit la reformulation ; une interdiction n'est pas une garantie.** Le plan s'en remettait entièrement au prompt et à la recette terrain (son piège 3). Ajouté : `IsPlausibleCorrection`, qui écarte une réponse tombée sous la moitié ou passée au-delà du double de l'original — un résumé ou un développement, plus une correction. Bornes volontairement larges (elles n'attrapent que le grossier) et marge additive pour les textes courts, où un accent pèse proportionnellement lourd. Une réponse écartée suit le fail-open, donc le pire cas d'un faux positif est le texte brut, jamais une perte | §7.15.3 |
| 107 | **Un délai réglable seulement dans `settings.json` n'est pas réglable** : le plan ne prévoyait dans l'onglet IA que l'interrupteur, le sélecteur de modèle, la note et le consentement. Or le piège 8 du même plan demande à l'utilisateur de **mesurer** sa latence et de réexaminer le défaut — arbitrage impossible sans éditer un fichier JSON à la main. Ajout d'un pas-à-pas `− 10 s +` (§9.7 : nombre borné = pas-à-pas), aligné sur les bornes 5..30 de `Sanitize` pour ne pas rejouer le défaut d'Annexe D 65 (un curseur dont un tiers de la course ne produit rien) | §7.15.5, §9.8 |
| 108 | **« J'ai demandé une réponse au message, l'IA m'a rendu le même message réécrit » (test terrain du 27/07)** — et c'est nous qui le lui avions interdit. Mesuré : sélection de 133 caractères, instruction de 32, sortie de 128 en 3,1 s ; la chaîne a parfaitement fonctionné. Le prompt système du §7.12.2 porte « **Ne transforme pas un message en réponse à ce message** » et « **n'y réponds pas** » : le prompt système l'emporte toujours sur l'instruction utilisateur, le modèle a obéi, et le seul travail encore autorisé était de retoucher. Ces règles datent du lot 17, écrites pour une bulle de **dictée** — le texte y est la voix de l'utilisateur. Le lot 18 a branché le **même service, inchangé**, sur le texte d'**autrui** sans rouvrir le prompt : réutiliser une brique « telle quelle » n'est gratuit que si ses hypothèses tiennent encore. Cause profonde : la garde anti-injection (légitime, porte sur le TEXTE) et la contrainte de tâche (indue, porte sur ce que le modèle doit faire) étaient écrites dans une même règle. Séparées ; seule l'INSTRUCTION a autorité | §7.12.2, §7.13.4 |
| 109 | **Autoriser la rédaction rendait la remise destructrice** : une réponse rédigée qui « remplace la sélection » écraserait, dans un éditeur de courriel, le message cité que l'utilisateur venait de sélectionner — il demandait une réponse, pas la perte de l'original. Le modèle **classe donc son propre travail** (`kind` ∈ `retouche` \| `redaction`, sortie structurée, coût nul) : il est le seul à savoir ce qu'il vient de faire, là où deviner côté client à partir des mots de l'instruction serait une heuristique. Une rédaction part **toujours** en bulle, test placé avant celui de la cible. `TryReadOutput` est pure et publique — elle décide d'un écrasement de texte (même leçon qu'en 92-93) — et retombe sur `retouche` dès que le champ manque ou est inconnu : le défaut sûr est le comportement historique, et le seul cas destructeur exige une valeur explicitement reconnue | §7.13.4 |
| 110 | **La bulle disait « TRANSCRIPTION PRÊTE » sur un texte revenu du réseau.** `HandOffSelectionRewrite` créait une bulle ordinaire : le marqueur permanent promis au §7.12.1 n'a **jamais** été posé sur aucun des deux chemins du §7.13, depuis le lot 18. Une promesse de confidentialité tenue par le code mais pas par l'affichage ne vaut rien — c'est l'affichage que l'utilisateur lit. Corrigé par un état `_aiOrigin` **distinct** de `_rewritten` : bandeau permanent, mais **pas** de bouton « Annuler la retouche », puisqu'il n'existe aucun texte antérieur à restaurer et qu'il rendrait exactement le même texte. Trois chemins composaient ce libellé chacun de leur côté et deux ignoraient le nouvel état — d'où un point de vérité unique, `RestingLabel` | §7.12.1, §7.13.4 |

| 111 | **La bulle coupait la réponse à 150 caractères** — « Je reste à … » sur les 223 produits. Le plafond n'était pas faux, il était **calibré pour une autre charge** : une transcription dictée, qu'on relit en connaissant son contenu. Une réponse rédigée (§7.13.4) se lit **avant** d'être insérée ; la tronquer oblige à l'insérer à l'aveugle pour la découvrir, ou à survoler pour une info-bulle. Le débordement est désormais traité par la **hauteur** (la bulle grandit, puis défile à 264 px) et non par la troncature, qui remonte à 1500 et ne sert plus que de filet. Enseignement transverse : un lot qui change la **nature** de ce qui transite doit rouvrir les bornes dimensionnées pour l'ancienne — comme le prompt du §7.12.2 avait dû l'être (108) | §7.9.3 |
| 112 | **Éditer le texte d'une bulle était réputé impossible ; c'était vrai d'un champ PERMANENT, pas d'une édition bornée.** La règle « `WS_EX_NOACTIVATE` partout, jamais d'`Activate()` » (§7.9.3) est ce qui rend « Insérer » trivial, et elle interdisait tout clavier — d'où l'instruction dictée du §7.12.2. Levée le temps d'une édition seulement, déclenchée par un **clic simple** (aucun bouton : `_dragArmed` encore armé au relâchement dit déjà « la souris n'a pas bougé », la distinction du §7.9.4 servait déjà au glisser-déposer). Trois conditions rendent la levée sûre : lire `GetForegroundWindow()` **avant** toute activation (après, la cible est perdue) ; ne déclencher que par un clic, car `SetForegroundWindow` n'est accordé qu'au processus ayant reçu la dernière entrée ; et **ne reprendre le premier plan en sortie que si la bulle l'a encore** — sinon un utilisateur parti dans une troisième application se le fait arracher, soit exactement le vol de focus que la règle combat | §7.9.3, §7.9.4 |
| 113 | **La correction automatique du lot 20 n'a jamais fonctionné une seule fois — un paramètre incompatible avec son propre modèle par défaut.** `effort` et le thinking adaptatif datent de la génération 4.6 ; `claude-haiku-4-5` lui est antérieur et l'API y **refuse** `effort` (400). Or la décision D3 avait choisi Haiku *pour la latence* tout en envoyant `Effort.Low` : onze appels, onze `AnthropicBadRequestException`, mesurés au premier passage du harnais. Le fail-open du §7.15.2 a parfaitement joué son rôle — texte brut livré, ligne de journal, aucune notification — et c'est précisément ce qui a rendu la panne **invisible** : un mode dont l'échec est silencieux par conception ne se signale jamais tout seul, il ne peut être constaté que par une mesure. Deux amplificateurs : `AvailableModels` est **commune** aux trois réglages, donc le même défaut dormait dans la retouche (qui n'y échappait que par la grâce de son défaut Sonnet 5) et dans « Tester la clé », où il aurait annoncé une **clé invalide sur une clé bonne** — le pire des trois symptômes, puisqu'il envoie l'utilisateur réparer ce qui n'est pas cassé. Corrigé par `AiRewriteService.SupportsEffort`, fonction **pure** appliquée aux trois points d'appel, en liste **noire** (un modèle inconnu est présumé moderne, ce qui vaut de tout ce qui sort depuis la 4.6). Enseignement : un réglage n'est pas une propriété du produit mais du **couple (modèle, paramètre)** — une liste de modèles offerte à l'utilisateur est une matrice de compatibilité, et elle se teste | §7.15.6 |
| 114 | **Le protocole de mesure du piège 8 ne pouvait pas mesurer ce qu'il visait, et la moitié de la recette ne demandait pas de micro.** Le §7.15.7 exigeait de chronométrer « raccourci relâché → texte au curseur, avec et sans, sur les mêmes phrases » : un temps de réaction humain pèse 200-300 ms sur chaque borne contre un seuil de 2 500, et « les mêmes phrases » est irréalisable — deux dictées produisent deux audios, donc deux durées de décodage, et la comparaison appariée mélange les deux effets. Or l'appel est **synchrone** dans le thread de finalisation : sa durée, déjà journalisée à la milliseconde, **EST** le surcoût. La mesure se lit donc dans le journal et le bras témoin disparaît — dix dictées au lieu de vingt, et plus juste. Second constat du même mouvement : trois des sept vérifications (corrige-t-il, abîme-t-il un texte propre, en combien de temps) portent sur le **comportement du modèle**, pas sur la plomberie du bureau, et ne demandent qu'un texte en entrée — d'où `--selftest-correction` (`Services/CorrectionSelfTest.cs`), qui les déroule en vingt secondes et a trouvé 113 avant qu'un micro soit branché. Une recette qui mélange « ce qui exige des mains » et « ce qui exige seulement un texte » retarde la seconde moitié au rythme de la première. **Mesure du 28/07/2026** : médiane **1 229 ms** sur onze appels (min 913, max 2 598), `claude-haiku-4-5`, 73 termes de vocabulaire — sous le seuil des 2 500 ms. Les trois textes déjà propres sont rendus **caractère pour caractère** (piège 3 tenu) et les deux erreurs hors de portée d'un correcteur sans audio restent inchangées : le modèle n'invente pas | §7.15.7 |
| 115 | **La prise en main des fenêtres flottantes (v1.8), et l'ordre qu'elle a imposé.** Trois choix ne sont pas interchangeables. (a) **Le contenu rétrécit, pas la fenêtre** : `DragMove()` entre dans la boucle modale de Windows, qui suit la souris à partir du rectangle saisi *à l'appel* — redimensionner en cours de boucle fait dériver le contenu sous le curseur, et coûterait en prime une passe de layout, une pile optique reconstruite et un échantillon de fond périmé, soit exactement le poste de coût mesuré au §7.5 quand la capsule suivait le texte mot à mot. (b) **L'échelle est posée sur le PLAN, pas sur la surface** : `RootScale` ne porte que le verre, l'`AuraLayer` est son frère — réduire la surface seule laisserait le halo à sa taille pleine, décollé de la carte. (c) **Le rééchantillonnage du fond s'ordonnance DANS la repousse** : l'extinction de ~60 ms qu'exige le §7.10.8 était jouée après le déplacement, à pleine taille, et se lisait comme un clignotement ; elle est devenue le temps mort du geste — échelle rendue à 1 pendant l'extinction pour que la copie GDI voie la géométrie **finale**, puis ramenée au format de préhension et rendue à 1 par le ressort **pendant** le fondu de retour. Intervertir (c) donnerait un décor agrandi et décentré dans la réfraction de bord. Origine de la réduction = **point de préhension**, seule origine qui laisse le pixel sous le curseur là où il est ; une contraction vers un point intérieur envoie le rectangle dans lui-même, donc rien ne peut sortir de la fenêtre | §7.10.13 |
| 116 | **Un déplacement ne coûte pas ce qu'on croit — et le repos non plus.** Une fenêtre à couches ne re-rend pas son contenu quand elle bouge : le coût d'un déplacement, c'est ce qui tourne *par ailleurs*. Or les deux horloges les plus chères tournaient précisément pendant le geste : l'ondulation de silhouette de `GlassSurface` à 24 Hz (huit `StreamGeometry` par image, §7.10.9), portée à son maximum par le survol du bouton de la souris, et l'horloge d'aura à 20 Hz avec son `BlurEffect`. Aucune ne raconte rien pendant un déplacement — la fenêtre bouge déjà. D'où `SetMotionSuspended(bool)`, qui **conserve la phase** au lieu d'éteindre : rien ne disparaît, rien n'est recalculé. **Constat non corrigé du même examen** : ces deux horloges ne s'arrêtent JAMAIS sous une bulle au repos. `OnPulse` ne se coupe que si `Wobble < 0,03` **et** `AuraEnergy < 0,01`, et `AuraLayer.OnTick` que si `Energy < 0,005` — or une bulle au repos vaut 0,44 (la plus récente) ou **0,16** (les autres). Le « halo figé à 0,16 » du §7.11.3 est donc figé d'intensité, pas de mouvement : cinq bulles ouvertes font tourner **dix** horloges en continu, et l'écart assumé du §7.10.1 (« ces surfaces sont statiques et n'invalident rien au repos ») ne décrit pas le code. La primitive du correctif existe désormais ; son branchement — geler une bulle non récente après la fin de sa transition d'énergie, dégeler au survol — reste à faire et à mesurer | §7.10.13, §7.11.3 |
| 117 | **« Ça saccade un peu entre les deux tailles » (test terrain du 28/07, premier essai réel).** Le point 3 avait suspendu les horloges de rendu — et il avait raison, mais il ne pouvait pas suffire : il traite le coût *par seconde*, or ce qui saccadait était l'**animation d'échelle elle-même**. Deux postes, un par bout du geste. À la **prise** : l'`AuraLayer` porte un `BlurEffect` gaussien de rayon ~22 ; un flou n'est pas une transformation, il se recalcule à chaque échelle, donc à chaque image des 180 ms. Au **relâchement** : `Reseat` enchaînait `Materialize(320)`, qui anime `Refraction` — propriété `AffectsRender` — pendant que le ressort de repousse tournait ; chacune de ses ~19 images reconstruisait les huit `StreamGeometry` de `GlassSurface.OnRender`. Corrigé par `CacheMode = BitmapCache` sur le plan pour toute la durée du geste (le sous-arbre est rastérisé une fois, le ressort met à l'échelle une image) **et** par la suppression du `Materialize` sur ce chemin : la réfraction n'avait pas bougé, seule l'image de fond avait changé, et `RefreshBackdrop` l'affiche en une passe. Enseignement : suspendre ce qui tourne **en continu** ne dit rien de ce que coûte une animation **ponctuelle** — un `Effect` et une propriété `AffectsRender` sont invisibles à une comptabilité en hertz | §7.10.13 |
| 118 | **Le repli en jeton ne pouvait pas être joué au même endroit que la réduction.** Masquer la rangée d'actions pendant un déplacement (demande utilisateur du 28/07 : « qu'elles soient encore plus petites ») passe par `Visibility.Collapsed`, donc par `SizeToContent="Height"`, donc par un **redimensionnement de fenêtre** — exactement ce que le point 1 interdit à l'intérieur de la boucle modale de `DragMove()`. Résolu par le calendrier et non par la mécanique : le repli est joué **avant** l'entrée dans la boucle et défait **après** en être sorti, si bien que la boucle démarre sur un rectangle déjà replié et n'a rien à subir. Deux propriétés rendent le tour indolore — la hauteur change par le bas (`Top` immobile, donc la poignée reste sous la main), et le dépliage tombe dans l'extinction de 60 ms du point 4, donc il ne se voit pas. `UpdateLayout()` est obligatoire : sans lui la mesure est différée à la première image, c'est-à-dire dans la boucle | §7.10.13 |
| 119 | **« Quand je relâche et qu'elle grandit, il y a un clignotement glitch » (test terrain du 28/07, second essai).** La correction 115 avait ordonnancé l'extinction du §7.10.8 *dans* la repousse en pariant qu'elle s'y lirait comme le temps mort du geste. Le pari était faux, et il l'était par construction : ~60 ms d'invisibilité totale plus 140 ms de fondu font **200 ms d'absence** d'une fenêtre `Topmost` claire au-dessus d'un éditeur sombre — l'envelopper dans une animation ne la cache pas, ça la déplace. **Une extinction ne se déguise pas, elle se supprime.** Elle n'existait que parce que `BackdropSampler` fait un `StretchBlt` du DC écran : fenêtre visible ⇒ elle se photographie elle-même. Or Windows sait retirer une fenêtre d'une **capture** sans la retirer de l'**écran**. Vérifié avant d'être adopté, sur une fenêtre à couches capturant son propre rectangle : sans affinité **100 %** de ses pixels dans la copie, `WDA_EXCLUDEFROMCAPTURE` posée **0 %**, affinité retirée **100 %** — et l'exclusion est effective **sans attendre** de composition (0 `DwmFlush` suffisait déjà ; celui qui reste coûte ~13 ms et achète une garantie plutôt qu'un pari). Conséquences en cascade : plus d'extinction nulle part, donc le rééchantillonnage se place **après** le ressort au lieu d'être enchevêtré dedans, donc les deux sauts d'échelle qui servaient à lui montrer la géométrie finale disparaissent — la correction a retiré du code au lieu d'en ajouter. Le même clignotement disparaît du chemin `NotifyLayoutChanged` (§7.12.5, piège 2), où il sévissait depuis le lot 17 sans avoir jamais été nommé | §7.10.8, §7.10.13 |
| 120 | **« J'attrape la bulle pour la dragguer et elle disparaît » (test terrain du 28/07) — et le code faisait exactement ce qui était écrit.** Le journal a tranché en deux lignes : `Bulle de note affichée (64 caractères)` puis `Bulle déposée par glisser-déposer (64 caractères)`. C'était le **second** geste du §7.9.4, `DoDragDrop`, avec un dépôt accepté (`Copy`) — donc le texte est parti dans la cible et `bubble.closeAfterUse` a fermé la bulle. Aucun bug, rien de perdu. Le défaut est ailleurs : la prise faisait **18 px sur 376**, l'auteur de l'application l'a manquée, et manquer la prise ne rate pas le geste — ça **consomme la bulle**. Une cible que son propre auteur manque est trop petite ; une sanction destructrice pour un écart de quelques pixels est disproportionnée. Toute la carte déplace désormais, sauf le texte et les boutons. Deux corollaires découverts en l'écrivant, chacun capable de casser l'autre geste : (a) l'appui doit **armer** au lieu d'engager — au seuil système, celui que le glisser-déposer du texte utilisait déjà —, sans quoi un simple clic sur le verre détache la bulle de l'empilement et fait clignoter le repli du §7.10.13 ; (b) l'appui sur le texte doit être marqué `Handled`, sinon il remonte à la surface qui arme *aussi* le déplacement et le premier des deux à franchir son seuil l'emporte, soit un comportement aléatoire. Le marquage se fait **avant** le contrôle de `ButtonState` — un arbitrage entre deux gestes ne peut pas dépendre d'une condition qui décrit le périphérique — et c'est le test qui l'a imposé, en échouant sur un appui synthétique où l'état du bouton vaut `Released`. Troisième piège, silencieux : `Cursor` est **héritée**, donc `SizeAll` sur la surface l'aurait donné aux boutons, qui se seraient annoncés comme des prises | §7.9.4, §7.10.13 |
| 121 | **Vingt-cinq boutons en permanence au-dessus du travail de l'utilisateur** (demande du 28/07 : « ne pas trop surcharger l'écran »). Cinq actions par bulle, cinq bulles au plafond (§7.9.6). La rangée est désormais **repliée** au repos et révélée au survol — `Collapsed` et non `Hidden`, sinon on remplace des boutons par une bande vide et l'écran n'est pas moins chargé. Trois pièges, dont deux invisibles à la relecture. (a) **L'oscillation révèle/cache n'existe pas, et ce n'est pas de la chance** : la pile ancre le bord bas, donc une bulle empilée grandit vers le haut ; une bulle détachée garde son `Top`, donc elle grandit vers le bas — dans les deux cas le nouveau rectangle contient l'ancien, le curseur ne peut pas se retrouver dehors du fait de la révélation. Inverser l'ancrage de la pile réintroduirait le défaut, et rien dans `Layout()` ne le dit. (b) **Le toast partage la rangée 3** : rangée repliée, il en devient le seul occupant et redéfinit la hauteur de la carte — soit exactement le défaut que le §7.9.7 l'avait introduit pour supprimer. Il fait donc partie des quatre états qui forcent l'affichage, avec l'occupation, l'édition et la proposition en attente (§7.14.5 — « Exécuter maintenant » EST le message ; une confirmation invisible n'est pas une confirmation). (c) Le point de décision est **unique** et branché sur `SetStatus`, dénominateur commun par lequel ces quatre bascules passent déjà pour écrire leur bandeau ; quatre appels dispersés auraient laissé le prochain état ajouté oublier le sien. **Enseignement de calendrier** : cette demande n'était pas payable une heure plus tôt — tout changement de hauteur passe par `NotifyLayoutChanged`, donc par un rééchantillonnage qui, avant l'Annexe D 119, éteignait la fenêtre 200 ms. Révéler au survol aurait fait clignoter chaque bulle survolée. Une correction de confort en a rendu une autre possible | §7.9.7 |
| 122 | **Deux gestes ne peuvent pas se partager les mêmes pixels.** « Rendre toute la carte déplaçable » (demande du 28/07) et le glisser-déposer OLE du texte revendiquaient la même surface ; il a fallu en retirer un. Le choix n'était pas arbitraire : le §7.9.4 notait **depuis l'origine** que le dépôt OLE n'est pas universel (Windows Terminal, plusieurs applications Electron l'ignorent silencieusement) et que « Insérer » existe parce que `Ctrl+V`, lui, marche partout. Le geste retiré est donc le moins fiable des deux — et c'est celui qui, manqué, fermait la bulle (Annexe D 120). Corollaire : l'édition passe du clic simple au **double-clic**, le clic simple étant devenu l'amorce du déplacement. Les deux ne se disputent rien (un double-clic ne franchit aucun seuil de glissement) mais le premier de ses deux clics arme un déplacement qui ne partira jamais — d'où un désarmement explicite à l'ouverture de l'édition, sans quoi un mouvement de souris juste après ferait décoller la carte. Et puisqu'un double-clic ne s'annonce pas tout seul, le texte prend un **creux au survol** (`Glass.OnMaterial.Well`, bleu-nuit à 11 % — un gris neutre paraîtrait sale sur un matériau bleuté, §7.10.12), peint DERRIÈRE le texte et non en fond de celui-ci : animer l'opacité d'un parent ferait pâlir le texte avec lui. Marges négatives, pour que le creux respire sans déplacer une ligne | §7.9.3, §7.9.4 |
| 123 | **« Elle s'ouvre trop brutalement et se ferme trop brutalement » — la révélation du 121 changeait la hauteur d'un coup.** `Collapsed` ↔ `Visible` est un saut de mise en page, et l'opacité seule ne l'adoucit pas : c'est la HAUTEUR qu'il faut animer. Trois conséquences qu'on ne voit qu'en le faisant. (a) **Détente et non ressort** — `SizeToContent` fait suivre la fenêtre, donc chaque dépassement d'un ressort est un redimensionnement de fenêtre pour rien ; c'est la leçon déjà tirée au §7.5 pour la largeur du badge, et elle vaut identiquement ici. (b) **Le reflux de la pile doit suivre chaque image, le rééchantillonnage du fond surtout pas** : le premier ne coûte qu'un `SetWindowPos` par bulle, le second un `StretchBlt` plus un `DwmFlush`, soit ~14 ms sur les 16 d'une image. D'où deux canaux distincts — `SizeChanged` porte le reflux, la fin d'animation porte l'échantillon. Sans le premier, une carte qui grandit dépasserait le bas de la zone de travail pendant toute l'animation puis sauterait à sa place à la dernière image. (c) **La hauteur est RELÂCHÉE à l'arrivée** (`Height = NaN`) : la laisser tenue par l'animation épinglerait la rangée à la valeur mesurée ce jour-là, et « Annuler » apparaissant après une retouche — ou le `WrapPanel` du §7.12.5 passant à deux lignes — serait rogné par une hauteur figée avant lui. La hauteur naturelle est donc **remesurée à chaque ouverture**, jamais mise en cache | §7.9.7 |
| 121 | **Rien ne distinguait « je dicte » de « je parle à l'IA » — même micro, même badge, même halo** (demande utilisateur du 28/07). Les deux raccourcis du §6.7 passent par la même machine à états, donc par les mêmes palettes : jusqu'à l'appel réseau, deux à trois secondes plus tard, l'écran montrait strictement la même chose. Corrigé par une **seconde roue conique** (`SpectrumAction`, arc chaud resserré) et **un seul** commutateur — `TranscriptionSession.IsInstruction`, l'inverse d'`addToHistory`, qui porte déjà exactement ce sens depuis le §7.12.3 et que la garde du §7.15 lit déjà. Inventer un drapeau « mode action » de plus aurait créé une seconde définition de la même chose, vouée à diverger. **Un piège d'ordonnancement au passage** : `_addToHistory` était affecté dans le bloc « réinitialisation complète », donc **après** `TryTransition(Listening)` — or le badge lit le drapeau *sur l'événement d'état*, et aurait donc peint la session **précédente** (une dictée ordinaire suivant une retouche serait partie en orange, et inversement). L'affectation remonte avant la transition, seule des dix-huit à devoir le faire. La règle 7.6 est tenue par le libellé « Dites l'instruction… » : le halo double l'information, il ne la porte pas | §7.11.3 |
| 122 | **Un `ai.powerLevel` aurait été une seconde source de vérité.** L'échelle du §7.16 décrit une paire (modèle, effort) que d'autres chemins écrivent déjà — l'ancien sélecteur de modèle posait `ai.model` seul. Persister le CRAN aurait donc créé deux champs décrivant la même chose, périmés dès qu'un seul des deux bouge, et `Sanitize` aurait dû arbitrer entre eux sans qu'aucun arbitrage soit correct : croire le niveau efface un choix de modèle explicite, croire la paire rend le niveau menteur. Le cran est donc **déduit** (`AiPower.LevelOf`), et l'invariant `LevelOf(Rung(n)) == n` est ce qui rend la déduction sûre — sans lui, la molette dériverait d'un cran à chaque redémarrage. Corollaire tiré dans le même mouvement : l'assainissement borne le **vocabulaire** de l'effort, il ne ramène pas la paire sur un cran. Une combinaison hors échelle écrite à la main reste légitime, l'indicateur montre le cran le plus proche, et l'info-bulle nomme la **paire réelle** — afficher un libellé de cran qui ne décrit pas ce qui sera envoyé serait un mensonge, pas une approximation. Le précédent existait dans le dépôt : `ActionsSettings` stocke `Model` + `Effort` en chaînes bornées, jamais un « niveau » | §7.16.3 |
| 123 | **Le cran 5 dépassait le délai du client, donc demander plus de puissance rendait un ÉCHEC.** `GetClient` fige `Timeout` au plus long des deux réglages (§7.15.5), soit 30 s par défaut, et le client est **caché** : le délai est celui de sa construction. Opus 5 en effort élevé avec thinking adaptatif dépasse couramment 30 s sur un texte de bulle, et davantage sur les 20 000 caractères du §7.13.3 — l'appel revenait en `TimedOut`, message « La retouche a pris trop de temps », après une reprise possible (`MaxRetries = 1`) : **deux appels Opus facturés pour zéro résultat, et un toast de 2,2 s**. Le cran porte donc un **plancher** de délai, jamais une écriture de `ai.timeoutSeconds` — écraser ce réglage ferait que le cran 3 ne serait plus le comportement d'avant pour qui l'a porté à 45 s. Deux fausses pistes écartées : un `CancellationTokenSource` local dans `RewriteAsync` y lèverait une `OperationCanceledException` non liée à `ct`, qui tomberait dans le `default:` de `Classify` et produirait un `_log.Error` + « Retouche impossible » — le mauvais message ET une fausse erreur au journal, parce que cette méthode n'a pas le `catch (OperationCanceledException)` que `CorrectAsync` possède. Bénéfice collatéral : la politique de délai devient une fonction **pure et testable**, ce qu'elle n'était pas au milieu de `GetClient` | §7.16.8 |
| 124 | **Une réponse tronquée était diagnostiquée « schéma non respecté ».** Dans `RewriteAsync`, le test `stop_reason == "max_tokens"` venait **après** `TryReadOutput`. Or une sortie tronquée est d'abord un JSON coupé en plein milieu : le schéma échouait le premier, l'utilisateur lisait « Réponse inattendue du modèle » et le journal accusait le **schéma**, c'est-à-dire tout sauf la cause. Le défaut était inatteignable tant que la retouche tournait à 8192 jetons sur Sonnet ; il devient courant au cran 5, où le raisonnement mange le budget — car ce plafond couvre le raisonnement **et** la réponse. Corrigé avant de rendre le cran atteignable : l'ordre est inversé, le plafond suit l'effort (16384 au cran 5), et le message nomme le cran (« redescendez d'un cran à la molette ») au lieu de renvoyer vers une longueur de texte que l'utilisateur ne contrôle pas. Enseignement : dans une chaîne de diagnostics, **l'ordre des tests EST le diagnostic** — le premier qui échoue est celui que l'utilisateur lira, indépendamment de celui qui a raison | §7.16.2 |
| 125 | **`TextTrimming` ne se déclenche jamais dans un empilement horizontal — et la rangée 1 de la bulle n'avait aucune colonne.** Deux défauts découverts en y posant l'indicateur de puissance, tous deux **silencieux**. (a) Le `Grid` du bandeau n'avait aucune `ColumnDefinition` : ses deux enfants occupaient la même cellule et ne se croisaient que par la grâce de leurs alignements — WPF ne rogne ni n'avertit dans ce cas, donc un troisième élément aurait chevauché sans rien dire. (b) Une fois les colonnes posées, le libellé débordait toujours : dans un `StackPanel` horizontal la largeur disponible d'un enfant est **infinie**, donc `TextTrimming` ne s'arme pas — 254 unités mesurées pour 241 disponibles. Résolu par un `Grid` intérieur (`Auto`, `*`), qui borne réellement le texte. Troisième constat du même examen, sans rapport avec l'indicateur : le seul test de géométrie de la bulle était une `[Theory]` sur `Badge.TextSize` « Normal »/« Grande », or ce réglage n'est lu QUE par `BadgeWindow` — la bulle a ses tailles en dur. Les deux cas étaient le **même** cas, et la garantie « la barre d'actions tient en texte grand » n'a jamais été prouvée. Un test qui rassure à tort est exactement le mécanisme du 113 : il est ramené à ce qu'il mesure | §7.16.6 |
| 126 | **Le canal d'activité du badge n'est pas éphémère, et le réutiliser aurait effacé un transcript.** Trois pièges, tous dans `BadgeWindow`. `RenderActivity` vide `HeadRun`/`AccumRun` et écrit dans `PartialRun` : afficher « Puissance 4/5 » par ce chemin **effacerait le texte de la dictée en cours à l'écran**. `ShowActivity` mémorise `_activityLabel` **même** sous dictée, et `HandleState` le **restaure** au retour à `Idle` : le libellé aurait survécu à la dictée et se serait rallumé après elle, sans que rien ne l'ait redemandé. `ClearActivity` **masque** le badge : régler la puissance l'aurait fait disparaître. D'où un troisième canal, sans état, qui ne touche ni `_activityLabel`, ni les points animés, ni l'aura. Quatrième piège du même endroit : `_hideTimer` doit être **prolongé, jamais armé** — il n'est démarré que dans la branche `Idle` de `HandleState`, et le lancer ailleurs masquerait le badge en pleine dictée. Limite assumée et documentée plutôt que contournée : au repos le badge est `Visibility.Hidden`, donc il ne reçoit aucune entrée souris — la molette n'y vit que lorsqu'il est déjà à l'écran. Le rallumer exigerait un hook souris global interceptant toute molette du bureau | §7.16.5 |
| 130 | **« Qu'elle reste affichée quand je la survole, même si je lâche Ctrl+Alt » (demande utilisateur du 28/07) — et la propriété qui l'en empêchait avait été posée pour une bonne raison.** La bulle de puissance portait `IsHitTestVisible="False"` sur toute la fenêtre, parce qu'elle apparaît sous le curseur pendant que la molette tourne encore : intercepter le geste ferait qu'un cran avalerait l'encoche suivante, et le réglage paraîtrait bloqué. Mais une fenêtre inerte est aussi une fenêtre insurvolable — la contrainte et la demande étaient la même propriété, vue des deux côtés. Le correctif n'était donc pas de rendre la fenêtre inerte mais de lui **apprendre le geste** : une surface qui répond à la molette ne peut pas l'avaler, et pointer l'indicateur pour régler la puissance est le geste le plus évident qui soit. Deux corollaires découverts en l'écrivant : (a) sans ce `OnWheel`, une fenêtre survolable posée au-dessus de tout priverait de molette la bulle de note qu'elle recouvre, donc le repli du §7.16.4 (hook global coupé) cesserait de marcher — la fenêtre n'aurait pas juste été passive, elle aurait été **nuisible** ; (b) `MouseLeave` ne se déclenche pas sur un `Hide()`, donc une bulle masquée alors qu'elle était survolée resterait « survolée » et ne se retirerait plus jamais toute seule. Troisième point, géométrique : le décalage de 26 unités sous le curseur cesse d'être cosmétique et devient un **invariant** — née survolée, elle ne repartirait plus tant que la souris n'a pas bougé ; près du bas de l'écran, où le bornage la ramènerait sur le curseur, elle bascule au-dessus | §7.16.5 |
| 129 | **« Ça s'active que quand je hover sur la bulle » (test terrain du 28/07) — le geste était juste, sa PORTÉE ne l'était pas.** Le plan avait écarté le hook souris global d'une phrase (« il intercepterait toute molette du bureau — hors de question ») et branché le geste sur les seules fenêtres de VoxLocal. C'était juste sur le principe et faux en pratique : la molette n'atteint que les fenêtres de son propre processus, or le badge est masqué au repos et une bulle n'existe que si une dictée en a produit une. Un réglage global n'était donc réglable que dans les rares instants où l'application avait quelque chose à l'écran. Le hook est installé — mais le vrai enseignement est ailleurs : **rendre un geste global change la combinaison qu'il peut porter**. `Ctrl + molette`, parfaitement acceptable dans une fenêtre à soi, devient inacceptable globalement, car un hook doit CONSOMMER l'événement et `Ctrl + molette` est le zoom dans à peu près tout — navigateurs, éditeurs, Explorateur, lecteurs PDF. D'où `Ctrl + Alt`, qui appartient déjà à la famille du §6.7, et deux garde-fous : un réglage pour reprendre la combinaison, et la non-consommation quand la retouche IA n'est pas configurée (§7.12.1 — rien n'est confisqué à qui n'a rien demandé). Différence structurante avec le hook d'Échap (§6.6) : celui-ci est appelé pour **chaque mouvement de souris du bureau**, pas seulement pour les touches — le test le moins cher vient donc en premier, le prédicat de disponibilité en dernier, et il vit toute la session au lieu d'être posé pendant la seule capture | §7.16.4 |
| 128 | **« Je ne suis pas fan de montrer la jauge des bulles de message » (test terrain du 28/07, premier essai réel) — et l'arbitrage spatial en était la cause, pas la jauge.** L'indicateur permanent n'avait pas été posé dans le bandeau des bulles par goût : c'était le **prix** de l'arbitrage du §7.16.4 première version (le texte garde la molette, le reste de la carte règle la puissance). Sans affordance résidente, un geste dont le sens dépend d'une frontière invisible est indevinable. Le retirer supposait donc de changer d'abord l'**arbitrage** : `Ctrl + molette` rend le geste explicite, identique sur les deux fenêtres, rend la molette nue au défilement partout — et rend l'indicateur permanent inutile. Il est alors parti dans sa **propre fenêtre** (`PowerHudWindow`), qui ne coûte rien au repos parce qu'elle n'existe pas. Deux propriétés non évidentes de cette fenêtre : `IsHitTestVisible="False"` sur tout, car elle apparaît **sous le curseur** pendant que la molette tourne encore et avalerait l'encoche suivante ; et elle ne **se déplace pas** une fois visible — suivre le curseur la ferait papillonner et périmerait l'échantillon de fond du §7.10.8 à chaque cran. Enseignement transverse : quand une affordance résidente gêne, la question n'est pas où la mettre mais **quel arbitrage l'exige** — ici, supprimer la cause a supprimé le besoin. Bénéfice collatéral, la rangée 1 de la bulle redevient à deux colonnes, mais garde les `ColumnDefinition` explicites et le `TextTrimming` du 125 : ce sont des correctifs, pas des échafaudages | §7.16.4, §7.16.5 |
| 127 | **`SupportsEffort` répond `false` sur un modèle VIDE pour dire « je ne peux pas me prononcer », pas « ce modèle refuse ».** Trouvé par le test de repli de `LevelOf` : un `settings.json` tronqué (modèle absent) voyait son effort ignoré dans le calcul du score, et retombait donc au cran 2 (« Sonnet + effort faible ») au lieu du cran 3, le défaut. La liste noire du 113 est écrite pour un usage — décider si un effort peut PARTIR — où l'abstention et le refus se confondent sans dommage ; réutilisée pour CLASSER, la confusion devient un décalage d'un cran. Corrigé par un test de non-vacuité explicite. Enseignement : une fonction pure réutilisée hors de son intention d'origine doit être relue pour ce que valent ses cas dégénérés, pas seulement pour ce que dit son nom | §7.16.3 |
| 130 | **« Si je ne sélectionne pas de texte, je ne peux pas poser une question ? » (demande utilisateur du 28/07).** Non, et le refus était CORRECT au sens du §7.13 — la fonctionnalité retouche *la sélection*. Mais le raccourci s'était fait une autre réputation dans la tête de son utilisateur : « celui par lequel je parle à l'IA ». Cinq appuis sans sélection en quarante secondes, cinq refus corrects, et la conclusion « le raccourci ne marche plus » — le même mode de panne qu'à l'Annexe D 88, un cran plus haut : là le refus était invisible, ici il est visible et c'est l'INTENTION qu'il ne couvre pas. Un refus juste peut être une mauvaise réponse. Traité en réutilisant tout le parcours du §7.13.4 et en n'en changeant que ce qui n'a plus d'objet : pas de capture (l'absence de sélection EST le déclencheur), prompt dédié (celui du §7.12 est bâti autour d'un TEXTE — sans lui ses règles sont bancales ou vides, exactement le défaut du 108), et **remise en bulle imposée** (la cascade du §7.13.4 arbitre un remplacement ; une réponse n'a rien à remplacer, l'injecter la collerait au milieu de ce que l'utilisateur écrivait). Décoché par défaut, parce que le geste passe d'un refus gratuit à un envoi réseau | §7.13.7 |
| 131 | **Deux issues indiscernables cessent de l'être dès qu'une branche apparaît en aval.** `SelectionCapture` rendait `NothingSelected` dans DEUX situations : la séquence du presse-papiers n'a pas bougé (rien n'était sélectionné) et la copie a bien eu lieu mais n'est pas du texte (une image, un fichier de l'Explorateur). La confusion était sans conséquence tant que les deux menaient au même refus — elle était même documentée comme telle. Le mode question du §7.13.7 l'a rendue fausse en une ligne : sur une image copiée, le raccourci aurait ouvert le micro pour poser une question, alors que l'utilisateur venait précisément de DÉSIGNER quelque chose et que son presse-papiers, lui, avait été écrasé sans être restaurable (§8.4). Trouvé à la relecture, avant tout test terrain. Corrigé par un statut `NonTextual` distinct, une bascule devenue **fonction pure** (`ShouldAskInstead`, doctrine du §7.15) et un test qui épingle les sept statuts un par un. Enseignement : quand on ajoute une branche à un aval, relire les statuts d'amont pour ce qu'ils DISTINGUENT, pas pour ce qu'ils déclenchent aujourd'hui | §7.13.3, §7.13.7 |
| 132 | **« Quelle est la capitale de la France » a coûté 11,0 s pour six caractères de réponse** (test terrain du 28/07). Décomposition au journal, du raccourci à la bulle : 0,65 s de sonde presse-papiers, 2,5 s de réaction humaine, 1,9 s de question, 2,0 s de silence d'arrêt, 0,9 s de décodage local — et **11,0 s d'appel réseau**, soit 85 % de tout ce qui suit la fin de la parole. Trois comparaisons ont désigné le coupable sans l'ouvrir : deux appels identiques au jeton près (953→10 et 955→12) ont donné **4,1 s et 11,0 s** ; la correction automatique, mêmes ~1 000 jetons d'entrée mais **raisonnement coupé**, tient une médiane de **1,9 s** sur une vingtaine d'appels ; et une vraie rédaction de 456 caractères au cran 5 n'a pris que **8,8 s** — la latence ne suivait pas le travail. Cause supposée alors : `AskAsync` armait le raisonnement adaptatif dès qu'un effort existait, par recopie de `RewriteAsync` (§7.12.4). **⚠ CETTE CAUSE EST FAUSSE — voir 133**, qui l'a mesurée à 0 jeton de pensée au cran 3. L'indice était pourtant dans cette ligne même : 12 jetons de sortie, or le raisonnement en est un sous-ensemble, donc il valait au plus 12 — il ne pouvait pas porter onze secondes. Une hypothèse plausible a été retenue *contre* une donnée déjà présente. `AiPower.ThinksAt` reste en place et reste juste (le bas de l'échelle ne doit pas payer une pensée), mais comme **garde-fou**, jamais comme correctif de latence. **Second défaut, révélé par l'enquête** : le journal ne portait qu'entrée/sortie, or les jetons de raisonnement n'entrent pas dans `OutputTokens` — un appel de 11 s à douze jetons de sortie était donc indiagnostiquable, « le modèle a pensé » et « le service a mis longtemps » étant indiscernables. `Usage.OutputTokensDetails.ThinkingTokens` est désormais journalisé sur les deux chemins : c'est l'angle mort de l'Annexe D 113 transposé du statut à la durée. **Ce second correctif-là était le bon** : c'est lui qui a permis au 133 de trancher une heure plus tard | §7.13.7, §7.16.3 |
| 133 | **Le cran ne rend pas la réponse plus lente : il la rend plus LONGUE.** Trois questions identiques passées aux crans 1, 3 et 5 (test terrain du 28/07, mesure demandée pour valider le 132) : **2,4 s / 107 jetons / 355 car.**, **7,1 s / 381 / 920 car.**, **12,1 s / 616 / 1422 car.** Le rapport qui compte n'est pas dans le tableau, il est dans la division : **45, 54 et 51 jetons par seconde** — en retirant ~0,3 s de coût fixe, 51, 56, 52. Les trois modèles produisent au même débit. La durée est donc entièrement prédite par le nombre de jetons écrits, et rien d'autre. Deux conséquences. (a) **Le raisonnement ne joue AUCUN rôle sur une question** : 0 jeton au cran 3, 30 au cran 5, alors que l'adaptatif était demandé — le modèle a le droit de penser et décline, ce qui invalide la cause du 132 et réduit `ThinksAt` à un garde-fou. Sur la RETOUCHE le même jour, à l'inverse, il pense pour de bon (73 jetons au cran 4, 185 au cran 5) : l'asymétrie prompt-question / prompt-retouche est donc réelle et mesurée, pas supposée. (b) **Le vrai levier est le PROMPT**, pas le modèle : sa règle de longueur (« proportionnée », « pas un exposé ») rendait 1422 caractères pour une question de 85, et tenait de moins en moins à mesure que le modèle est capable. Une consigne qualitative ne borne rien ; remplacée par un budget chiffré — une à trois phrases, deux échappatoires nommées. Enseignement de méthode : sur une chaîne à débit constant, **toute question de latence est une question de volume**, et se traite là où le volume est décidé | §7.13.7, §7.16.3 |
| 134 | **« Plusieurs VoxLocal.exe vivants, muets et inutiles » — aucun des deux suspects n'était coupable, et la mesure qui tranchait ne figurait dans aucune des deux hypothèses.** Deux pistes étaient instruites : un garde d'instance unique laissant des zombies (`Application.Shutdown()` est asynchrone, et un zombie gardant son handle ferait de tout lancement suivant une « seconde instance » — panne auto-entretenue), et un journal à écrivain unique tuant son thread d'écriture. Les deux sont plausibles, aucune n'explique le symptôme. La mesure décisive était la **ligne de commande** : les processus surnuméraires portaient `--mcp-stdio` et avaient `claude.exe` pour parent — ce sont les ponts MCP du lot 14, un par session de Claude Code, enregistrés globalement dans `~/.claude.json`. Ils ne journalisent pas (stderr seulement, stdout sacré), n'enregistrent aucun raccourci et ne chargent aucun modèle : **par construction**, 31 Mo et 6 threads contre 1,3 Go et 58. Deux indices avaient égaré : `Process.Responding` rend `true` pour **tout** processus sans fenêtre principale — l'instance saine et les ponts sont indiscernables sur ce critère — et le journal du 28/07 montre un trou de **17:49:50 à 22:44:52**, c'est-à-dire que pendant l'épisode « trois processus muets » l'application n'était pas lancée *du tout* : un `Stop-Process` d'avant compilation avait tué la seule vraie instance, et les trois ponts survivants donnaient l'illusion du contraire. Le garde du §2.5 a été soumis au protocole quand même : lancement unique et trois lancements simultanés se terminent en < 1 s avec le code 0, et un mutex « abandonné » n'existe pas (tuer le détenteur ferme ses handles, l'objet nommé meurt avec le dernier). **Aucune correction au garde** — seul le champ est renommé `_createdMutex`, parce que `_ownsMutex` nommait une propriété que le code ne lit jamais et que c'est ce nom qui rendait le soupçon crédible. Enseignement : un symptôme énoncé en termes de *processus* se diagnostique d'abord sur ce qui distingue un processus d'un autre — sa ligne de commande et son parent — avant toute hypothèse sur ce que le code fait à l'intérieur | §2.5 |
| 135 | **Un second processus journalisait dans le vide, et c'étaient précisément les harnais de diagnostic.** Instruite comme seconde piste du 134, cette cause s'est révélée **réelle et reproductible, mais étrangère au symptôme**. `Logger.WriterLoop` ouvrait le fichier du jour par `new StreamWriter(chemin, append: true)`, dont le partage par défaut refuse un second écrivain — et le `catch` était **hors** de la boucle `foreach` : une `IOException` à la première ligne faisait sortir la boucle, mourir le thread, et le processus restait muet à vie. Or le §2.5 autorise explicitement `--transcribe` et les deux auto-tests à tourner *pendant* que l'application est ouverte. A/B mesuré, même commande, même WAV : application arrêtée → toutes les lignes ; application lancée → **zéro**. Les outils qui ont le plus besoin d'un journal tournaient à l'aveugle, dont le harnais du lot 20 qui avait découvert que ce lot ne fonctionnait pas du tout (113). La correction évidente — élargir à `FileShare.ReadWrite` — est la mauvaise : elle laisserait entrer le second écrivain pour un résultat **pire**, deux `FileStream` en `Append` tenant chacun leur position et s'écrasant mutuellement (le mode `Append` de .NET se positionne à l'ouverture, il ne réclame pas la sémantique atomique `FILE_APPEND_DATA` du système ; le partage, lui, est symétrique — c'est aussi pourquoi un `StreamReader` nu échoue sur un journal vivant alors que `Get-Content` réussit, celui-ci demandant `ReadWrite`). Le refus est donc **conservé et utilisé comme signal** : qui ne peut pas ouvrir `voxlocal-{date}.log` bascule sur `voxlocal-{date}-pid{n}.log`, même dossier, même rotation. L'ordre des candidats est extrait en fonction **pure** (`Logger.CandidatePaths`, testée) et l'ouverture est réessayée à chaque ligne, l'écriture étant gardée à part : une ligne peut être perdue, plus jamais le journal entier — même parti que la file bornée, dégrader et non mourir | §10.3, §2.5 |
| 136 | **« Le glow ne tourne pas entièrement autour de la bulle » (test terrain du 29/07) — et le trou tournait, ce qui est précisément pourquoi il avait survécu à deux passes de finition.** Une `ImageBrush` en `TileMode.None` dont la `RelativeTransform` porte une rotation autour du centre **ne couvre plus les coins de sa boîte englobante** : le carré unité tourné de 45° laisse quatre triangles de 0,293 de côté sans aucune peinture, donc transparents. Sur la silhouette d'une bulle, cela fait une zone morte d'environ 94 × 73 unités qui **fait le tour de la carte** au rythme de la roue. Le défaut est nul aux multiples de 90° — donc une capture d'écran sur quatre le dément, et la première version du test de non-régression, qui ne pouvait atteindre que la phase 0 (l'horloge est un `DispatcherTimer`, absent hors application), **serait passée sur le code cassé**. D'où `AuraLayer.SetPhaseForTest` et un `InternalsVisibleTo` assumé : un test qui ne peut pas atteindre l'état fautif ne teste rien. La correction est gratuite — un dégradé conique ne dépend que de l'angle, donc l'agrandir de √2 autour de son centre ne change pas une teinte. Enseignement : quand un artefact visuel **se déplace avec l'animation**, il faut le chercher dans la géométrie du pinceau, pas dans les couleurs ; et un test de rendu doit balayer la phase, jamais l'échantillonner à l'origine | §7.11.4 |
| 137 | **« Je le trouve un peu large » ne voulait pas dire trop grand, mais intégralement diffus.** `AuraLayer` posait **un seul** `BlurEffect` de 13 unités sur toute la couche : les deux silhouettes qu'elle dessinait étaient donc floutées ensemble, et il ne restait aucune arête nulle part. Or un nuage sans bord n'a pas de taille lisible — l'œil ne peut pas juger « large » ce dont il ne voit pas la limite. La recette de référence, identique chez Apple (halo Apple Intelligence, deux couches `Effect`/`EffectNoBlur`) et dans les bordures animées en `conic-gradient` du web (un `::before` net, un `::after` flouté en `z-index:-2`), est en **deux couches du même dégradé** : une nette et serrée, une floue et large à faible opacité. Un `Effect` ne s'appliquant qu'à un élément entier (règle 13.3), les deux passes deviennent deux **enfants visuels** d'`AuraLayer`, qui ne dessine plus rien elle-même. Deux corollaires trouvés en l'écrivant. (a) Le contour net doit se dilater par un **vrai décalage** (`Squircle.Get(w+2g, h+2g, r+g)`) et non par une mise à l'échelle, qui n'agrandit pas le rayon de coin dans la même proportion — 26 devient 26,5 au lieu de 29, et le liseré s'amincit d'un sixième dans les coins ; invisible sous 13 unités de flou, très visible sur une arête. Le coût en cache reste d'une géométrie par taille parce que la dilatation du contour est **constante** : la respiration passe par l'opacité, jamais par l'épaisseur. (b) La portée était bornée à `Inset − 2` **au repos**, alors que la respiration la gonfle jusqu'à 1,3× : au sommet de chaque inspiration le halo était donc tranché par le bord de la fenêtre. Le budget se vérifie désormais à `SwellMax`. Au passage, `Spread` **ne servait à rien** — `min(Spread, (Inset−2)/1,95)` valait toujours le second terme ; c'est devenu un vrai réglage | §7.11.4 |
| 138 | **La moitié du « il ne fait pas le tour » ne venait pas de l'aura mais de l'ombre du verre, et le constat était déjà écrit à moitié.** L'Annexe D 50 avait noté que l'ombre portée se compose **par-dessus** le halo (le verre est au-dessus de l'aura dans l'arbre visuel) et avait renoncé à l'élargir pour cette raison. Ce qui n'avait pas été vu, c'est qu'elle était surtout **décentrée** : `Direction = 270` la décale vers le bas de `ShadowDepth`. À 6 unités de décalage et 22 de flou, elle couvrait 28 unités sous la carte — c'est-à-dire **exactement** la portée de l'aura, `Inset` valant 28. Le halo était donc intégralement effacé en pied et intact en tête, ce qui se lit comme un halo qui ne fait pas le tour. Décalage et flou resserrés (3/15 en densité épaisse, 2/11 en fine) : l'ombre redevient un contact, le décollement est porté par l'aura comme le §7.10.4 l'affirmait déjà. La correction **structurelle** — sortir l'ombre du verre pour la poser sous l'aura — est écartée et non oubliée : une silhouette noire sous une plaque translucide traverse le givre et modifie la luminance sur laquelle repose le plancher de contraste du §7.10.10 ; ce n'est pas un réglage de halo, c'est une reprise du matériau. Enseignement : un défaut visuel attribué à une couche peut être **produit par la couche voisine**, et l'ordre de composition est le premier endroit à regarder | §7.10.4, §7.11.4 |
| 139 | **Interpoler des couleurs en sRGB creuse les dégradés — et le correctif s'est fait annuler par son propre dernier maillon.** La roue conique mélangeait ses teintes composante par composante sur des valeurs encodées en gamma : la moyenne y est plus sombre que la moyenne perceptuelle. Mesuré sur les cinq secteurs de la palette livrée, le creux de clarté au milieu va de 0,7 à **3,4 L\***, le pire étant vert #2FD9A0 → orange #FFB03D, dont les deux bornes ont *exactement* la même clarté et dont le milieu tombe pourtant à un #97C46E olive terne. Passé en OKLab, le creux est nul. Mais le triangle sRGB **n'est pas convexe dans OKLab** : le segment droit entre deux teintes affichables en sort, et le réflexe — borner composante par composante, « ce que font tous les navigateurs » — change la clarté, donc **réintroduit exactement le creux qu'on venait de corriger**. Mesuré par le test : L retombait à 0,778 sur un secteur dont les bornes valent 0,789 et 0,815. Parade de CSS Color 4 : garder L et la teinte, réduire la **chroma** par dichotomie jusqu'à rentrer dans la gamme (à chroma nulle la couleur est un gris de clarté L, toujours affichable, donc la recherche converge). Deux enseignements de méthode. (a) Les chiffres de cette entrée ont d'abord été **écrits au jugé** dans un commentaire, puis mesurés : la paire citée était fausse et l'ordre de grandeur aussi. (b) La première version du test mesurait la clarté en **CIE L\***, et échouait sur du code correct — à L d'OKLab constant, L\* varie légitimement avec la teinte, c'est précisément ce qu'OKLab corrige de CIELab. Le test avait tort, pas la roue ; l'invariant juste est « L d'OKLab reste entre les deux bornes », exact par construction pour une interpolation linéaire | §7.11.4 |
| 140 | **« Les trois petits points font bouger la taille — une pulsation de l'aura, ce ne serait pas mieux ? » (demande utilisateur du 29/07).** Oui, et l'échange vaut d'être noté pour la raison qui l'a rendu payable : la preuve de vie du badge et le halo d'énergie résolvaient **le même problème** depuis le §7.11, sans que personne ne l'ait remarqué, parce qu'ils avaient été écrits à des lots différents. Les points animés dataient d'avant l'aura ; ils sont restés par inertie, et leur coût était réel — chaque point allonge le libellé, donc la capsule, donc la fenêtre en `SizeToContent`, soit **trois redimensionnements par seconde** pendant toute l'attente, le poste de coût nº 1 du §7.5. Trois décisions à ne pas défaire. (a) Le battement **réutilise l'horloge à 20 Hz de l'aura** au lieu d'animer `Energy` : une `DoubleAnimation` en `RepeatBehavior.Forever` ferait tourner le rappel de propriété à 60 Hz et referait les deux `BlurEffect` à chaque passage — l'horloge est à 20 Hz *parce que* le flou se paie (§7.11.4), l'y contourner par une animation aurait triplé le coût du correctif censé en retirer. Changer l'amplitude et la cadence d'une sinusoïde déjà calculée coûte zéro. (b) L'attente est déclarée sur la **palette** (`AuraPalette.Waiting`), pas dans les six appelants : « ça travaille » se dit au même endroit que « voici les couleurs de ce moment-là ». (c) Les points **restent en repli** et ne sont pas supprimés — l'aura est désactivable, coupée en contraste élevé, en transparence réduite et sur GPU faible, or une action peut durer 112 s (§7.14.6) et un badge immobile deux minutes se lit « planté » (règle 7.6). Dans ce repli la largeur est figée **une fois** sur l'état à trois points : le défaut d'origine ne revient pas par la porte de service. Enseignement : quand deux mécanismes disent la même chose, ce n'est pas forcément une redondance à arbitrer — c'est souvent un vestige, et le plus récent a déjà gagné | §7.11.6, §7.5 |
| 141 | **Passer le dépôt en privé a tué l'auto-update, silencieusement, et aucune ligne de code n'a changé.** Le 26/07 `MicheHak/SpeachToText` est passé public → privé. `App.UpdateFeedUrl` vise `https://github.com/…/releases/latest/download` et `new UpdateManager(string)` émet une requête HTTP **anonyme** — ce n'est pas un oubli mais une propriété structurelle : le flux doit être lisible par des machines qui n'ont aucune identité GitHub. Mesuré le 29/07 en anonyme : `releases.win.json` → **404**, `api.github.com/repos/…/releases/latest` → **404**. Toute install déployée (1.0.0 → 1.1.0) cesse donc de voir les mises à jour. Et la panne est **muette** : `UpdateService` avale l'exception au nom du §13 (« une MAJ ne bloque jamais l'app ») et ne laisse qu'un « Mises à jour indisponibles » dans le journal — le fail-open, parfaitement correct, est **encore** ce qui rend la panne invisible, exactement comme à l'entrée 113 où onze appels en 400 n'avaient produit aucun signal. Trois choses vérifiées comme **non** touchées : le téléchargement du modèle au 1ᵉʳ lancement (`ModelDownloader` tape le dépôt **tiers public** k2-fsa), `git push` (authentifié) et `vpk upload github` (jeton `gh`) — on peut donc toujours publier dans un flux que personne ne peut lire, ce qui est le pire des états. Le piège à ne pas rater est celui de la **migration** : une install existante ne peut *jamais* apprendre une nouvelle URL de flux, puisqu'elle ne peut plus rien télécharger ; changer d'hébergement exige en toute rigueur de repasser le dépôt public le temps d'une release portant la nouvelle URL. Sans effet ici, l'utilisateur étant le seul installé. Vérifié aussi, contre l'intuition qui a motivé la privatisation : `vpk upload github` n'a **aucune option capable d'envoyer du code** (API de release, jamais de `git push`), et un fork GitHub **ne copie ni les releases ni leurs assets** — un dépôt public dédié au flux ne contient donc rien d'autre qu'un README et des binaires déjà distribués à chaque utilisateur. Enseignement : la **visibilité d'un dépôt est une dépendance de production**, au même titre qu'une URL ou un certificat, et c'est la seule qui ne soit déclarée nulle part dans le code | §12.5, `docs/PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md` |
| 142 | **`VoxLocal.pdb` est livré à tous les utilisateurs depuis la 1.0.0 — constat NON corrigé.** `scripts/build-velopack.ps1` publie en dossier sans `DebugType` explicite : le dossier empaqueté par `vpk pack` contient `VoxLocal.dll` (544 768 octets) **et** `VoxLocal.pdb` (90 644 octets), tous deux embarqués dans chaque `.nupkg` et donc dans chaque installation. Or les symboles portables rendent à un décompilateur les **noms des variables locales** et la correspondance fichier/ligne ; sans eux le code décompilé retombe sur `num`, `str2`, `flag`. C'est le plus grand écart de lisibilité disponible pour une ligne de build et zéro risque de régression — sans commune mesure avec l'obfuscation, évaluée le même jour et reportée (coût récurrent de validation manuelle, gain défait par `de4dot`). Contrepartie à ne pas escamoter : sans PDB à l'exécution, les traces d'exception perdent fichier et ligne, les noms de méthodes subsistant ; l'app journalisant ses exceptions (§13), c'est un arbitrage et non une évidence. Enseignement plus général : ce qui fuit d'un logiciel fermé ne fuit pas par le dépôt, il fuit par le **paquet** — et personne n'avait regardé le contenu du paquet depuis dix publications | §12.5, §13, `docs/PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md` |
| 143 | **Le repos des bulles : la primitive existait, il ne restait qu'à la brancher — et le mouvement réduit la contournait par l'ordre des gardes.** L'Annexe D 116 avait constaté que les deux horloges d'une bulle (ondulation de silhouette de `GlassSurface` à 24 Hz, halo d'`AuraLayer` à 20 Hz) ne s'arrêtent jamais au repos : leurs prédicats d'arrêt (`Wobble < 0,03 && AuraEnergy < 0,01` d'un côté, `Energy < 0,005` de l'autre) sont hors d'atteinte pour une bulle posée à 0,44 ou 0,16, soit dix horloges pour cinq bulles ouvertes. La primitive du correctif existait déjà — `SetMotionSuspended`, qui **conserve la phase** au lieu d'éteindre (§7.10.13) — mais n'avait que des appelants transitoires (le déplacement du lot 18). Le correctif la branche sur le repos : `SetLiving(false)` arme un `DispatcherTimer` one-shot de ~600 ms (la transition d'énergie dure 520 ms), à l'échéance duquel les deux couches d'une bulle **non-récente** sont suspendues ; le timer est annulé et la suspension relâchée au survol (avant le réveil à 0,78 préexistant), sur `SetLiving(true)` et au début d'une retouche/action. Deux pièges tenus. (a) `DragLift.Release()` relâche la suspension pour tout le monde à la fin d'un déplacement : sur une bulle non-récente il faut **ré-armer** le timer, sinon un simple glissement la dégèle pour toujours. (b) La bulle la plus récente (0,44) n'est **jamais** gelée — « seule la plus récente respire » est un choix d'interface (§7.11.3), pas un défaut ; ne pas mettre l'énergie à 0 pour geler, le halo doit rester visible. Constat jumeau **P2**, corrigé au passage : `GlassSurface.SetAura` appelait `StartPulse()` **avant** la garde `!AllowMotion`, si bien qu'un utilisateur en « mouvement réduit » — précisément celui que la règle 11.5 protège — faisait tourner l'horloge 24 Hz en permanence sur un halo qui, lui, ne bougeait pas ; une ligne déplacée et « figée » veut enfin dire *sans horloge* (§7.11.5). Enseignement : quand une primitive de correction existe déjà mais n'a que des appelants transitoires, le défaut n'est pas l'absence d'outil mais un branchement jamais posé — et l'asymétrie entre `AuraLayer.StartClock` (qui teste `AllowMotion` en première ligne) et `GlassSurface.SetAura` (qui ne le testait pas) désignait l'oubli | §7.11.3, §7.10.1, §7.11.5 |
| 144 | **Un arrêt qui n'invente rien : cinq façons de mourir ou d'inventer en quittant, une seule cause — rien ne sérialise le démontage avec ce qui est encore en vol.** Le chemin d'arrêt était le point le plus fragile du dépôt (constats C1, C3, C7). (a) **C1** — « Quitter » pendant qu'un segment se décode pouvait tuer le processus par `AccessViolationException` non rattrapable, *sans une ligne de journal* (le diagnostic §2.5/§10.3 aurait conclu à tort à un `Stop-Process` externe) : `SpeechEngine.Dispose` libère `_finalRecognizer` sans prendre `_finalGate`, pendant que `DecodeFinal` a capturé la référence native **avant** son `lock`. Le dispose natif est désormais pris sous `_finalGate` puis `_partialGate`, et `TranscriptionSession.Dispose` attend la fin de `FinalizeSession` (borné ~2 s) — l'attente **hors de tout verrou**, car `FinalizeSession` prend `_finalGate` via `DecodeFinal` : l'y placer sous verrou rendrait l'interblocage. (b) **C7** — la même sortie faisait échouer `FinalizeSession` *en silence* : journalisant sur un fil de pool après qu'`ExitApplication` a disposé le journal, son `TryAdd` levait (comportement .NET après `CompleteAdding`), le `catch` rappelait `_log.Error` qui relevait, et `SessionEnded` n'était jamais émis — buffer audio non effacé, aucun signe nulle part. `Enqueue` teste `IsAddingCompleted` : « dégrader, pas mourir » (§10.3) vaut aussi à la fermeture. (c) **C3** — à l'**arrêt de Windows**, `OnExit` ne rejouait rien d'`ExitApplication` (`ShutdownMode="OnExplicitShutdown"` ne protège pas de `SessionEnding`) : MAJ Velopack non appliquée, cran de puissance des dernières 600 ms perdu, capture et hooks pas arrêtés proprement. Le démontage est extrait en `TeardownOnce()` (booléen de garde), appelé depuis `ExitApplication`, `OnExit` **et** `SessionEnding` — tous les `?.` conservés, `OnExit` pouvant courir sur un état partiel (§12.5, §7.16.7). (d) **C5** — un agent d'action annulé tôt, ou quitté en cours, laissait l'arbre `cmd→node→claude` orphelin avec ses connecteurs MCP : `RunProcessAsync` gagne un `try/finally` qui ne tue que sur exception/annulation (jamais avant le flush stdout du chemin nominal, sinon `ReadStream` perd le `result`), et un registre statique des processus vivants est vidé par `TeardownOnce` (§7.14.4, backstop). (e) **C2** — « Retélécharger » disposait le moteur après un `MessageBox` qui *pompe la boucle de messages* : une dictée démarrée pendant la boîte se faisait disposer sous les pieds, la valeur de retour du `TryTransition(Loading)` refusé étant ignorée. `_session.IsActive` est re-testé **après** la boîte, et l'abandon respecte le refus de transition (même motif que la garde d'entrée du §7.13.4). (f) **`_flashTimer`** du badge : arrêté dans `OnClosed`. Enseignement : cinq symptômes sans rapport apparent (crash natif, échec muet, MAJ perdue, processus zombie, dispose concurrent) ne sont qu'une seule lacune — le démontage n'était pas une *phase* sérialisée mais une suite d'appels que n'importe quel travail en vol pouvait traverser. La parade tient en trois primitives : un verrou déjà présent qu'on prend enfin au dispose, une attente bornée hors verrou, et un `TeardownOnce` unique où convergent tous les chemins de sortie | §12.5, §10.3, §7.14.4 |
| 145 | **Le consentement du §7.12 n'existait pas : `ai.consentGiven` était un champ mort, et le réglage au clic était moins protégé que le réglage automatique.** Cocher « Activer la retouche IA » posait `ai.enabled = true` et sauvegardait **sans aucun dialogue** ; `ai.consentGiven` n'était ni lu, ni écrit, ni assaini nulle part (grep exhaustif : seules survivances, trois tests d'aller-retour JSON). Le commentaire du champ promettait pourtant « tant que l'utilisateur n'a pas explicitement accepté, aucun texte ne sort », et le §7.15.4 s'y appuyait comme référence (« `ai.consentGiven` couvre un envoi déclenché par un clic ») — une promesse que personne ne tenait. L'asymétrie était indéfendable : la correction **automatique** (lot 20, pourtant plus tardive) avait son dialogue complet (`OnAutoCorrectChanged`, §7.15.4) ; le geste au clic, plus ancien, en était dépourvu — le réglage le moins engageant des deux était le mieux protégé. Nuance honnête relevée par l'audit (S4) : le comportement réel respectait déjà l'**esprit** du §7.12.1 — désactivé par défaut, bouton IA invisible sans clé, rien ne part sans clic — le manque était le dialogue promis, pas une fuite. Décision arbitrée : **implémenter le dialogue** plutôt qu'amender la spec dans l'autre sens (supprimer le champ), seule option cohérente avec la posture du produit. Correctif : `OnAiEnabledChanged` copie le motif exact d'`OnAutoCorrectChanged` — dialogue de confirmation à l'activation disant trois choses (ce qui sort, quand, la facture sur la clé de l'utilisateur) ; un refus **n'est pas un changement d'état** (ni `Save()`, ni ligne de journal, case rendue décochée — Annexe D 82) ; migration dans `Sanitize` : `Ai.Enabled` vrai et `ConsentGiven` faux ⇒ `ConsentGiven` posé, on ne re-demande jamais un consentement donné en substance. Enseignement : un champ de données qu'aucun code ne lit ni n'écrit est une **promesse sans exécuteur** — il ne suffit pas qu'il figure dans le modèle et dans le JSON par défaut pour que la garantie qu'il nomme soit tenue ; c'est le chemin d'activation qui la tient, ou personne | §7.12.1, §9.8, §7.15.4 |
| 146 | **Un journal qui tient sa promesse : « jamais le texte, y compris dans les exceptions » n'était garanti par aucun code, et six écrans relayaient un `ex.Message` brut.** Deux constats jumeaux du lot D. **S2** — `Logger.Error` construisait `"{message} — {Type}: {ex.Message}{NewLine}{pile}"` pour *n'importe quelle* exception : la règle des §10.3 lots 17/20 (« jamais le texte… y compris dans les messages d'exception ») ne tenait qu'à la nature des exceptions qui atteignent le journal aujourd'hui, pas à une garde. Or plusieurs attrape-tout tournent pendant que le texte ou l'instruction est en vol (branche `default` de `Classify` dans `AiRewriteService`, `TranscriptionSession`, les trois gestionnaires globaux d'`App`, les toasts de `NoteBubbleWindow`), et un `JsonException` sur `history.json` peut citer un fragment de transcription — le SDK Anthropic et `System.Text.Json` évoluant hors de notre contrôle, rien ne le réfute. Correctif : `ex.Message` réservé à une **liste close de familles sûres** (`IOException`, `UnauthorizedAccessException`, `COMException`, `Win32Exception` — matériel/système/réseau, aucun contenu personnel) ; pour tout le reste, `GetType().Name` + **pile** seulement (le motif existe déjà : `CredentialStore` journalise le type exprès). La pile est conservée : principal outil de diagnostic, elle ne porte pas de contenu. La promesse tient enfin *par construction*. **S3** — six surfaces d'interface affichaient un `ex.Message` brut : la notification « Impossible d'ouvrir le micro : … » (texte construit dans `TranscriptionSession`, porté par le champ `Error` de fin de session), deux toasts de bulle, le test micro et deux écrans de téléchargement (dont un exposant l'URL d'un `HttpRequestException`). Contenu matériel/réseau, gravité cosmétique — mais c'est la pratique que §7.12.4/§10.3 interdisent, quand le chemin IA montre l'inverse (neuf messages typés, zéro brut). Correctif : libellés français fixes à l'écran, détail au journal (filtré par S2) ; le champ `Error` de fin de session ne transporte plus `ex.Message` (message construit côté session, type seul journalisé). Enseignement : une clause de confidentialité écrite dans la spec mais qu'aucune garde n'applique n'est pas une garantie — c'est un pari sur la forme des exceptions à venir, que le premier attrape-tout perd | §10.3, §13 |
| 147 | **La frontière des prompts était écrite, pas tenue : un délimiteur FIXE se referme depuis la donnée qu'il enferme.** La règle « le texte est une donnée délimitée, jamais une consigne » (§7.12.2, §7.15.3) figurait dans la spec depuis le lot 17, mais le code interpolait `{text}` et `{instruction}` **bruts** dans des balises constantes (`<texte>…</texte>`, `<instruction>…</instruction>` pour la retouche/question ; `<texte>` pour le correcteur automatique). Une sélection ou une dictée contenant littéralement `</texte>` refermait le bloc : la suite se lisait comme du prompt, exactement l'injection que les délimiteurs prétendaient empêcher. Le contraste **prouvait** que le risque était connu du dépôt : `SanitizeTerm` (lot 20, §9.6) neutralise déjà chevrons et contrôles pour les termes du vocabulaire, avec un commentaire qui décrit l'attaque mot pour mot — la protection n'avait simplement jamais été généralisée aux autres blocs délimités. Deux corrections de nature **différente**, et c'est le cœur de la décision (le §2-S1 laissait le choix, tranché ainsi). Pour le TEXTE et l'INSTRUCTION : **délimiteur à marqueur aléatoire par appel** — un nonce de 4-8 hex tiré à chaque appel (`<texte-a3f9>…</texte-a3f9>`), annoncé dans le message utilisateur — et **surtout pas** un nettoyage des chevrons : le modèle retouche le texte reçu, altérer l'entrée altérerait la sortie (« corrige la ponctuation » d'un texte qui parle de balises `<b>` doit rendre les `<b>` intacts). Pour les **descriptions d'outils MCP** (`WritableCatalogue`, texte produit par un serveur tiers) : nettoyage façon `SanitizeTerm`, là où la fidélité n'importe pas. Même doctrine que tout le dépôt, appliquée à la mise en forme du prompt : ce qui décide de la forme d'un appel réseau est extrait en fonctions **pures et publiques** (`BuildRewriteMessage(text, instruction, nonce)`, `BuildCorrectorMessage` gagnant le nonce), testables sur un texte contenant `</texte>` sans jamais toucher au réseau. Enseignement : une garde anti-injection ne vaut que si le délimiteur est **imprévisible depuis la donnée** ; un délimiteur constant est une convention polie, pas une barrière — et « les modèles récents résistent souvent » n'est pas une garantie structurelle, seulement un pari probabiliste que la spec du §7.12.2 refuse | §7.12.2, §7.15.3 |
| 148 | **Les verdicts se testaient mal parce qu'ils étaient enfouis : cinq décisions critiques vivaient dans des méthodes à effets, sans couture de test (constats O2, T1).** Le motif qui a déjà coûté deux lots (Annexe D 92-93, 113) — une décision critique noyée dans une méthode qui touche le réseau, le presse-papiers, un `AutomationElement` ou le premier plan, donc invérifiable sans le matériel réel. Cinq cas relevés, classés par ce qu'un faux verdict coûterait, tous corrigés par **déplacement de logique vers une fonction pure + tests, sans changement de comportement**. (1) **Écrasement de texte** — la cascade « Choix de la remise » du §7.13.4, *seule* décision d'écrasement du dépôt, dont l'ordre des gardes a déjà cédé (Annexe D 109) : extraite en fonction pure `SelectionDelivery.Decide(AiOutputKind kind, bool hasInput, bool stillForeground) → {Inject | Bubble}`, l'ordre des gardes conservé mot pour mot (`Draft` → bulle ; cible non éditable → bulle ; cible perdue → bulle ; sinon injection), l'échec de l'injection elle-même restant chez l'appelant. C'est la **seule** des cinq qui exigeait un nom dans la spec (encadré du §7.13.4). (2) **« L'opération a-t-elle eu lieu ? »** — `ActionService.VerifyOutcome` + `DivergingFields` + `JsonEquivalent`, qui portent les verdicts des Annexes D 101/103 (« ACTION EXÉCUTÉE » sur un ticket inexistant ; divergence d'arguments = consentement porté sur autre chose que ce qui part), passent `private → internal` (l'`InternalsVisibleTo` existe déjà). (3) **Validation d'une proposition** — `ActionService.TryReadJson` (scanner d'accolades manuel : bloc ` ```json `, accolades dans les chaînes, échappements, objet non équilibré → refus) passe `internal`. (4) **Champ de saisie** — `FocusProbe.IsTextEntry` gagne une surcharge pure sur quatre booléens, la table de décision du §7.9.2 (corrigée sur mesures, Annexe D 27) devenant huit `[InlineData]` (Bloc-notes, VS Code, Terminal, Calculatrice, corps de page Chrome…). (5) **Localisation du CLI** — `ClaudeCodeAgent.Locate` extrait sa construction de liste de candidats en `LocateCandidates` pure, sur le modèle exact de `Logger.CandidatePaths` (8 tests). Enseignement : une décision qui « coûterait un texte d'autrui perdu » ou « une panne totale silencieuse » si elle était fausse ne doit pas dépendre, pour être vérifiée, d'un vrai Chrome, d'un vrai processus ou d'un vrai presse-papiers — elle s'extrait, pure, et un test la fige | §7.13.4, §7.9.2, §7.14.5 |
| 149 | **Le chemin chaud : allocation LOH croissante tenue sous `_vadGate`, et sons joués en synchrone sur le fil audio (constats P3, P4, C6).** La boucle des partiels (§5.5.1) copiait le segment courant dans un `new float[length]` croissant (jusqu'à ~1,9 Mo à 30 s), **sous `_vadGate`** — passé 85 Ko chaque allocation part sur le Large Object Heap non compacté (fragmentation, P3), et le verrou couvrait une copie de 1,9 Mo qui, en retardant le callback WASAPI, pouvait déclencher `DiscardOnBufferOverflow` et perdre des mots (P4). Le correctif « buffer réutilisé » énoncé au §2 était une **impasse**, découverte en préparant le lot : `AcceptWaveform(sampleRate, float[])` consomme le tableau **entier**, aucune surcharge avec longueur — un tampon réutilisé ou un `ArrayPool` ferait décoder des zéros de queue. Plan réel : (1) sortir l'allocation et la copie du verrou (sous `_vadGate`, ne lire que `start`/`end` ; allouer et copier dehors — sûr, l'anneau `_sessionAudio` n'est écrit que vers l'avant, au-delà du `end` capturé) ; (2) sortir le drain des segments clos de la boucle par bloc de 512 (`AcceptWaveform` reste sérialisé, §5.4 intouchable) ; (3) **compaction LOH bornée** une fois en fin de session (`FinalizeSession`, après `Array.Clear`) : `GCSettings.LargeObjectHeapCompactionMode = CompactOnce` + `GC.Collect()` — l'allocation par tick restant imposée par l'API, on traite la fragmentation, pas la cause. **C6** — le retour sonore (§7.8) était joué en synchrone dans le handler `StateChanged`, événement levé sous le verrou de `StateMachine` et parfois sous `_vadGate` ; un appel winmm lent y bloquait le fil audio → `DiscardOnBufferOverflow`. Le lambda des sons est marshalé par `Dispatcher.BeginInvoke` (ses douze voisins l'étaient déjà) et `AppState.cs` documente que `StateChanged` est levé sous verrou — toute souscription synchrone future est un interblocage en puissance. Enseignement : « asynchrone » ne vaut que **de bout en bout** — un `SoundPlayer.Play` asynchrone déclenché depuis un handler tenu sous deux verrous n'est pas asynchrone du point de vue du fil audio ; et un correctif d'allocation doit d'abord vérifier ce que l'API consomme en aval (ici, tout le tableau) avant de promettre un buffer réutilisé | §5.5.1, §7.8 |
| 150 | **Micro-duplications : trois façons de dire deux fois la même chose, dont l'invariant le plus non négociable du produit, et trois pièges de lecture (constats O1, O3, H2).** Lot mécanique, aucun changement de comportement — mais chaque copie était une occasion de corriger l'une en oubliant l'autre. **O1** — le ressort d'échelle d'une surface flottante (`ScaleTransform` animée, badge/bulle/`DragLift`) vivait en **trois** corps identiques, dont **deux avaient interverti leurs paramètres** `to`/`milliseconds` : `AnimateScale(null, 220, 0.97)` copié d'un fichier à l'autre compilait sans erreur en signifiant *autre chose*. Point unique `GlassScale.Animate(ScaleTransform, double? from, double to, double milliseconds, Action? onCompleted)` dans `UI/Glass/` ; la garde `_held` (§7.10.13) **reste** chez `DragLift`, portée par le `onCompleted` que Release fournit — le helper ignore le geste. **O3** — deux sous-cas. (a) Le style « fenêtre outil non activable » (`WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`), **l'invariant §7.2 le plus non négociable du produit**, était posé à la main dans trois `OnSourceInitialized` byte-identiques (`BadgeWindow`, `NoteBubbleWindow`, `PowerHudWindow`) : réduit à un point unique greppable `Win32.MakeNoActivateToolWindow(hwnd)` (la dérogation locale `SetWindowActivatable` de la bulle, §7.9.3, ne bouge pas). (b) Bornes, formules et défauts en double/triple source de vérité — le clamp `1..12` de `Bubble.MaxVisible` (trois exemplaires), le mapping libellé → taille de police du badge (deux), la formule `Min(5000, silence+600)` de l'arrêt automatique (deux), les modèles par défaut `claude-sonnet-5`/`claude-haiku-4-5` (initialisation *et* repli) — regroupés en `Models/SettingsBounds.cs` (constantes nommées + trois helpers purs, testés). Ce qui **n'y entre pas**, et c'est la moitié de la décision : les divergences *voulues* restent locales — opacité badge 0,40 fichier / 0,60 UI (Annexe D 65, §9.4), `SelectionRewrite.MaxCharacters` 200 / 5 000, `History.MaxEntries` 1..10 000 / 25..1 000 (§9.5) ; une double valeur justifiée n'est pas un doublon. **H2** — trois pièges de lecture désamorcés : `Behavior.StartWithWindows` (écrit mais jamais relu — la vérité est la clé de registre Run) annoté comme **miroir** non-autoritaire ; l'en-tête de `Tests/VoxLocal.Tests.csproj` (« ne teste que des classes pures », faux depuis le lot 21 qui instancie des fenêtres WPF) rafraîchi ; le « 1.2.0 » du paquet NuGet Velopack (`VoxLocal.csproj`) commenté comme coïncidence fortuite avec la version produit — le troisième « 1.2.0 » non-produit (outil `vpk`, `scripts/build-velopack.ps1`) laissé à une passe hors campagne (les `*.ps1` ont un BOM que l'outillage d'édition retire). Enseignement : une duplication n'est un défaut que si les copies **doivent** rester égales ; l'audit d'un doublon commence par distinguer la répétition accidentelle (à fusionner) de la divergence délibérée (à documenter, jamais à « corriger ») — et le cas le plus dangereux n'est pas la valeur numérique répétée mais l'invariant de sécurité (§7.2) recopié, qu'un seul des trois sites pourrait un jour cesser de poser | §7.2, §7.10.13, §9.4 |
| 151 | **Les deux plus gros code-behind du dépôt découpés en `partial class` — déplacement pur, aucun changement de comportement (constat O4).** `SettingsWindow.xaml.cs` (1806 l., 16 dépendances de constructeur) et `NoteBubbleWindow.xaml.cs` (1550 l.) étaient déjà régionalisés en bandeaux `// ─── … ───` suivant les onglets et les fonctionnalités, l'état de chaque bloc encapsulé — mais la longueur rendait la **revue** coûteuse : retrouver la dérogation `SetWindowActivatable` (§7.9.3) au milieu de 1300 lignes, ou vérifier qu'un bloc IA ne modifie pas le constructeur. Chaque bandeau est **déplacé, jamais réécrit**, vers un fichier `partial class` frère ; les commentaires d'Annexe D embarqués (D88/98/100/103/120 côté bulle, D72/82 côté paramètres) voyagent avec le code, le résultat est byte-identique. `SettingsWindow` cède quatre régions IA à `SettingsWindow.Ai.cs` (retouche §7.13, puissance §7.16, correction auto §7.15, clé/légende §9.8) et la région actions à `SettingsWindow.Actions.cs` (§7.14/§9.9), retombant de 1806 à 970 l. ; `NoteBubbleWindow` cède trois régions non contiguës à `.Actions.cs` (barre d'actions §7.14.5), `.Edit.cs` (édition directe §7.9.3) et `.Reveal.cs` (actions révélées au survol §7.9.7), retombant de 1550 à 848 l. **Interdits O4 tenus** : constructeurs + `InitializeComponent` + le seul `OnSourceInitialized` posant `WS_EX_NOACTIVATE` restent au fichier principal ; `_initializing` reste initialisé avant `InitializeComponent` ; `SetWindowActivatable` voyage vers `.Edit.cs` (la région §7.9.3 qu'elle habite) mais **reste `private`** — l'interdit vise la visibilité, pas l'emplacement, et `partial` ne change pas l'accès inter-fichiers. Aucun test neuf : un déplacement structurel n'ouvre aucune couture unitaire, et les tests de fumée existants (`SettingsWindowSmokeTests`, `NoteBubbleSmokeTests`/`NoteBubbleRestTests`, construction positionnelle) échoueraient sur une `partial` cassée ou un `InitializeComponent` déwiré. Enseignement : la longueur d'un fichier n'est pas en soi un défaut — ce qui se paie, c'est de devoir lire 1300 lignes pour trouver la seule qui déroge à un invariant de sécurité ; la découpe mécanique par région rend cette ligne greppable sans rien changer d'autre | §4.1, §7.9.3, §7.14.5 |
| 152 | **L'hygiène opposable : rendre le build intraitable sur ce qu'il tolérait, sans rien changer d'observable — mais scopée au code livré (constat H1).** Le dépôt tenait déjà une discipline à la main (`ConfigureAwait(false)`, `StringComparison.Ordinal`, NuGet épinglés, zéro `NoWarn`) sans que rien ne la rende *opposable* : `dotnet build` à la racine ne compilait pas les tests (aucun `.sln`), la version du SDK n'était pas épinglée quand tous les NuGet l'étaient, `Nullable`/`ImplicitUsings`/`LangVersion` étaient dupliqués dans les deux `.csproj`, et surtout le code neutralise le nullable par des `!` de champ (`_log!`, `_settings!`…), chacun justifié par la séquence de démarrage — mais un `!` de trop est un `NullReferenceException` **sans le moindre avertissement**. Échafaudage posé sans toucher une ligne de code produit (L1) : `VoxLocal.sln` (les deux projets, les tests compilent par défaut), `global.json` (SDK installé, `rollForward=latestFeature`), `Directory.Build.props` (trois props communes remontées + `AnalysisLevel=latest-recommended` + `EnforceCodeStyleInBuild`), `.editorconfig` minimal (UTF-8, indent 4 ; aucune sévérité — la fixer changerait le décompte — ni fin de ligne — LF-BOM et CRLF cohabitent). Les analyseurs alors actifs ont mesuré **54 sites uniques** (le brut ×4 par la passe WPF `_wpftmp`), **tous** traités en préservant le comportement (L2) : CA1001 ×5 par `[SuppressMessage]` justifié PAR TYPE (les deux services sont des singletons partagés — `IDisposable` cascaderait sur leurs porteurs ; `App` est un `Application` ; les fenêtres disposent déjà leur CTS en fin de flux) ; CA1305 ×23 + CA1304 par culture **explicite** choisie site par site (`InvariantCulture` au machine/rapport, `CurrentCulture` à l'affichage FR, `ToUpperInvariant` au vocabulaire déterministe) ; CA1859 ×8 (type de retour narrower), CA1806 ×8 (discard sur P/Invoke ignoré), CA1725 ×4 (paramètre = base), CA1838 ×2 (`StringBuilder`→`[Out] char[]`), CA1822 ×2, CA1826. **Verrou final `TreatWarningsAsErrors=true` (L3)** : tout avertissement casse désormais le build — le `!` muet ne peut plus passer. Décision de **périmètre** tranchée à l'implémentation : TWAE est *scopé à la production*. Sa raison d'être ne vaut que pour le code **livré** ; or le projet de tests, qui n'expédie rien, trip des idiomes xUnit hors des 54 sites de production — CA1707 (noms à underscores, convention **voulue**), CA1861 (tableaux `[InlineData]` constants), CA1305/CA1310/CA1816, un total (22 sites hors CA1707) **non prévu par l'audit ni le heads-up**. Réécrire du code de test non livré serait un refactor hors du lot (règle 4) ; pister une liste mouvante de règles de style serait fragile. Le projet de tests désactive donc TWAE localement (la propriété du csproj écrase `Directory.Build.props`, importé avant) et neutralise le seul CA1707 (permanent) pour la lisibilité ; la dette de style restante est signalée pour une passe humaine. Enseignement : une discipline « tenue à la main » ne devient une garantie que le jour où l'outil la refuse — mais le périmètre du refus se règle sur ce qui est livré, pas sur tout ce qui compile | §2.3 |
| 153 | **La barrière honnête : deux vérités qu'elle se devait de dire, sans changer ce qu'elle refuse (constat S5).** La garde d'invocation (§7.14.4, règle 6) relève chaque `tool_use` du flux et abandonne l'appel dès qu'un outil hors allowlist a servi. Elle est *a posteriori* — assumé depuis la v1.7 — mais le produit le cachait à deux endroits. (a) **Message.** « Action **annulée** par sécurité » couvrait indistinctement le reçu `init` (règle 5, *préventif* : rien n'a été appelé) et cette garde (règle 6 : l'outil a déjà tourné, l'effet peut être acquis). Vrai pour l'un, faux pour l'autre — l'Annexe D 103 (« ne jamais afficher une affirmation dont on n'a pas le signal ») prise en défaut sur son propre terrain. Le libellé se scinde selon le contrôle qui déclenche : la garde d'invocation dit « un outil inattendu a été appelé — le résultat est écarté ; l'opération a pu avoir lieu », le reçu `init` garde « annulée » (§7.14.7, piège 16). (b) **Découverte.** Sur l'appel de découverte, allowlist vide par construction et serveur cible exempté du refus par serveur (Annexe D 93, sinon la panne totale du lot), un `permissions.allow` personnel sur un outil d'écriture du serveur découvert peut l'exécuter (mesuré sur l'appel 1 d'avant-correctif, Annexe D 94, même configuration). Durcissement : quand un cache d'outils existe **déjà** pour le serveur cible, ses outils marqués « Écriture » sont refusés nommément (règle 2 bis) *même* pendant la découverte — on ferme le connu. Le reste est **structurel** : une première découverte sans cache, ou un outil apparu côté serveur depuis la dernière (cache périmé), restent hors d'un refus préventif, car on ne peut pas clore une allowlist dont l'objet est d'apprendre des noms ; là, la règle 6 est le seul filet, *a posteriori* (§7.14.7, piège 17). Interdit tenu : ne jamais refuser le serveur cible (Annexe D 93). Enseignement : quand une barrière a une limite assumée, la première dette n'est pas de la fermer — c'est de ne pas laisser l'interface prétendre qu'elle n'existe pas | §7.14.4, §7.14.7 |
| 154 | **La veille : une horloge qui s'arrête, et un fragment collé au réveil dans la mauvaise fenêtre (constat C4).** Le canal `RegisterSuspendResumeNotification` (§5.1.8, v1.2) livrait déjà `PBT_APMSUSPEND` — la spec le nommait même dans sa liste — mais `WndProc` ne filtrait que les deux événements de *reprise*. Deux conséquences, l'une gênante et l'autre grave. (a) **Aucun délai ne peut plus expirer.** Toute la temporisation de session se compte en échantillons (`_sessionSamples * 1000 / SampleRate`) : c'est un choix sain — l'horloge suit l'audio réellement capturé, pas le temps mural — mais il suppose que l'audio coule. En veille il ne coule plus, donc ni le silence de 2 s ni le plafond de 55 s ne tombent : badge affiché et hook clavier bas niveau posé pendant toute la veille. (b) **Le fragment d'avant-veille est injecté au réveil.** Le handler de reprise appelait `RequestStop()`, qui décode **et injecte**, dans la fenêtre au premier plan à cet instant — pas la cible mémorisée au déclenchement (§8.6), qui peut avoir disparu depuis des heures. Le commentaire du code affirmait « la capture d'avant-veille est invalidée » : une intention que `RequestStop` ne réalisait pas, l'écart le plus coûteux à repérer puisque le code *disait* faire la bonne chose. Correctif : `PBT_APMSUSPEND` → événement `SystemSuspending` → `Cancel()`, jamais `RequestStop()` — l'audio est jeté, rien n'est décodé ni injecté (§5.6-5). La perte est assumée : la veille interrompt de toute façon la dictée, et l'utilisateur préfère perdre une phrase que la voir surgir n'importe où. Le handler de reprise, lambda `async void` — donc dont l'exception est **non rattrapable** et tue le processus, et de surcroît invisible à un `grep async void` — reçoit un `try/catch` journalisant. Enseignement : un compteur dérivé d'un flux hérite des pannes de ce flux ; là où une horloge murale aurait seulement mal mesuré, un compteur d'échantillons s'**arrête**, et tout ce qui en dépend cesse silencieusement d'exister | §5.1.8 |
| 155 | **Le presse-papiers, seul chemin par lequel une transcription quittait la machine (constat S6).** Le §8.4 énonçait depuis la v1.0 que les gestionnaires de presse-papiers « captureront le texte injecté » et que « c'est inhérent à la méthode ». C'était faux : Windows documente trois formats par lesquels une application déclare un contenu sensible, et le dépôt n'en portait aucun (grep exhaustif vérifié sur `ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory`, `CanUploadToCloudClipboard`). Avec l'historique Win+V et sa synchronisation entre appareils activés — deux réglages Windows courants — chaque dictée était conservée et potentiellement **envoyée chez Microsoft**, sans qu'aucun des consentements du produit (§7.12, §7.15) ne soit en jeu : le seul chemin de sortie qui ne demandait rien à personne. Aggravant : VoxLocal « restaure » le presse-papiers après le collage (§8.4), ce qui donne à l'utilisateur l'illusion exactement inverse — l'historique, lui, a déjà capturé. Correctif : un point d'écriture unique (`ClipboardPrivacy`) construit un `DataObject` portant le texte plus les trois formats à DWORD `0`, et **toutes** les écritures de texte issu de VoxLocal y passent (injection, replis « cible perdue », copie depuis une bulle ou l'historique). **Décision produit prise à contre-pied de l'audit** : celui-ci recommandait un réglage `behavior.excludeFromClipboardHistory` par défaut vrai ; retenu sans réglage du tout, parce qu'une case à cocher n'aurait offert que la faculté d'affaiblir une garantie de confidentialité pour un bénéfice déjà couvert — l'historique interne (§10.2) est le filet de récupération du produit, pas Win+V. Trois limites énoncées plutôt que masquées : la **restauration** du contenu antérieur écrit en clair (il appartient à l'utilisateur — l'exclure le retirerait de son propre historique) ; la **sélection capturée** (§7.13.3) échappe à la mesure, la copie étant faite par l'application cible à qui l'on envoie Ctrl+C et à laquelle aucun format ne peut être attaché de l'extérieur ; la **sentinelle** `GetClipboardSequenceNumber` continue de voir le changement, `SetDataObject` incrémentant le compteur comme toute écriture. Enseignement : « c'est inhérent à la méthode » est la formulation par laquelle une spec cesse de chercher — ici la plateforme offrait la réponse depuis Windows 10 1809, exactement la cible minimale du produit | §1.1, §8.4 |

| 156 | **La passe d'hygiène : six défauts que la campagne avait VUS sans les corriger, tous muets (BUGS hors tâche).** L'agent de campagne les avait relevés hors du périmètre de sa tâche du tour, chacun documenté et laissé à l'arbitrage humain ; ils partagent un trait — aucun ne se voit à l'usage, et aucun analyseur ne les signale. (1) **Vocabulaire, casse dépendante de la locale** : `RegexOptions.IgnoreCase` sans `CultureInvariant` fait suivre l'APPARIEMENT à la culture courante ; sous une locale turque « I » ne s'apparie pas à « i » (§9.6 promettait pourtant « déterministe »). Le pendant, côté appariement, du CA1304 déjà traité côté sortie — invisible aux analyseurs, il n'existe pas de règle CA sur `Regex.IgnoreCase`. (2) **Septième surface d'`ex.Message`** : `SpeechEngine.LoadFailureMessage` manquait à l'énumération du constat S3, qui n'en listait que six — le grep du constat cherchait les sites d'AFFICHAGE, pas les **champs** qui les alimentent. (3) **Le filtre S2 ne couvrait que `Logger.Error`** : `Warn` n'ayant pas de surcharge à exception, une quinzaine de sites préformataient `$"… {ex.Message}"`, hors de portée du filtre — la garantie « par construction » du §10.3 avait un trou de la taille de la moitié du journal. Le point de décision est extrait en `SafeDetail` (pure, testée) et partagé par `Warn`, `FormatError` et le pont MCP (qui écrit sur `stderr`, sans logger, et réinventait son formatage) ; pas de pile sur un avertissement, qui se répète. (4) **Deux fuites** : le client IA remplacé sans être libéré au changement de clé (son pool HTTP avec), et un `CancellationTokenSource` dont la libération était LINÉAIRE — donc **sautée par le `return` du chemin de succès** dans `ModelDownloadWindow`, ce que la note d'origine sous-estimait (« si le dispatcher meurt » : en réalité, à chaque téléchargement réussi). Les deux passent en `finally` ; les disposer dans `OnClosed` reste exclu, cela frapperait un jeton en vol. (5) **Le troisième « 1.2.0 »** de `build-velopack.ps1` — la version de l'outil `vpk`, homonyme du produit et du paquet NuGet — enfin commenté ; il l'avait été refusé à la campagne, qui s'interdisait les `*.ps1` à cause du BOM UTF-8 que l'outillage d'édition retire (édition faite en `utf-8-sig`, BOM et CRLF vérifiés après coup). (6) **La dette de style du projet de tests** traitée (11 sites réels — le « 22 » de L3 comptait le double passage WPF), ce qui permet de **retirer la dérogation** : `TreatWarningsAsErrors` s'applique désormais aux deux projets, seul `CA1707` (noms de tests à underscores, convention voulue) reste neutralisé. Enseignement : un défaut « relevé mais hors périmètre » n'est pas une dette neutre — il est déjà diagnostiqué, donc son coût de correction ne sera jamais plus bas qu'au moment où on l'a vu ; ce qui le rend dangereux, c'est qu'aucun des six n'aurait jamais produit de symptôme réclamant qu'on y revienne | §2.3, §9.6, §10.3, §13 |
| 157 | **Le plateau des favoris laisse voir le bureau, flouté — troisième jet de la transparence, et il a fallu le bon diagnostic ET la bonne API (demande utilisateur, 30/07/2026).** Le §7.17.3 avait arrêté « fond opaque » après deux jets ratés (le « film blanc », deux tours de recette perdus) ; or le diagnostic consigné — le fond de composition WPF laissé **blanc** sous un voile semi-transparent — désignait une pièce que le dépôt possédait déjà : rendre ce fond transparent (`HwndTarget.BackgroundColor`) **avant** que quiconque ne peigne, la mécanique du §7.10.7, en production sur deux fenêtres. Première tentative : reprendre `WindowBackdrop.TryApply` tel quel — et à l'écran, **toujours un aplat noir**. Une sonde à cinq variantes (fenêtres d'essai réelles, captures d'écran **composées**) a départagé : `DWMWA_SYSTEMBACKDROP_TYPE` est **accepté** (`S_OK`) sur une fenêtre sans cadre, petite ou plein écran, cadre étendu ou non — et composé en **aplat opaque, sans aucun flou** ; l'Acrylic « blur-behind » (`SetWindowCompositionAttribute`, `ACCENT_ENABLE_ACRYLICBLURBEHIND`, `WCA_ACCENT_POLICY`) rend, lui, le **vrai flou du bureau**, petite fenêtre comme plein écran. Retenu : accent Acrylic à teinte légère (~8 % de `#0B0C0F`, l'alpha zéro empêchant le flou sur certains builds) + **scrim** WPF — le dégradé radial de la maquette à ~10-16 % — soit ~15-20 % d'assombrissement total, le flou assurant à lui seul le contraste ; gardes `AllowMaterial` et fond de composition transparents repris de `WindowBackdrop` (`TryApplyBlurBehind`, même fichier) ; repli dégradé opaque si refus (règle 11.7), **journalisé** — un refus est un signal (§10.3). Assumé : API non documentée mais stable depuis Windows 10 1803 (PowerToys, Files…) ; sa lenteur connue au **déplacement** de la fenêtre est sans objet, le plateau est immobile. Second piège, découvert à l'usage : l'accent **perd le premier rendu complet** de toute fenêtre du processus après la première — flou seul, plateau invisible… à l'exception du **curseur de la recherche**, qui clignotait sur le vide : les redessins **partiels** composent, seul le rendu initial est perdu, et c'est ce curseur qui a donné le diagnostic. Correctif : un redessin complet forcé après la première présentation (`OnContentRendered` → `InvalidateVisual`). Vérifié par capture composée sur **trois ouvertures successives** : le plateau réel, ouvert par un double-Ctrl synthétique, montre couloirs et cartes sur le bureau flouté. Enseignement double : une « conclusion tenue » reste révisable quand son propre diagnostic pointe un correctif éprouvé ailleurs ; et un `S_OK` n'est pas un rendu — la seule preuve d'un effet de composition est l'écran composé, capture ou œil, jamais le code de retour | §7.17.3, §7.10.7 |
| 158 | **L'anneau du plateau : un trait là où la maquette peint une aura (demande utilisateur, 31/07/2026).** Pendant un glisser, la case visée s'allumait d'un **trait** dégradé de 2 px doublé d'une ombre portée violette — une bordure, quand la maquette pose une **aura** : la roue conique des cinq teintes, floutée (`blur(11px)`), fondue aux bords par un masque radial, débordant de 14 px autour de la case, à 0,85 sur la case visée et 0,3 sur **chaque place libre** pendant le geste — ce second état n'existait pas du tout. Le dépôt possédait pourtant la brique exacte : `ConicWheel` (§7.11.4), la roue conique mélangée en OKLab, peinte une fois et mise en cache. Rendu WPF : la roue en `ImageBrush` sur un rectangle arrondi débordant, `BlurEffect` sur l'hôte et `OpacityMask` radial reproduisant le masque CSS (`66 % 78 %`, noir à 44 %, transparent à 82 %). Deux écarts assumés : l'aura ne **tourne pas** (§7.11.3 — rien ne tourne au repos ; et un transform dans un template est figé, §7.10.5), seule son opacité suit le geste ; et elle **sort de l'arbre visuel** hors geste (`Visibility` liée, pas seulement l'opacité) — un élément à opacité nulle se compose quand même, et vingt effets de flou invisibles ne sont pas gratuits. Fidélité au passage : l'anneau et le grossissement ignorent désormais la case d'**origine** (`isOver && !isSource` dans la maquette) — s'allumer en survolant sa propre case promettrait un dépôt qui n'est qu'un non-geste. Enseignement : quand une maquette de référence existe, « s'en inspirer » n'est pas l'implémenter — l'écart se mesure élément par élément, et celui-ci portait le seul retour visuel du geste central du plateau | §7.17.3 |
| 159 | **L'invariant §C1 avait une porte de sortie : la référence native était lue AVANT le verrou censé la protéger (audit mémoire/perf du 27/08/2026, plan 25 §3.2).** L'entrée 144 (a) avait fermé le côté *destructeur* de la course — `SpeechEngine.Dispose` libère `_finalRecognizer` puis `_partialRecognizer` **sous** `_finalGate`/`_partialGate` — et adossé l'invariant à une attente : `TranscriptionSession.Dispose` attend la fin de `FinalizeSession` avant que `TeardownOnce` ne dispose le moteur, « plus aucun décodage n'est en vol quand on prend les verrous ». Deux détails la rouvraient. (1) Côté *lecteur*, `DecodeFinal` et `DecodePartial` capturaient le champ **avant** leur `lock` : entre la capture et l'entrée dans le verrou, la référence n'est protégée par rien. (2) L'attente est **bornée à ~2 s** — elle doit l'être (hors verrou, sinon interblocage : `FinalizeSession` prend `_finalGate` via `DecodeFinal`), alors qu'une fin de session légitime peut durer bien plus (drain de la chaîne de décodage sur 30 s de parole, appel réseau de correction §7.15). Passé le délai, le journal écrit « libération forcée » et le moteur est disposé : un décodage encore en vol appelait `CreateStream()` sur un objet natif détruit → `AccessViolationException` non rattrapable, sans une ligne de journal — exactement le symptôme que §C1 devait faire disparaître, et que le diagnostic du §2.5/§10.3 aurait imputé à un `Stop-Process` externe. Correctif (quatre lignes, aucun coût) : la lecture du champ descend **sous** le verrou dans les deux décodages ; `Dispose` y met déjà le champ à `null` sous le même verrou, donc un décodage qui gagne la course lit une référence vivante et un décodage qui la perd lit `null` — comportement observable inchangé (`InvalidOperationException` « Moteur non chargé » côté final, `null` sans aperçu côté partiel). Enseignement : un verrou ne protège que ce qui est **lu** sous lui ; adosser un invariant de durée de vie à une attente *bornée* en fait un filet de sécurité, jamais une garantie — la garantie doit tenir même quand le filet cède, et ici elle ne coûtait que de déplacer une ligne | §5.6, §5.8 |
| 160 | **Le tube MCP avait une durée bornée et un volume libre — un déni de service local à quatre tampons (audit mémoire/perf du 27/08/2026, plan 25 §3.4, point 1).** `McpPipeServer.ReadLineRawAsync` lisait **octet par octet** dans une `List<byte>` sans plafond, et le jeton d'annulation qu'elle reçoit ne tombe qu'à l'**arrêt du serveur** : une connexion ouverte qui n'envoie jamais de `\n` n'est jamais interrompue. Le tube n'accepte que quatre instances de serveur (une par session de Claude Code, §2.5) ; un processus local du **même utilisateur** — l'ACL du tube borne la sévérité à ce seul cas, il n'y a pas de surface distante — pouvait donc les occuper toutes les quatre, faire croître quatre tampons indéfiniment et priver les vrais ponts de toute acceptation, sans qu'aucune ligne de journal ne le dise. Bornes gelées avant l'implémentation : **64 Ko par ligne** (une requête nominale — `{"op":"dictate",…}` — pèse ~100 octets, le rapport est de 600) et **10 s d'inactivité de lecture** par lecture, jamais un délai global (un client légitime a le droit d'être lent, pas d'être muet). Le dépassement de l'une ou l'autre est traité comme une **fin de flux** : retour `null`, connexion fermée **sans réponse** — répondre supposerait une requête, et on n'en a jamais lu une complète. Au passage, lecture par blocs : le coût par octet d'un `ReadAsync` d'un octet sur un `NamedPipeServerStream` n'était pas la faille, mais il n'avait aucune raison d'être. Enseignement : une entrée dont la **durée** est bornée peut rester non bornée en **volume**, et c'est la borne qu'on oublie de vérifier — le contrôle de flux d'un protocole texte tient dans le terminateur, or c'est précisément ce que l'attaquant refuse d'envoyer | §2.5, §7.14 |
| 161 | **Le backstop de l'agent plafonnait le temps, pas ce qui s'accumulait pendant ce temps (audit mémoire/perf du 27/08/2026, plan 25 §3.4, point 2).** `ClaudeCodeAgent.RunProcessAsync` protégeait déjà de l'agent *trop long* (240 s, arbre tué — entrée 144) et de l'agent *orphelin* ; il ne protégeait de rien du côté du volume. `stdout` et `stderr` étaient chacun avalés par un `ReadToEndAsync` pendant toute la durée autorisée, puis `ReadStream` re-`Split('\n')` et reconstruisait — pic transitoire à ~2-3× le volume lu. Un CLI ou un connecteur MCP bavard (un outil de lecture rendant un gros document, une boucle de journalisation) faisait donc grossir deux chaînes sans plafond, à la merci d'un tiers dont le contenu n'est ni choisi ni connu de VoxLocal. Rétention **transitoire** — libérée à la fin de l'action, jamais une fuite — mais rien ne la bornait. Plafond gelé : **16 Mo cumulés** stdout + stderr ; au-delà, l'arbre est tué (chemin non nominal, `TryKillTree`, comme pour l'échéance) et l'action rend un **échec explicite** « sortie de l'agent trop volumineuse ». Deux issues écartées à dessein : l'exception non gérée (le §13 veut un message, pas un plantage) et surtout la **troncature silencieuse**, qui rendrait un compte rendu d'apparence complète à partir d'un flux amputé — la faute même que le §7.14.9 nomme, « du texte rendu n'est pas l'opération a eu lieu ». Enseignement : un backstop se définit par la dimension qu'il borne ; en nommer une (la durée) donne l'illusion que le processus est encadré, alors que chaque dimension non nommée reste ouverte — et la mémoire est celle qu'on ne voit pas venir, puisqu'elle ne se manifeste par aucune lenteur | §7.14.4, §7.14.9 |
| 162 | **L'IA de VoxLocal n'avait qu'un fournisseur possible, et rien ne l'exigeait (plan 27, décision utilisateur du 28/08/2026).** Les trois chemins de texte (§7.12, §7.13, §7.15) étaient câblés en dur sur le SDK Anthropic : exceptions typées de `Classify()`, sortie structurée `output_config`, vocabulaire d'effort, catalogue de trois modèles Claude, clé unique dans `credentials.dat`. Or l'acquis réel de ces trois lots — les prompts, la délimitation par nonce, `TryReadOutput`, `IsPlausibleCorrection`, `ShouldAutoCorrect`, et l'enum `AiRewriteStatus` que le badge et les bulles consomment — est **portable tel quel** ; seul le transport ne l'est pas. Un utilisateur déjà équipé d'une clé OpenAI, Mistral, Groq ou OpenRouter, ou faisant tourner un modèle en local avec Ollama — le positionnement même de VoxLocal — devait ouvrir un compte Anthropic. D'où le contrat `IAiProvider`, la façade `AiRewriteService` qui route sur `ai.provider` (**défaut `anthropic`**, borné par `Sanitize`), et un second prestataire **générique « compatible OpenAI »** (`chat/completions` en `HttpClient` nu, aucune dépendance nouvelle, clé facultative pour Ollama, jamais de `response_format`, `max_tokens`, lecture JSON tolérante) plutôt que trois intégrations natives : un seul transport en couvre cinq. **Non-régression absolue** : un `settings.json` d'avant le plan produit exactement les mêmes requêtes qu'avant, sans re-consentement (mêmes destinataires possibles, seul le choix s'élargit) et sans renommage de `credentials.dat`. **Aucun identifiant de modèle tiers en dur** : invalide à la publication suivante du fournisseur et invisible avant le premier 404, c'est un champ saisi. Les actions dictées (§7.14), le serveur MCP `ask_user` et l'échelle de puissance (§7.16, qui reste Anthropic) sont hors périmètre | §7.18, §4.1, §10.4 |
| 163 | **Cinq sections décrivaient encore « l'API Claude » là où il n'y a plus qu'« un prestataire » (plan 27, tâche [S2]).** Suite de la ligne 162 : le §7.18 pose le contrat, mais les sections qui l'emploient continuaient de nommer un fournisseur unique — et une spec qui se contredit d'un § à l'autre laisse le code choisir. **§7.12 et §7.13** — le transport est celui de `ai.provider` (défaut `anthropic`) ; les quatre règles de confidentialité, la discipline de prompt (Annexe D 108), la sentinelle de capture et les gardes de lecture sont **inchangées** ; le consentement nomme le prestataire par son **nom d'affichage**, et **aucun re-consentement** n'est demandé — ni au parc existant (§2.1.9 du plan : prestataire implicite `anthropic`, mêmes destinataires qu'avant), ni au changement de prestataire dans les Paramètres, où le nom est sous les yeux. La sortie structurée n'étant garantie que chez `anthropic`, `kind` = « retouche » par défaut redevient un vrai filet. **§7.15** — le « modèle rapide » de la correction automatique est rendu par une fonction pure : `ai.autoCorrectModel` chez `anthropic`, `ai.compat.fastModel` sinon, **repli sur** `ai.compat.model` ; `ShouldAutoCorrect` teste la **disponibilité du prestataire** au lieu de la seule présence d'une clé (condition identique chez `anthropic`) ; fail-open silencieux, prompt dédié D2 et délai 5..30 s inchangés. **§7.16** — l'échelle de puissance et la molette restent **propres à `anthropic`** (§2.1.5, gelé) : cinq crans de modèles Claude et un vocabulaire d'effort qui n'existe nulle part ailleurs. Hors Anthropic, le hook ne consomme pas l'événement (il repart intact vers l'application dessous) et le pas-à-pas est **masqué plutôt que grisé** ; le cran restant déduit et jamais persisté, revenir à Claude le retrouve intact. **§9.8** — l'onglet nomme d'abord le destinataire : sélecteur en tête, panneau conditionnel (préréglage → base URL en lecture seule sauf « Personnalisé », modèle, modèle rapide facultatif), clé et « Tester la clé » portant sur le prestataire **sélectionné**, puissance masquée hors Anthropic. Tour de documentation : aucune ligne de code, suite verte inchangée. |
| 164 | **Le prestataire compatible obligeait l'utilisateur à TAPER un nom de modèle, et son journal écrivait ce champ libre en clair (recette du 28/08/2026, 13 h 39-13 h 53).** La campagne du plan 27 avait gelé « aucun identifiant de modèle tiers en dur » (§7.18.6) et « molette réservée à Anthropic » (§7.18.3) parce que l'agent de la boucle n'avait pas le réseau et ne pouvait vérifier aucun nom — une décision d'**outillage** prise pour une contrainte de **produit**. Résultat mesuré à la première recette : l'utilisateur, pour qui « le modèle se choisit à la molette », a collé sa clé OpenAI dans le champ « Modèle » ; le prestataire restait indisponible (aucune clé au magasin), Ctrl+& ne produisait qu'une notification muette, puis — clé enregistrée mais modèle toujours égal à la clé — trois 404 d'affilée, et la ligne « Question IA démarrée (… modèle sk-proj-…) » a **écrit la clé dans le journal du jour**, en plus de `settings.json` : deux violations du §10.4/§13, et une clé à régénérer. Trois correctifs, tous en fonctions pures testées : (1) le préréglage pré-remplit les modèles, **vérifiés sur la documentation du fournisseur le 28/08/2026** (OpenAI famille GPT-5.6 avec tarifs, Groq, Mistral), et le préréglage OpenAI reçoit **sa propre échelle de cinq crans** (§7.16.2) sur la paire `ai.compat.model` + `ai.compat.effort` — sur OpenAI, l'utilisateur ne fait que coller sa clé ; le budget passe en `max_completion_tokens` et `reasoning_effort` part avec le cran (les modèles à raisonnement d'OpenAI refusent `max_tokens`, §7.18.4) ; (2) le champ « Modèle » passe dans un panneau « Avancé » replié, et une saisie à **forme de clé** (préfixe `sk-`, `gsk_` ou `AIza`, ou 32 caractères et plus sans séparateur) est refusée par l'onglet, vidée par `Sanitize` et remplacée par le défaut du préréglage ; (3) le modèle journalisé est **masqué** dès qu'il a cette forme (`MaskModelForLog`). Enseignement, double : une règle posée pour protéger la boucle autonome ne doit pas survivre telle quelle au retour en session interactive — le réseau revenu, « non vérifiable » redevient « vérifié à telle date » ; et tout champ **libre** qui atteint le journal est une fuite en attente, quel que soit son nom — le §13 ne se vérifie pas sur ce qu'un champ est censé contenir, mais sur ce qu'un utilisateur pressé peut y coller | §7.16.2, §7.18.4, §7.18.5, §7.18.6, §9.8 |
| 165 | **La question dictée pouvait tout demander sauf ce qu'on avait sous les yeux — et son prompt le disait au modèle (plan 28, 31/08/2026).** Le §7.13.7 fait du geste sans sélection une **question**, dont le prompt affirmait au modèle qu'il ne disposait pas d'« informations qu'il n'a pas — l'écran de l'utilisateur ». Or c'est précisément ce qui manquait : la question qu'on pose le plus souvent porte sur une capture, une figure, un graphique — déjà dans le presse-papiers (`Impr. écran`, `Win+Maj+S`, une image copiée depuis un navigateur), à un `Ctrl+&` de distance. La décrire de vive voix pour qu'un modèle la devine était un détour absurde. Nouvelle section **§7.13.9** : l'image du presse-papiers est jointe **à la seule question**, avec aperçu retirable, fraîcheur mesurée (écouteur `AddClipboardFormatListener` qui ne mémorise que le couple `(séquence, TickCount64)` — jamais le contenu, jamais un format, jamais une taille ; moins de 60 s ⇒ joint d'office, âge inconnu ⇒ clic requis) et dégradation explicite quand le prestataire ou l'API n'accepte pas l'image. Trois amendements l'accompagnent : la capacité **`SupportsImages`** au §7.18.1 — vraie sur `anthropic`, vraie sur le **seul** préréglage OpenAI (vérifié sur la documentation du fournisseur le 31/08/2026, §7.18.6), ailleurs portée par une **attestation** utilisateur révoquée à toute écriture de `ai.compat.preset`/`ai.compat.model` ; la frontière de confidentialité au **§13** — ce qui sort (une image JPEG, une seule, dans le corps de la requête, sous trois conditions cumulatives) et ce qui n'est **jamais** écrit (ni disque, ni historique, ni journal ; le journal ne porte que dimensions, poids et âge) ; et le couple `UI/AttachmentPreviewWindow.xaml(.cs)` au **§4.1**. Le `CLAUDE.md` de la racine est corrigé de la même main : sa ligne « toujours du texte déjà transcrit, jamais l'audio » devenait fausse — c'était la seule phrase du dépôt qui résumait la frontière réseau, et la laisser périmée aurait fait mentir la relecture qui s'y fie. Ce qui **ne bouge pas**, écrit noir sur blanc pour que personne ne le « simplifie » : `SelectionCaptureResult.ShouldAskInstead` et le parcours retouche à l'octet près, le refus du statut `NonTextual` (il couvre aussi les fichiers de l'Explorateur : le faire basculer serait une révision normative du §7.13.7 pour un gain marginal), la dictée `Ctrl+²` et la correction automatique du §7.15 — aucun des trois ne voit jamais d'image. Enseignement : un prompt qui **décrit au modèle les limites du produit** est du code au même titre que le transport — quand la limite tombe, la phrase devient un mensonge actif, et c'est le prompt qu'il faut versionner (d'où deux prompts de question distincts, jamais une chaîne concaténée sous condition) ; et une promesse de confidentialité ne vaut que si elle s'arrête où le produit s'arrête : l'image est déjà dans l'historique `Win+V` de Windows, VoxLocal ne l'y a pas mise et ne peut pas l'en retirer — le dire est plus solide que de promettre trop | §7.13.9, §7.18.1, §13, §4.1 |
| 166 | **L'aperçu de la pièce jointe était une fenêtre à part — créée, placée, journalisée, et JAMAIS VUE (première recette réelle, 01/09/2026).** Le §7.13.9 le justifiait pourtant bien : le badge est désactivable, et son canal `ShowActivity` est muet pendant toute la dictée (§7.13.5) — donc l'aperçu méritait sa propre fenêtre. Le raisonnement tenait, la conclusion était fausse. À la première question réelle avec image, le journal montre l'enchaînement complet — image lue (824 × 647, 88 Ko), aperçu créé, réponse de 394 caractères contre 73 sans image, donc un modèle qui a bel et bien vu l'écran — et l'utilisateur : « tu vois bien qu'il n'y a rien », capture à l'appui. **Pendant qu'on dicte, l'œil ne quitte pas la pastille** ; ce qui se pose ailleurs pendant ces six secondes n'existe pas. La cause exacte de l'invisibilité n'a pas été cherchée : réparer une surface que la recette venait de désigner comme la mauvaise aurait été du travail perdu. La pièce jointe vit désormais DANS la pastille, à côté du texte partiel — ce qui était muet, c'était le canal `ShowActivity`, pas le badge, distinction que la première rédaction avait manquée. Contrepartie assumée et arbitrée avec l'utilisateur : la vignette y est trop petite pour vérifier le détail de l'image, et **badge désactivé ⇒ image jamais jointe** — sans surface, ni regard ni croix, donc pas d'envoi. Enseignement : un raisonnement juste sur une contrainte technique (« ce canal est muet ») peut désigner la mauvaise surface si l'on n'a pas mesuré **où le regard se trouve** ; et une recette réelle de trente secondes réfute ce que deux modèles en débat contradictoire avaient validé — le duel avait examiné le badge et l'avait écarté sur la bonne preuve de code, sans jamais poser la question de l'attention | §7.13.9 |
| 167 | **L'application savait toujours quel prestataire répondait, et ne le disait nulle part où l'on regarde (demande du 01/09/2026 : « savoir avec qui je parle et qui me répond »).** Le nom du prestataire n'apparaissait qu'à la configuration (§9.8) et au consentement (§7.18.8) — jamais sur les surfaces où l'on parle réellement à l'IA. Quatre points corrigés (§7.18.11). Trois enseignements, dont deux qui ont failli produire du faux. (a) **Un invariant peut interdire plus qu'il ne voulait** : « aucun consommateur n'apprend jamais quel prestataire a répondu » (§7.18.1) se lisait comme une interdiction d'AFFICHER, alors qu'il visait le **branchement** — le lire au pied de la lettre aurait fait refuser une demande légitime, le contourner en douce aurait défait la section. La distinction est désormais écrite : comportement contre ornement, et la fonction rend une valeur affichable, jamais un identifiant à tester. (b) **Le logo aurait menti quatre fois sur six** : `openai-compat` s'affiche « Compatible OpenAI » mais couvre aussi Mistral, Groq, OpenRouter, Ollama et « Personnalisé » (§7.18.4.1) ; router la marque sur le seul `ai.provider` — le réflexe, puisque c'est là que vit `DisplayNameOf` — aurait posé la fleur d'OpenAI sur un Mistral, soit l'inverse exact du besoin. La marque se décide sur le COUPLE prestataire + préréglage, avec repli neutre : le même raisonnement qu'au §7.18.6, où un modèle non vérifié n'entre pas en dur. (c) **La marque devait être figée à l'appel** : relue à la peinture, elle aurait changé sur une bulle déjà ouverte au moment où l'on change de prestataire dans les Paramètres — faux témoignage silencieux. Elle voyage donc avec le bandeau, comme lui. Deux notes d'exécution : le `.svg` officiel du logo Claude n'était **qu'un PNG encapsulé en base64**, d'où une vectorisation maison (arêtes orientées + Douglas-Peucker, 100 sommets, `#D97757` relevé sur les pixels) ; et le tracé OpenAI exige `F1` — WPF remplit en `EvenOdd` là où SVG est en `nonzero`, et l'entrelacement des anneaux se remplissait à l'envers. **Révision, recette du même jour** : deux corrections, et la même erreur derrière les deux — avoir raisonné sur la liste des surfaces plutôt que sur le regard. (a) Dans une bulle, la marque **remplace** la pastille d'état au lieu de l'accompagner : la spec avait argumenté l'inverse (« on échangerait qui a répondu contre par où c'est passé »), l'écran a répondu « ça fait doublon » — quand une marque est là, la pastille ne dit rien de plus qu'elle, et la marque le dit mieux puisqu'elle nomme le destinataire. (b) La **pastille** (§7.2) n'était pas dans la liste des surfaces, alors que c'est la seule qu'on regarde pendant qu'on attend l'IA — exactement le constat de la ligne 166, non réutilisé un jour plus tard sur le même écran | §7.18.11, §7.9.7, §7.13.5, §7.16.5, §9.8 |
| 168 | **« J'en ai marre de faire Ctrl+² à chaque fois que je veux parler » (demande du 02/09/2026, lot 29).** Deux besoins : se réveiller AU SON, livrer AU FIL DE L'EAU. Relevé concurrentiel du jour (§7.19.1) : les « mains libres » grand public (Wispr Flow, Superwhisper) collent tout à la fin ; seul hyprwhspr émet par bloc de silence ; aucun outil toujours-à-l'écoute (Dragon, Voice Access, Talon) n'existe sans états veille/éveil ni geste explicite — Dragon documente le micro éveillé qui transcrit les conversations téléphoniques. Architecture retenue : AUCUN état neuf ni pipeline neuf — la dictée continue est une politique de RELANCE au-dessus du cycle existant (`Idle → Listening → … → Idle`), décidée par `ShouldRearmContinuous` (pure) ; la « session infinie », envisagée d'abord, était fausse à coût caché : `_sessionAudio` est un tampon LINÉAIRE de 57 s à comptage global, le plafond de 55 s serait tombé pendant la veille et le tampon aurait débordé en une minute. D'où trois aménagements mesurés : rognage de veille (queue de 1,5 s conservée tant qu'aucune parole n'est vue, `_audioBase`, §7.19.5), plafond compté depuis la première parole de la phrase (§7.19.4), cible refixée au début de CHAQUE phrase (§7.19.6). Enseignement principal : une veille de plusieurs heures change la CLASSE DE COÛT de tout ce qui était acceptable 15 s — le badge animé à 30 Hz (leçon 116 réutilisée : badge calme en veille), le hook clavier global (retiré en veille : un Échap de fermeture de menu aurait désarmé le mode des heures après l'armement), le tampon linéaire, la notification « aucun texte » (une toux = une notification) ont chacun dû être réexaminés à l'aune de la durée. Échap reste fail-safe : il jette la phrase ET désarme — après Échap, plus rien n'écoute. Révision du jour même (« plus simple ») : raccourci DÉDIÉ Ctrl + é (VK 0x32, 0xA003) pour armer/désarmer, enregistré seulement si le réglage est coché (§6.7) — Ctrl + ² garde partout son sens historique (premier jet : en mode armé il clôtait la phrase sans éteindre la veille). Seconde retouche de recette, une heure plus tard : des SONS PAR PHRASE — début à la parole détectée, fin à la clôture (le silence total désorientait ; seules les relances de veille restent muettes) — et tout geste vocal COUPE la veille : Ctrl + ² désarme (phrase livrée), la retouche/question coupe et ENCHAÎNE (phrase jetée) | §7.19, §4.4, §6.7, §9.3, Annexe B |
| 177 | **« Que quand je parle à l'IA, elle me réponde en vocal » (demande du 02/09/2026, lot 30).** La réponse d'une question dictée (§7.13.7) arrive en bulle et s'y lit en silence — c'est le seul texte de l'application qu'on **attend sans le regarder**, et c'est ce qui justifie de le porter à l'oreille plutôt qu'une retouche (qu'on a sous les yeux) ou une correction (qui tourne à chaque dictée). Le §7.20 le fait lire par le prestataire qui vient de l'écrire (`POST /v1/audio/speech`, `gpt-4o-mini-tts`, vérifié sur la documentation du fournisseur le 02/09/2026). **Deux pièges, trouvés tous les deux en lisant le code AVANT de l'écrire**, aucun à la recette. (a) La formulation naturelle du besoin — « s'il y a une clé OpenAI, la voix s'active » — était **dangereuse** : `credentials-openai-compat.dat` est le MÊME fichier pour les cinq préréglages (§7.18.7), donc « une clé existe » est vrai chez un utilisateur Mistral, et la règle aurait envoyé **une clé Mistral dans un en-tête `Authorization` vers `api.openai.com`**. C'est la leçon 167 rejouée un cran plus haut : là un logo mentait, ici un **secret fuit chez un tiers**. La capacité se lit donc sur le COUPLE `ai.provider` + `ai.compat.preset`, comme `ProviderBrand.Of`. (b) Le défaut du parc est `anthropic` (§7.18.2), qui **ne publie aucune API de synthèse** : la fonctionnalité est donc invisible sur la configuration par défaut — dit et arbitré avec l'utilisateur avant d'écrire, jamais découvert après. Trois formes reprises telles quelles d'ailleurs dans le dépôt : le réglage vit **dans le panneau du prestataire** (§7.18.4 — sinon un aller-retour entre prestataires l'écrase) ; il **disparaît** hors préréglage OpenAI comme `AiPowerSection` hors échelle, jamais un contrôle grisé que personne ne sait expliquer ; et la décision d'envoi est une **fonction pure** `ShouldSpeak` à cinq termes, testée sans clé ni réseau (doctrine §7.15, Annexe D 92-93) — parce que masquer une case ne la remet pas à `false` dans `settings.json`. Le seul point capable de casser autre chose que lui-même : le **demi-duplex**. Avec un AGC ×15 (§5.3) et un VAD (§5.4), un haut-parleur qui récite pendant que le micro est ouvert fait transcrire à VoxLocal **sa propre voix**, et la session ne se termine plus puisque le silence de 2 s n'arrive jamais ; toute transition vers `Listening` coupe donc la lecture, marshalée sur le Dispatcher pour la raison C6 (Annexe D 149). Enseignement : **la formulation d'un besoin par son utilisateur est une spécification, pas une implémentation** — « s'il y a une clé » disait exactement la bonne intention et exactement la mauvaise condition, et c'est la lecture du magasin de clés, pas le débat, qui a fait apparaître l'écart. **Quatre défauts trouvés à la relecture, sur la seule question « est-ce production ready ? »** — aucun n'aurait été vu autrement, et c'est l'enseignement secondaire : (i) la garde du demi-duplex n'était lue qu'AVANT l'appel réseau, si bien que `Suspend` pouvait passer entre le contrôle et le démarrage du son — elle se relit désormais sous le verrou de lecture ; (ii) le TRANSPORT n'avait aucun test, sur une fonctionnalité dont l'échec est silencieux par construction, donc invisible à jamais — d'où `FetchAsync` extraite et un faux `HttpMessageHandler` ; (iii) le poids annoncé du WAV était faux d'un facteur quatre (~1 Mo, pas « quelques centaines de Ko ») — un chiffre inventé dans une spec normative vaut moins que pas de chiffre ; (iv) **rien n'arrêtait la voix** (§7.20.8), le seul moyen étant d'ouvrir une dictée. La voie **locale** (`OfflineTts` de sherpa-onnx, déjà référencé pour la transcription, voix Piper française de 20 Mo) est consignée au §7.20.7 : elle reste le seul chemin vers une voix qui marche sur `anthropic` | §7.20, §7.20.8, §7.18.1, §7.18.7, §9.8, §4.1 |
| 178 | **La voix ne sortait pas, et le journal disait que tout allait bien (recette réelle du 02/09/2026, 17:03 et 19:07).** Réglages parfaits — préréglage OpenAI, clé en place, case cochée —, appel réseau réussi, **117 Ko de synthèse reçus**, et pas un son. Trois lignes de journal séparaient le succès de l'échec : `lecture de 117 Ko de synthèse.` puis `§7.20.4 : lecture audio impossible — silence. — ArgumentOutOfRangeException`. **Cause** : l'endpoint `/v1/audio/speech` écrit son audio **en flux**, si bien que l'en-tête RIFF d'une sortie `wav` porte une taille de bloc `data` **provisoire** — la vraie n'est pas connue au moment où l'en-tête part. `WaveFileReader` en tire une longueur invalide et lève. Le §7.20.4 avait pourtant choisi le WAV **contre** le MP3 pour « un mode de panne en moins » (pas d'ACM à installer) : le raisonnement était juste, la prémisse fausse — un WAV de flux n'est pas un fichier WAV. Corrigé en demandant du **PCM brut** et en portant le format nous-mêmes (`PcmFormat`, 24 kHz/16 bits/mono, vérifié le jour même) : sans en-tête, il n'y a plus rien à mal lire, et la classe entière de défauts disparaît au lieu du seul défaut du jour. **Deux enseignements, et le second est le plus cher.** (a) Un format « standard » choisi pour sa robustesse peut être le maillon fragile quand la source l'écrit en flux — le format le plus sûr est celui qui n'a **rien à analyser**. (b) Le **fail-open silencieux** (§7.20.4), posé pour qu'un échec de synthèse ne ressemble jamais à un échec de la question, a transformé une panne **totale** en non-événement : la fonctionnalité n'a jamais fonctionné une seule fois, et rien à l'écran ne l'a dit. Le journal, lui, l'a dit exactement — d'où le fait qu'un WARN avec le type d'exception soit la contrepartie NON NÉGOCIABLE de tout fail-open, et que la première recette réelle reste la seule preuve qui compte (leçon 166, rejouée un lot plus loin sur le même produit). Ce qui **ne bouge pas** : le fail-open lui-même, qui reste le bon choix — un confort qui échoue doit se taire, pas alarmer | §7.20.4 |
| 179 | **« Il y a un décalage entre l'affichage de la bulle et la réponse audio, c'est normal ? » (recette du 02/09/2026, après le correctif 178).** Oui, et le journal le chiffrait : bulle à 21:52:34.024, requête de synthèse 6 ms plus tard, voix à 21:52:35.380 — **1,35 s** (0,75 s et 1,62 s aux essais précédents). Le décalage n'était pas dans la lecture mais dans la FABRICATION : deux appels réseau, le second devant aboutir avant la première syllabe. **Le §7.20.4 avait nommé le mauvais levier** : il annonçait le passage au MP3 (dix fois moins de données) comme « premier levier si la latence gêne ». Faux — 105 Ko sur une liaison domestique se transfèrent en une fraction de seconde, donc l'essentiel du délai est du temps de GÉNÉRATION chez le fournisseur ; le MP3 aurait économisé de la bande passante, pas de l'attente. Une optimisation raisonnée sans mesure désigne la mauvaise pièce, et l'avait écrite dans une spec normative. Corrigé par la **diffusion continue** (§7.20.9) : `ResponseHeadersRead`, `BufferedWaveProvider`, la carte son démarre sur 300 ms d'audio en tampon. Le PCM brut du 178 — choisi contre un défaut — se trouve être la **condition** de ce gain : rien à décoder, les octets reçus sont déjà des échantillons jouables. Trois précautions : étranglement de la réception (la synthèse arrive plus vite que le temps réel, sans plafond une réponse de quatre minutes tiendrait en mémoire), `ReadFully` pour qu'un à-coup rende du silence au lieu de terminer la voix — d'où une fin que **nous** constatons, NAudio ne s'arrêtant plus de lui-même —, et `Stop` qui coupe **aussi la réception**, sans quoi une requête vivante alimenterait un tampon que plus personne n'écoute. Le piège à ne jamais simplifier : **deux délais distincts** — le délai configuré (§7.12) couvre jusqu'aux EN-TÊTES, pas la diffusion, qui dure aussi longtemps que la parole ; les confondre couperait toute réponse longue en plein milieu d'une phrase. **Et le texte ?** Question posée dans le même souffle, réponse NON, d'abord pour une raison contre-intuitive : diffuser le texte **aggraverait** l'écart remarqué, la bulle arrivant encore plus tôt pendant que la voix attend toujours sa synthèse. S'y ajoutent trois empêchements, chacun suffisant : la remise lit un objet structuré `{text, kind}` qu'on ne peut pas parser à moitié (§7.18.4), les gardes portent sur le texte complet, et la bulle est dimensionnée par son contenu dans un empilement à reflux (§7.9.6). Enseignement : **mesurer avant de nommer un levier** — la question naïve d'un utilisateur (« c'est normal ? ») a produit le chiffre qui a défait une phrase de spec écrite avec assurance | §7.20.9, §7.20.4 |
| 180 | **Audit Astra du 08/09/2026 — les contrats des lots A et B, écrits AVANT une ligne de code (règle n° 1 du dépôt).** Quatre défauts trouvés par lecture, aucun par la recette, et aucun ne laissant de trace dans un journal. **(a) Une session de dictée n'était identifiée par rien** : `TranscriptionSession` est unique, `TryStart` réarme ses champs, et l'appartenance d'un résultat se déduisait d'un booléen global. Or `SessionEnded` part **avant** la fin du `finally`, et le courtier MCP s'abonnait à **tous** les `SessionEnded` puis attendait son tour sur le dispatcher : la dictée **humaine** qui finissait entre-temps résolvait son TCS, et son texte partait chez l'appelant externe. Ce n'est pas un mélange d'affichage, c'est une **fuite de confidentialité** — du texte dicté à l'écran d'un tiers, sur un produit dont c'est l'argument. Enseignement : **un abonnement sans destinataire est un abonnement à tout le monde** ; d'où l'identifiant **immuable**, réservé avant que le moindre callback du démarrage puisse survenir, porté par le résultat et par les aperçus, et visé par les annulations différées (§5.6.1). **(b) Un délai d'attente n'est pas une annulation** — `Join(500)`, attente de 30 s : passé le délai on cesse d'attendre, le worker natif continue et écrit dans les segments de la session **suivante**. L'identifiant seul ne suffit pas ici : il empêche une *publication*, pas une *course mémoire* sur un tableau partagé, d'où le **contexte de session** capturé par les workers au démarrage. Trois dégradations étaient possibles ; retenue, la seule qui ne mente à personne : la session **reste en finalisation** et le recognizer **refuse temporairement** un nouveau travail. Écartés : le processus d'inférence remplaçable — la seule issue qui rendrait l'annulation réellement effective, mais une refonte dont la preuve demande une recette réelle — et l'identifiant seul. Ni `Thread.Abort`, ni `Dispose` d'un recognizer en cours d'usage : l'invariant §C1 (Annexe D 144, 159) tient. **(c) `AgentToolCall(..., bool Failed = false)`, ou l'absence de nouvelle prise pour une bonne nouvelle** : un `tool_use` suivi d'un texte final sans aucun `tool_result` — flux tronqué, processus tué, sortie bornée atteinte — passait pour « action exécutée ». C'est le §7.14.9 rejoué un cran plus bas : on ne lisait plus la prose du modèle, on lisait un **défaut de champ**. D'où trois états sans défaut optimiste (`Pending` / `Succeeded` / `Failed`), le rattachement par identifiant exact, les résultats hors ordre et identifiants dupliqués traités explicitement, et le statut terminal du CLI retenu — un succès d'outil suivi d'une erreur CLI restant un effet **acquis**, sans quoi on s'autoriserait à le rejouer. **(d) Et le plus coûteux à admettre : « visible, non impossible » n'était pas une garantie.** Le §7.14.5 disait exactement le vrai — VoxLocal ne parle pas MCP, c'est le modèle qui compose l'appel — et en tirait la mauvaise conclusion : l'utilisateur confirme l'outil T avec les arguments A, rien n'empêche le modèle d'appeler T avec B, de l'appeler deux fois, ou de réussir une opération puis une autre. L'épinglage rendait la divergence visible **après**, sur un effet **irréversible chez un tiers**. Une barrière qui constate n'est pas une barrière. Les deux parades préventives — adaptateur déterministe, passerelle à autorisation éphémère — supposent un transport ou un mécanisme de permission qu'il faut **vérifier sur la documentation du CLI réellement installé** ; sans cette vérification, les écrire serait inventer un flag, faute que le §7.18.6 interdit déjà pour les identifiants de modèle. **Décision : l'écriture MCP devient indisponible, avec une explication produit, la lecture reste entière.** Enseignement transverse aux quatre : *quand une garantie ne peut pas être tenue, la réponse produit honnête est de retirer la fonction, pas de la décorer* — et un prompt plus strict, une analyse du flux après coup ou un avertissement mieux formulé ne ferment aucun des quatre | §5.6.1, §7.14.5, §7.14.9, §7.14.4 |
| 181 | **Audit Astra du 08/09/2026 — les contrats des lots C à H, écrits AVANT une ligne de code (suite de l'entrée 180).** Sept défauts de plus, tous trouvés par lecture, aucun par la recette, et six d'entre eux muets dans le journal. **(a) L'injection attendait sur le fil UI (AST-07).** `TextInjector` crée un thread STA — nécessaire pour le presse-papiers — mais l'appelant faisait `thread.Join()` sans borne, et cet appelant est le fil qui héberge la molette, le double-Ctrl et Échap : un presse-papiers verrouillé par une autre application gèle les hooks, et Windows **retire silencieusement** un hook bas niveau qui dépasse son délai. D'où `InjectAsync`/`CopyToClipboardAsync`, tous les appelants convertis, **transactions presse-papiers sérialisées** (sans quoi l'asynchrone est pire que le synchrone : deux remises entrelacées, l'une restaurant le contenu de l'autre), cible revalidée **dans le worker** juste avant l'effet, annulation consultée avant `SendInput`, et les deux politiques de réactivation — dictée (§8.6) et retouche (§7.13.6) — séparées par un mode explicite, jamais fondues. **(b) Le sens retour du tube MCP n'était pas borné (AST-08).** L'entrée 160 avait borné la lecture ; l'écriture se terminait par `WaitForPipeDrain()`, attente native et synchrone, précédée d'une écriture au jeton global. Quatre clients qui envoient une requête valide puis cessent de lire immobilisent les quatre boucles d'acceptation. Le drainage est **retiré**, pas enveloppé — `Task.Run(…).WaitAsync(délai)` déplacerait la fuite sur des workers —, l'écriture et la fin de connexion prennent un jeton lié à l'arrêt, un seul lecteur possède le flux à la fois, et **le protocole ne change pas** : pas d'ACK, un serveur neuf doit servir un pont déjà lancé. **(c) HTTP distant était accepté, clé et texte compris (AST-11).** `IsAbsoluteHttpUrl` ne distinguait pas les schémas : une adresse de prestataire compatible en `http://` envoyait en clair la clé API *et* le texte de l'utilisateur. Règle : HTTPS, `http` seulement si `uri.IsLoopback` — jamais sur un nom qui *ressemble* à localhost —, pas d'userinfo, vérification aux **trois** endroits (chargement, UI, transport juste avant l'envoi — le seul qui protège d'un réglage muté en mémoire), **redirections refusées** et snapshot d'appel unique pour adresse, clé, modèle et capacités. **(d) La réponse du prestataire n'avait aucun plafond d'octets (AST-12).** Le budget de jetons est une demande faite à un tiers, pas une limite locale, et le corps était matérialisé entièrement avant tout examen, corps d'erreur compris. Plafond **4 MiB** posé dans `Client()` avant le premier envoi, dépassement en échec contrôlé, aucun corps tronqué analysé, correction automatique toujours fail-open. **(e) Une sauvegarde qui échoue s'annonçait réussie (AST-10).** `SaveLocked` rendait `void`, `Save()` appelait `AnnounceSaved()` sans rien demander ; disque plein = « enregistré » puis réglage perdu au redémarrage, et `Clear` d'historique annonçait une suppression qui ne survivait pas. Résultat de persistance explicite à cause contrôlée, `Clear` qui persiste **avant** de publier, `Add` d'historique à la politique **inverse** (le texte reste en mémoire et se rend quand même — on ne jette jamais une dictée), et propagation jusqu'à l'UI, au cran de puissance différé et aux favoris : un `TrySave` non employé partout laisse le défaut entier. **(f) Un `null` dans un JSON valide remettait tout à zéro (AST-14).** Les propriétés de `Settings` sont non-nullables à la compilation, ce qui n'empêche pas `System.Text.Json` d'y écrire `null` : un `"audio": null` faisait jeter `Sanitize`, que le `catch` global confondait avec un fichier corrompu — `.bak` et défauts, tous les autres réglages perdus. Réparation **nœud par nœud** avec les fabriques spécifiques, collections filtrées sans perte des entrées valides, droits Actions les plus restrictifs, aucun consentement inventé, vocabulaire de démonstration jamais réinjecté chez un utilisateur existant, `Sanitize` idempotente, et JSON corrompu distingué de nœud nul. **(g) Le flux de mises à jour restait figé dans le code (AST-13).** Adresse rendue configurable par build/canal et **injectable**, sans aucun PAT embarqué, plus un état de vérification observable dans les Paramètres (date, issue, version prête) au lieu d'une alerte à chaque démarrage hors ligne. La part humaine — hébergement, recette N ⇒ N+1, rollback, migration des installations qui ne peuvent plus apprendre l'adresse — n'entre pas dans le code : le constat reste **préparé**, pas corrigé | §2.5, §7.13.6, §7.18.4.1, §7.18.4.2, §8.7, §9.7, §10.1, §12.5 |
| 182 | **Une garantie qui tenait par accident, rompue par la correction d'à côté (retouche d'examen du lot B1, audit Astra, 11/09/2026).** Le contrat 5 venait de faire primer le verdict d'outil sur le verdict terminal : un outil qui réussit puis un CLI qui se termine mal ferme désormais la proposition, pour ne pas inviter au rejeu d'un effet acquis. Correction juste — mais jusque-là, `Ok` n'existait *que* si le texte final était non vide (`TerminalStatus(..., hasText)`), si bien que les trois statuts de clôture impliquaient toujours un corps à afficher. Plus maintenant : un flux coupé après le `tool_result`, ou un `result` d'un sous-type d'erreur sans champ exploitable, sort en clôture avec `Text = ""`. Or `ApplyActionResult` ne remplace le corps de la bulle que si le texte reçu est non vide — le corps restait donc celui de la **proposition**, et l'utilisateur lisait « ⏸ RIEN N'EST ENCORE FAIT — à confirmer : … » **sous le bandeau ACTION EXÉCUTÉE**. Exactement la contradiction de l'entrée 100, rejouée par l'autre bout, et avec la conséquence qu'AST-03 nomme : il refait à la main ce qui est déjà passé chez le tiers. Parade : le verdict garantit lui-même son compte rendu (`WithClosingReport`, fonction pure appliquée dans `FinalVerdict`), en reprenant le message qu'il vient de composer. Deux enseignements. **(a)** Un invariant qui n'est vrai que par la conjonction de deux conditions ailleurs dans le code n'est pas un invariant : c'est une coïncidence, et elle meurt sans bruit à la première correction voisine — celle-ci a survécu à un examen complet parce que les tests portaient sur le *statut*, jamais sur ce que la bulle afficherait. **(b)** Une correction dont la valeur est « l'utilisateur ne doit pas croire une chose fausse » doit être vérifiée **jusqu'au pixel qu'il lit**, pas jusqu'au champ qu'elle écrit | §7.14.9 |
| 183 | **Un téléchargement qui ne finissait jamais, et quatre pannes derrière un seul message (audit Astra, constat AST-09a, 11/09/2026).** Trois défauts au même endroit. (a) Le délai de 30 min portait sur `HttpClient`, donc — en `ResponseHeadersRead` — sur les seuls en-têtes : des en-têtes immédiats suivis d'un corps qui se tait bloquaient l'écran de premier lancement indéfiniment. Correctif : une échéance **liée** couvrant tout (en-têtes, corps, écritures, extraction) plus une borne d'**inactivité** de lecture de 60 s, qui est ce qui ferme réellement ce cas — l'échéance totale, elle, aurait fait patienter une demi-heure. (b) L'extraction tournait dans `Task.Run(action, ct)` : le jeton empêche le délégué de DÉMARRER, il n'interrompt jamais un délégué déjà parti. « Annuler » rendait la main à l'écran pendant que 650 Mo continuaient de se décompresser. Correctif : boucle d'entrées consultant le jeton à chaque entrée et à chaque bloc, avec reconduction explicite du refus des chemins sortant du dossier de destination — remplacer une API sûre par une boucle sans refaire sa garde aurait été un recul. (c) L'issue était une exception, et l'UI en devinait le libellé : disque plein, archive corrompue, délai dépassé et annulation s'affichaient tous en « Échec du téléchargement. Vérifiez votre connexion Internet » — un conseil faux dans trois cas sur quatre. Correctif : `DownloadAndInstallAsync` rend une **cause** et son libellé fixe, classée par une fonction pure (`Classify`, `Describe`), que les deux écrans affichent tel quel. Preuve : six tests à transport double et archives tar.bz2 synthétiques ; discriminance vérifiée par mutation — sans la borne d'inactivité le cas (a) attend 30 s de plus, sans le jeton dans la boucle les 1 500 entrées sortent toutes, sans le classement du disque plein les quatre causes retombent à trois. Enseignement : un délai posé sur un objet de transport ne borne que ce que CET objet fait encore — dès qu'on lit un flux soi-même, c'est à soi de tenir l'horloge. |
| 184 | **L'installation du modèle détruisait la précédente avant de savoir si la nouvelle marcherait (audit Astra, constat AST-09b, 11/09/2026).** Suite immédiate de l'entrée 183, et le défaut le plus coûteux des deux : le VAD était écrit **dans le dossier actif** à la première seconde, l'archive extraite par-dessus les fichiers en service, et l'issue validée par le `Validate()` **global** — celui qui regarde la racine. Trois conséquences enchaînées. (a) N'importe quelle panne à n'importe quelle phase — disque plein, archive tronquée, réseau coupé, fenêtre fermée — laissait une installation **mi-ancienne mi-neuve** ; (b) §3.5 valide **par motif**, donc un mélange de deux versions passait pour un modèle complet ; (c) et la validation regardant la racine, elle pouvait rendre `IsValid` **grâce à l'ancien modèle** alors que le candidat était incomplet — un feu vert qui parlait d'autre chose que de ce qu'on venait de télécharger. L'utilisateur y perdait le seul actif de 650 Mo qu'il ne peut pas reconstituer hors ligne, et le message d'erreur, lui, parlait de réseau. Correctif : une installation **transactionnelle** (§3.4) — staging unique par tentative, VAD et Parakeet dans le **même** ensemble candidat, validation appelée **sur le staging**, bornes de taille téléchargée, de taille extraite et de nombre d'entrées, garde des chemins d'entrée reconduite sur le staging, bascule par **pointeur atomique** (`current.txt`, `previous.txt` écrit avant lui) et ancien ensemble conservé jusqu'au **chargement** réussi, `SpeechEngine.Load` confirmant ou revenant en arrière. Deux points méritent d'être dits explicitement. **Le premier : la vérification d'empreintes est écrite, la table est vide.** Le code calcule et compare le SHA-256, la table `ModelIntegrity.ReferenceHashes` attend qu'un humain relève les empreintes officielles ; tant qu'elle est vide le journal dit « intégrité non vérifiée ». Inventer un hash aurait produit une panne silencieuse — la même faute que le §7.18.6 interdit pour les identifiants de modèle — et présenter l'**existence** des fichiers comme une preuve d'intégrité aurait été le mensonge d'à côté : c'est exactement ce que le `Validate()` par motif faisait croire. **Le second : la résolution devait apprendre à ignorer les tentatives.** Le balayage de §3.5 élit « le premier sous-dossier valide » ; un `staging-*` interrompu dont l'archive pose ses fichiers à plat serait devenu le modèle actif — le correctif aurait alors **créé** la panne qu'il prétendait fermer, d'où les noms réservés sautés par la résolution. Enseignement : *une opération qui remplace un actif irremplaçable n'a pas le droit de commencer par le détruire* ; et son verdict doit porter sur ce qu'elle vient de produire, pas sur le dossier où les deux versions se mélangent. Preuve : neuf tests à transport double et archives synthétiques — panne à chaque phase, empreinte fausse, entrée sortant du staging, bornes dépassées, crash simulé avant et après bascule, échec de chargement, seconde installation concurrente — chacun vérifiant que l'ensemble ACTIF n'a pas bougé | §3.4, §3.5 |
| 185 | **Le premier lancement ne disait rien, et le sélecteur de langue promettait une traduction qui n'existait pas (plan 31, arbitrages utilisateur du 13/09/2026).** Constat : l'installation se résumait à `ModelDownloadWindow` — une barre de progression, puis une icône dans la zone de notification. Personne n'apprenait le raccourci, personne ne vérifiait son micro avant la première dictée ratée, personne n'apprenait ce qui sort de la machine et ce qui n'en sort **jamais** ; et le quart d'heure de téléchargement **était** l'installation au lieu de courir derrière elle. Cette entrée journalise les **contrats**, écrits avant la première ligne de code (règle n° 1) : **§17** — sept écrans, un sujet chacun, une seule fenêtre qui change de page (sept fenêtres, c'est sept fois le risque de focus du §7.17.6), un gabarit qui ne bouge pas, un écran d'attente **conditionnel**, trois écrans de panne, « Passer » partout sauf au dernier, reprise à l'étape, et la navigation entièrement portée par la fonction **pure** `OnboardingFlow.NextStep` ; **§18** — l'interface passe réellement en deux cultures (`fr` neutre, `en`), avec le contrat inverse écrit noir sur blanc : journaux, commentaires, commits, noms de tests et rapports d'auto-test **restent en français**, les traduire serait une régression. Quatre arbitrages de l'utilisateur ont tranché autant de débats, et chacun a la même forme — *préférer ce qui se prouve à ce qui impressionne*. (a) **La langue est localisée pour de bon** plutôt que retirée ou transformée en langue de dictée ; la surface a été **mesurée** (207 littéraux dans les XAML, ~500 chaînes visibles côté C# hors journaux), pas estimée, et deux tests-gardes la tiennent — parité des clés, et **aucun littéral visible en dur**, sans lequel la localisation se défait au premier lot suivant. (b) **L'écran ④ écoute la session, il n'injecte pas** : l'injection réelle était plus convaincante, mais sa preuve aurait été une recette humaine, là où tout le reste du parcours se prouve par des tests — `TextInjector`, le presse-papiers et `FocusProbe` sortent du chemin, `TrialVerdict` est une fonction pure. (c) **L'écran ⑤ va jusqu'à la saisie de la clé**, chiffrée par `CredentialStore.Save(providerId, cle)`, mais **sans aucun appel réseau** : pas de bouton « Vérifier la clé » — une installation n'est pas le moment de faire sortir quelque chose de la machine, une clé invalide se signale déjà en français au premier usage réel (§7.12.4), et cette décision rend le lot entièrement testable en boucle. `ai.enabled` ne passe à vrai que si une clé a réellement été saisie (§7.12.1), et la frontière se dit en une phrase au mot près : « Du texte déjà transcrit peut sortir. Votre voix, jamais. » (d) **La reprise `Range` entre dans le périmètre**, avec le partiel logé **hors des stagings** (`models\.partial\`) : y loger le partiel aurait obligé à excepter `RemoveStagings`, c'est-à-dire à fragiliser le mécanisme qu'AST-09b venait d'installer deux jours plus tôt — un correctif qui rouvre la panne fermée par le précédent est le scénario le plus coûteux du dépôt, et il est déjà arrivé (entrée 184). Deux points sont notés comme dettes assumées, pas comme oublis : le **fond sombre sans chrome** du parcours est une **exception bornée** au langage Glass (§7.10.1) — bornée parce qu'une exception non écrite devient six mois plus tard un précédent pour la fenêtre suivante ; et un nœud `onboarding` **nul** se répare en `completed = true` (§10.1), parce qu'un fichier écrit avant l'existence du parcours appartient à une installation existante — le réparer en `false` rejouerait sept écrans à tout le parc au premier redémarrage après la mise à jour. Enseignement : *ce qu'un produit ne dit pas au premier lancement, il ne le dira jamais* — et la seule façon de le dire sans mentir est de faire tourner le vrai pipeline derrière chaque écran, en n'ayant à raconter que la marche qu'on ne peut pas prouver | §17, §18, §7.10.1, §3.4, §10.1 |
| 186 | **Vingt et une classes justes, un parcours qui ne l'était pas : la relecture de production du 14/09/2026.** Constat : la campagne du plan 31 s'était close sur 1 381 tests verts et un `COMPLETE` vérifié ; une relecture indépendante de `60203bf..f58c706` a néanmoins conclu que le parcours n'était **pas livrable**. Les 1 381 tests étaient vrais, et c'est précisément ce qui rend l'entrée intéressante : ils éprouvaient les **classes**, jamais leurs **raccordements**. Vingt-cinq mutations ciblées l'ont montré — **douze ont survécu** à la suite complète, dont : neutraliser le gestionnaire d'appui de la vue (16 tests `OnboardingHotkeyTests` restés verts), renvoyer « terminé » sans jamais appeler `OnboardingFinish.Complete` (12 verts), remplacer `ai.Enabled = true` par `false` dans `OnboardingAi` (18 verts), ne plus transmettre `ModelReady` à la navigation (23 verts), poser en dur une phrase française dans un bouton construit en C# (85 tests de localisation verts). Les défauts eux-mêmes suivaient tous le même patron : **la classe faisait ce qu'il fallait, personne ne l'appelait**. Deux bloquants — la session d'essai empruntait `ToggleDictation` avec `clipboardFallbackIfNoTarget: true`, donc écrasait le presse-papiers ou injectait dans l'application d'à côté au mépris du §17.9 point 4 ; et `behavior.checkForUpdates`, vrai par défaut, faisait partir `CheckAndDownloadAsync` dès le moteur chargé, **pendant** l'accueil, contre le §17.9 point 1 (un 404 de dépôt privé est une requête **partie**, pas une requête absente). Douze défauts graves — l'appui réel n'avançait pas l'écran ③, le micro choisi n'était pas celui de la première dictée, « Passer » déposait l'utilisateur sur l'écran ⑦ sans rien écrire, une fin volontaire **annulait** le téléchargement encore nécessaire, quitter un écran coupait la capture sous une session vivante, une reprise à l'étape 2 laissait l'installation à « pas démarré » pour toujours, « Retoucher » était enseigné alors que `selectionRewrite.enabled` restait faux, « C'est prêt » s'affichait en titre au-dessus du message disant que rien n'avait pu s'écrire, et une dictée de 623 caractères poussait le bouton « Continuer » à y ≈ 764 dans une fenêtre haute de 720. Sept corrections de forme complétaient le tableau, dont le vrai premier lancement partant en **français sur un Windows anglais** (`Load()` ne normalisait pas les réglages neufs) et une réponse **503** détruisant le partiel de reprise que l'entrée 185 venait d'introduire. Le §17.10 énonce désormais les seize **raccordements** point par point, sous une forme citable et opposable à un test ; chacun est fermé par un test qui éprouve la vue ou `App` avec des dépendances simulées, et qui rougit sur la mutation correspondante. Enseignement, et il vaut au-delà de ce parcours : *une suite de tests verte sur des fonctions pures mesure la justesse des décisions, pas leur mise en service* — la question « qui appelle cette méthode, et avec quels arguments ? » n'a pas de réponse dans un test de fonction pure, et c'est exactement là que le produit casse | §17.10, §18.4, §10.1, §3.4 |
| 187 | **Le produit devient un monorepo sans mélanger ses chaînes de build (23/09/2026).** L'application Windows, ses tests, sa documentation et son installeur quittent la racine pour `windows/`. Deux racines indépendantes, `ios/` et `landing-page/`, sont réservées aux futurs livrables sans choisir prématurément leur pile. Les fichiers de build .NET (`global.json`, `Directory.Build.props`, solution et projets) restent bornés à `windows/` ; la racine ne garde que les règles, la navigation et le harness transversal, configuré explicitement pour cibler `windows/`. Les scripts Windows continuent de résoudre leur racine depuis leur propre emplacement et les commandes se jouent depuis `windows/`. Cette séparation empêche une future chaîne iOS ou web d'hériter par accident des conventions et artefacts WPF | §4.1 |
| 188 | **La distribution n'est plus une suite de gestes manuels sans garde (23/09/2026).** Le choix d'hébergement resté ouvert depuis l'entrée 141 est tranché : Laravel Object Storage, bucket public `vox2ai_downloads`. Le site et Windows restent indépendants : Windows possède la version, le binaire signé et le flux Velopack ; la landing ne consomme qu'une URL stable. Une release naît d'un tag `vX.Y.Z`, jamais d'un simple push : la CI refuse une version différente du `.csproj`, rejoue les tests, recharge l'historique du flux avant de produire les deltas, publie d'abord le chemin immuable puis le flux et enfin `latest`. Les clés R2 restent dans l'environnement GitHub `windows-release` ; les quatre secrets sont configurés et le diagnostic manuel a lu le bucket avec succès (run `35922968197`), en utilisant la valeur interne `AWS_BUCKET` et non son nom d'affichage. La prépublication non signée n'est tolérée que par une variable explicite et tant que la CI reçoit elle-même un 401 de `www.vox2ai.com` ; toute diffusion publique exige une signature Authenticode valide. Aucun échec ne supprime les anciennes versions du bucket. Ce mécanisme automatise la publication future, mais la recette réelle installation N ⇒ découverte ⇒ téléchargement ⇒ fermeture ⇒ N+1 et rollback reste obligatoire avant de déclarer l'auto-update rétabli | §12.5, `docs/PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md` |
| 189 | **L'icône provisoire cède la place à la marque Vox2AI (23/09/2026).** `Assets/VoxLocal.ico`, un placeholder au logo filigrané, est remplacé par `Assets/Vox2AI.ico`, issu du pack de marque (16 à 256 px). Il sert à l'exécutable, au Setup Inno et au `Setup.exe` Velopack, qui gardait jusque-là l'icône par défaut de Velopack. Le §11.1 et l'entrée « aucun binaire dans le dépôt » de la v1.2 ne visaient que les icônes d'état de la zone de notification. Celles-ci restent générées à l'exécution, puisque leur couleur porte l'état. Le nom du produit (`VoxLocal`, identifiants Velopack et Inno) n'est pas modifié par ce changement | §11.3, §11.1, §12 |
| 190 | **Une mise à jour disponible ne doit pas surprendre l'utilisateur après sa fermeture (24/09/2026).** Le téléchargement silencieux de §12.5 faisait apparaître une notification puis remplaçait l'application au prochain arrêt, sans offrir de moment clair pour accepter, différer ou suivre l'opération. Le flux est désormais scindé en deux décisions : la vérification au démarrage ne télécharge rien ; une version trouvée ouvre, lorsque l'application est `Idle`, une fenêtre qui nomme la version et propose **Plus tard** ou **Mettre à jour**. Le second choix affiche la progression Velopack de 0 à 100 %, transforme **Plus tard** en **Annuler**, puis ferme proprement l'application, applique le paquet et la relance. Un refus, la croix ou une annulation conserve la version installée et reporte la proposition au prochain démarrage. L'échec reste fail-open. Le service porte les états `UpdateAvailable` et `Downloading`, tandis que la fenêtre porte exclusivement le consentement et la progression ; cette séparation permet de tester la décision sans réseau et de charger le vrai XAML sur un thread STA. Enseignement : une automatisation de distribution est plus fiable quand elle automatise la mécanique tout en laissant à l'utilisateur la décision du moment | §12.5 |
| 191 | **La recette montante quitte enfin le domaine des doubles (24/09/2026).** La 1.4.0 a été installée depuis son URL publique sur l'installation Velopack 1.2.0, puis la release 1.4.1 a été publiée par le run `35967750687`. Au redémarrage, la vraie application a détecté 1.4.1, ouvert la fenêtre bilingue, affiché la progression du téléchargement, appliqué le delta et redémarré sur `1.4.1+4f323982…`. Le flux `/velopack/`, la décision utilisateur, le téléchargement, le démontage propre et la relance sont donc éprouvés ensemble. Le rollback reste à tester avant de clore entièrement le plan de distribution ; il ne remet pas en cause la disponibilité des mises à jour montantes | §12.5, `docs/PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md` |
| 192 | **L'icône disait Vox2AI, l'application disait encore VoxLocal (24/09/2026).** Le remplacement graphique de l'entrée 189 avait explicitement laissé le nom produit intact ; l'infobulle de la zone de notification rendait donc « VoxLocal — Idle » sous l'icône Vox2AI, et la même incohérence parcourait les titres, dialogues, notifications, premier lancement et installateurs. La marque visible devient **Vox2AI** sur toute la surface française et anglaise. La correction ne renomme aucun identifiant distribué : `VoxLocal.exe`, l'assembly, le `packId`, les dossiers de données et les clés de registre restent stables, faute de quoi une retouche cosmétique casserait précisément l'auto-update validé à l'entrée 191. `packTitle=Vox2AI` sépare désormais le nom affiché de l'identité Velopack. Enseignement : une marque possède deux noms dans un logiciel déjà livré — celui que lit l'utilisateur et celui qui garantit la continuité ; le premier se corrige partout, le second ne se renomme qu'avec une migration | §11.4, §12 |
| 193 | **La migration visible Vox2AI est livrée par le canal existant (24/09/2026).** La release 1.4.2 a été publiée par le run `35969399973`, puis l'installation réelle 1.4.1 l'a détectée, téléchargée, appliquée et relancée. L'exécutable installé annonce `ProductName=Vox2AI`, `ProductVersion=1.4.2+ba455e1…` ; ses ressources neutre et anglaise contiennent respectivement « Vox2AI — Au repos » et « Vox2AI — Idle », sans l'ancien libellé. Le maintien de `packId=VoxLocal` a donc conservé la continuité de mise à jour tout en corrigeant toute la marque visible | §11.4, §12.5 |
| 195 | **« Trop compliqué pour les utilisateurs de mettre leur propre clé » : l'IA devient un service Vox2AI (plan 33, 24/09/2026).** Le cap « utilisateur non technique » acté le 28/08 (encadré de `PLAN-26`) rendait la clé personnelle intenable : créer un compte chez un prestataire, saisir une carte, coller une clé. Décisions de l'utilisateur, gelées : dictée locale gratuite sans compte ; toute l'IA par le serveur Vox2AI, qui détient les clés, route vers le modèle adapté et décompte un abonnement mensuel en crédits ; prix = coût du prestataire × un coefficient serveur, calculé après la réponse ; l'utilisateur ne voit qu'une barre ; compte créé seulement à l'activation de l'IA ; clés personnelles retirées ; actions Claude Code laissées en exception. La spec s'écrit **avant** le code (règle n° 1) : nouvelle section §7.22 et encadrés « Révision (plan 33) » aux §1.1, §7.12, §7.13, §7.15, §7.16, §7.18, §7.20, §9.8, §10.4, §10.5, §13 et §17.4, qui décrivent la cible des lots A1 à A6 ; tant qu'un lot n'est pas livré, le code suit le texte révisé. Le format des échanges est fixé hors de cette spec, par le **premier contrat transversal du monorepo** (`docs/CONTRAT-API-IA.md`, propriétaire : le serveur), avec des exemples JSON que les tests des deux produits doivent traiter à l'identique. Trois points arbitrés au passage, chacun contre une solution plus « naturelle » : (a) **les prompts passent côté serveur**, sinon une application modifiée fait du serveur un relais vers le modèle le plus cher, aux frais de Vox2AI ; les fonctions pures de lecture restent dans l'application, qui ne fait pas plus confiance au serveur qu'avant au prestataire ; (b) **se connecter n'active aucune fonction** : les consentements par fonction restent, et celui de la correction est redemandé puisque le destinataire change ; (c) **la voix perd sa diffusion en continu en v1**, recul assumé pour n'avoir qu'un format de réponse et un règlement unique. Deux revues contradictoires avec Codex (plans 32 et 33) ont fait tomber, avant toute ligne de code, une capture de moniteur entier, un schéma strict hors du sous-ensemble accepté, un arrondi qui facturait dix fois le coût d'une petite demande et une voix que le plan ne raccordait nulle part. Enseignement : **« on attend le prix dans la réponse » est une intention juste et une implémentation fausse** — les API renvoient une consommation, pas un prix, et le prix se calcule avec un barème ; les rapports de coûts en dollars existent, mais par jour et par organisation, bons pour le rapprochement, inutilisables pour débiter un utilisateur. L'entrée 194 est réservée au tuteur du plan 32 | §1.1, §7.12, §7.13, §7.15, §7.16, §7.18, §7.20, §7.22, §9.8, §10.4, §10.5, §13, §17.4 |
| 196 | **« Opacité du matériau » ne touchait que le badge (audit des Paramètres du 31/07/2026, constat C-1, porté sur `main` le 04/12/2026).** Depuis le renommage de l'onglet en « Apparence » (v1.4, §9.4), le réglage est censé régir le matériau de **toute** l'interface ; or seul `BadgeWindow` poussait sa valeur vers son `GlassSurface` (plus l'aperçu vivant). Les bulles de notes et le HUD de puissance ne liaient jamais `GlassSurface.MaterialOpacity` et restaient au défaut 0,72. Trois sources concordantes annonçaient l'inverse — la légende du §9.4, le doc-comment de `BadgeSettings.Opacity` et la SPEC — sans qu'aucun test ni analyseur ne voie le manque : un réglage silencieusement partiel ne produit ni exception ni avertissement. La spec a raison, le code se corrige : la même valeur, au même clamp bas 0,60 que le badge, est posée à la création de chaque bulle et du HUD, puis repoussée à chaud par la racine de composition (`NoteBubbleManager.RefreshAppearance`, `PowerHudWindow.RefreshAppearance`). Enseignement : une valeur affichée qui ne change rien à l'écran est le défaut le plus discret d'un panneau de réglages — pour le voir, il faut croiser chaque consommateur runtime avec ce que promet la légende | §9.4, §7.10.4 |
| 197 | **La règle « point de passage unique » avait des exceptions tues (audit des Paramètres du 31/07/2026, constat C-3, porté sur `main` le 04/12/2026).** Le §9.7 affirmait « tous les chemins de sauvegarde passent par `SettingsWindow.Save()` » ; d'autres sites écrivaient pourtant `settings.json`. Un était un **bug** : la remise à zéro de la position du badge, déclenchée DEPUIS la fenêtre mais muette — elle s'annonce désormais selon le résultat réel de l'écriture (§10.1 contrat 4). Les autres sont des **écrivains légitimes hors fenêtre**, que la spec nomme maintenant : le cran de puissance réglé à la molette (§7.16.7), la position du badge au glisser (§7.4), la persistance résiliente du périphérique (§5.1.3) et, depuis le plan 31, les écrans du parcours de premier lancement (§17.7), qui lisent eux-mêmes leur résultat. La règle amendée ne porte que sur les écritures **déclenchées depuis la fenêtre** ; le `CLAUDE.md` de l'application est corrigé du même coup. Enseignement : une invariante énoncée en absolu (« tout passe par X ») vieillit mal — chaque écrivain légitime hors du point de passage doit être nommé, sans quoi le prochain audit le relève comme un écart et le prochain contributeur le supprime comme une faute | §9.7, §7.16.7, §7.4, §5.1.3, §17.7 |
| 198 | **Le délai de la retouche IA : réglé, borné, consommé — et sans le moindre contrôle (audit des Paramètres du 31/07/2026, constat C-2, porté sur `main` le 04/12/2026).** `ai.timeoutSeconds` (défaut 30 s, borné 5..120) borne chaque demande adressée à l'IA, mais n'apparaissait nulle part dans l'onglet « IA » (§9.8), alors que son jumeau exact `ai.autoCorrectTimeoutSeconds` (§7.15.5) porte un pas-à-pas et l'`InvalidateClient()` qu'exige le client partagé. Modifiable seulement à la main dans `settings.json`, il n'était même alors pris en compte qu'au redémarrage, le client Anthropic figeant son `Timeout` à la construction. Le délai devient réglable par un pas-à-pas « Abandonner la retouche au bout de » (pas de 5 s, 5..120) sous la puissance de l'IA, visible pour tout prestataire, avec l'invalidation du client au changement et le no-op en butée (Annexe D 82). Le plan 33 refondra cet onglet (§9.8, révision du 24/09/2026) ; le délai, lui, borne toujours un appel réseau et reste un réglage de l'utilisateur. Enseignement : un réglage qui se consomme sans s'exposer est le pendant du réglage qui s'expose sans se consommer (entrée 196) — dans les deux cas le fichier et l'interface se contredisent en silence | §9.8, §7.15.5, §7.16 |
| 199 | **L'onglet « Actions » promettait « chemin résolu et version », lisait une panne comme une absence, et taisait trois réglages « fichier seulement » (audit des Paramètres du 31/07/2026, constats C-4 et C-7b, décisions D3 et D4, porté sur `main` le 04/12/2026).** (a) Le chemin résolu (`ClaudeCodeAgent.Executable`) existait sans être montré ; la version n'était collectée nulle part, et l'obtenir coûterait un processus `claude --version` à chaque ouverture pour une donnée décorative : la spec la retire, et l'info-bulle de l'état porte désormais le chemin. (b) Une exception de `claude mcp list` (délai, plantage) vidait la liste et affichait « Aucun connecteur n'est configuré » — une panne se lisait comme une absence ; elle a maintenant son propre message, qui renvoie au journal. (c) `actions.timeoutSeconds`, `actions.model` et `actions.effort` n'ont aucun contrôle, et c'est **voulu** (réglages mesurés, Annexe D 99 et 102) ; la spec le nomme, ainsi que la valeur `fable` admise par `Sanitize` sans UI. Les deux libellés passent par des fonctions pures, testées hors fenêtre. Enseignement : « ni exposé ni destiné à l'être » est une **décision**, et une décision tue se lit comme un oubli au prochain audit | §9.9, §7.14.3, §7.14.8 |
| 200 | **La fenêtre de réglages, non redimensionnable et haute de 756, débordait sous la zone de travail des petits écrans (audit des Paramètres du 31/07/2026, constat C-8, porté sur `main` le 04/12/2026).** `SettingsWindow` est `ResizeMode="CanMinimize"` : ni l'utilisateur ni Windows ne peuvent réduire sa hauteur. Sur un portable 1366 × 768 (zone de travail d'environ 728 après la barre des tâches), ou à un zoom d'affichage élevé, les 756 px passaient sous le bas de l'écran et emportaient la barre d'état — l'état du moteur et l'accusé « Modifications enregistrées », seule preuve visible qu'un réglage sans bouton « Enregistrer » a été écrit (§9.7). Le contenu était déjà à l'abri, chaque onglet étant un `ScrollViewer`. Correctif minimal : `MaxHeight = SystemParameters.WorkArea.Height`, posé une fois à la construction (fenêtre à vie courte et immobile) ; sans effet sur un écran plus haut. Enseignement : une fenêtre non redimensionnable se borne à la zone de travail par principe — sa taille nominale est choisie sur l'écran du développeur, et ce qui déborde en premier est le bas, là où vivent les affordances de statut | §9.1, §9.7 |
| 201 | **Les libellés des crans de puissance restaient en français sous une interface anglaise (constaté à l'écran le 05/12/2026).** Les libellés des deux échelles (§7.16.2) et leurs cinq mots de légende étaient écrits en dur dans `AiPower`, hors du catalogue : la bulle de puissance (§7.16.5) et l'onglet IA affichaient « Rapide — Claude Sonnet 5 · effort faible » à qui avait choisi l'anglais. Aucun garde du §18.5 ne pouvait le voir : `Services/AiPower.cs` n'est pas un fichier d'interface, et une table de crans ne ressemble à aucun appel d'interface recensé. Correctif : la table porte des CLÉS, que `AiRung.Label` et `AiRung.ShortLabel` résolvent à la LECTURE — une table statique peut être construite avant que la langue soit posée (§18.3), et la résoudre à l'initialisation aurait figé le français. Le français est celui d'avant, mot pour mot, épinglé par un test témoin avec l'anglais. Le rapport `--selftest-puissance` reste en français sans rien toucher : il tourne avant que la langue soit appliquée (§18.2). Le cran neutre d'un préréglage sans échelle perd son tiret de légende, jamais affiché puisque la section et la bulle sont alors masquées | §7.16.2, §7.16.5, §18 |
| 202 | **Les noms accessibles restaient en français sous une interface anglaise (relevé par UI Automation le 06/12/2026, en vérifiant l'Annexe D 201).** Un lecteur d'écran annonçait « Diminuer la puissance de l'IA » sur le bouton − de l'onglet IA en anglais, et c'était le cas des 49 `AutomationProperties.Name` écrits en dur dans `UI/*.xaml` : 47 dans les Paramètres (correction n° 72), 2 dans les favoris. Aucun garde ne pouvait le voir : le balayage du §18.5 ne lisait que `Text`, `Content`, `Header`, `ToolTip` et `Title`. Correctif : les 49 noms passent par le catalogue. 19 sont identiques au libellé visible de leur contrôle et réutilisent sa clé ; les 30 autres reçoivent une clé `A11y_*`. Le balayage des deux gardes XAML inclut désormais `AutomationProperties.Name`, et une fixture prouve qu'il attrape un nom réintroduit en dur. Le français est celui d'avant, mot pour mot, épinglé par les tables témoins. Le seul nom posé côté C# (`SettingsWindow.Actions.cs`, segments des outils) assemble déjà des libellés traduits : il reste hors du balayage | §9.7, §18.5 |
| 203 | **Les dates s'affichaient en français sous une interface anglaise (relevé par UI Automation le 06/12/2026, sur le plateau des favoris).** Les cartes portaient « 28 août », « 30 juil. » : `Loc.Apply` posait la culture d'**interface** et laissait la culture **courante** au format régional de Windows, ici français, alors que tout ce qui s'affiche se formate dans la culture courante (`Loc.F`, `FavoriteEntry.Tag`, la date d'installation du modèle, l'état des mises à jour). Aucune règle ne disait quelle culture vaut à l'affichage : la seule, « `CurrentCulture` à l'affichage FR » (Annexe D 152), datait d'avant l'interface bilingue. Correctif : `Loc.Apply` pose aussi la culture courante, choisie par la fonction pure `LocalizationCatalog.FormatCulture` — le format régional s'il parle la langue de l'interface, la culture d'interface sinon. Les sites d'affichage ne changent pas : ils lisaient déjà la culture courante. Témoins : la table de la règle (fr-FR/fr, fr-CA/fr, en-GB/en, fr-FR/en, de-DE/en, en-US/fr) et « 28 Aug » pour une interface anglaise sur un format français. Le test du parcours qui appelle `Loc.Apply` remet les deux cultures par défaut du processus telles qu'il les a trouvées | §18.3 |
| 204 | **L'état des mises à jour et l'accusé d'enregistrement des Paramètres restaient en français sous une interface anglaise (relevé à la lecture du code le 06/12/2026).** `UpdateStatusPresenter.Describe` (§12.5 point 3) et `PersistAnnouncement.For` (§9.7, AST-10) écrivaient leurs phrases en dur, et la cause d'un échec d'écriture (`PersistResult.Label`) entrait aussi, en français, dans les toasts traduits du plateau et des bulles. Ces deux fichiers manquaient à la liste du garde des services (§18.5), pour la raison déjà vue au constat A03 : rien n'y a l'air d'un fichier d'interface. Correctif : les phrases passent par le catalogue (`UpdateStatus_*`, `Persist_*`, et `Param_EtatEnregistre` réutilisée pour l'accusé), `formats` ne règle plus que la date ; `PersistResult.Label` est traduit pour l'écran, tandis que `PersistResult.Describe` reste en français pour le journal (§18.2), nommé dans la liste blanche du garde. Les deux fichiers entrent dans la liste. Le français est celui d'avant, à une correction voulue près : la marque visible est Vox2AI, le code écrivait « VoxLocal » | §9.7, §12.5, §18.5 |
| 205 | **Le plateau des favoris, la bulle, le badge et les fenêtres de mise à jour et de modèle annonçaient des signes, des noms de classe et du français (relevé par UI Automation le 06/12/2026, à la vérification des favoris en anglais).** Un lecteur d'écran disait « ⧉ », « ✕ », « ★ » sur les boutons d'icône, « VoxLocal.UI.BoardLane » et « VoxLocal.UI.BoardSlot » sur les couloirs et les cases, rien sur le champ de la note, l'aperçu d'image du badge et les deux barres de progression. Le code écrivait aussi en dur les libellés du badge (« Veille », « Dites l'instruction… », « À l'écoute… »), sa raison de transition brute en erreur, et les bandeaux de remise de la bulle (« RÉPONSE DE L'IA », « RÉDIGÉ PAR IA »…). Cause : le lot 202 ne visait que les noms déjà écrits ; un bouton à signe passe le garde 2 par construction, un élément de liste sans nom tombe sur son `ToString()`, et ni `BadgeWindow.xaml.cs` ni `SelectionDelivery.cs` n'étaient dans la liste du garde. Correctif : noms `A11y_*` (ou la clé de l'infobulle quand elle est un bon nom court), reposés par `ApplyLabels` pour le badge construit avant le choix de la langue ; `ToString()` du couloir (son nom) et de la case (le titre du favori, sinon « Emplacement libre ») ; libellés et bandeaux au catalogue ; en erreur, le badge affiche « Erreur » (`Badge_Error`) — chaque chemin vers `Error` dit déjà sa cause ailleurs, et la raison reste au journal (§18.2) ; la relecture a trouvé le seul chemin muet, la dictée demandée par un agent MCP sans micro, dont la cause part désormais aussi en notification (`McpPipeServer.DictationFailed`). La collection de tests « WPF », qui bascule la langue de l'interface, ne tourne plus en parallèle d'aucune autre. Gardes : `XamlAccessibleNameTests` (tout bouton à signe porte un nom, fixtures dans les deux sens, sous-dossiers compris), tables témoins XAML et code, motifs propres aux deux fichiers ajoutés avec leurs fixtures, tests du badge (nom reposé après `Loc.Apply("en")`, jamais la raison) et du plateau. Vérifié à l'écran par UI Automation : plateau entièrement en anglais, dates comprises | §2.5, §7.17.3, §9.7, §18.5 |
| 206 | **Les Paramètres annonçaient des noms de classe et l'onglet Actions parlait français sous une interface anglaise (relevé à la lecture du code le 06/12/2026).** Le lecteur d'écran lisait « ✕ » sur la suppression d'une correction, « VoxLocal.Models.VocabularyRule » sur ses lignes, « BrandChoice { Id = … } » sur les prestataires, et rien sur les deux listes du vocabulaire ni sur la barre de téléchargement du modèle. L'onglet Actions montrait en français l'état des connecteurs, leurs consignes et les messages de l'agent. Les modèles de correction, « Personnalisé », « (modèle masqué) » et l'aide des jetons de termes restaient français eux aussi. Cause : ces textes naissaient hors du catalogue — tables de données, `Theme.xaml` fusionné avant `Loc.Apply`, `ClaudeCodeAgent`, dont l'onglet reconnaissait les états en comparant du français. Correctif : noms UIA par `{loc:T}` et `ToString()` explicites (« source → remplacement », libellé du prestataire) ; l'état d'un serveur devient une catégorie (`McpServerState`) dont les clés se résolvent à l'affichage, et l'état inconnu garde le texte du CLI ; les messages de l'agent sont résolus à leur production, le contrat d'`ActionService` ne change pas ; les tables de réglages portent des clés, seul l'identifiant persiste ; l'aide des jetons passe du thème au gabarit des Paramètres ; le séparateur des segments d'outil devient une clé de format (« {0} : {1} » / « {0}: {1} »). Gardes : tables témoins du français d'avant, garde (b) du §18.5 portée au code des Paramètres, à l'agent et aux tables de réglages, avec sa contrefaçon, et balayage des `Setter` visibles du thème | §7.14, §9.7, §18.5 |
| 207 | **Le parcours avait quatre contrôles sans nom, et cinq phrases visibles naissaient en français dans `Core/` et `Services/` (relevé à la lecture du code le 06/12/2026).** Le sélecteur de micro, les trois cartes IA (leur contenu est un panneau), le champ de clé et le champ de capture du parcours n'avaient pas de nom accessible. Les phrases : l'échec de chargement du moteur, l'erreur interne de fin de session, l'avertissement « n'accepte pas les images », « Compatible OpenAI » (tournure française), et l'espace avant les deux-points des arguments d'action. Cause : ces fichiers n'ont pas l'air d'interface, et le message du moteur servait à la fois au journal et à l'écran. Correctif : noms posés par `AutomationProperties.SetName` depuis les clés déjà affichées ; phrases au catalogue ; `ProviderDisplayName` devient une propriété (rien ne le persiste ni ne le compare, la liste sélectionne par identifiant). Le journal du moteur garde la liste des fichiers et le renvoi à `BUILD.md` (§18.2) ; l'écran dit quoi faire, « retéléchargez-le dans Paramètres → Avancé » — correction voulue du §3.5 (révision du 06/12/2026). Seul effet de bord : le fichier d'erreur de `--transcribe` reçoit cette phrase, la liste reste au journal. Gardes : `SpeechEngine.cs` entre dans la liste de `ServicesLocalisationTests`, quatre formes d'appel neuves avec leurs contre-tests, six lignes témoins ; un test de nom accessible par écran du parcours | §3.5, §17, §18.5 |
| 208 | **Un connecteur dont le nom porte un « _ » le perdait dans sa pastille (relevé par UI Automation le 06/12/2026, à la vérification de l'onglet Actions en anglais).** `MCP_DOCKER` s'affichait et s'annonçait « MCPDOCKER ». Cause : le libellé de la pastille est le `Content` texte d'un `RadioButton`, que WPF fait passer par une touche d'accès ; le premier « _ » y est une marque, effacée à l'affichage comme dans le nom accessible. Antérieur à la localisation, présent aussi en français. Correctif : `SettingsWindow.SegmentLabel` double les « _ », comme le menu de l'icône. L'info-bulle et le titre de la fiche, et les noms d'outils, rendus par des `TextBlock`, n'étaient pas touchés. Garde : un vrai `RadioButton` doit s'annoncer « MCP_DOCKER » (`AgentStatusLabelTests`), rouge sans le correctif | §7.14.3, §18.5 |

## Annexe E — Positionnement face à Superwhisper

VoxLocal vise l'équivalent de Superwhisper (macOS/Windows/iOS, abonnement), avec une transcription intégralement locale. État de la comparaison, fonctionnalité par fonctionnalité :

| Fonctionnalité Superwhisper | VoxLocal v1 |
|---|---|
| Dictée par raccourci global, indicateur flottant | ✔ Inclus |
| Arrêt automatique sur silence (mains libres) | ✔ Inclus (§4.4) |
| Texte affiché pendant la parole | ✔ Inclus — pseudo-streaming (§5.5) |
| Insertion automatique dans l'application active | ✔ Inclus (§8) |
| Historique des transcriptions | ✔ Inclus (§10.2) |
| Fonctionnement 100 % hors ligne | ✔ Inclus — et imposé, là où Superwhisper le propose en option |
| Maintien du raccourci en « push-to-talk » (parler tant que la touche est tenue) | ✘ Piste v2 — demande un hook clavier permanent pour détecter le relâchement, que la v1 évite |
| Correction du transcript par LLM (« AI formatting »), activée par défaut | ✔ Inclus depuis le lot 20 (§7.15) — mais **désactivée** par défaut : c'est la seule différence de posture, et elle est délibérée (§1.1) |
| Modes par contexte (message, e-mail…), reformulation LLM à la volée | ✘ Hors périmètre v1 (§1.2) — la retouche (§7.12/§7.13) couvre le besoin sur demande explicite |
| Vocabulaire personnalisé | ✘ Piste v2 — réalisable via les « hotwords » de sherpa-onnx |
| Transcription de fichiers audio/vidéo, notes de réunion | ✘ Hors périmètre v1 (§1.2) |
