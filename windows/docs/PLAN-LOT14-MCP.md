# Lot 14 — Serveur MCP `ask_user`

> Plan d'implémentation. Objectif d'une nuit : un agent (Claude Code) peut poser
> une question à l'utilisateur et recevoir sa réponse **orale**, sans que
> l'utilisateur touche le clavier ni change de fenêtre.
>
> Hors périmètre ce soir : TTS (lot 15), `ask_for_approval`, barge-in.
> On fait la boucle **agent → question texte → micro → transcript → agent**.
> L'utilisateur *lit* encore la question ; il n'y *répond* plus au clavier.

---

## 1. Architecture retenue

```
Claude Code
   │ lance en sous-process (stdio, JSON-RPC)
   ▼
VoxLocal.exe --mcp-stdio          ← même binaire, mode sans WPF
   │ named pipe  \\.\pipe\voxlocal-mcp-<session>
   ▼
VoxLocal.exe (instance tray)      ← micro, Parakeet chargé, UI
   └─ DictationBroker → TranscriptionSession.TryStart(IntPtr.Zero, false)
```

### Pourquoi un seul binaire et pas un second projet

Le `.csproj` est `SelfContained` + `PublishSingleFile`. Un second projet =
un second exe de ~70 Mo à publier, signer et installer. Un commutateur
`--mcp-stdio` sur le binaire existant coûte une classe `Program` et rien d'autre.

### Pourquoi un pipe et pas le moteur dans le process MCP

Charger un second Parakeet = 600 Mo de RAM et ~3 s au démarrage **à chaque
appel d'outil**, plus deux process qui se disputent le micro. Le process MCP
doit rester un relais sans état.

### Pourquoi stdio et pas HTTP

Claude Code applique un **timeout de 60 s aux connexions MCP HTTP**. Une
dictée dépasse. Le transport stdio n'a pas cette limite.

---

## 2. Étape 0 — Vérifications préalables (15 min)

- [x] Confirmer que `TryStart(IntPtr.Zero, clipboardFallbackIfNoTarget: false)`
      ne touche ni au presse-papiers ni à `TextInjector`.
      → Lire `FinalizeSession`, branche `_targetWindow != IntPtr.Zero` / `_clipboardFallback`.
      **Vérifié : les deux sont faux, seul `SessionEnded` est levé.**
- [x] **Vérifié : mutex `Local\VoxLocal.SingleInstance` dans `App.OnStartup`**,
      la seconde instance se termine silencieusement. Le mode `--mcp-stdio` doit
      **contourner** ce contrôle — acquis d'office avec le `Program.cs` de
      l'Étape 4 : la branche `--mcp-stdio` ne crée jamais `App`, donc jamais le
      mutex (même logique que le mode `--transcribe` existant, qui court-circuite
      aussi le mutex).
- [ ] Noter la version courante du protocole MCP sur
      <https://modelcontextprotocol.io/specification> (chaîne `protocolVersion`,
      format `AAAA-MM-JJ`). **Ne pas la deviner.**

---

## 3. Étape 1 — `DictationBroker` (1 h)

Nouveau fichier : `Core/DictationBroker.cs`.

Rôle : transformer l'API événementielle de `TranscriptionSession` en une API
`async` utilisable par un appelant externe, et **sérialiser** les demandes.

```csharp
// Core/DictationBroker.cs — dictée déclenchée par un tiers (lot 14).
// Sérialise les demandes : une seule session à la fois, la dictée manuelle
// de l'utilisateur reste prioritaire.
public sealed class DictationBroker
{
    private readonly TranscriptionSession _session;
    private readonly Dispatcher _dispatcher;   // thread UI
    private readonly Logger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<DictationOutcome> DictateAsync(
        string reason, TimeSpan timeout, CancellationToken ct)
    {
        if (!await _gate.WaitAsync(TimeSpan.FromSeconds(2), ct))
            return DictationOutcome.Busy;

        try
        {
            var tcs = new TaskCompletionSource<SessionResult>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            void OnEnded(SessionResult r) => tcs.TrySetResult(r);
            _session.SessionEnded += OnEnded;
            try
            {
                // TryStart touche à la capture WASAPI et à la machine à états :
                // toujours l'appeler sur le thread UI, comme le fait HotkeyManager.
                bool started = false;
                string? error = null;
                await _dispatcher.InvokeAsync(() =>
                    started = _session.TryStart(IntPtr.Zero, false, out error));

                if (!started) return DictationOutcome.Failed(error);

                using var reg = ct.Register(() => _dispatcher.BeginInvoke(_session.Cancel));
                var completed = await Task.WhenAny(tcs.Task, Task.Delay(timeout, ct));
                if (completed != tcs.Task)
                {
                    await _dispatcher.InvokeAsync(_session.Cancel);
                    return DictationOutcome.TimedOut;
                }

                var result = await tcs.Task;
                return result.Cancelled
                    ? DictationOutcome.Cancelled
                    : DictationOutcome.Ok(result.Text);
            }
            finally { _session.SessionEnded -= OnEnded; }
        }
        finally { _gate.Release(); }
    }
}
```

