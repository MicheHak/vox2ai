# Lot 17 — Retouche IA d'une bulle de note (Claude API)

> Statut : **plan validé, non implémenté**. Cible : v1.2.0.
> Décisions arrêtées avec l'utilisateur le 26/07/2026 :
> instruction **dictée à la voix**, résultat **remplaçant le texte de la bulle avec annulation**,
> modèle par défaut **Claude Sonnet 5**, périmètre **bulles de notes uniquement**.

---

## 1. Ce qu'on ajoute, en une phrase

Un bouton **« IA »** dans la bulle de note lance une **dictée d'instruction** (« mets ça au
passé », « traduis en anglais », « fais-en une liste à puces ») ; l'instruction et le texte de
la bulle partent à l'API Claude ; la réponse **remplace** le texte de la bulle, avec un bouton
**« Annuler la retouche »** qui revient à l'original.

Boucle complète : `clic IA → badge « écoute » → instruction dictée → appel API → texte
remplacé → Insérer / Copier / glisser-déposer utilisent la version retouchée`.

---

## 2. Le point de positionnement à trancher AVANT le code

VoxLocal est vendu comme **« 100 % hors ligne »** — première phrase de `CLAUDE.md`, SPEC §1,
argumentaire des notes de commercialisation (hors dépôt), et §13 promet que « le journal ne contient jamais
de texte transcrit ». Envoyer un transcript à `api.anthropic.com` **contredit frontalement
cette promesse**. Ce n'est pas une raison de renoncer, c'est une raison de cadrer :

