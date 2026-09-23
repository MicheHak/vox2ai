# Lot 20 — Audit d'état et recette terrain exécutable

> Statut au 28/07/2026 : **tests 1, 2 et 7 DÉROULÉS et verts** par le harnais hors ligne
> `--selftest-correction` ; **tests 3 à 6 en attente d'un micro**.
> Ce document fusionne l'audit de ce qui est réellement en place et le protocole de
> recette. Il remplace, pour l'exécution, les sept lignes d'intention de
> **SPEC §7.15.7** et de **PLAN-20 §8** — qui restent normatives sur le *quoi*, ce
> document ne fixant que le *comment*.
>
> **Ce que le harnais a trouvé au premier passage : le lot 20 ne fonctionnait pas du
> tout.** `effort` est refusé par `claude-haiku-4-5` (400), qui était son modèle par
> défaut — onze appels, onze rejets. Le fail-open a joué son rôle, et c'est exactement
> ce qui rendait la panne invisible. Corrigé (Annexe D 113), puis **médiane 1 229 ms**
> sur onze appels, sous le seuil des 2 500 ms (Annexe D 114).
>
> Reste à faire : **les quatre tests du bureau, ~20 min au micro** (§4, lignes 3 à 6).

---

## 1. Audit — ce qui est en place

Vérifié dans le code le 28/07, pas déduit du plan.