### Points d'attention

| Point | Détail |
|---|---|
| Thread | `SessionEnded` est levé depuis `Task.Run(FinalizeSession)` → thread pool. Le `TaskCompletionSource` doit être `RunContinuationsAsynchronously` pour ne pas exécuter la suite sur ce thread. |
| Concurrence | Si l'utilisateur dicte déjà (`IsActive`), `TryStart` renvoie `false`. Le sémaphore évite deux appels MCP simultanés ; le `false` couvre le cas « l'humain a pris la main ». Renvoyer `Busy` à l'agent, pas une exception. |
| Annulation | `ct` vient de l'agent (il peut abandonner l'appel d'outil). On appelle `Cancel()`, qui met `_cancelled = true` → le transcript est jeté. |
| Fuite d'abonnement | Toujours désabonner `SessionEnded` dans le `finally`. Sinon chaque appel MCP ajoute un handler mort. |

---

## 4. Étape 2 — ⚠️ Le timeout de silence initial (30 min)

**C'est le piège n°1 de ce lot.** Dans `TranscriptionSession` :

```csharp
private const int InitialSilenceTimeoutMs = 15_000;   // §4.4
```

Scénario réel : l'agent pose une question, l'utilisateur la **lit**, réfléchit,
puis répond. Facilement plus de 15 s. La session s'arrête toute seule avec
« Aucune parole détectée » avant qu'il ait ouvert la bouche.

Correctif minimal — transformer la constante en paramètre optionnel :

```csharp
public bool TryStart(IntPtr targetWindow, bool clipboardFallbackIfNoTarget,
                     out string? error, int? initialSilenceTimeoutMs = null)
```

Stocker dans un champ `_initialSilenceMs`, l'utiliser dans `EvaluateTimeouts()`
à la place de la constante. Défaut `15_000` (dictée manuelle, comportement
inchangé), **`45_000` pour les appels MCP**.

### ⚠️ Second piège dans `EvaluateTimeouts` : `AutoStopEnabled`

L'arrêt sur silence est **conditionnel** :

```csharp
if (transcription.AutoStopEnabled) { ... }
```

Si l'utilisateur a désactivé l'arrêt automatique dans les paramètres, une
session MCP ne se termine **jamais d'elle-même** : elle court jusqu'à
`MaxSessionMs` (55 s), l'agent poireaute, et l'utilisateur ne comprend pas
pourquoi sa réponse ne part pas. En dictée manuelle c'est un choix légitime
(il ré-appuie sur `Ctrl + ²` pour finir) ; en session MCP c'est un blocage.

→ Ajouter au même `TryStart` un paramètre `forceAutoStop = false`, à `true`
pour les appels du broker : dans `EvaluateTimeouts`, tester
`transcription.AutoStopEnabled || _forceAutoStop`.

### Comportement du raccourci pendant une session MCP — c'est déjà bon

Vérifié dans `App.ToggleDictation` : en état `Listening`/`Speaking`, l'appui
sur `Ctrl + ²` appelle `RequestStop()` — session MCP comprise. Résultat :
l'utilisateur peut **terminer sa réponse manuellement** avec le raccourci, et
le transcript part à l'agent. Rien à coder, mais à tester en recette (et ça
sert de filet si `forceAutoStop` déçoit). Idem `Échap` → `Cancel()` → l'agent
reçoit « annulé ». Les sons de début/fin (§7.8) et le badge s'appliquent aussi
aux sessions MCP automatiquement — le retour utilisateur est déjà là.

> `MaxSessionMs = 55_000` reste tel quel : c'est une contrainte physique
> (taille de `_sessionAudio`). Une réponse orale à une question tient largement
> dedans. Ne pas y toucher cette nuit.

---

## 5. Étape 3 — Serveur named pipe (1 h 30)

Nouveau fichier : `Services/McpPipeServer.cs`, démarré depuis `App.xaml.cs`
après le chargement du moteur.

- Nom : `voxlocal-mcp-{Environment.UserName}` — évite les collisions en session
  multi-utilisateur.
