// monitor-test.js — éprouve la LOGIQUE de harness-monitor.html sans navigateur.
//
// Le tableau de bord lit cinq formats produits par le moteur (TODO.md,
// turns.tsv, loop.log, BUGS.md, sorties de runners de tests). Chacun est un
// contrat implicite entre `loop.sh` et le front : quand le moteur change une
// phrase, le front devient muet SANS ERREUR — il affiche « — » et personne ne
// remarque rien. C'est exactement ce qui s'était produit pour le verdict .NET,
// dont le motif attendait « Passed: » avant « Failed: » alors que `dotnet test`
// imprime l'inverse : le KPI « build / tests » n'a jamais rien montré de juste.
//
// Aucune dépendance, aucun navigateur : on extrait la partie PURE du <script>
// (tout ce qui précède la section RENDU, qui elle touche au DOM) et on
// l'évalue.  Emploi :  node harness/monitor-test.js
//
// À rejouer après toute modification des messages de `say()` dans loop.sh.

const fs = require('fs');

// Tout ce qui précède la section RENDU est pur (aucun DOM, aucun appel réseau
// au chargement) : on l'évalue tel quel, sans le retoucher.


// Un checkout Windows (core.autocrlf=true) livre ce fichier en CRLF : node lit
// les \r que les outils du shell MASQUENT (mesuré : awk/cat -A n'en montraient
// aucun), et le marqueur '\n<script>\n' ne matchait plus — le banc du tableau
// de bord mourait en SyntaxError en avalant le haut du HTML. On normalise.
const html = fs.readFileSync(require('path').join(__dirname, 'harness-monitor.html'), 'utf8').replace(/\r\n/g, '\n');
// ⚠ le mot « <script> » apparaît AUSSI dans le commentaire d'en-tête : on vise
// la balise seule sur sa ligne, sinon on extrait le commentaire.
const OPEN = '\n<script>\n', CLOSE = '\n</script>\n';
const start = html.indexOf(OPEN) + OPEN.length;
const body  = html.slice(start, html.indexOf(CLOSE, start));
// ⚠ L'ancre vise la LIGNE de titre de la bannière, seule sur sa ligne — pas la
// simple sous-chaîne : un commentaire qui contenait le mot en tête de ligne a
// déplacé la coupe en amont, et la moitié des fonctions pures disparaissait
// (« parseTurns is not defined », loin de la vraie cause).
const pure  = body.slice(0, body.lastIndexOf('/* ====', body.indexOf('\n   RENDU\n')));
eval(pure + '\nglobalThis.T={parseTurns,parseTodo,parseBugs,parseLoopLog,loopSignals,sniffVerdict,readLive,totalSpent,ctxWindow,costTrack,costChartSvg,taskGrid,taskStats,gridLegend,auditsByTask,escHtml,currentActivityBase,providerInfo,parseRuntime,runtimeHealth,stderrNotice,parseProgress};');
const T = globalThis.T;
const E = T;
let ko = 0;
const chk = (nom, cond, got) => { if (cond) console.log('  ok  ' + nom); else { console.log('  KO  ' + nom + '  →  ' + JSON.stringify(got)); ko++; } };

const acts = '<a href="turn-2-0908-1200.jsonl"></a><a href="audit-2-0908-1200.jsonl"></a><a href="turn-3-0908-1200.jsonl"></a>';
for (const provider of ['claude', 'codex']){
  const audit = `audit-2-0908-1200-${provider}`;
  chk(`activité : audit suffixé ${provider}`, T.currentActivityBase(`turn-2-0908-1200.jsonl ${audit}.jsonl`) === audit, audit);
  chk(`activité : double audit suit le fournisseur actif ${provider}`, T.currentActivityBase('audit-2-0908-1200-claude.jsonl audit-2-0908-1200-codex.jsonl', provider) === audit, audit);
  chk(`activité : tour suivant après audit ${provider}`, T.currentActivityBase(`${audit}.jsonl turn-3-0908-1200.jsonl`) === 'turn-3-0908-1200', audit);
  const success = T.readLive([provider === 'codex' ? {type:'turn.completed'} : {type:'result', is_error:false}]).result;
  const failure = T.readLive([provider === 'codex' ? {type:'turn.failed'} : {type:'result', is_error:true}]).result;
  chk(`stderr ${provider} : fin réussie sans fausse panne`, E.stderrNotice('diagnostic CLI', success).kind === 'warn', null);
  chk(`stderr ${provider} : échec conservé`, E.stderrNotice('Permission denied: .git/index.lock', failure).kind === 'err', null);
}
const snapshot = '2026-09-09T05:27:12.191134Z WARN codex_core::shell_snapshot: Failed to create shell snapshot for powershell: Shell snapshot not supported yet for PowerShell';
chk('stderr : snapshot seul informatif', E.stderrNotice(snapshot, null).kind === 'info', null);
chk('stderr : erreur derrière le snapshot visible', E.stderrNotice(snapshot + '\nPermission denied: .git/index.lock', null).text === 'Permission denied: .git/index.lock', null);
chk('stderr : vide sans alerte', E.stderrNotice('', null) === null, null);
const dotted = T.parseTodo('## Lot A\n- [x] **[T16.1]** fini\n- [ ] **[T16.2]** suivant');
chk('TODO : sous-tâches identifiées et avancement conservé', dotted.lots[0].tasks[0].id === 'T16.1' && dotted.lots[0].tasks[0].done && dotted.lots[0].tasks[1].id === 'T16.2', dotted);
chk('journal : sous-tâche identifiée', E.parseProgress('- [T16.1] tests : verts').has('T16.1'), null);
const commandStart = {type:'item.started', item:{id:'cmd1', type:'command_execution', command:'run-tests', status:'in_progress'}};
const commandEnd = {type:'item.completed', item:{...commandStart.item, status:'completed', exit_code:1}};
const liveStart = T.readLive([commandStart]);
const liveEnd = T.readLive([commandStart, {...commandStart, type:'item.updated'}, commandEnd]);
chk('Codex : outil visible avant sa fin', liveStart.rows.some(r => r.kind === 'tool') && !liveStart.result, liveStart);
chk('Codex : outil compté une seule fois', liveEnd.tools[0].c === 1 && liveEnd.rows.filter(r => r.kind === 'tool').length === 1, liveEnd);
chk('Codex : échec sans texte reconnu et rattaché', liveEnd.rows.some(r => r.kind === 'res' && r.ko && r.id === 'cmd1'), liveEnd);
const claudeTool = T.readLive([{type:'assistant', message:{content:[{type:'tool_use', id:'c1', name:'Bash', input:{command:'run-tests'}}]}}, {type:'user', message:{content:[{type:'tool_result', tool_use_id:'c1', is_error:true, content:''}]}}]);
chk('Claude : outil et résultat restent rattachés', claudeTool.rows.some(r => r.kind === 'tool' && r.id === 'c1') && claudeTool.rows.some(r => r.kind === 'res' && r.id === 'c1' && r.ko), claudeTool);
chk('activité : le tour suivant prend la priorité sur la review précédente',
    T.currentActivityBase(acts) === 'turn-3-0908-1200', T.currentActivityBase(acts));