| Élément | Emplacement | État |
|---|---|---|
| Réglages `AutoCorrect`, `AutoCorrectModel` (défaut `claude-haiku-4-5`), `AutoCorrectTimeoutSeconds` (10, borné 5..30), `AutoCorrectMinChars` (15), `AutoCorrectConsentGiven` | [Settings.cs:195-218](../Models/Settings.cs#L195) | ✅ |
| `CorrectAsync` + prompt correcteur dédié + termes du vocabulaire délimités | [AiRewriteService.cs:378-625](../Services/AiRewriteService.cs#L378) | ✅ |
| Garde pure `ShouldAutoCorrect` (5 conditions) | `AiRewriteService` | ✅ testée condition par condition |
| Garde-fou `IsPlausibleCorrection` (< ½ ou > 2× ⇒ écartée) | [AiRewriteService.cs:509](../Services/AiRewriteService.cs#L509) | ✅ Annexe D 107 |
| Point d'appel gardé + fail-open + notice unique clé | [TranscriptionSession.cs:701-736](../Core/TranscriptionSession.cs#L701) | ✅ |
| Jeton d'annulation lié à la session (Échap) | `_sessionCts`, [TranscriptionSession.cs:73](../Core/TranscriptionSession.cs#L73) | ✅ Annexe D 104 |
| Délai max(retouche, correction) sur le client partagé | [AiRewriteService.cs:218](../Services/AiRewriteService.cs#L218) | ✅ Annexe D 105 |
| UI onglet IA : interrupteur, sélecteur de modèle, pas-à-pas du délai, **dialogue de consentement** | [SettingsWindow.xaml:690-723](../UI/SettingsWindow.xaml#L690), [.xaml.cs:379-415](../UI/SettingsWindow.xaml.cs#L379) | ✅ |
| Journal conforme §13 : longueurs, durée, statut, **jamais le texte** | [AiRewriteService.cs:605](../Services/AiRewriteService.cs#L605) | ✅ |
| Tests unitaires | [Tests/AutoCorrectTests.cs](../Tests/AutoCorrectTests.cs) | ✅ |

**Il ne manque que la recette.** Aucun code à écrire avant de dérouler ce document.

---

## 2. Correction de méthode — le chronomètre est remplacé par le journal

Le piège 8 (§7.15.6) demande de chronométrer *raccourci relâché → texte au curseur*,
« avec et sans le mode, sur les mêmes phrases ». **Ce protocole ne peut pas mesurer ce
qu'il vise**, pour deux raisons :

1. **Le bruit de mesure écrase le signal.** Un temps de réaction humain est de 200 à
   300 ms, sur les deux bornes, pour un seuil fixé à 2 500 ms. On mesurerait à ±20 %.
2. **La comparaison appariée est confondue.** « Les mêmes phrases » est impossible :
   deux dictées d'une même phrase produisent deux audios différents, donc deux durées
   de décodage local différentes. La différence observée mélangerait la correction et
   la variance du décodage.

Or l'appel est **synchrone dans le thread de finalisation**
([TranscriptionSession.cs:711](../Core/TranscriptionSession.cs#L711)) : sa durée
s'ajoute intégralement à la latence perçue, et elle est déjà journalisée à la
milliseconde. **La ligne `Correction IA : … en N ms` EST le surcoût**, mesuré en
interne, sans bras témoin et sans chronomètre.

Conséquence pratique : le bras « sans » disparaît, et la mesure ne demande plus de micro
du tout — c'est le harnais qui la rend.

> Écart consigné en **Annexe D 114** et appliqué au §7.15.7 (Règle n° 1). ✔ Fait.

---

## 3. Préparation (10 min, avant de parler)

1. Paramètres → **IA** : clé API renseignée, `Activer la retouche IA` **ON**,
   `Corriger automatiquement chaque dictée` **ON** → le dialogue de consentement doit
   apparaître (D4). **S'il n'apparaît pas, c'est un échec** : noter et continuer.
2. Vérifier que le modèle affiché est **Haiku 4.5** et le délai **10 s** (les défauts).
3. **Cliquer « Tester la clé » sur chacun des trois modèles** (Sonnet 5, Opus 5, Haiku
   4.5). Les trois doivent réussir. C'est le seul point d'appel touché par le correctif
   d'Annexe D 113 qu'aucun test automatique n'atteint — et c'était le symptôme le plus
   trompeur : avec Haiku sélectionné, il annonçait une **clé invalide sur une clé bonne**.
4. Fermer et rouvrir les Paramètres : les trois réglages doivent avoir tenu
   (`SettingsWindow.Save()`, pas de bouton Enregistrer). Remettre **Haiku 4.5** en
   correction si le test de clé a changé la sélection.
5. Ouvrir le Bloc-notes — cible d'injection neutre, pas de champ riche.
6. Garder ce terminal ouvert :

```powershell
$log = "$env:LOCALAPPDATA\VoxLocal\logs\voxlocal-$(Get-Date -Format 'yyyy-MM-dd').log"
Get-Content $log -Wait -Tail 5 | Select-String "Correction IA|Post-traitement|Redécodage"
```

---

## 4. Le protocole — sept vérifications

**Les lignes 1, 2 et 7 sont déjà vertes** — le harnais les couvre sans micro. Les rejouer
après tout changement de modèle ou de prompt :

```powershell
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe --selftest-correction rapport.md
```

Il exige une clé et `Activer la retouche IA` ; il force `Corriger automatiquement` **en
mémoire seulement** (rien n'est enregistré), déroule onze cas de longueurs étalées et rend
la médiane, le verdict du §7 et les textes avant/après. ~20 s.

| # | Geste | Attendu | Où le lire | Échec si |
|---|---|---|---|---|
| **1** | *(harnais)* Textes fautifs de longueurs variées | Chacun corrigé | Rapport, colonne Verdict | Un cas `Corrigeable` ressort inchangé |
| **2** | *(harnais)* Trois textes déjà propres | Rendus **caractère pour caractère** | Rapport, `N → N` | Longueur différente ⇒ piège 3 non tenu |
| **3** | Couper le Wi-Fi, dicter une phrase | Texte **brut** livré, retard < 1 s, **aucune** notification | Journal : une ligne `Offline`, rien à l'écran | Un toast apparaît, ou la dictée est perdue |
| **4** | Dicter une phrase longue, presser **Échap** pendant les points animés | Abandon propre, **aucun texte** injecté | Journal : `Correction IA annulée (N ms)` avec N ≪ 10 000 | Le texte arrive quand même, ou l'attente dure 10 s |
| **5** | Faire apparaître une bulle, cliquer **IA**, dicter « mets ça au passé » | L'instruction n'est **pas** corrigée ; la retouche fonctionne | Journal : **une seule** ligne `Correction IA` pour la dictée initiale, aucune pour l'instruction | Deux lignes ⇒ piège 5 cassé, une consigne a été déformée |
| **6** | Paramètres → mode **Prompt**, dicter une phrase avec des « euh » | Hésitations retirées **puis** correction, pas de résurrection | `Post-traitement (Prompt)` **avant** `Correction IA` | Un « euh » dans le texte final |
| **7** | *(harnais)* Onze appels de longueurs étalées | Médiane du surcoût | Rapport, section Latence | Voir §7 |

Remettre le mode **OFF** après le test 7 tant que la décision du §7 n'est pas prise.

---

## 5. Matériel à dicter

**Les cinq phrases d'origine** (une dictée chacune — attention, elles font moins de
15 caractères pour certaines : les enchaîner dans une même dictée si le journal montre
que la garde `AutoCorrectMinChars` les écarte) :

1. « je vais manger une pizza »
2. « tu peux faire la tâche »
3. « vois-tu la voiture rouge »
4. « claude »
5. « Linear »

**Le texte déjà propre** (~205 caractères — contient un point-virgule, une tournure
elliptique et une fin que le modèle zélé voudra raccourcir) :

> La réunion de lundi est reportée à jeudi matin, faute de salle disponible. J'ai
> prévenu les trois personnes concernées et mis à jour l'invitation ; il n'y a rien
> d'autre à faire de votre côté pour l'instant.

---

## 6. Relevé du test 7 — fait par le harnais

Plus de feuille à remplir à la main : le corpus étale les longueurs (20 → ~310
caractères, la latence suivant le nombre de jetons **produits**) et le rapport donne
médiane, min et max. Rejouer le harnais suffit.

La commande ci-dessous ne sert plus qu'à **recouper une session de dictée réelle** — par
exemple pendant les tests 3 à 6, pour vérifier que le surcoût observé au bureau
correspond bien à celui mesuré hors ligne :

```powershell
$log = "$env:LOCALAPPDATA\VoxLocal\logs\voxlocal-$(Get-Date -Format 'yyyy-MM-dd').log"
$ms = Select-String -Path $log -Pattern 'Correction IA : \d+ . \d+ caractères en (\d+) ms' |
      ForEach-Object { [int]$_.Matches[0].Groups[1].Value }
$s = $ms | Sort-Object
if ($s.Count -eq 0) { "aucune mesure" }
elseif ($s.Count % 2) { "médiane $($s[[int]($s.Count/2)]) ms sur $($s.Count)" }
else { "médiane $((($s[$s.Count/2-1] + $s[$s.Count/2])/2)) ms sur $($s.Count)" }
```

---

## 7. Critères de décision — **mesuré le 28/07/2026 : 1 229 ms ⇒ publier**

Onze appels aboutis, min 913 ms, max 2 598 ms, `claude-haiku-4-5`, 73 termes de
vocabulaire injectés. Sous le seuil des 2 500 ms : **aucun levier à actionner**. Le
barème ci-dessous reste la référence pour rejouer la mesure après un changement de
modèle, de prompt ou de liste de vocabulaire.

Le seuil du piège 8 porte sur le **surcoût médian**, pas sur la latence totale.

| Médiane | Verdict | Action |
|---|---|---|
| **< 1 500 ms** | Confortable | Publier. Envisager `AutoCorrect` mis en avant à l'installation |
| **1 500 – 2 500 ms** | Acceptable | Publier tel quel, mode opt-in comme prévu |
| **2 500 – 4 000 ms** | À corriger avant publication | Leviers, dans cet ordre : abaisser le plafond de termes du vocabulaire (200 → 50, §7.15.6 piège 6 — c'est le seul poste du prompt qui grossit) ; vérifier que `thinking` est bien coupé ; **pas** de changement de modèle, Haiku est déjà le plus rapide |
| **> 4 000 ms** | Bloquant | Le mode ne peut pas rester synchrone. Réexaminer D1 (correction **après** injection, à la Wispr Flow) — ce qui est un autre lot |

Un point à noter dans tous les cas : si la médiane des **longues** dictées dépasse
nettement celle des courtes, c'est le nombre de jetons produits qui domine, pas la
latence réseau — et le seul levier est alors la longueur du prompt.

---

## 8. Ce qu'on écrit après

Dans l'ordre, et **avant** toute retouche de code (Règle n° 1) :

1. ✔ **SPEC Annexe D 113** — le défaut `effort`/Haiku trouvé par le harnais.
2. ✔ **SPEC Annexe D 114** — la correction de méthode (chronomètre → journal) et la
   mesure obtenue, comme l'exige le §7.15.7 point 7.
3. ✔ **SPEC §7.15.6 piège 9 et §7.15.7** — protocole réécrit, bras témoin supprimé.
4. ✔ **CLAUDE.md** — ligne « Reste à faire » du lot 20 à jour, médiane consignée.
5. **Reste** : consigner en Annexe D le résultat des tests 3 à 6 une fois déroulés au
   micro. Si l'un d'eux échoue, l'écart va **d'abord** dans la spec, puis dans le code.

---

## 9. Limite connue à observer pendant la recette

`IsPlausibleCorrection` écarte silencieusement toute réponse tombée sous la moitié ou
passée au double de l'original (Annexe D 107). C'est un garde-fou juste, mais il est
**muet côté utilisateur** : une correction légitimement ample — une longue dictée
truffée d'erreurs — serait rejetée sans que rien ne le signale, l'utilisateur recevant
son texte brut sans savoir pourquoi.

Surveiller la ligne `Correction IA écartée : N → M caractères` pendant les dix dictées
du test 7. **Si elle apparaît plus d'une fois sur dix**, le seuil est trop serré et
mérite une entrée d'Annexe D — ce n'est pas dans le périmètre de la recette, mais c'est
le genre de chose qu'on ne voit qu'ici. *(Aucune occurrence sur les onze appels du
28/07.)*

## 10. Angle mort du harnais, à vérifier au micro

Le harnais appelle `CorrectAsync` **directement** : il court-circuite donc tout ce qui
s'exécute avant, et notamment le `TranscriptPostProcessor` du lot 16 (vocabulaire exact,
fuzzy, hésitations). Ce n'est pas un défaut — c'est ce qui isole le comportement du
modèle — mais ça se voit dans les résultats : sur `vocabulaire-1`, « cloud code » est
ressorti **« Cloud Code »** et non « Claude Code ». En usage réel la règle de vocabulaire
(§9.6) aurait déjà substitué « Claude » *avant* que le texte parte sur le réseau, et le
modèle n'aurait rien eu à deviner.

À vérifier au micro, donc : que la chaîne complète rend bien « Claude Code » sur une
dictée réelle. Si ce n'est pas le cas, le défaut est **en amont** (règle de vocabulaire
absente ou non appliquée), pas dans le correcteur.