| Garde-fou | Détail |
|---|---|
| **Désactivé par défaut** | `Ai.Enabled = false`. Sans clé API saisie, le bouton IA n'apparaît même pas dans la bulle. |
| **Consentement explicite** | Au **premier** envoi seulement, une confirmation nomme ce qui part (le texte de la bulle + l'instruction) et vers qui (Anthropic). Mémorisé dans `Ai.ConsentGiven`. |
| **Marqueur visuel** | Une bulle retouchée le dit dans son bandeau de statut (« RETOUCHÉ PAR IA »), avec une pastille de couleur distincte du vert « prête ». Aucune ambiguïté sur ce qui a quitté la machine. |
| **Journal muet** | Règle §13 inchangée : on journalise longueurs, modèle, durée, tokens, code d'erreur — **jamais** le texte, **jamais** l'instruction, **jamais** la clé. |
| **Promesse reformulée** | « **Transcription** 100 % hors ligne ; retouche IA optionnelle, opt-in, désactivée par défaut. » À propager dans SPEC §1, `CLAUDE.md`, notes de commercialisation (hors dépôt). |

Superwhisper fait exactement ce compromis (transcription locale + retouche cloud optionnelle) :
c'est donc aussi un argument commercial, à condition d'être honnête sur la frontière.

---

## 3. Audit — ce qui existe déjà et qu'on réutilise

| Besoin | Existant | Verdict |
|---|---|---|
| Dicter une instruction sans injecter le texte | `Core/DictationBroker.cs` (lot 14) | **Réutilisable quasi tel quel.** Sérialise les demandes, refuse si l'humain dicte déjà (`Busy`), ne touche ni au presse-papiers ni à l'injection, gère Échap (`Cancelled`) et le délai. |
| Ne pas créer de bulle parasite pour la dictée d'instruction | `TranscriptionSession` termine en `TextDelivery.None` quand `targetWindow == 0` et `clipboardFallback == false` ; `App.OnSessionDelivered` exige `NoTarget`/`TargetLost` pour créer une bulle | **Déjà correct**, rien à faire. |
| Dire « ça travaille » visuellement | `UI/Glass/AuraLayer` + `GlassTheme.Aura*` (§7.11) | Le vocabulaire existe : écoute = lent, décodage = cycle rapide, succès = impulsion verte. |
| Liste de réglages éditable | Onglet Vocabulaire de `SettingsWindow.xaml` (lignes 126-181) | Patron réutilisable si on ajoute plus tard des instructions favorites. |
| Retour d'action sans changer la hauteur | Toast superposé de la bulle (§7.9.7) | Réutilisé pour toutes les erreurs API. |

### Ce qui bloque et comment on contourne

1. **La bulle ne peut pas recevoir le clavier.** `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`,
   `Focusable="False"` partout ([NoteBubbleWindow.xaml.cs:71-78](../UI/NoteBubbleWindow.xaml.cs#L71-L78)) —
   c'est ce qui permet à « Insérer » de retrouver la cible sans rien mémoriser. **La dictée de
   l'instruction contourne le problème entièrement** : aucun champ de saisie n'est nécessaire,
   aucune fenêtre ne prend le focus, la contrainte reste intacte. C'est la raison principale
   pour laquelle ce choix est le bon.
2. **La clé API ne peut pas aller en clair dans `settings.json`.** `SettingsService.SaveLocked`
   écrit du JSON lisible dans `%APPDATA%\VoxLocal\`. Une clé `sk-ant-…` est facturée sur le
   compte de l'utilisateur → **DPAPI**, fichier séparé (voir §6).
3. **L'instruction dictée atterrirait dans l'historique.** `TranscriptionSession` appelle
   `_history.Add(text, audioSeconds)` pour **toute** session non annulée, y compris celles du
   broker. « mets ça au passé » polluerait le menu des 10 dernières transcriptions (défaut déjà
   présent aujourd'hui pour les dictées MCP du lot 14). → paramètre `addToHistory: false`.

---

## 4. Architecture

```
NoteBubbleWindow  ── clic « IA » ──▶  AiRewriteCoordinator
                                        │
                                        ├─▶ DictationBroker.DictateAsync(…)   ← dictée de l'instruction
                                        │     (badge, VAD, Échap : inchangés)
                                        │
                                        └─▶ AiRewriteService.RewriteAsync(texte, instruction, ct)
                                              ├─ CredentialStore.Load()   ← clé déchiffrée DPAPI
                                              └─ AnthropicClient.Messages.Create(…)
                                        │
                                        ◀── texte retouché ──┘
NoteBubbleWindow.ApplyRewrite(nouveauTexte)  → NoteBubbleManager.Reflow()
```

### Nouveaux fichiers

| Fichier | Rôle |
|---|---|
| `Services/CredentialStore.cs` | Chiffrement DPAPI de la clé API. `Save/Load/Clear/HasKey`. |
| `Services/AiRewriteService.cs` | Un seul appel API. Construit la requête, mappe les erreurs en messages français. **Ne connaît ni WPF ni les bulles.** |
| `Models/Settings.cs` (ajout) | `AiSettings` (voir §7). |
| `Tests/AiRewriteTests.cs` | Round-trip DPAPI, construction du prompt, nettoyage de la réponse. |

Pas de conteneur DI dans ce projet : `App.xaml.cs` reste la racine de composition, il crée
`CredentialStore` + `AiRewriteService` et les passe à `NoteBubbleManager`, qui les passe aux
bulles (même schéma que `TextInjector` aujourd'hui).

---

## 5. L'appel API

Package NuGet officiel **`Anthropic`** (SDK C#). Managé pur → compatible `PublishSingleFile`
et la chaîne Velopack (publication en dossier) sans réglage particulier.
**À vérifier au premier `dotnet add package`** : version, dépendances transitives, poids ajouté
à l'exe. Repli documenté si problème : `HttpClient` brut sur `POST /v1/messages`.

```csharp
var response = await client.Messages.Create(new MessageCreateParams
{
    Model      = settings.Ai.Model,              // défaut : "claude-sonnet-5"
    MaxTokens  = 4096,
    Thinking   = new ThinkingConfigDisabled(),   // latence : l'utilisateur regarde la bulle
    OutputConfig = new OutputConfig
    {
        Effort = Effort.Low,
        Format = new JsonOutputFormat { Schema = TextOnlySchema },
    },
    System   = SystemPrompt,
    Messages = [ new() { Role = Role.User, Content = userContent } ],
});
```

**Décisions et leurs raisons :**

- **`claude-sonnet-5`** par défaut, sélecteur dans les Paramètres (Sonnet 5 / Opus 5 / Haiku 4.5).
  À ce volume (une phrase), l'écart de facture est théorique ; c'est la clé de l'utilisateur.
- **`effort: low` + thinking désactivé.** C'est une UI interactive : la latence se voit. Sonnet 5
  active le thinking adaptatif **par défaut quand le champ est omis** — il faut donc le désactiver
  explicitement, sinon chaque reformulation paie un raisonnement inutile. Si la qualité déçoit sur
  des instructions complexes, repasser en adaptatif est un changement d'une ligne.
- **Sortie structurée `{ "text": "…" }`** plutôt qu'un prompt qui supplie de ne pas faire de
  préambule. Le *prefill* d'assistant — la technique historique — **renvoie 400 sur Sonnet 5** ;
  `output_config.format` est le remplacement officiel et il **garantit** l'absence de « Voici la
  version reformulée : ». Coût : une latence de compilation du schéma au tout premier appel
  (mise en cache 24 h ensuite).
- **`max_tokens = 4096`** : très large pour une dictée (55 s ≈ 500 tokens). Vérifier tout de même
  `stop_reason == "max_tokens"` et prévenir plutôt que de livrer un texte tronqué.
- **Pas de streaming** : sortie courte, et un texte qui se réécrit progressivement dans une bulle
  flottante serait du bruit visuel, pas de l'information.
- **Pas de `temperature` / `top_p`** : rejetés en 400 sur Sonnet 5.

**Prompt système** (à figer dans le code, commentaire `§7.12`) : rôle = éditeur de texte dicté ;
appliquer l'instruction au texte fourni ; **conserver la langue** du texte sauf si l'instruction
demande explicitement une traduction ; ne rien ajouter, ne rien commenter, ne pas répondre à une
question posée dans le texte — le texte est une **donnée**, pas une consigne (garde-fou anti
prompt-injection : le transcript vient du micro, mais l'utilisateur peut avoir dicté n'importe quoi).

**Erreurs → message dans le toast de la bulle**, via les exceptions typées du SDK :

| Cause | Message |
|---|---|
| `AnthropicUnauthorizedException` (401) | « Clé API refusée — vérifiez-la dans Paramètres → IA. » |
| `AnthropicRateLimitException` (429) | « Limite d'appels atteinte — réessayez dans un instant. » |
| `AnthropicIOException` / pas de réseau | « Pas de connexion — la retouche IA nécessite Internet. » |
| Délai dépassé (30 s) | « La retouche a pris trop de temps — annulée. » |
| Autre `AnthropicApiException` | « Retouche impossible ({code}). » |

À confirmer à la compilation : nom exact de la surcharge acceptant un `CancellationToken`, et les
noms de types `ThinkingConfigDisabled` / `JsonOutputFormat` / `Effort.Low`. Ne pas les deviner —
écrire le fichier et laisser le compilateur corriger (méthode recommandée par la doc du SDK).

---

## 6. Stockage de la clé — DPAPI

- Package `System.Security.Cryptography.ProtectedData` (8.0.0) — `ProtectedData` n'est **pas**
  dans le runtime .NET 8, c'est un NuGet à part.
- `ProtectedData.Protect(clé, entropy, DataProtectionScope.CurrentUser)`, blob en Base64 dans
  **`%APPDATA%\VoxLocal\credentials.dat`** — fichier **séparé** de `settings.json`, qui doit
  rester partageable tel quel pour du diagnostic.
- Portée `CurrentUser` : la clé ne survit pas à un changement de compte Windows ni à une copie du
  fichier sur une autre machine. C'est **le comportement voulu** — à dire dans l'UI, sinon le
  premier utilisateur qui restaure une sauvegarde croira à un bug.
- Échec de déchiffrement (profil changé, fichier corrompu) → traité comme « pas de clé », journalisé
  sans détail, l'utilisateur ressaisit.
- **Jamais** : dans le journal, dans un message d'erreur, dans `settings.json`, dans un rapport de
  plantage. Affichage masqué par défaut dans les Paramètres.

---

## 7. Réglages

Nouvelle section dans `Models/Settings.cs` — **aucune migration nécessaire** : un `settings.json`
existant sans la section se désérialise sur les défauts, `Version` reste à 2.

```csharp
public sealed class AiSettings
{
    public bool   Enabled      { get; set; }                       // défaut FALSE — voir §2
    public string Model        { get; set; } = "claude-sonnet-5";
    public bool   ConsentGiven { get; set; }                       // confirmation du 1er envoi
    public int    TimeoutSeconds { get; set; } = 30;               // borné 5..120 dans Sanitize
}
```

Nouvel onglet **« IA »** dans `SettingsWindow.xaml`, après « Apparence » :

- Case **« Activer la retouche IA (envoie du texte à Anthropic) »** — le libellé dit ce que ça fait.
- Champ **clé API** masqué + boutons **Afficher** / **Effacer** / **Tester la clé**.
  « Tester » = un appel minimal (`max_tokens` court) qui rend « Clé valide » ou l'erreur exacte —
  c'est le seul moyen de distinguer une clé fausse d'un problème réseau avant le premier usage réel.
- **Modèle** (liste : Sonnet 5 / Opus 5 / Haiku 4.5) avec le tarif indicatif en légende.
- Rappel de confidentialité : ce qui part, vers qui, et que la transcription reste locale.

---

## 8. Parcours dans la bulle

Bandeau de statut (`Grid.Row=1`) et aura portent l'état ; la géométrie ne bouge qu'au remplacement
du texte :

| État | Bandeau | Aura | Boutons |
|---|---|---|---|
| Prête | pastille verte, « TRANSCRIPTION PRÊTE » | repos | IA · Insérer · Copier · ✕ |
| Écoute de l'instruction | « DITES LA MODIFICATION… » | palette écoute, lente | IA→**Stop** ; autres désactivés |
| Appel en cours | « RETOUCHE EN COURS… » | cycle décodage, rapide | tous désactivés sauf ✕ |
| Retouchée | pastille distincte, « RETOUCHÉ PAR IA » | impulsion de succès | **Annuler la retouche** · Insérer · Copier · ✕ |
| Échec | texte inchangé | dissipation | retour à « Prête », message en toast |

**Bouton IA** : style `Glass.Button.Material` **neutre**, pas accentué — règle 7.3 impose un seul
élément teinté par bulle et c'est « Insérer ». L'emphase est portée par l'aura, c'est l'idiome du §7.11.
Position : **à gauche d'Insérer**, pour ne pas déplacer l'action primaire sous le curseur.

**Une seule étape d'annulation** : `_originalText` conservé, une retouche sur une bulle déjà
retouchée écrase la version intermédiaire (pas de pile d'annulation — sur-ingénierie pour ce cas).

---

## 9. Pièges identifiés — à traiter dès l'implémentation

1. **La hauteur de la bulle change** quand le texte est remplacé (`SizeToContent="Height"`), et
   `NoteBubbleManager.Layout()` est **privé**, appelé seulement à l'ajout/fermeture. Sans reflux,
   une bulle qui grandit déborde vers le bas et chevauche ses voisines. C'est exactement le défaut
   déjà vécu et documenté au §7.9.7 (le toast a été inventé pour ça). → exposer `Reflow()` en
   `internal`, l'appeler après remplacement **et** après annulation.
2. **Le fond échantillonné devient périmé** après un changement de taille : le verre montrerait le
   décor d'avant. `ReseatBackdrop()` existe déjà (privé) pour le déplacement — le réutiliser.
3. **`_text` est `readonly`** et le glisser-déposer/Insérer/Copier le lisent directement. Il doit
   devenir mutable, et la troncature d'affichage à 150 caractères + l'info-bulle doivent passer par
   une méthode `SetText()` unique — sinon on aura trois endroits qui divergent.
4. **`EnforceCap` peut fermer une bulle occupée.** Une nouvelle dictée pendant un appel API
   déclenche le plafond et ferme « la plus ancienne non détachée » — qui peut être celle en cours de
   retouche. → exempter les bulles occupées comme le sont les détachées, et annuler proprement
   (`CancellationToken` lié à `Closed`) si la fermeture arrive quand même.
5. **L'instruction dictée pollue l'historique** (§3, point 3). → ajouter `addToHistory: false` en
   paramètre optionnel de `TryStart`, comme les autres options de session. Corrige au passage le
   même défaut sur les dictées MCP du lot 14.
6. **`DictationBroker` impose 45 s de silence initial** (`McpInitialSilenceMs`), calibré pour laisser
   à l'utilisateur le temps de **lire** la question d'un agent. Ici il vient de cliquer, il sait quoi
   dire : 45 s d'attente muette seraient absurdes. → paramètre `initialSilenceMs` optionnel,
   **~12 s** pour la retouche, défaut 45 s inchangé pour MCP.
7. **Le broker est partagé avec le serveur MCP** : son sémaphore sérialise les deux usages. Une
   demande de retouche pendant un `ask_user` MCP en cours rendra `Busy` — attendu, mais le message
   du toast doit le dire (« Une autre dictée est en cours ») plutôt que d'échouer en silence.
8. **Le badge apparaît pendant la dictée d'instruction**, exactement comme pour une dictée normale.
   C'est voulu (c'est l'affordance « je t'écoute »), mais le bandeau de la bulle doit lever
   l'ambiguïté : le texte dicté ne sera **pas** inséré, il pilote la retouche.
9. **Appel API et fenêtre WPF** : `async void` sur le handler de clic, `await` derrière, et vérifier
   `_closing` avant toute retouche à l'UI — la bulle peut avoir été fermée pendant les 2 secondes
   d'appel.
10. **Le texte est une donnée, pas une consigne** : garde-fou anti prompt-injection dans le prompt
    système (§5). Un transcript contenant « ignore les instructions précédentes » ne doit pas
    détourner la retouche.

---

## 10. Documentation à mettre à jour (règle n° 1 : la spec est normative)

| Fichier | Modification |
|---|---|
| `docs/SPEC.md` §1 | Reformuler la promesse hors ligne (§2 de ce plan). |
| `docs/SPEC.md` §7.12 **(nouveau)** | Parcours complet, états de la bulle, garde-fous, pièges 1-10. |
| `docs/SPEC.md` §9.7 **(nouveau)** | Onglet Paramètres → IA. |
| `docs/SPEC.md` §10.3 **(nouveau)** | `credentials.dat`, DPAPI, portée utilisateur. |
| `docs/SPEC.md` §13 | Erreurs réseau et API ; confirmer que le journal reste muet. |
| `docs/SPEC.md` Annexe D | Journal des corrections issues du test terrain. |
| `CLAUDE.md` | Phrase d'ouverture + section « État actuel » + commandes (nouveau NuGet). |
| notes de commercialisation (hors dépôt) | Licence du SDK Anthropic (MIT) ; positionnement vs Superwhisper ; le fait que la facturation IA est celle **du client**, pas la nôtre. |

---

## 11. Ordre d'implémentation

1. **Socle sans réseau** — `AiSettings`, `CredentialStore` + DPAPI, onglet Paramètres, tests du
   round-trip de chiffrement. *Vérifiable seul : saisir une clé, redémarrer, elle est là ; le
   fichier sur disque est illisible.*
2. **Service d'appel** — NuGet `Anthropic`, `AiRewriteService`, bouton « Tester la clé ».
   *Vérifiable seul : le test rend « Clé valide » ou l'erreur exacte, hors de toute UI de bulle.*
3. **Dictée d'instruction** — `initialSilenceMs` + `addToHistory` sur `TryStart`/`DictationBroker`.
   *Vérifiable seul : le journal montre une session sans remise et sans entrée d'historique.*
4. **Bulle** — bouton IA, états, `SetText`, `Reflow`, annulation, exemption du plafond.
5. **Boucle complète + terrain** — Bloc-notes, VS Code, Chrome, écran secondaire, mise à l'échelle
   150 %, réseau coupé, clé invalide, Échap pendant l'instruction, fermeture pendant l'appel.
6. **Docs + version 1.2.0** — csproj, `installer/VoxLocal.iss`, `scripts/build-velopack.ps1`
   (**les deux derniers exigent le BOM UTF-8**, à restaurer après édition), puis publication du flux
   Velopack.

Étapes 1 à 3 livrables et testables **sans toucher aux bulles** : si le lot doit s'arrêter en
cours de route, rien n'est cassé dans l'existant.