chk('activité : la review prend la priorité sur son tour',
    T.currentActivityBase('<a>turn-2-0908-1200.jsonl audit-2-0908-1200.jsonl</a>') === 'audit-2-0908-1200', null);
chk('fournisseur : champ explicite Codex', T.providerInfo('openai','').id === 'openai', T.providerInfo('openai',''));
chk('fournisseur : ancien flux Claude déduit du modèle', T.providerInfo('', 'claude-opus-4-8').id === 'claude', T.providerInfo('', 'claude-opus-4-8'));
const RT = T.parseRuntime('state=running\nrole=execution\nprovider=codex\nreason=tour 2\n');
chk('runtime : format clé=valeur', RT.state === 'running' && RT.provider === 'codex' && RT.reason === 'tour 2', RT);
chk('runtime : heartbeat frais = actif', T.runtimeHealth(RT, '995', true, 1000, 20).active === true, T.runtimeHealth(RT, '995', true, 1000, 20));
chk('runtime : verrou orphelin = interrompu', T.runtimeHealth(RT, '900', true, 1000, 20).interrupted === true, T.runtimeHealth(RT, '900', true, 1000, 20));
chk('runtime : état terminal gagne sur le verrou', T.runtimeHealth({state:'failed'}, '999', true, 1000, 20).active === false, null);
chk('runtime : ancien moteur garde le repli verrou', T.runtimeHealth({}, '', true, 1000, 20).active === true, null);
chk('header : badge et logos présents', /id="provider-pill"/.test(html)
    && /assets\/claude\.svg/.test(html) && /assets\/chatgpt\.svg/.test(html), null);

const todo = T.parseTodo(`# TODO — essai
## Lot A — premier
- [x] A1 — tâche finie
- [ ] A2b — tâche en cours
## Étape suivante
- [ ] **[T1]** tâche du gabarit générique
- [ ] [T2] sans gras
- [ ] sans identifiant du tout
`);
const all = todo.lots.flatMap(l => l.tasks);
chk('TODO : 5 tâches', all.length === 5, all.length);
chk('TODO : id « A1 »',  all[0].id === 'A1' && all[0].text === 'tâche finie', all[0]);
chk('TODO : id « A2b »', all[1].id === 'A2b', all[1]);
chk('TODO : id « **[T1]** »', all[2].id === 'T1' && all[2].text === 'tâche du gabarit générique', all[2]);
chk('TODO : id « [T2] »', all[3].id === 'T2', all[3]);
chk('TODO : sans id', all[4].id === '' && all[4].text === 'sans identifiant du tout', all[4]);

/* --- grille des tâches ----------------------------------------------------
   Une case par ticket, groupée par lot. L'ambre sur la PREMIÈRE non cochée, le
   gris sur tout ce qui suit : la lecture « ce qu'il reste à faire » d'un coup
   d'œil. Ici la grille est appelée SANS examen ni attribution des tours —
   c'est exactement ce que rend un moteur ancien : elle doit rester entière,
   juste moins bavarde. */