- `NamedPipeServerStream` avec `PipeOptions.Asynchronous`, boucle
  `WaitForConnectionAsync` → traite **une** connexion → boucle. Autoriser
  plusieurs instances (`maxNumberOfServerInstances: 4`) : tu auras plusieurs
  agents ouverts en même temps.
- Protocole interne : **une ligne JSON par message**, UTF-8, `\n` comme
  terminateur. Pas besoin de JSON-RPC ici, c'est privé.

```json
→ {"op":"dictate","reason":"Quelle équipe : Dev Team ou AI Engineers ?","timeoutMs":120000}
← {"ok":true,"text":"mets-le sur Dev Team"}
← {"ok":false,"reason":"busy"}
```

- ACL : par défaut un named pipe est accessible aux autres utilisateurs de la
  machine. Poser un `PipeSecurity` restreint à l'utilisateur courant
  (`WindowsIdentity.GetCurrent().User`, `PipeAccessRights.ReadWrite`).
  **Un pipe ouvert = n'importe quel process local peut allumer ton micro.**

---

## 6. Étape 4 — Mode `--mcp-stdio` (1 h)

### Point d'entrée

Créer `Program.cs` et déclarer `<StartupObject>VoxLocal.Program</StartupObject>`
dans le `.csproj` (sinon WPF génère son propre `Main`).

```csharp
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--mcp-stdio"))
            return McpStdioBridge.RunAsync().GetAwaiter().GetResult();   // pas de WPF

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
```

> `OutputType` reste `WinExe` : aucune console n'apparaît. Quand Claude Code
> lance le process, il redirige lui-même stdin/stdout, donc
> `Console.OpenStandardInput()` / `OpenStandardOutput()` fonctionnent
> normalement. Ne **pas** repasser en `Exe`, ça ferait clignoter une console
> noire au démarrage normal de l'app.

### Règle absolue

> **Rien d'autre que du JSON-RPC ne sort sur stdout.**
> Un seul `Console.WriteLine` de debug corrompt le flux, et Claude Code affiche
> une erreur générique illisible. Tous les logs du bridge partent sur
> **stderr** (`Console.Error`) ou dans le fichier de log habituel.

---

## 7. Étape 5 — JSON-RPC MCP (2 h)

Fichier : `Services/McpStdioBridge.cs`. Trois méthodes à gérer, c'est tout.

Cadrage des messages : `Content-Length: N\r\n\r\n<json>` (comme LSP) selon la
version du protocole, ou du JSON délimité par lignes. **Vérifier sur la spec
avant d'écrire** — c'est le seul endroit où se tromper coûte une heure.

### `initialize`

Renvoyer le `protocolVersion` (voir Étape 0), `capabilities: { tools: {} }`,
et `serverInfo: { name: "voxlocal", version: "1.0.0" }`.
Renvoyer la version demandée par le client si tu la supportes.

### `tools/list`

```json
{
  "tools": [{
    "name": "ask_user",
    "description": "Pose une question à l'utilisateur et attend sa réponse orale. À utiliser pour TOUTE question, choix ou demande de précision — l'utilisateur ne lit pas le terminal.",
    "inputSchema": {
      "type": "object",
      "properties": {
        "question": { "type": "string", "description": "La question, formulée pour être comprise à l'oral : courte, une seule idée." }
      },
      "required": ["question"]
    }
  }]
}
```

> La `description` n'est pas de la documentation : c'est **le prompt qui décide
> si l'agent appelle l'outil ou pas**. Elle mérite autant de soin que le code.

### `tools/call`

1. Ouvrir le pipe (`NamedPipeClientStream`, `ConnectAsync` avec 2 s de timeout)
2. Si la connexion échoue → renvoyer un résultat **d'erreur applicative**, pas
   une erreur JSON-RPC : `{ content: [{ type: "text", text: "VoxLocal n'est pas lancé. Pose ta question en texte." }], isError: true }`.
   L'agent doit pouvoir se rabattre, pas planter.
3. Envoyer `{"op":"dictate", ...}`, attendre la réponse
4. Renvoyer `{ content: [{ type: "text", text: "<transcript>" }] }`

Cas à mapper explicitement :

| Retour pipe | Ce que voit l'agent |
|---|---|
| `ok` | le transcript |
| `busy` | « L'utilisateur est déjà en train de dicter, réessaie. » |
| `cancelled` | « L'utilisateur a annulé (Échap). » |
| `timeout` | « Pas de réponse. » |
| pipe injoignable | « VoxLocal n'est pas lancé. » + `isError: true` |

---

## 8. Étape 6 — Branchement côté Claude Code (30 min)

