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
const pure  = body.slice(0, body.lastIndexOf('/* ====', body.indexOf('   RENDU')));
eval(pure + '\nglobalThis.T={parseTurns,parseTodo,parseBugs,parseLoopLog,loopSignals,sniffVerdict};');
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

const log = [
'═══ session 0730-1800 · projet · 2026-07-30 18:00:00 ═══',
"2026-07-30 18:00:01\t⚠⚠ DISALLOWED vide : l'agent tourne SANS aucun refus d'outil (réseau et MCP compris)",
'2026-07-30 18:00:02\t⚠ COLLECT_CMD vide — garde-fou « des tests ont disparu » DÉSACTIVÉ',
'2026-07-30 18:00:03\t✔ préflight ok',
"2026-07-30 18:05:00\t✔ suite verte (vérifiée par la boucle, pas par l'agent)",
'2026-07-30 18:05:01\tℹ état : 3/42 tâche(s) cochée(s), 277 test(s), 3 commit(s) cette session, 7.21 $ dépensés',
"2026-07-30 18:20:00\t⚠ plafond d'outils atteint — reprise de la session abc (1/2), contexte conservé",
"2026-07-30 18:30:00\t⚠ erreur transitoire de l'API — ce tour NE compte pas ; nouvelle tentative dans 30s",
'2026-07-30 18:40:00\t✔ sauvetage commité : 0a35324 harness : sauvetage du travail',
'2026-07-30 18:50:00\t❌ suite ROUGE après ce tour (1/2) — le tour suivant devra la réparer',
].join('\n');
const LL = T.parseLoopLog(log), SIG = T.loopSignals(LL.rows);
chk('loop.log : session lue', /0730-1800/.test(LL.session), LL.session);
chk('SIG : 2 garde-fous inactifs', SIG.guards.length === 2, SIG.guards.map(g=>g.k));
chk('SIG : DISALLOWED = erreur',  SIG.guards[0] && SIG.guards[0].k === 'err', SIG.guards[0]);
chk('SIG : suite ROUGE en dernier', SIG.suite === false, SIG.suite);
chk('SIG : 277 tests lus',        SIG.tests === 277, SIG.tests);
chk('SIG : 7.21 $ lus',           SIG.spent === 7.21, SIG.spent);
chk('SIG : 1 sauvetage',          SIG.rescues === 1, SIG.rescues);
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

const bugs = T.parseBugs('# Bugs\n## Reste\n- [ ] recette manuelle\n- [ ] **Relire le commit de sauvetage `0a35324`** : commité par la boucle\n## Défauts\n- **fuite mémoire** (App.cs:42) — vu hors tâche\n');
chk('BUGS : 2 à faire, 1 défaut', bugs.todo.length === 2 && bugs.found.length === 1, bugs);
chk('BUGS : dette de sauvetage détectable', bugs.todo.some(t => /sauvetage/i.test(t)), bugs.todo);

const tr = T.parseTurns('2026-07-30 15:14:00\tT28\tessai1\t1198s\trc=0\tsubtype=success is_error=False num_turns=109 cost_usd=10.04 session=x\n2026-07-30 15:14:23\tT28\tSANS-TEST\tf570dad harness : quelque chose');
chk('turns : 1 tour + 1 note', tr.filter(x=>x.kind==='turn').length===1 && tr.filter(x=>x.kind==='note').length===1, tr.map(x=>x.kind));
chk('turns : coût 10.04', tr[0].cost === 10.04, tr[0].cost);
chk('turns : note SANS-TEST + sha', tr[1].tag==='SANS-TEST' && tr[1].sha==='f570dad', tr[1]);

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
