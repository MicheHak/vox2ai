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
eval(pure + '\nglobalThis.T={parseTurns,parseTodo,parseBugs,parseLoopLog,loopSignals,sniffVerdict,readLive,totalSpent,ctxWindow,costTrack,costChartSvg,todoRibbon,escHtml};');
const T = globalThis.T;
let ko = 0;
const chk = (nom, cond, got) => { if (cond) console.log('  ok  ' + nom); else { console.log('  KO  ' + nom + '  →  ' + JSON.stringify(got)); ko++; } };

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

/* --- frise des tickets ----------------------------------------------------
   Une case par ticket, l'ambre sur la PREMIÈRE non cochée, le gris sur tout ce
   qui suit : c'est la lecture « ce qu'il reste à faire » d'un coup d'œil. */
const frise = T.todoRibbon(todo.lots);
chk('frise : une case par ticket', (frise.match(/<i class="tick/g) || []).length === 5, frise);
chk('frise : la 1re cochée est « done »', /^<i class="tick done"/.test(frise), frise.slice(0, 60));
chk('frise : la 1re NON cochée est « now »', (frise.match(/tick now/g) || []).length === 1, frise);
chk('frise : les suivantes sont « todo » (gris)', (frise.match(/tick todo/g) || []).length === 3, frise);
// L'écart entre lots ne se pose jamais sur la toute première case : sinon la
// frise démarre décalée du bord, et l'œil croit à un lot vide devant.
chk('frise : écart de lot posé une seule fois (pas sur la 1re case)',
    (frise.match(/ lot"/g) || []).length === 1 && !/^<i class="tick done lot"/.test(frise), frise);
chk('frise : libellé et lot dans l\'infobulle', /title="Lot A — premier · \[A1\] tâche finie — fait"/.test(frise), frise);
chk('frise : aucun ticket → chaîne vide (le rendu pose son repli)', T.todoRibbon([]) === '', T.todoRibbon([]));
// Les libellés viennent de TODO.md, écrit à la main : un guillemet ou un chevron
// y est banal et casserait l'attribut title — ou pire, injecterait du balisage.
const frisePiege = T.todoRibbon([{name:'Lot "X" <b>', tasks:[{done:false, id:'Z1', text:'a < b & "c"'}]}]);
chk('frise : titre échappé', !/<b>/.test(frisePiege) && /&quot;/.test(frisePiege) && /&lt;/.test(frisePiege), frisePiege);
// Un TODO autoportant porte des lignes de 400 caractères : l'infobulle tronque.
const friseLong = T.todoRibbon([{name:'L', tasks:[{done:false, id:'A1', text:'x'.repeat(400)}]}]);
chk('frise : infobulle tronquée', /…/.test(friseLong) && friseLong.length < 300, friseLong.length);

/* Contrat réparti CSS ↔ JS ↔ légende : les trois doivent exister ensemble,
   sinon la frise sort invisible ou muette sans qu'aucun test ne rougisse. */
chk('frise : règle CSS du gris « à faire »', /\.tick\.todo\{background:var\(--faint\)/.test(html), null);
chk('frise : règle CSS de la case en cours', /\.tick\.now\{background:var\(--warn\)/.test(html), null);
chk('frise : conteneur déclaré dans le HTML', /id="rib-todo"/.test(html) && /id="rib-todo-note"/.test(html), null);
chk('frise : légende annonce le gris', /gris = à faire/.test(html), null);
// Archiver ne doit pas faire reculer l'avancement : le monitor lit l'archive.
chk('archive : fichier configuré', /todoArchiveFile:\s*'TODO-archive\.md'/.test(body), null);
chk('archive : relue à chaque tick', /conditionalGet\(CONFIG\.todoArchiveFile\)/.test(body), null);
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

console.log(ko ? `\n▶ ${ko} échec(s)` : '\n▶ tout vert');
process.exit(ko ? 1 : 0);
