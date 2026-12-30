const $ = (id) => document.getElementById(id);
const el = (tag, className, text) => {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
};

const state = { samples: [], activeSample: null, lastResult: null };

async function api(path, options) {
  const response = await fetch(path, options);
  let body = null;
  try { body = await response.json(); } catch { /* empty body */ }
  return { ok: response.ok, status: response.status, body };
}

function setStatus(text, ok) {
  const node = $('status');
  node.textContent = text;
  node.classList.toggle('ok', Boolean(ok));
}

function showError(message) {
  const node = $('error');
  if (!message) { node.hidden = true; node.textContent = ''; return; }
  node.hidden = false;
  node.textContent = message;
}

async function loadHealth() {
  const { ok, body } = await api('/api/health');
  if (!ok || !body) { setStatus('API unreachable', false); return; }
  setStatus(body.keyConfigured ? `API ready · ${body.model}` : 'API up, Gemini key missing', body.keyConfigured);
}

async function loadSamples() {
  const { ok, body } = await api('/api/samples');
  if (!ok || !Array.isArray(body)) return;
  state.samples = body;
  const bar = $('samples');
  bar.replaceChildren();
  body.forEach((sample, index) => {
    const button = el('button', '', sample.name);
    button.type = 'button';
    button.addEventListener('click', () => {
      $('commentary').value = sample.commentary;
      state.activeSample = index;
      [...bar.children].forEach((child) => child.classList.remove('active'));
      button.classList.add('active');
      showError('');
    });
    bar.append(button);
  });
}

function inningsCard(innings, index) {
  const card = el('section', 'panel');

  const head = el('div', 'innings-head');
  head.append(el('h3', '', `${index + 1}. ${innings.team}`));
  head.append(el('span', 'score', `${innings.runs}/${innings.wickets}`));
  card.append(head);
  card.append(el('p', 'sub', `${innings.overs} overs · extras ${innings.extras.total}`));

  const extras = el('div', 'extras');
  [['Wides', innings.extras.wides], ['No balls', innings.extras.noBalls], ['Byes', innings.extras.byes], ['Leg byes', innings.extras.legByes]]
    .forEach(([label, value]) => {
      const span = el('span');
      span.append(document.createTextNode(`${label} `));
      span.append(el('b', '', String(value)));
      extras.append(span);
    });
  card.append(extras);

  const figures = el('dl', 'figures');
  const addFigure = (label, value) => {
    const box = el('div', 'figure');
    box.append(el('dt', '', label));
    box.append(el('dd', '', value));
    figures.append(box);
  };
  addFigure('Top scorer', innings.topScorer ? `${innings.topScorer.name} ${innings.topScorer.runs} (${innings.topScorer.balls})` : '—');
  addFigure('Best bowler', innings.bestBowler ? `${innings.bestBowler.name} ${innings.bestBowler.wickets}/${innings.bestBowler.runsConceded}` : '—');
  card.append(figures);

  const bat = el('table', 'table');
  bat.append(headerRow(['Batter', 'R', 'B', 'How out']));
  const batBody = el('tbody');
  innings.batters.forEach((b) => {
    const tr = el('tr');
    tr.append(el('td', '', b.name));
    tr.append(el('td', 'num', String(b.runs)));
    tr.append(el('td', 'num', String(b.balls)));
    tr.append(el('td', '', b.out ? b.dismissal : 'not out'));
    batBody.append(tr);
  });
  bat.append(batBody);
  card.append(bat);

  const bowl = el('table', 'table');
  bowl.append(headerRow(['Bowler', 'O', 'R', 'W']));
  const bowlBody = el('tbody');
  innings.bowlers.forEach((b) => {
    const tr = el('tr');
    tr.append(el('td', '', b.name));
    tr.append(el('td', 'num', b.overs));
    tr.append(el('td', 'num', String(b.runsConceded)));
    tr.append(el('td', 'num', String(b.wickets)));
    bowlBody.append(tr);
  });
  bowl.append(bowlBody);
  card.append(bowl);

  return card;
}

function headerRow(labels) {
  const thead = el('thead');
  const tr = el('tr');
  labels.forEach((label, index) => tr.append(el('th', index === 0 ? '' : 'num', label)));
  thead.append(tr);
  return thead;
}

function renderBalls(scorecard) {
  const host = $('balls');
  host.replaceChildren();
  scorecard.innings.forEach((innings) => {
    host.append(el('h4', '', innings.team));
    const table = el('table', 'table');
    table.append(headerRow(['Ball', 'Batter', 'Bowler', 'Runs', 'Extra', 'Wicket']));
    const body = el('tbody');
    (innings.balls || []).forEach((ball) => {
      const tr = el('tr');
      tr.append(el('td', '', ball.ball));
      tr.append(el('td', '', ball.batter || '—'));
      tr.append(el('td', '', ball.bowler || '—'));
      tr.append(el('td', 'num', String(ball.runsOffBat + ball.extraRuns)));
      tr.append(el('td', '', extraLabel(ball.extra)));
      tr.append(el('td', '', ball.isWicket ? dismissalLabel(ball.dismissal) : ''));
      body.append(tr);
    });
    table.append(body);
    host.append(table);
  });
}

function extraLabel(extra) {
  return { 0: '', 1: 'wide', 2: 'no ball', 3: 'bye', 4: 'leg bye' }[extra] ?? '';
}