const grille = T.taskGrid(todo.lots);
chk('grille : une case par ticket', (grille.match(/<i class="cell/g) || []).length === 5, grille);
chk('grille : un bloc par lot', (grille.match(/<div class="gl">/g) || []).length === 2, grille);
chk('grille : la 1re cochée est verte', /<i class="cell g1"/.test(grille), grille.slice(0, 200));
chk('grille : la 1re NON cochée est « now »', (grille.match(/class="cell now"/g) || []).length === 1, grille);
chk('grille : les suivantes sont « todo » (gris)', (grille.match(/class="cell todo"/g) || []).length === 3, grille);
chk('grille : compte du lot dans son en-tête', /<span class="n">1\/2<\/span>/.test(grille), grille);
// Un lot entièrement coché se signale : c'est ce qui permet de voir quels lots
// sont derrière soi sans recompter les cases une à une.
const grilleFull = T.taskGrid([{name:'Fini', tasks:[{done:true, id:'A1', text:'x'}]}]);
chk('grille : lot entièrement coché marqué', /class="n full">1\/1</.test(grilleFull), grilleFull);
chk('grille : libellé, lot et état portés par la case',
    /data-lot="Lot A — premier"/.test(grille) && /data-id="A1"/.test(grille)
    && /data-st="faite"/.test(grille) && /data-t="tâche finie"/.test(grille), grille);
// LE point de la rétro-compatibilité : sans source, la carte de survol ne
// s'emplit pas de tirets — elle n'a simplement rien à dire de plus.
chk('grille : sans examen ni tours, aucune ligne de détail', !/data-meta="[^"]/.test(grille), grille);
chk('grille : aucun ticket → chaîne vide (le rendu pose son repli)', T.taskGrid([]) === '', T.taskGrid([]));

/* --- l'EXAMEN, par tâche --------------------------------------------------
   `loop.sh` écrit une annotation AUDIT par examen, chronologique et en TOURS ;
   ce qu'on veut lire est par TÂCHE : combien d'examens elle a coûtés, et
   combien de retouches à chacun. C'est un contrat de format de plus entre le
   moteur et le front — donc un contrat à éprouver. */
const audNotes = T.parseTurns([
  '2026-08-02 10:00:00\tT1\tAUDIT\ttask=B08 examen=1/3 retouches=4 verdict=retouches',
  '2026-08-02 10:20:00\tT2\tAUDIT\ttask=B08 examen=2/3 retouches=2 verdict=retouches',
  '2026-08-02 10:40:00\tT3\tAUDIT\ttask=B08 examen=3/3 retouches=0 verdict=clean',
  '2026-08-02 11:00:00\tT4\tAUDIT\ttask=B09 examen=1/3 retouches=0 verdict=clean',
].join('\n'));
chk('examen : les annotations AUDIT sont des notes', audNotes.length === 4 && audNotes.every(n => n.tag === 'AUDIT'), audNotes[0]);
const AUD = T.auditsByTask(audNotes);
chk('examen : B08 a coûté 3 tours', AUD.B08 && AUD.B08.rounds === 3, AUD.B08);
chk('examen : historique des retouches 4→2→0', AUD.B08 && AUD.B08.hist.join('→') === '4→2→0', AUD.B08);
chk('examen : verdict final retenu', AUD.B08 && AUD.B08.verdict === 'clean', AUD.B08);
chk('examen : B09 passée du premier coup', AUD.B09 && AUD.B09.rounds === 1 && AUD.B09.hist[0] === 0, AUD.B09);
// Une tâche RÉEXAMINÉE dans une session ultérieure repart à 1 côté moteur :
// additionner les deux séries donnerait un historique qui n'a jamais existé.
const AUD2 = T.auditsByTask(T.parseTurns([
  '2026-08-02 10:00:00\tT1\tAUDIT\ttask=B08 examen=1/3 retouches=4 verdict=retouches',
  '2026-08-03 09:00:00\tT1\tAUDIT\ttask=B08 examen=1/3 retouches=1 verdict=retouches',
].join('\n')));
chk('examen : une reprise de session écrase, elle ne cumule pas',
    AUD2.B08.rounds === 1 && AUD2.B08.hist.join('→') === '1', AUD2.B08);
// …et la grille le porte dans l'INTENSITÉ du vert : un ticket repris n'est pas
// un ticket passé du premier coup, alors que la case cochée est la même.
const grilleEx = T.taskGrid([{name:'Lot', tasks:[{done:true, id:'B08', text:'reprise'}]}], AUD);
chk('grille : l\'examen dans le détail', /examen : 3 tour\(s\), retouches 4→2→0/.test(grilleEx), grilleEx);
chk('grille : trois examens → vert soutenu', /class="cell g3"/.test(grilleEx), grilleEx);
const grillePremier = T.taskGrid([{name:'Lot', tasks:[{done:true, id:'B09', text:'nette'}]}], AUD);
chk('grille : passé du premier coup → vert pâle', /class="cell g1"/.test(grillePremier), grillePremier);
// L'intensité PLAFONNE à quatre : une cinquième nuance ne se distinguerait plus
// de la quatrième, et deux verts que l'œil confond valent moins qu'un plafond.
const AUD5 = T.auditsByTask(T.parseTurns(
  '2026-08-02 10:00:00\tT1\tAUDIT\ttask=Z1 examen=5/6 retouches=1 verdict=retouches'));
chk('grille : l\'intensité plafonne au 4e examen',
    /class="cell g4"/.test(T.taskGrid([{name:'L', tasks:[{done:true, id:'Z1', text:'x'}]}], AUD5)), AUD5);
// Les libellés viennent de TODO.md, écrit à la main : un guillemet ou un chevron
// y est banal et casserait les attributs — ou pire, injecterait du balisage.
const grillePiege = T.taskGrid([{name:'Lot "X" <b>', tasks:[{done:false, id:'Z1', text:'a < b & "c"'}]}]);
chk('grille : attributs échappés', !/<b>/.test(grillePiege) && /&quot;/.test(grillePiege) && /&lt;/.test(grillePiege), grillePiege);

/* --- ce que turns.tsv sait d'une tâche ------------------------------------
   `task=` est écrit dans la ligne de TOUR depuis la v1.4.0 ; les notes, elles,
   ne portent qu'un numéro de tour. Rattacher une note SANS-TEST à sa tâche
   passe donc par une table tour → tâche : c'est ce contrat-là qu'on éprouve. */
const rows = T.parseTurns([
  '2026-08-02 10:00:00\tT1\tessai1\t610s\trc=0\ttask=A1 cost_usd=1.50 subtype=success',
  '2026-08-02 10:20:00\tT2\tessai1\t720s\trc=9\ttask=A2 cost_usd=2.00 is_error=True subtype=error',
  '2026-08-02 10:40:00\tT3\tessai1\t500s\trc=0\ttask=A2 cost_usd=1.00 subtype=success',
  '2026-08-02 10:41:00\tT1\tSANS-TEST\tdeadbee code livré sans test neuf',
].join('\n'));
const ST = T.taskStats(rows);
chk('tâche : les tours sont attribués', ST.A1 && ST.A1.turns.join(',') === '1', ST.A1);
chk('tâche : le coût s\'additionne sur les tours', ST.A2 && Math.abs(ST.A2.cost - 3) < 1e-9, ST.A2);
chk('tâche : un tour en échec est compté', ST.A2 && ST.A2.fails === 1, ST.A2);
// Le DERNIER tour fait foi : A2 a échoué PUIS abouti, elle n'est pas bloquée.
// Sans cette règle, le tableau crierait au rouge pour de l'histoire ancienne.
chk('tâche : échec puis succès → plus bloquée', ST.A2 && ST.A2.lastRc === 0, ST.A2);
chk('tâche : SANS-TEST rattaché par son numéro de tour', ST.A1 && ST.A1.sansTest === 1, ST.A1);
chk('tâche : sans `task=`, aucune attribution (moteur < 1.4.0)',
    Object.keys(T.taskStats(T.parseTurns(
      '2026-08-02 10:00:00\tT1\tessai1\t610s\trc=0\tcost_usd=1.50 subtype=success'))).length === 0, 'vide');

// Le fond ROUGE ne peut désigner que la tâche EN COURS : une tâche en échec est
// forcément celle que la boucle reprend. Le rouge remplace l'ambre, il ne s'y
// ajoute pas — deux signaux sur un même objet ne se lisent plus.
const STko = T.taskStats(T.parseTurns(
  '2026-08-02 10:00:00\tT5\tessai1\t100s\trc=9\ttask=C5 cost_usd=1 is_error=True subtype=error'));
const grilleKo = T.taskGrid([{name:'L', tasks:[{done:false, id:'C5', text:'bloquée'}]}], null, STko);
chk('grille : en cours + dernier tour en échec → rouge', /class="cell ko"/.test(grilleKo), grilleKo);
chk('grille : le code de sortie est dit dans le détail', /rc=9/.test(grilleKo), grilleKo);
// Un seul liseré à la fois : la relecture humaine passe devant l'histoire des
// échecs, parce que c'est elle qui demande une action.
chk('grille : commit sans test neuf → liseré ambre',
    /class="cell g1 st"/.test(T.taskGrid([{name:'L', tasks:[{done:true, id:'A1', text:'x'}]}], null, ST)), ST.A1);
chk('grille : faite malgré un échec → fond vert, liseré rouge',
    /class="cell g1 fx"/.test(T.taskGrid([{name:'L', tasks:[{done:true, id:'A2', text:'x'}]}], null, ST)), ST.A2);

/* --- la légende ne promet que ce que la campagne peut produire ------------
   Annoncer quatre nuances d'examen à quelqu'un dont le moteur n'écrit pas
   l'examen, c'est lui décrire une grille qu'il ne verra jamais. */
chk('légende : sans examen, une seule nuance de vert', !/opacity:\.34/.test(T.gridLegend({})), T.gridLegend({}));
chk('légende : avec examen, les quatre nuances', /opacity:\.34/.test(T.gridLegend({audit:true})), T.gridLegend({audit:true}));
chk('légende : un état jamais produit n\'est pas annoncé', !/tour en échec/.test(T.gridLegend({})), T.gridLegend({}));
chk('légende : un état produit est annoncé', /tour en échec/.test(T.gridLegend({ko:true})), T.gridLegend({ko:true}));
// Un TODO autoportant porte des lignes de 400 caractères : la carte tronque.
const grilleLong = T.taskGrid([{name:'L', tasks:[{done:false, id:'A1', text:'x'.repeat(400)}]}]);
chk('grille : libellé tronqué', /…/.test(grilleLong) && grilleLong.length < 700, grilleLong.length);

/* Contrat réparti CSS ↔ JS ↔ légende : les trois doivent exister ensemble,
   sinon la grille sort invisible ou muette sans qu'aucun test ne rougisse. */
chk('grille : règle CSS du gris « à faire »', /\.cell\{[^}]*background:var\(--faint\)/.test(html), null);
chk('grille : règle CSS de la case en cours', /\.cell\.now\{background:var\(--warn\)/.test(html), null);
chk('grille : règle CSS de la case en échec', /\.cell\.ko\{background:var\(--err\)/.test(html), null);
chk('grille : les quatre nuances d\'examen existent en CSS',
    /\.cell\.g1\{/.test(html) && /\.cell\.g2\{/.test(html)
    && /\.cell\.g3\{/.test(html) && /\.cell\.g4\{/.test(html), null);
// LE contrat de la pulsation : elle est portée par `body.running`, que le
// rendu ne pose QUE si le verrou est tenu. Sans ce sélecteur, une case
// respirerait sur une campagne arrêtée depuis une heure — un tableau de bord
// de supervision qui anime le vide ment sur l'essentiel.
chk('grille : la pulsation est conditionnée au verrou',
    /body\.running \.cell\.now,body\.running \.cell\.ko\{animation:breathe/.test(html), null);
chk('grille : conteneurs déclarés dans le HTML',
    /id="task-grid"/.test(html) && /id="glegend"/.test(html) && /id="gtip"/.test(html), null);
// Le ruban de coût a quitté l'en-tête pour l'onglet « budget » : s'il revenait
// sans son rendu, il laisserait une bande vide en permanence sous les KPI.
chk('en-tête : plus de ruban de coût permanent', !/id="rib-cost"/.test(html), null);
// Un KPI sans source DISPARAÎT au lieu d'afficher « — » : chacun a donc besoin
// d'un conteneur nommé, sinon le masquage ne peut pas l'atteindre.
chk('KPI : les dix ont un conteneur nommé',
    ['turn','spent','live','ctx','todo','med','fail','verdict','guards','retry']
      .every(k => html.includes('id="w-' + k + '"')), null);
// La légende n'est plus une phrase figée dans le HTML : elle se construit
// selon ce que la campagne produit. Le gris, lui, existe sur TOUS les moteurs.
chk('légende : le gris est annoncé quelle que soit la version', /à faire/.test(T.gridLegend({})), T.gridLegend({}));
// Archiver ne doit pas faire reculer l'avancement : le monitor lit l'archive.
chk('archive : fichier configuré', /todoArchiveFile:\s*'TODO-archive\.md'/.test(body), null);
chk('archive : relue avec backoff si absente', /conditionalGet\(CONFIG\.todoArchiveFile, true\)/.test(body), null);
chk('archive : comptée dans les totaux', /const allLots\s*=\s*\[\.\.\.arch\.lots,\s*\.\.\.todo\.lots\]/.test(body), null);

const log = [
'═══ session 0730-1800 · projet · 2026-07-30 18:00:00 ═══',
"2026-07-30 18:00:01\t⚠⚠ DISALLOWED vide : l'agent tourne SANS aucun refus d'outil (réseau et MCP compris)",
'2026-07-30 18:00:02\t⚠ COLLECT_CMD vide — garde-fou « des tests ont disparu » DÉSACTIVÉ',
'2026-07-30 18:00:03\t✔ préflight ok',
'2026-07-30 18:04:00\t───────────── TOUR 3 / 8 · 18:04:00 ─────────────',
"2026-07-30 18:05:00\t✔ suite verte (vérifiée par la boucle, pas par l'agent)",
'2026-07-30 18:05:01\tℹ état : 3/42 tâche(s) cochée(s), 277 test(s), 3 commit(s) cette session, 7.21 $ dépensés',
"2026-07-30 18:20:00\t⚠ plafond d'outils atteint — reprise de la session abc (1/2), contexte conservé",
"2026-07-30 18:30:00\t⚠ erreur transitoire de l'API — ce tour NE compte pas ; nouvelle tentative dans 30s",
'2026-07-30 18:40:00\t✔ sauvetage commité : 0a35324 harness : sauvetage du travail',
'2026-07-30 18:50:00\t❌ suite ROUGE après ce tour (1/2) — le tour suivant devra la réparer',
].join('\n');
const LL = T.parseLoopLog(log), SIG = T.loopSignals(LL.rows);
chk('loop.log : session lue', /0730-1800/.test(LL.session), LL.session);
// Le KPI « tour » affiche T3 / 8 : sans le plafond demandé, « T3 » ne dit pas
// s'il reste un tour ou trente. Le second nombre de l'en-tête de tour le porte.
chk('loop.log : plafond de tours lu', LL.cap === 8, LL.cap);
chk('SIG : 2 garde-fous inactifs', SIG.guards.length === 2, SIG.guards.map(g=>g.k));
chk('SIG : DISALLOWED = erreur',  SIG.guards[0] && SIG.guards[0].k === 'err', SIG.guards[0]);
chk('SIG : suite ROUGE en dernier', SIG.suite === false, SIG.suite);
chk('SIG : 277 tests lus',        SIG.tests === 277, SIG.tests);
chk('SIG : 7.21 $ lus',           SIG.spent === 7.21, SIG.spent);
chk('SIG : 1 sauvetage',          SIG.rescues === 1, SIG.rescues);
// L'examen : ce que la BOUCLE a décidé, pas ce que l'examinateur a dit. Un
// abandon au plafond laisse du travail douteux commité — c'est un bandeau.
const SIGA = T.loopSignals(T.parseLoopLog([
  '═══ session x ═══',
  '2026-08-03 10:00:01\t⚠ EXAMEN de B08 : 4 retouche(s) — examen 1/3, retouches 4 ; le tour suivant les corrige (aucune nouvelle tâche)',
  '2026-08-03 10:20:01\t✔ EXAMEN de B08 : CLEAN — 2 examen(s), retouches 4→0',
  '2026-08-03 10:40:01\t⚠ EXAMEN de B09 ABANDONNÉ après 3 examens — retouches 2→2→2 ; le reste part dans BUGS.md, la campagne avance',
  '2026-08-03 11:00:01\t⚠ examen indisponible pour ce tour — non bloquant, la campagne continue',
].join('\n')).rows);
chk('SIG : 2 examens comptés', SIGA.audits === 2, SIGA.audits);
chk('SIG : 1 examen a demandé une correction', SIGA.auditFixes === 1, SIGA.auditFixes);
chk('SIG : 1 abandon au plafond', SIGA.auditGiveUp === 1, SIGA.auditGiveUp);
chk('SIG : 1 examen indisponible', SIGA.auditDown === 1, SIGA.auditDown);
const SIGO = T.loopSignals(T.parseLoopLog([
  '═══ session x ═══',
  '2026-08-03 10:00:00\t⚠ examen DÉSACTIVÉ (AUDIT=0) — un tour vert mais CREUX ne sera repéré par personne',
].join('\n')).rows);
chk('SIG : examen coupé signalé', SIGO.auditOff === true, SIGO.auditOff);
const SIGF = T.loopSignals(T.parseLoopLog([
  '═══ session x ═══',
  '2026-08-03 10:00:01\t⚠ FLAKE : suite rouge au run 1, verte au run 2 (tour 3)',
].join('\n')).rows);
chk('SIG : 1 flake', SIGF.flakes === 1, SIGF.flakes);
chk('SIG : 1 reprise, 1 rejeu',   SIG.resumes === 1 && SIG.retries === 1, [SIG.resumes, SIG.retries]);
chk("SIG : motif d'arrêt",        /suite ROUGE/.test(SIG.stop || ''), SIG.stop);

const v = [
  ['.NET',   'Passed!  - Failed: 0, Passed: 277, Skipped: 0', true,  '277'],
  ['.NET ko','Failed! - Failed: 3, Passed: 274',              false, '3'],
  ['jest',   'Tests:       2 failed, 45 passed, 47 total',    false, '45'],
  ['jest ok','Tests:       47 passed, 47 total',              true,  '47'],
  ['pytest', '45 passed, 2 failed in 3.21s',                  false, '45'],
  ['pytest2','120 passed in 8.4s',                            true,  '120'],
  ['cargo',  'test result: ok. 31 passed; 0 failed;',         true,  '31'],
  ['maven',  'Tests run: 48, Failures: 0, Errors: 0',         true,  '48'],
];
for (const [nom, txt, wantOk, wantN] of v){
  const r = T.sniffVerdict(txt);
  chk('verdict ' + nom, r && r.ok === wantOk && r.label.includes(wantN), r);
}
chk('verdict go FAIL', (T.sniffVerdict('--- FAIL: TestTruc (0.00s)')||{}).ok === false, T.sniffVerdict('--- FAIL: TestTruc'));

// Le CLI émet un `rate_limit_event` à chaque tour pour rapporter l'état de la
// fenêtre de quota — `status: allowed` = rien n'est bridé. Le compter quand
// même faisait crier un bandeau « limite de débit atteinte » et comptait une
// étape « en échec » à TOUS les tours, pour une simple information (mesuré le
// 31/07 : premier tour d'une campagne saine, 1 échec affiché, aucun réel).
const rlOk = T.readLive([{type:'rate_limit_event', rate_limit_info:{status:'allowed'}}]);
chk('flux : quota « allowed » ignoré', rlOk.rateLimit === 0 && rlOk.rows.length === 0, [rlOk.rateLimit, rlOk.rows.length]);
const rlKo = T.readLive([{type:'rate_limit_event', rate_limit_info:{status:'rejected'}}]);
chk('flux : quota refusé compté',      rlKo.rateLimit === 1 && rlKo.rows.length === 1, [rlKo.rateLimit, rlKo.rows.length]);
const codexLive = T.readLive([
  {type:'thread.started', thread_id:'11111111-2222-3333-4444-555555555555'},
  {type:'item.completed', item:{type:'command_execution', command:'npm test', status:'completed', aggregated_output:'12 passed in 1s'}},
  {type:'item.completed', item:{type:'agent_message', text:'Tâche terminée'}},
  {type:'turn.completed', usage:{input_tokens:900, cached_input_tokens:500, output_tokens:100}},
]);
chk('flux Codex : fournisseur et fin reconnus', codexLive.provider === 'openai' && codexLive.result && codexLive.result.total_tokens === 1000, codexLive);
chk('flux Codex : commande et verdict reconnus', codexLive.tools.some(t => t.n === 'command') && codexLive.verdict && codexLive.verdict.ok, codexLive);

// Occupation du contexte : c'est la DERNIÈRE valeur vue qui compte, jamais la
// somme des messages (le `usage` du `result` est un cumul sur tout le tour —
// mesuré : 4,8 M de jetons lus en cache sur un tour à 175 k de contexte réel).
const ctx = T.readLive([
  {type:'system', subtype:'init', model:'un-modele[1m]', session_id:'abc'},
  {type:'assistant', message:{content:[], usage:{input_tokens:5, cache_creation_input_tokens:100, cache_read_input_tokens:1000}}},
  {type:'assistant', message:{content:[], usage:{input_tokens:2, cache_creation_input_tokens:300, cache_read_input_tokens:9000}}},
]);
chk('contexte : dernier message, pas la somme', ctx.ctxTokens === 9302, ctx.ctxTokens);
chk('contexte : modèle retenu du reçu init',    ctx.model === 'un-modele[1m]', ctx.model);
chk('contexte : fenêtre 1 M sur « [1m] »',      T.ctxWindow('un-modele[1m]') === 1000000, T.ctxWindow('un-modele[1m]'));
// Sans le suffixe, la fenêtre n'est PAS déductible du flux : supposer 200 k
// donnait 117 % sur des tours réels (235 069 jetons mesurés le 30/07).
chk('contexte : sans suffixe ⇒ aucun ratio',    T.ctxWindow('un-modele') === 0, T.ctxWindow('un-modele'));
chk('contexte : modèle absent ⇒ aucun ratio',   T.ctxWindow('') === 0, T.ctxWindow(''));

const bugs = T.parseBugs('# Bugs\n## Reste\n- [ ] recette manuelle\n- [ ] **Relire le commit de sauvetage `0a35324`** : commité par la boucle\n## Défauts\n- **fuite mémoire** (App.cs:42) — vu hors tâche\n');
chk('BUGS : 2 à faire, 1 défaut', bugs.todo.length === 2 && bugs.found.length === 1, bugs);
chk('BUGS : dette de sauvetage détectable', bugs.todo.some(t => /sauvetage/i.test(t)), bugs.todo);

const tr = T.parseTurns('2026-07-30 15:14:00\tT28\tessai1\t1198s\trc=0\tsubtype=success is_error=False num_turns=109 cost_usd=10.04 session=x\n2026-07-30 15:14:23\tT28\tSANS-TEST\tf570dad harness : quelque chose');
chk('turns : 1 tour + 1 note', tr.filter(x=>x.kind==='turn').length===1 && tr.filter(x=>x.kind==='note').length===1, tr.map(x=>x.kind));
chk('turns : coût 10.04', tr[0].cost === 10.04, tr[0].cost);
chk('turns : note SANS-TEST + sha', tr[1].tag==='SANS-TEST' && tr[1].sha==='f570dad', tr[1]);
const trt = T.parseTurns('2026-08-03 10:00:00	T3	essai1	200s	rc=0	subtype=success is_error=False num_turns=9 cost_usd=1.10 session=y task=B08');
chk('turns : task= exposé', trt[0].task === 'B08', trt[0].task);
chk('turns : task= absent ⇒ vide', tr[0].task === '', tr[0].task);
const trCodex = T.parseTurns('2026-09-08 10:00:00\tT1\tessai1\t20s\trc=0\tsubtype=success cost_usd=? session=z provider=openai input_tokens=900 cached_tokens=500 output_tokens=100 total_tokens=1000');
chk('turns : jetons Codex exposés sans faux coût', trCodex[0].totalTokens === 1000 && trCodex[0].cost === 0 && trCodex[0].provider === 'openai', trCodex[0]);

// Coût cumulé : le tour EN COURS ne compte que tant que la boucle n'a pas
// écrit sa ligne. Sans dédup par session, le dernier tour comptait deux fois
// (mesuré le 31/07 : 12,32 $ affichés pour une session à 7,47 $).
const trs = tr.filter(x => x.kind === 'turn');
chk('coût : session déjà écrite, pas de doublon',
    T.totalSpent(trs, {session_id:'x', total_cost_usd:10.04}) === 10.04,
    T.totalSpent(trs, {session_id:'x', total_cost_usd:10.04}));
chk('coût : tour en cours pas encore écrit, ajouté',
    T.totalSpent(trs, {session_id:'autre', total_cost_usd:2.5}) === 12.54,
    T.totalSpent(trs, {session_id:'autre', total_cost_usd:2.5}));
chk('coût : aucun tour en cours', T.totalSpent(trs, null) === 10.04, T.totalSpent(trs, null));

// ── Budget : dépensé, projeté, plafond ─────────────────────────────────────
// La question à laquelle le graphe doit répondre : au rythme actuel, est-ce
// qu'on passe sous le plafond ? Trois tours à 2 $ sur 10 prévus ⇒ 20 $ projetés.
const tk = T.costTrack([{cost:2},{cost:2},{cost:2}], 10, 15);
chk('budget : cumulé réel',      tk.spent === 6 && tk.real.length === 3, [tk.spent, tk.real.length]);
chk('budget : moyenne par tour', tk.avg === 2, tk.avg);
chk('budget : projection à 10 tours', tk.forecast === 20, tk.forecast);
chk('budget : dépassement vu',   tk.over === true, tk.over);
chk('budget : sous le plafond',  T.costTrack([{cost:1}], 10, 50).over === false, null);
// Plafond inconnu : aucune ligne de limite plutôt qu'une ligne inventée.
chk('budget : sans plafond, aucun dépassement', T.costTrack([{cost:9}], 3, 0).over === false, null);
chk('budget : svg trace la limite quand elle est connue',
    /plafond 15 \$/.test(T.costChartSvg(tk)), null);
chk('budget : svg le dit quand elle ne l’est pas',
    /plafond non annoncé/.test(T.costChartSvg(T.costTrack([{cost:1}], 3, 0))), null);
chk('budget : svg sans aucun tour ne casse pas',
    /<svg/.test(T.costChartSvg(T.costTrack([], 0, 0))), null);

// ── Bordure animée de la tâche en cours ────────────────────────────────────
// Contrat réparti sur TROIS endroits : la classe posée par le rendu, la règle
// CSS qui l'anime, et le drapeau `body.running` qui la conditionne. Renommer
// l'un des trois éteint l'animation SANS erreur — le mode de panne muet que ce
// banc existe pour attraper.
chk("carte en cours : classe .now posée par le rendu", /'\s?now'|\s now'/.test(body), null);
chk("carte en cours : règle CSS animée sous body.running", /body\.running\s+\.task\.now::before/.test(html), null);
chk("carte en cours : drapeau running posé sur <body>", /classList\.toggle\('running'/.test(body), null);
chk("carte en cours : animation déclarée", /@keyframes\s+spin-border/.test(html), null);

// ── Cohérence DOM ──────────────────────────────────────────────────────────
// `$('k-guards')` sur un identifiant absent rend `null`, et `null.textContent`
// lève : le rendu s'arrête AU MILIEU, laissant la moitié du tableau de bord sur
// les valeurs du tour précédent. Rien dans la page ne le dit. On vérifie donc
// que chaque identifiant lu par le rendu existe bien dans le HTML.
const ids = [...body.matchAll(/\$\('([a-z0-9-]+)'\)/g)].map(m => m[1]);
const declared = new Set([...html.matchAll(/\bid="([a-z0-9-]+)"/g)].map(m => m[1]));
const orphans = [...new Set(ids)].filter(i => !declared.has(i));
chk(`DOM : ${new Set(ids).size} identifiants lus par le rendu existent tous`, orphans.length === 0, orphans);

// Exécuter le rendu avec un DOM minimal vérifie aussi que les compteurs et
// les lots changent ensemble, sans exception qui fige la moitié de la page.
const vm = require('vm');
const nodes = new Map();
const context = vm.createContext({TextDecoder, TextEncoder, document:{
  body:{classList:{toggle(){}}},
  getElementById(id){
    if (!nodes.has(id)) nodes.set(id, {style:{}, scrollHeight:0, scrollTop:0, clientHeight:0});
    return nodes.get(id);
  }
}});
vm.runInContext(body.slice(0, body.indexOf('/* Onglets.')) + '\nglobalThis.view={S,render,scopedTurns,conditionalGet,pollLive};', context);
for (const provider of ['claude', 'codex']){
  const {S, render} = context.view;
  S.ok = true;
  S.todo = '## Lot A\n- [ ] **[T16.1]** tâche';
  S.locked = true;
  S.err = provider === 'codex' ? snapshot : '';
  S.live = provider === 'codex' ? [commandStart] : [{type:'assistant', message:{content:[{type:'tool_use', id:'c1', name:'Bash', input:{command:'run-tests'}}]}}];
  render();
  chk(`rendu ${provider} : tâche ouverte et étape visible`, nodes.get('k-todo').textContent === '0/1' && nodes.get('flow-note').textContent.startsWith('1 étapes'), nodes.get('k-todo'));
  S.todo = S.todo.replace('[ ]', '[x]');
  S.progress = '- [T16.1] tests : verts';
  S.live.push(provider === 'codex' ? {type:'turn.completed'} : {type:'result', is_error:false});
  render();
  chk(`rendu ${provider} : compteur et lot actualisés`, nodes.get('k-todo').textContent === '1/1' && nodes.get('board').innerHTML.includes('✓1'), nodes.get('board'));
  chk(`rendu ${provider} : aucune fausse panne stderr`, !nodes.get('banners').innerHTML.includes('banner err'), nodes.get('banners'));
}

{
  const {S, render} = context.view;
  S.scope = 'session';
  S.runtimeRaw = 'state=running\nrole=execution\nprovider=claude\ntokens=1500\ntokens_unmeasured=2\n';
  render();
  chk('KPI jetons : cumul incomplet affiché (+N?)', /\+2\?/.test(nodes.get('k-tokens').textContent) && nodes.get('w-tokens').hidden === false, nodes.get('k-tokens').textContent);
  S.runtimeRaw = 'state=running\nrole=execution\nprovider=claude\ntokens=1500\ntokens_unmeasured=0\n';
  render();
  chk('KPI jetons : rien d\'ajouté sans appel non mesuré', !/\?/.test(nodes.get('k-tokens').textContent), nodes.get('k-tokens').textContent);
}

async function networkChecks(){
  const {S, conditionalGet, pollLive, scopedTurns} = context.view;
  const log = '═══ session 0908-1200 · campagne · 2026-09-08 12:00:00 ═══\n═══ session 0909-1200 · campagne · 2026-09-09 12:00:00 ═══\n';
  const records = '2026-09-08 12:01:00\tT1\tessai1\t1s\trc=1\tcost_usd=10\n2026-09-09 12:01:00\tT1\tessai1\t1s\trc=0\tcost_usd=1\n';
  chk('session : ancienne erreur exclue par défaut', scopedTurns(records, log, 'session').length === 1 && scopedTurns(records, log, 'session')[0].rc === 0, null);
  chk('session : historique complet disponible', scopedTurns(records, log, 'campaign').length === 2, null);
  chk('stderr : code de sortie prime sur succès JSON', T.stderrNotice(snapshot, {is_error:false}, 1).kind === 'err', null);
  chk('activité : retry courant reconnu', T.currentActivityBase('turn-1-0909-1200.jsonl turn-1-0909-1200-r2.jsonl') === 'turn-1-0909-1200-r2', null);
  const response = (status, text, headers={}) => ({status, ok:status >= 200 && status < 300,
    headers:{get:k => headers[k] || null}, text:async()=>text,
    arrayBuffer:async()=>new TextEncoder().encode(text).buffer});
  let requests = 0;
  context.fetch = async () => { requests++; return response(404, ''); };
  await conditionalGet('optional-test', true);
  await conditionalGet('optional-test', true);
  chk('HTTP : absence mémorisée, pas de 404 à chaque tick', requests === 1, requests);
  S.missing['optional-test'].until = 0;
  context.fetch = async () => { requests++; return response(200, 'nouveau'); };
  chk('HTTP : fichier apparu relu après backoff', await conditionalGet('optional-test', true) === 'nouveau' && requests === 2, requests);
  let stream = JSON.stringify(commandStart) + '\n';
  let rangeEnd = false;
  context.fetch = async (path, options={}) => {
    if (path === 'logs/') return response(200, 'turn-1-0909-1200.jsonl');
    if (options.method === 'HEAD') return response(200, '', {'Last-Modified':'Wed, 09 Sep 2026 12:00:00 GMT'});
    if (path.endsWith('.err')) return response(200, snapshot);
    if (path.endsWith('.exit-code')) return response(200, '0');
    return rangeEnd ? response(416, '', {'Content-Range':`bytes */${new TextEncoder().encode(stream).length}`}) : response(200, stream);
  };
  S.base = null;
  await pollLive();
  S.lastLineAt = 123;
  await pollLive();
  chk('HTTP sans Range : anciennes lignes ni dupliquées ni signalées actives', S.live.length === 1 && S.lastLineAt === 123, S.live);
  stream += JSON.stringify({type:'turn.completed'}) + '\n';
  await pollLive();
  chk('HTTP sans Range : nouveaux événements ajoutés', S.live.length === 2 && S.live[1].type === 'turn.completed', S.live);
  rangeEnd = true;
  await pollLive();
  chk('HTTP 416 en fin de fichier : timeline conservée', S.live.length === 2, S.live);
}
networkChecks().then(() => {
  console.log(ko ? `\n▶ ${ko} échec(s)` : '\n▶ tout vert');
  process.exitCode = ko ? 1 : 0;
}).catch(error => { console.error(error); process.exitCode = 1; });