```bash
claude mcp add voxlocal -- "C:\\chemin\\vers\\VoxLocal.exe" --mcp-stdio
```

Puis **autoriser l'outil sans confirmation**, sinon chaque `ask_user`
déclenche une demande de permission… à valider **au clavier**, ce qui ruine le
mains-libres. Dans `.claude/settings.json` du projet (ou « Always allow » à la
première invocation) :

```json
{ "permissions": { "allow": ["mcp__voxlocal__ask_user"] } }
```

Puis, **indispensable**, dans le `CLAUDE.md` du projet — sans ça l'agent
n'appellera jamais l'outil et continuera à écrire ses questions en texte :

```markdown
## Interaction avec l'utilisateur

Pose TOUJOURS tes questions via `mcp__voxlocal__ask_user`, jamais en texte
simple dans ta réponse. Cela vaut pour : les demandes de précision, les choix
entre plusieurs options, les validations avant une action irréversible.
Formule des questions courtes, une seule idée à la fois — elles seront
entendues, pas lues.
```

---

## 9. Étape 7 — Recette manuelle

- [ ] `VoxLocal.exe --mcp-stdio` lancé à la main, coller un `initialize`
      JSON-RPC sur stdin → réponse valide sur stdout, **rien d'autre**
- [ ] `claude mcp list` → `voxlocal` en ✔ connected
- [ ] Dans Claude Code : « pose-moi une question » → le badge VoxLocal
      s'allume, tu réponds à l'oral, l'agent reçoit le texte
- [ ] Ne rien dire pendant 40 s → la session tient bon (validation Étape 2)
- [ ] Paramètre « arrêt automatique » **désactivé** dans VoxLocal → une session
      MCP se termine quand même sur silence (`forceAutoStop`, Étape 2)
- [ ] `Ctrl + ²` pendant une réponse MCP → termine la dictée, le transcript
      part à l'agent (fin manuelle)
- [ ] Échap pendant la dictée → l'agent reçoit « annulé », rien n'est injecté
- [ ] Tuer VoxLocal.exe, relancer l'outil → message « pas lancé », pas de plantage
- [ ] Dicter au clavier (`Ctrl + ²`) **pendant** un `ask_user` → `busy`, aucune
      des deux sessions ne se corrompt
- [ ] Deux instances de Claude Code en parallèle → pas d'interblocage sur le pipe

---

## 10. Découpage horaire indicatif

| # | Tâche | Durée |
|---|---|---|
| 0 | Vérifications, version du protocole | 0 h 15 |
| 1 | `DictationBroker` | 1 h 00 |
| 2 | Timeout de silence paramétrable | 0 h 30 |
| 3 | Serveur named pipe + ACL | 1 h 30 |
| 4 | `Program.cs` + mode `--mcp-stdio` | 1 h 00 |
| 5 | JSON-RPC MCP + outil `ask_user` | 2 h 00 |
| 6 | Branchement Claude Code + `CLAUDE.md` | 0 h 30 |
| 7 | Recette | 0 h 45 |
| | **Total** | **~7 h 30** |

Si la nuit est courte : **les étapes 0 à 5 suffisent** pour voir la boucle
tourner. Le reste est du confort.

---

## 11. Les six pièges, rassemblés

1. **stdout est sacré** — un seul `Console.WriteLine` parasite tue le protocole.
2. **`InitialSilenceTimeoutMs = 15 s`** coupe la session pendant que
   l'utilisateur réfléchit à la question. À porter à 45 s côté MCP.
3. **`AutoStopEnabled` désactivé** = session MCP qui ne se termine jamais
   d'elle-même (55 s d'attente pour l'agent). `forceAutoStop` obligatoire.
4. **HTTP est plafonné à 60 s** par Claude Code. stdio obligatoire.
5. **La description de l'outil est un prompt** — et sans directive dans
   `CLAUDE.md`, l'agent ignorera l'outil. Et sans allowlist de permission,
   chaque appel exige une validation **au clavier**.
6. **ACL du pipe** — sans restriction, n'importe quel process local peut
   déclencher ton micro.

---

## 12. Ce que ça débloque ensuite

- **Lot 15 — TTS local** (Piper/Kokoro ONNX) : la question est *entendue* et
  plus seulement lue. C'est là que la boucle devient réellement mains-libres.
  L'infra ONNX + NAudio est déjà là.
- **`ask_for_approval`** : même tuyau, réponse booléenne, avec relecture de
  confirmation avant que l'agent agisse.
- **Barge-in** : couper le TTS dès que le VAD détecte de la parole.