function dismissalLabel(dismissal) {
  return { 0: '', 1: 'bowled', 2: 'caught', 3: 'lbw', 4: 'stumped', 5: 'run out' }[dismissal] ?? 'out';
}

function renderResult(payload) {
  const scorecard = payload.scorecard;
  state.lastResult = payload;

  $('result').hidden = false;
  $('result-line').textContent = scorecard.result;
  $('result-meta').textContent = `${payload.teams} · ${scorecard.warnings.length} warning${scorecard.warnings.length === 1 ? '' : 's'}`;

  const inningsHost = $('innings');
  inningsHost.replaceChildren();
  scorecard.innings.forEach((innings, index) => inningsHost.append(inningsCard(innings, index)));

  const warningPanel = $('warnings-panel');
  const warningList = $('warnings');
  warningList.replaceChildren();
  if (scorecard.warnings.length === 0) {
    warningPanel.hidden = true;
  } else {
    warningPanel.hidden = false;
    $('warning-count').textContent = `${scorecard.warnings.length} left out`;
    scorecard.warnings.forEach((warning) => {
      const li = el('li');
      li.append(el('b', '', warning.ball));
      li.append(document.createTextNode(` — ${warning.reason}`));
      warningList.append(li);
    });
  }

  renderBalls(scorecard);
  renderComparison(payload);
  loadHistory();
}

function renderComparison(payload) {
  const panel = $('compare-panel');
  if (state.activeSample === null || !state.samples[state.activeSample]) { panel.hidden = true; return; }
  const sample = state.samples[state.activeSample];
  if (!sample.expected || sample.expected.length === 0) { panel.hidden = true; return; }

  panel.hidden = false;
  $('compare-name').textContent = sample.name;
  const table = $('compare');
  table.replaceChildren(headerRow(['Team', 'Expected', 'Got', 'Check']));
  const body = el('tbody');

  sample.expected.forEach((expected, index) => {
    const got = payload.scorecard.innings[index];
    const gotScore = got ? `${got.runs}/${got.wickets} (${got.overs})` : '—';
    const gotTop = got && got.topScorer ? `${got.topScorer.name} ${got.topScorer.runs}` : '—';
    const scoreMatches = got && `${got.runs}/${got.wickets}` === expected.score && got.overs === expected.overs;
    const tr = el('tr', scoreMatches ? 'match' : '');
    tr.append(el('td', '', expected.team));
    tr.append(el('td', '', `${expected.score} (${expected.overs}) · top ${expected.topScorer}`));
    tr.append(el('td', '', `${gotScore} · top ${gotTop}`));
    tr.append(el('td', '', scoreMatches ? 'matches' : 'differs'));
    body.append(tr);
  });

  const expectedResult = sample.expectedSummary.split(' - ').pop();
  const resultMatches = expectedResult && payload.scorecard.result === expectedResult.replace(/ \(.*\)$/, '');
  const resultRow = el('tr', resultMatches ? 'match' : '');
  resultRow.append(el('td', '', 'Result'));
  resultRow.append(el('td', '', expectedResult));
  resultRow.append(el('td', '', payload.scorecard.result));
  resultRow.append(el('td', '', resultMatches ? 'matches' : 'differs'));
  body.append(resultRow);
  table.append(body);
}

async function loadHistory() {
  const { ok, body } = await api('/api/scorecards?take=10');
  const table = $('history');
  const body_ = table.querySelector('tbody');
  body_.replaceChildren();
  if (!ok || !Array.isArray(body) || body.length === 0) {
    $('history-empty').hidden = false;
    return;
  }
  $('history-empty').hidden = true;
  body.forEach((match) => {
    const tr = el('tr');
    tr.append(el('td', '', new Date(match.createdAt).toLocaleString()));
    tr.append(el('td', '', match.teams));
    tr.append(el('td', '', `${match.runs1}/${match.wickets1} v ${match.runs2}/${match.wickets2}`));
    tr.append(el('td', '', match.resultLine));
    tr.append(el('td', 'num', String(match.warningCount)));
    body_.append(tr);
  });
}

async function score() {
  const commentary = $('commentary').value.trim();
  showError('');
  if (!commentary) { showError('Paste some ball-by-ball commentary first.'); return; }

  const button = $('score');
  button.disabled = true;
  button.textContent = 'Scoring…';
  try {
    const { ok, body, status } = await api('/api/scorecards', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ commentary })
    });
    if (!ok) {
      const message = body?.errors ? Object.values(body.errors).join(' ') : `Request failed (${status}).`;
      showError(message);
      return;
    }
    renderResult(body);
  } catch {
    showError('Could not reach the API. Check the connection and try again.');
  } finally {
    button.disabled = false;
    button.textContent = 'Score it';
  }
}

$('score').addEventListener('click', score);
$('clear').addEventListener('click', () => {
  $('commentary').value = '';
  state.activeSample = null;
  [...$('samples').children].forEach((child) => child.classList.remove('active'));
  $('result').hidden = true;
  showError('');
});
$('refresh').addEventListener('click', loadHistory);
$('commentary').addEventListener('input', () => { if (state.activeSample !== null) { state.activeSample = null; [...$('samples').children].forEach((c) => c.classList.remove('active')); } });

loadHealth();
loadSamples();
loadHistory();
