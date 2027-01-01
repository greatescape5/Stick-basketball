import { boot } from './boot.js';

const $ = id => document.getElementById(id);
const LABELS = ['Playmaker', 'Sharpshooter', 'Slasher', 'Hi-Flyer', 'Lockdown', 'Glass Cleaner', 'Stretch Big', 'Two-Way'];
const store = { get(k, d) { try { return JSON.parse(localStorage.getItem(k)) ?? d; } catch { return d; } }, set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch { /* private mode */ } } };

// ------------------------------------------------------------------ bindings: [id, label, default key, default pad button]
const ACTIONS = [
  ['up', 'Move up', 'KeyW'], ['left', 'Move left', 'KeyA'], ['down', 'Move down', 'KeyS'], ['right', 'Move right', 'KeyD'],
  ['sup', 'Up: layup, rebound, hands up', 'ArrowUp'], ['sleft', 'Stick left', 'ArrowLeft'], ['sdown', 'Down: step back, shoot, stay low, box out', 'ArrowDown'], ['sright', 'Stick right', 'ArrowRight'],
  ['sprint', 'Sprint', 'ShiftLeft', 7], ['stance', 'Post up, stay low, box out', 'KeyQ', 6], ['shoot', 'Shoot, steal', 'Space', 2], ['pass', 'Pass, switch player', 'KeyE', 0],
  ['bounce', 'Bounce pass, take charge', 'KeyR', 1], ['lob', 'Lob, block', 'KeyF', 3], ['screen', 'Call for a screen', 'KeyC', 4], ['icon', 'Icon pass (hold)', 'Tab', 5],
  ['box', 'Box score (hold)', 'Backspace', 8], ['camera', 'Change camera', 'KeyV', 11], ['pause', 'Pause', 'KeyP', 9],
];
const BITS = ['sprint', 'stance', 'shoot', 'pass', 'bounce', 'lob', 'screen', 'icon'];
const DEFAULTS = () => ({ keys: Object.fromEntries(ACTIONS.map(x => [x[0], x[2]])), pad: Object.fromEntries(ACTIONS.filter(x => x[3] !== undefined).map(x => [x[0], x[3]])), zoom: 1, high: 1 });
let set = { ...DEFAULTS(), ...store.get('sb-settings', {}) }, usingPad = false, sony = false;
const XBOX = ['A', 'B', 'X', 'Y', 'LB', 'RB', 'LT', 'RT', 'View', 'Menu', 'L3', 'R3', 'Up', 'Down', 'Left', 'Right', 'Guide'];
const SONY = ['\u2715', '\u25cb', '\u25a1', '\u25b3', 'L1', 'R1', 'L2', 'R2', 'Create', 'Options', 'L3', 'R3', 'Up', 'Down', 'Left', 'Right', 'PS'];
const keyName = c => ({ ArrowUp: '\u2191', ArrowDown: '\u2193', ArrowLeft: '\u2190', ArrowRight: '\u2192', ShiftLeft: 'Shift', ShiftRight: 'R Shift', ControlLeft: 'Ctrl', Backspace: 'Bksp' })[c] ?? c.replace(/^Key|^Digit/, '');
const padName = i => (sony ? SONY : XBOX)[i] ?? `B${i}`;
const K_ = id => keyName(set.keys[id]), P_ = id => padName(set.pad[id]);
/** The label for an action on whatever the person is holding right now. */
const hint = id => usingPad && set.pad[id] !== undefined ? P_(id) : K_(id);
function help() {
  const arrows = `${K_('sleft')} ${K_('sdown')} ${K_('sright')}`;
  const rows = [
    ['Move, sprint', `${K_('up')}${K_('left')}${K_('down')}${K_('right')}, ${K_('sprint')}`, `LS, ${P_('sprint')}`],
    ['Shoot: hold, release in the green', `${K_('shoot')} or hold ${K_('sdown')}`, `${P_('shoot')} or hold RS down`],
    ['Pump fake', `Tap ${K_('shoot')}`, `Tap ${P_('shoot')}`],
    ['Dribble moves', arrows, 'RS'],
    ['Layup near the rim', K_('sup'), 'RS up'],
    ['Dunk near the rim', `${K_('sprint')} + ${K_('sup')}`, `${P_('sprint')} + RS up`],
    ['Special dunk, open lane', `${K_('sprint')} + ${K_('sdown')}`, `${P_('sprint')} + RS down`],
    ['Euro step on a drive', `Double ${K_('shoot')}`, `Double ${P_('shoot')}`],
    ['Pass, bounce, lob', `${K_('pass')}, ${K_('bounce')}, ${K_('lob')}`, `${P_('pass')}, ${P_('bounce')}, ${P_('lob')}`],
    ['Alley-oop', `Double ${K_('lob')}`, `Double ${P_('lob')}`],
    ['Icon pass, screen', `${K_('icon')}, ${K_('screen')}`, `${P_('icon')}, ${P_('screen')}`],
    ['Stay low, hands up', `${K_('sdown')}, ${K_('sup')}`, `${P_('stance')}, RS up`],
    ['Shot in the air: rebound, box out', `${K_('sup')}, hold ${K_('sdown')}`, `D-pad up, hold ${P_('stance')}`],
    ['Steal, block', `${K_('shoot')}, ${K_('lob')}`, `${P_('shoot')}, ${P_('lob')}`],
    ['Take charge, switch (hold: matchup)', `${K_('bounce')}, ${K_('pass')}`, `${P_('bounce')}, ${P_('pass')}`],
    ['Box score, camera, pause', `${K_('box')}, ${K_('camera')}, ${K_('pause')}`, `${P_('box')}, ${P_('camera')}, ${P_('pause')}`],
  ];
  $('padname').textContent = sony ? 'PlayStation' : 'Xbox pad';
  $('ctl').innerHTML = rows.map(r => `<tr>${r.map(c => `<td>${c}</td>`).join('')}</tr>`).join('');
}
help();
$('mate').innerHTML = $('mate2').innerHTML = LABELS.map((l, i) => `<option value="${i}">${l}</option>`).join('');
$('mate').value = 6; $('mate2').value = 4;
let roster5 = null;
$('mode').value = [2, 3, 5].includes(store.get('sb-mode', 2)) ? store.get('sb-mode', 2) : 2;
const showMates = () => {
  const m = $('mode').value; $('row2').hidden = m === '2'; $('rowq').hidden = m !== '5';
  $('rules').textContent = m === '5' ? 'Full court, four quarters, 2s and 3s. 24-second shot clock, fouls and free throws.' : 'Half court, first to 21. Threes count 2, everything else counts 1. Take the ball back past the arc after every change of possession.';
  chem();
};
/** Bonuses the chosen team gets. Random fill-ins can add more. */
function chem() {
  if (!roster5?.slots.length) return; const n = $('mode').value === '2' ? 1 : 2, c = game.Chemistry([roster5.slots[roster5.main].split(';')[2], $('mate').value, $('mate2').value].slice(0, n + 1).join());
  $('chem').textContent = `Chemistry: ${c ? c.toLowerCase() : 'none'}`;
}
$('mate').onchange = $('mate2').onchange = chem;
$('mode').onchange = () => { store.set('sb-mode', +$('mode').value); showMates(); };
showMates();

let waiting = null;
function drawBinds() {
  $('binds').innerHTML = ACTIONS.map(([id, label]) => `<div><span>${label}</span><button data-k="${id}">${K_(id)}</button>${set.pad[id] === undefined ? '<span></span>' : `<button data-p="${id}">${P_(id)}</button>`}</div>`).join('');
  $('zoom').value = set.zoom; $('high').value = set.high;
}
function bind(kind, value) {
  const map = set[kind], id = waiting.id, other = Object.keys(map).find(k => map[k] === value && k !== id);
  if (other) map[other] = map[id];
  map[id] = value; waiting = null; store.set('sb-settings', set); drawBinds(); help();
}
$('binds').onclick = e => { const t = e.target.closest('button'); if (!t) return; drawBinds(); const kind = t.dataset.k ? 'keys' : 'pad', id = t.dataset.k ?? t.dataset.p; waiting = { kind, id, armed: false }; const n = $('binds').querySelector(kind === 'keys' ? `[data-k=${id}]` : `[data-p=${id}]`); n.classList.add('wait'); n.textContent = 'Press'; n.focus(); };
addEventListener('keydown', e => { if (waiting?.kind !== 'keys') return; e.preventDefault(); e.stopImmediatePropagation(); if (e.code === 'Escape') { waiting = null; drawBinds(); } else bind('keys', e.code); }, true);
for (const [id, k] of [['zoom', 'zoom'], ['high', 'high']]) $(id).oninput = e => { set[k] = +e.target.value; store.set('sb-settings', set); };
$('toset').onclick = () => { $('menu').hidden = true; $('settings').hidden = false; drawBinds(); };
$('setdone').onclick = () => { waiting = null; $('settings').hidden = true; $('menu').hidden = false; };
$('setreset').onclick = () => { waiting = null; set = DEFAULTS(); store.set('sb-settings', set); drawBinds(); help(); };

const J = { Pelvis: 0, Chest: 1, Neck: 2, Head: 3, ShL: 4, ShR: 5, ElL: 6, ElR: 7, HaL: 8, HaR: 9, HipL: 10, HipR: 11, KnL: 12, KnR: 13, FtL: 14, FtR: 15 };
const HEAD = 18, PER = 6 + 48, TEAM = [0x3d8bff, 0xff8a1f];
const T = window.THREE;

// ------------------------------------------------------------------ scene. The game is left-handed, three.js is not, so Z is flipped here.
const renderer = new T.WebGLRenderer({ canvas: $('view'), antialias: true });
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = T.PCFSoftShadowMap;
renderer.outputEncoding = T.sRGBEncoding;
const scene = new T.Scene();
scene.background = new T.Color(0x1b2a38);
scene.fog = new T.Fog(0x1b2a38, 26, 75);
const cam = new T.PerspectiveCamera(46, 1, 0.1, 160);
const mat = (c, o = {}) => new T.MeshStandardMaterial({ color: new T.Color(c).convertSRGBToLinear(), roughness: 0.92, metalness: 0, ...o });
const put = (geo, m, x, y, z, shadow = true) => {
  const o = new T.Mesh(geo, m); o.position.set(x, y, -z); o.castShadow = shadow; o.receiveShadow = true; scene.add(o); return o;
};
const box = (w, h, d) => new T.BoxGeometry(w, h, d);

function court() {
  scene.add(new T.HemisphereLight(0xa9c4e6, 0x3a3f48, 0.5));
  const key = new T.DirectionalLight(0xffeccb, 0.95);
  key.position.set(9, 16, -14); key.target.position.set(0, 0, -5); key.castShadow = true;
  Object.assign(key.shadow.camera, { left: -13, right: 13, top: 13, bottom: -13, near: 1, far: 45 });
  key.shadow.mapSize.set(2048, 2048); key.shadow.bias = -0.0006;
  scene.add(key, key.target); sun = key;
  const rim = new T.DirectionalLight(0xffc98a, 0.45); rim.position.set(-10, 9, 6); scene.add(rim);
  const first = scene.children.length;

  put(new T.PlaneGeometry(160, 160), mat(0x3b4a39), 0, -0.03, 0, false).rotation.x = -Math.PI / 2;
  put(new T.PlaneGeometry(17.4, 17), mat(0x5d6163), 0, -0.01, 5.2, false).rotation.x = -Math.PI / 2;

  // Painted surface and lines, drawn once to a texture.
  const c = document.createElement('canvas'), S = 100; c.width = 15 * S; c.height = 14 * S;
  const g = c.getContext('2d'), X = x => (x + 7.5) * S, Z = z => (12.425 - z) * S;
  g.fillStyle = '#5c7c74'; g.fillRect(0, 0, c.width, c.height);
  g.fillStyle = '#a35c40';
  g.beginPath(); g.moveTo(X(-6.6), Z(-1.575)); g.lineTo(X(-6.6), Z(1.415)); g.arc(X(0), Z(0), 6.75 * S, Math.PI + 0.211, -0.211); g.lineTo(X(6.6), Z(-1.575)); g.fill();
  g.fillStyle = '#74392c'; g.fillRect(X(-2.45), Z(4.225), 4.9 * S, 5.8 * S);
  for (let i = 0; i < 5200; i++) { g.fillStyle = i % 2 ? '#ffffff10' : '#00000014'; g.fillRect(Math.random() * c.width, Math.random() * c.height, 3 + Math.random() * 9, 2 + Math.random() * 5); }
  g.strokeStyle = '#f0ebdd'; g.lineWidth = 6;
  g.strokeRect(3, 3, c.width - 6, c.height - 6);
  g.beginPath(); g.moveTo(X(-6.6), Z(-1.575)); g.lineTo(X(-6.6), Z(1.415)); g.arc(X(0), Z(0), 6.75 * S, Math.PI + 0.211, -0.211); g.lineTo(X(6.6), Z(-1.575)); g.stroke();
  g.strokeRect(X(-2.45), Z(4.225), 4.9 * S, 5.8 * S);
  g.beginPath(); g.arc(X(0), Z(4.225), 1.8 * S, 0, 7); g.stroke();
  g.beginPath(); g.arc(X(0), Z(0), 1.25 * S, Math.PI, 0); g.stroke();
  g.beginPath(); g.arc(X(0), Z(12.425), 1.8 * S, 0, Math.PI); g.stroke();
  const tex = new T.CanvasTexture(c); tex.encoding = T.sRGBEncoding; tex.anisotropy = 8;
  const floor = put(new T.PlaneGeometry(15, 14), new T.MeshStandardMaterial({ map: tex, roughness: 0.95 }), 0, 0, 5.425, false);
  floor.rotation.x = -Math.PI / 2; 
  // seen from -Z the texture's up must point at half court
  floor.scale.y = 1;

  const steel = mat(0x2d3336), white = mat(0xe9e7e0);
  put(new T.CylinderGeometry(0.09, 0.11, 3.6, 12), steel, 0, 1.8, -1.95);
  const arm = put(box(0.12, 0.12, 1.55), steel, 0, 3.35, -1.2); arm.rotation.x = 0;
  put(box(1.8, 1.05, 0.05), white, 0, 3.425, -0.405);
  for (const [w, h, x, y] of [[0.62, 0.05, 0, 3.1], [0.62, 0.05, 0, 3.52], [0.05, 0.46, -0.29, 3.31], [0.05, 0.46, 0.29, 3.31]]) put(box(w, h, 0.01), mat(0xd8442b), x, y, -0.372, false);
  const hoop = put(new T.TorusGeometry(0.2285, 0.014, 10, 36), mat(0xe2561f, { metalness: 0.3, roughness: 0.5 }), 0, 3.05, 0); hoop.rotation.x = Math.PI / 2;
  put(box(0.1, 0.05, 0.16), mat(0xe2561f), 0, 3.03, -0.3);
  const pts = [];
  for (let i = 0; i < 12; i++) for (const d of [1, -1]) {
    const ring = k => { const a = (i + d * k * 0.5) / 12 * 2 * Math.PI, r = 0.2285 - k * 0.022; return [Math.cos(a) * r, 3.04 - k * 0.1, Math.sin(a) * r]; };
    for (let k = 0; k < 4; k++) pts.push(...ring(k), ...ring(k + 1));
  }
  const ng = new T.BufferGeometry(); ng.setAttribute('position', new T.Float32BufferAttribute(pts, 3));
  net = new T.LineSegments(ng, new T.LineBasicMaterial({ color: 0xdfe3e6 })); scene.add(net);

  const hoopEnd = scene.children.slice(first + 1);   // slab, floor and hoop: everything after the grass
  // The Cage: posts and wire. The wire is drawn thin enough to watch the game through.
  const w = document.createElement('canvas'); w.width = w.height = 64; const q = w.getContext('2d');
  q.strokeStyle = '#b9c2c6'; q.lineWidth = 3; q.beginPath(); q.moveTo(0, 32); q.lineTo(32, 0); q.lineTo(64, 32); q.lineTo(32, 64); q.closePath(); q.stroke();
  const wall = (len, x, z, rot, op) => {
    const t = new T.CanvasTexture(w); t.wrapS = t.wrapT = T.RepeatWrapping; t.repeat.set(len * 6, 24);
    const m = new T.Mesh(new T.PlaneGeometry(len, 4), new T.MeshBasicMaterial({ map: t, transparent: true, opacity: op, side: T.DoubleSide, depthWrite: false }));
    m.position.set(x, 2, -z); m.rotation.y = rot; scene.add(m); return m;
  };
  const back = [wall(16.8, 0, -3, 0, 0.5)]; wall(16.4, -8.4, 5.2, Math.PI / 2, 0.5); wall(16.4, 8.4, 5.2, Math.PI / 2, 0.035); front = wall(16.8, 0, 13.4, 0, 0.035);
  const post = new T.CylinderGeometry(0.04, 0.04, 4, 8);
  for (let x = -8.4; x <= 8.5; x += 4.2) back.push(put(post, steel, x, 2, -3));
  for (let z = -3; z <= 13.5; z += 4.1) put(post, steel, -8.4, 2, z);
  back.push(put(box(16.8, 0.06, 0.06), steel, 0, 4, -3)); put(box(0.06, 0.06, 16.4), steel, -8.4, 4, 5.2);

  // Park and apartments
  const rnd = (s => () => (s = Math.imul(s ^ s >>> 15, 2246822519) + 0x9e3779b9 | 0, (s >>> 0) / 4294967296))(11);
  const leaf = [mat(0x4c6b3c), mat(0x5d7a41), mat(0x3f5b3a)], bark = mat(0x4a382c);
  const tree = (x, z, s) => { put(new T.CylinderGeometry(0.16 * s, 0.22 * s, 2.4 * s, 7), bark, x, 1.2 * s, z); put(box(2.4 * s, 2 * s, 2.3 * s), leaf[rnd() * 3 | 0], x, 3.1 * s, z).rotation.y = rnd() * 3; put(box(1.5 * s, 1.3 * s, 1.5 * s), leaf[rnd() * 3 | 0], x + 0.3, 4.6 * s, z).rotation.y = rnd() * 3; };
  for (const [x, z, s] of [[-12, -5, 1.1], [-7, -7, 0.95], [-1.5, -8, 1.15], [5, -7.2, 1], [10.5, -6, 1.2], [-13, 1.5, 1], [-12.4, 8, 1.2], [-13, 14, 1]]) tree(x, z, s);
  const flat = (x, z, wd, h, col, rot) => {
    const k = document.createElement('canvas'); k.width = 256; k.height = 256; const u = k.getContext('2d');
    u.fillStyle = col; u.fillRect(0, 0, 256, 256);
    for (let i = 0; i < 6; i++) for (let j = 0; j < 7; j++) { u.fillStyle = rnd() < 0.42 ? ['#ffd98c', '#ffe9b8', '#f6b667'][rnd() * 3 | 0] : '#232c35'; u.fillRect(14 + i * 40, 12 + j * 35, 22, 22); }
    const t = new T.CanvasTexture(k); t.encoding = T.sRGBEncoding;
    const m = new T.Mesh(box(wd, h, 8), new T.MeshStandardMaterial({ map: t, emissiveMap: t, emissive: 0xffffff, emissiveIntensity: 0.35, roughness: 1 }));
    m.position.set(x, h / 2, -z); m.rotation.y = rot; scene.add(m);
  };
  flat(-15, -19, 12, 17, '#7a4a3b', 0); flat(-1, -22, 13, 22, '#8b6a52', 0); flat(13, -20, 12, 15, '#6d4438', 0); flat(-27, 0, 13, 19, '#75503f', Math.PI / 2); flat(-28, 15, 13, 14, '#8a6350', Math.PI / 2);
  const lamp = new T.MeshBasicMaterial({ color: 0xfff4d6 });
  for (const [x, z] of [[-9.6, -3.8], [9.6, -3.8], [-9.6, 13]]) { put(new T.CylinderGeometry(0.09, 0.13, 8.4, 8), steel, x, 4.2, z); put(box(1.5, 0.5, 0.2), steel, x, 8.4, z); const l = new T.Mesh(box(1.35, 0.36, 0.06), lamp); l.position.set(x, 8.4, -z - 0.13); scene.add(l); }
  for (const z of [2, 6.4]) { put(box(0.42, 0.07, 1.8), mat(0x8a6238), -7.95, 0.46, z); for (const d of [-0.7, 0.7]) put(box(0.36, 0.44, 0.07), steel, -7.95, 0.22, z + d); }

  // Scoreboard on the fence
  boardCanvas = document.createElement('canvas'); boardCanvas.width = 512; boardCanvas.height = 192;
  boardTex = new T.CanvasTexture(boardCanvas); boardTex.encoding = T.sRGBEncoding;
  const sign = [put(box(3.3, 1.3, 0.2), steel, 4.9, 4.9, -3.05)];
  const face = new T.Mesh(new T.PlaneGeometry(3.1, 1.12), new T.MeshBasicMaterial({ map: boardTex })); face.position.set(4.9, 4.9, 2.94 ); face.rotation.y = Math.PI; scene.add(face); sign.push(face);

  // The other half, shown only for full-court games: this end turned half way round, and the left side carried on.
  far = new T.Group(); far.rotation.y = Math.PI; far.position.z = -LEN;
  for (const o of [...hoopEnd, ...back]) { const c = o.clone(); far.add(c); if (o === net) farNet = c; }
  hoop0 = hoopEnd.slice(2); end0 = [...back, ...sign]; hoop1 = far.children.slice(2, hoopEnd.length); end1 = far.children.slice(hoopEnd.length);
  const from = scene.children.length;
  wall(14.45, -8.4, 20.625, Math.PI / 2, 0.5); wall(14.45, 8.4, 20.625, Math.PI / 2, 0.035); put(box(0.06, 0.06, 14.45), steel, -8.4, 4, 20.625);
  for (let z = 17.5; z < 28; z += 4.1) put(post, steel, -8.4, 2, z);
  for (const [x, z, s] of [[-12, 19, 1.15], [-13, 24, 0.95], [-12, 30, 1.1], [-5, 31.5, 1], [2, 32, 1.15], [8, 31.5, 1]]) tree(x, z, s);
  flat(-28, 30, 13, 20, '#75503f', Math.PI / 2); flat(-27, 44, 13, 16, '#6d4438', Math.PI / 2); flat(-12, 45, 12, 18, '#8b6a52', 0); flat(2, 46, 12, 15, '#7a4a3b', 0);
  for (const z of [18, 22.4]) { put(box(0.42, 0.07, 1.8), mat(0x8a6238), -7.95, 0.46, z); for (const d of [-0.7, 0.7]) put(box(0.36, 0.44, 0.07), steel, -7.95, 0.22, z + d); }
  side = new T.Group(); side.add(...scene.children.slice(from));
  scene.add(far, side); showCourt(false);
}
const LEN = 24.85;
// Takes away whatever stands between a camera here and the play: the half-court fence, or the basket at the near end of a full court.
// A hoop is only in the way from right behind it, and the fence from outside it.
function clearView(x, z) {
  const behind = Math.abs(x) < 4.5; front.visible = !full && z < 13.4;
  for (const o of hoop0) o.visible = !full || !behind || z > 1; for (const o of end0) o.visible = !full || z > -2.7;
  for (const o of hoop1) o.visible = !behind || z < LEN - 1; for (const o of end1) o.visible = z < LEN + 2.7;
}
let hoop0, hoop1, end0, end1;
function showCourt(on) { far.visible = side.visible = on; front.visible = !on; }
let net, farNet, sun, far, side, front, kickFar = false, netKick = 0, boardCanvas, boardTex;

function drawBoard(a, b) {
  const g = boardCanvas.getContext('2d'); g.fillStyle = '#0b0d0e'; g.fillRect(0, 0, 512, 192);
  g.font = '800 150px "Barlow Condensed", sans-serif'; g.textBaseline = 'middle'; g.textAlign = 'center';
  g.fillStyle = '#5aa0ff'; g.fillText(a, 130, 104); g.fillStyle = '#ff9d42'; g.fillText(b, 382, 104); g.fillStyle = '#d8f23c'; g.fillRect(246, 60, 20, 20); g.fillRect(246, 116, 20, 20);
  boardTex.needsUpdate = true;
}

// ------------------------------------------------------------------ players
const UP = new T.Vector3(0, 1, 0), a = new T.Vector3(), b = new T.Vector3(), d = new T.Vector3(), mx = new T.Matrix4();
const cyl = new T.CylinderGeometry(1, 1, 1, 14, 1, true), ball14 = new T.SphereGeometry(1, 16, 12);
const torsoGeo = new T.LatheGeometry([[0, -0.03], [0.62, 0], [0.74, 0.1], [0.72, 0.3], [0.88, 0.6], [1.08, 0.8], [1.0, 0.92], [0.5, 1.02], [0, 1.05]].map(p => new T.Vector2(...p)), 18);
const shoeGeo = (() => { const g = new T.SphereGeometry(1, 14, 10); g.scale(0.058, 0.062, 0.155); g.translate(0, -0.012, 0.07); return g; })();

class Figure {
  constructor(p) {
    this.p = p; this.g = new T.Group(); scene.add(this.g);
    this.line = new T.MeshBasicMaterial({ color: TEAM[p.team], side: T.BackSide });
    const skin = mat(p.skin, { roughness: 0.8 }), top = mat(p.top), shorts = mat(p.shorts), shoe = mat(p.shoes), k = Math.pow(p.w / 92, 0.6);
    const L = (i, j, r0, r1, m) => { const g = new T.CylinderGeometry(r1 * k, r0 * k, 1, 14, 1, true); return { i, j, m: this.add(g, m, 0.02) }; };
    const S = (i, r, m) => ({ i, m: this.add(new T.SphereGeometry(r * k, 14, 10), m, 0.02) });
    this.limbs = []; this.balls = [];
    for (const s of ['L', 'R']) {
      this.limbs.push(L(J['Sh' + s], J['El' + s], 0.062, 0.048, skin), L(J['El' + s], J['Ha' + s], 0.048, 0.034, skin),
        L(J['Hip' + s], J['Kn' + s], 0.118, 0.105, shorts), L(J['Kn' + s], J['Ft' + s], 0.062, 0.042, skin));
      this.balls.push(S(J['Sh' + s], 0.07, top), S(J['El' + s], 0.049, skin), S(J['Ha' + s], 0.056, skin), S(J['Kn' + s], 0.066, skin), S(J['Hip' + s], 0.118, shorts));
    }
    this.limbs.push(L(J.Neck, J.Head, 0.062, 0.058, skin));
    this.head = this.add(ball14, skin, 0.02); this.head.scale.set(0.094, 0.125, 0.108);
    this.hair = this.add(ball14, mat(0x17120f), 0); this.hair.scale.set(0.098, 0.1, 0.112);
    if (p.band) { this.band = this.add(new T.CylinderGeometry(0.101, 0.101, 0.035, 18, 1, true), mat(TEAM[p.team], { side: T.DoubleSide }), 0); this.band.scale.set(1, 1, 1.13); }
    this.torso = this.add(torsoGeo, top, 0.02); this.k = k;
    this.feet = [this.add(shoeGeo, shoe, 0.015), this.add(shoeGeo, shoe, 0.015)];
    this.ring = new T.Mesh(new T.RingGeometry(0.42, 0.5, 40), new T.MeshBasicMaterial({ color: 0xd8f23c, transparent: true, opacity: 0.9, depthWrite: false }));
    this.ring.rotation.x = -Math.PI / 2; this.g.add(this.ring);
  }
  add(geo, m, out) {
    const o = new T.Mesh(geo, m); o.castShadow = true; o.receiveShadow = true; o.frustumCulled = false; this.g.add(o);
    if (out) {
      // Team outline: the same shape pushed out along its normals and drawn inside out.
      const g2 = geo.clone(), pos = g2.attributes.position, n = g2.attributes.normal; geo.computeBoundingSphere();
      if (geo === torsoGeo) g2.scale(1.1, 1.02, 1.16);
      else if (geo === ball14) g2.scale(1.16, 1.13, 1.16);
      else for (let i = 0; i < pos.count; i++) pos.setXYZ(i, pos.getX(i) + n.getX(i) * out, pos.getY(i) + n.getY(i) * out * (geo.type === 'CylinderGeometry' ? 0 : 1), pos.getZ(i) + n.getZ(i) * out);
      const e = new T.Mesh(g2, this.line); e.frustumCulled = false; o.add(e);
    }
    return o;
  }
  update(q, k, me) {
    const at = (i, v) => v.set(q[k + 6 + i * 3], q[k + 7 + i * 3], -q[k + 8 + i * 3]);
    for (const l of this.limbs) {
      at(l.i, a); at(l.j, b); d.subVectors(b, a); const n = d.length() || 1e-3;
      l.m.position.addVectors(a, b).multiplyScalar(0.5); l.m.quaternion.setFromUnitVectors(UP, d.divideScalar(n)); l.m.scale.set(1, n, 1);
    }
    for (const s of this.balls) at(s.i, s.m.position);
    const yaw = Math.PI - q[k];
    // Torso: shoulders give the width axis, spine gives the length, so it folds with the ragdoll.
    const x = at(J.ShR, new T.Vector3()).sub(at(J.ShL, a)), w = x.length(), pel = at(J.Pelvis, new T.Vector3()), up = at(J.Neck, new T.Vector3()).sub(pel), h = up.length();
    x.normalize(); up.normalize(); const z = new T.Vector3().crossVectors(x, up).normalize(); x.crossVectors(up, z);
    mx.makeBasis(x, up, z); this.torso.quaternion.setFromRotationMatrix(mx); this.torso.position.copy(pel); this.torso.scale.set(w * 0.52, h * 0.98, w * 0.33 * this.k);
    at(J.Head, this.head.position); this.head.quaternion.setFromAxisAngle(UP, yaw); at(J.Neck, a); d.subVectors(this.head.position, a).normalize();
    this.head.quaternion.premultiply(new T.Quaternion().setFromUnitVectors(UP, d).slerp(new T.Quaternion(), 0.5));
    const back = new T.Vector3(0, 0.034, -0.012).applyQuaternion(this.head.quaternion);
    this.hair.position.copy(this.head.position).add(back); this.hair.quaternion.copy(this.head.quaternion);
    if (this.band) { this.band.position.copy(this.head.position).add(back.set(0, 0.035, 0).applyQuaternion(this.head.quaternion)); this.band.quaternion.copy(this.head.quaternion); }
    [J.FtL, J.FtR].forEach((f, i) => { const m = this.feet[i]; at(f, m.position); at(f - 2, a); d.subVectors(a, m.position).normalize(); m.quaternion.setFromAxisAngle(UP, yaw).premultiply(new T.Quaternion().slerp(new T.Quaternion().setFromUnitVectors(UP, d), 0.45)); });
    this.ring.visible = me; at(J.Pelvis, this.ring.position); this.ring.position.y = 0.012;
    this.line.color.setHex(q[k + 5] && Math.sin(performance.now() / 70) > 0 ? 0xfff2a8 : TEAM[this.p.team]);
  }
  dispose() { scene.remove(this.g); }
}

const ballMesh = (() => {
  const c = document.createElement('canvas'); c.width = 256; c.height = 128; const g = c.getContext('2d'); g.fillStyle = '#d9742c'; g.fillRect(0, 0, 256, 128);
  g.strokeStyle = '#231a14'; g.lineWidth = 4; g.beginPath(); g.moveTo(0, 64); g.lineTo(256, 64); for (const x of [2, 128, 254]) { g.moveTo(x, 0); g.lineTo(x, 128); } g.stroke();
  for (const x of [64, 192]) { g.beginPath(); g.ellipse(x, 64, 34, 62, 0, 0, 7); g.stroke(); }
  const t = new T.CanvasTexture(c); t.encoding = T.sRGBEncoding; const m = new T.Mesh(new T.SphereGeometry(0.12, 24, 18), new T.MeshStandardMaterial({ map: t, roughness: 0.75 })); m.castShadow = true; scene.add(m); return m;
})();

// ------------------------------------------------------------------ sound, made from short synthesised hits
let ac;
function snd(freq, dur, vol, type = 'sine', noise = 0, slide = 0.5) {
  if (!ac) return; const t = ac.currentTime, g = ac.createGain(); g.gain.setValueAtTime(Math.min(vol, 0.5), t); g.gain.exponentialRampToValueAtTime(0.0008, t + dur); g.connect(ac.destination);
  if (freq) { const o = ac.createOscillator(); o.type = type; o.frequency.setValueAtTime(freq, t); o.frequency.exponentialRampToValueAtTime(freq * slide, t + dur); o.connect(g); o.start(t); o.stop(t + dur); }
  if (noise) { const n = ac.sampleRate * dur | 0, u = ac.createBuffer(1, n, ac.sampleRate), x = u.getChannelData(0); for (let i = 0; i < n; i++) x[i] = Math.random() * 2 - 1; const s = ac.createBufferSource(); s.buffer = u; const f = ac.createBiquadFilter(); f.type = 'bandpass'; f.frequency.value = noise; f.Q.value = 0.8; s.connect(f); f.connect(g); s.start(t); }
}
const EV = ['Bounce', 'Rim', 'Board', 'Fence', 'Net', 'Score', 'Dunk', 'Poster', 'Block', 'Steal', 'Rebound', 'Ankles', 'Knockdown', 'Hot', 'Clear', 'Release', 'Catch', 'Turnover', 'Check', 'GameOver', 'Switch', 'Foul', 'Buzzer'];
let shake = 0;
function onEvent(type, player, power, text) {
  const e = EV[type];
  if (e === 'Bounce') snd(105, 0.13, 0.05 + power * 0.045, 'sine', 700);
  else if (e === 'Rim') { snd(540, 0.34, 0.03 + power * 0.03, 'triangle', 2300, 0.96); snd(811, 0.25, 0.02 + power * 0.015, 'triangle', 0, 0.97); }
  else if (e === 'Board') snd(170, 0.16, 0.08 + power * 0.02, 'square', 900);
  else if (e === 'Fence') snd(0, 0.4, 0.1, 'sine', 3800);
  else if (e === 'Net') { snd(0, 0.28, 0.2, 'sine', 5200); netKick = power; kickFar = !!state[11]; }
  else if (e === 'Foul') snd(1900, 0.35, 0.12, 'square', 4000);
  else if (e === 'Buzzer') snd(150, 0.8, 0.25, 'sawtooth', 900);
  else if (e === 'Block' || e === 'Steal') snd(230, 0.09, 0.2, 'square', 1500);
  else if (e === 'Knockdown') { snd(70, 0.25, 0.35, 'sine', 300); shake = Math.max(shake, 0.4); }
  else if (e === 'Dunk') { snd(85, 0.4, 0.4, 'sine', 500); shake = 1; }
  if (text) say($('call'), text, 1300);
}
const say = (el, text, ms) => { el.textContent = text; el.getAnimations().forEach(x => x.cancel()); el.animate([{ opacity: 1 }, { opacity: 1, offset: 0.7 }, { opacity: 0 }], ms); };

// ------------------------------------------------------------------ input
const keys = new Set();
addEventListener('keydown', e => {
  if (tape) { tapeKey(e); return; }
  if (!playing) return;
  usingPad = false;
  if (Object.values(set.keys).includes(e.code)) e.preventDefault();
  if (!e.repeat && e.code === set.keys.camera) camMode = (camMode + 1) % 3;
  if (!e.repeat && (e.code === set.keys.pause || e.code === 'Escape')) pause();
  keys.add(e.code);
});
addEventListener('keyup', e => keys.delete(e.code));
addEventListener('blur', () => keys.clear());
let padWas = {}, boxHeld = false;
const findPad = () => { try { return [...navigator.getGamepads()].find(Boolean); } catch { return null; } };   // the frame may not allow controllers
function pollPad() {
  const pad = findPad(); if (!pad) return;
  const was = sony; sony = /054c|playstation|dualsense|dualshock/i.test(pad.id); if (was !== sony) help();
  if (waiting?.kind === 'pad') { const i = pad.buttons.findIndex(b => b.pressed); if (i < 0) waiting.armed = true; else if (waiting.armed) bind('pad', i); }
}
function read() {
  const K = id => keys.has(set.keys[id]) ? 1 : 0;
  let x = K('right') - K('left'), y = K('up') - K('down'), sx = K('sright') - K('sleft'), sy = K('sup') - K('sdown');
  let bits = BITS.reduce((n, id, i) => n | K(id) << i, 0); boxHeld = !!K('box');
  const pad = findPad();
  if (pad) {
    const B = id => { const b = pad.buttons[set.pad[id]]; return b && (b.pressed || b.value > 0.3) ? 1 : 0; }, dz = v => Math.abs(v) < 0.18 ? 0 : v;
    if (dz(pad.axes[0]) || dz(pad.axes[1])) { x = pad.axes[0]; y = -pad.axes[1]; usingPad = true; }
    if (dz(pad.axes[2]) || dz(pad.axes[3])) { sx = pad.axes[2]; sy = -pad.axes[3]; usingPad = true; }
    const free = i => !Object.values(set.pad).includes(i) && pad.buttons[i]?.pressed;   // the D-pad doubles as the right stick
    if (free(12) || free(13)) { sx = 0; sy = free(12) ? 1 : -1; usingPad = true; }
    const p = BITS.reduce((n, id, i) => n | B(id) << i, 0); if (p) usingPad = true; bits |= p; if (B('box')) boxHeld = true;
    if (B('camera') && !padWas.c) camMode = (camMode + 1) % 3; if (B('pause') && !padWas.p) pause(); padWas = { c: B('camera'), p: B('pause') };
  }
  const n = Math.hypot(x, y); if (n > 1) { x /= n; y /= n; }
  // The camera's view of up and right, back in game space.
  cam.getWorldDirection(d); const l = Math.hypot(d.x, d.z) || 1, fx = d.x / l, fz = -d.z / l, rx = -d.z / l, rz = -d.x / l;
  return [rx * x + fx * y, rz * x + fz * y, sx, sy, rx * sx + fx * sy, rz * sx + fz * sy, bits];
}

// ------------------------------------------------------------------ loop
let game, playing = false, paused = false, figs = [], roster = [], camMode = 0, swing = -1, last = 0, acc = 0, state = null, prevState = null, demo = true, practice = false, full = false, score = '', lesson = null, lessonIs = '', lessons = [], fresh = false;
const look = new T.Vector3(0, 1.2, -4.5);
court(); drawBoard(0, 0); cam.position.set(12, 6, -13);

function start(person, alone = false, teach = false) {
  demo = !person; practice = alone; lesson = teach ? [0, 0, 0, 0] : null; lessonIs = ''; const size = +$('mode').value;
  const spec = roster5.slots[roster5.main], mates = [+$('mate').value, +$('mate2').value].slice(0, size === 2 ? 1 : 2);
  full = !alone && size === 5; showCourt(full);
  roster = JSON.parse(teach ? game.Teach(spec) : game.Start(Math.random() * 1e6 | 0, spec, alone ? 1 : size, alone ? '' : mates.join(), person ? +$('diff').value : 1, +$('quarter').value));
  figs.forEach(f => f.dispose()); figs = roster.map(p => new Figure(p));
  state = prevState = game.State(); acc = 0; score = ''; overAt = 0; keys.clear();
  // The demo behind the menus restarts by itself, which must not close Settings or the welcome.
  const inSettings = demo && !($('settings').hidden && $('welcome').hidden);
  $('locker').hidden = true; if (!demo) $('settings').hidden = $('welcome').hidden = true; who();
  for (const t of [0, 1]) $('n' + t).textContent = full ? ['Home', 'Away'][t] : roster.filter(p => p.team === t).map(p => p.name).join(' + ');
  $('bug').classList.toggle('alone', alone); $('pmenu').hidden = true;
  $('hud').classList.toggle('teach', teach); $('lesson').hidden = !teach;
  $('hud').hidden = demo; $('menu').hidden = person || inSettings; $('over').hidden = true; playing = person; paused = false; camMode = 0; swing = -1;
  if (!inSettings) document.activeElement?.blur?.();
}
function pause() { if (tape) return; paused = !paused; $('pmenu').hidden = !paused; $('skip').hidden = !lesson; $('replay').hidden = !!lesson; say($('call'), paused ? 'PAUSED' : 'PLAY', paused ? 6e5 : 500); }
const esc = t => t.replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
function boxTable() {
  const rows = JSON.parse(game.BoxScore()), head = ['Player', 'PTS', 'FG', full ? '3PT' : '2PT', ...(full ? ['FT'] : []), 'REB', 'AST', 'STL', 'BLK', 'TO', full ? 'PF' : 'DNK', '+/-'];
  return `<thead><tr>${head.map(h => `<th>${h}</th>`).join('')}</tr></thead><tbody>${rows.map((r, i) => `<tr><td>${esc(roster[i].name)}, ${roster[i].label}${i ? '' : ' (you)'}</td>${[r[0], `${r[1]}/${r[2]}`, `${r[3]}/${r[4]}`, ...(full ? [`${r[12]}/${r[13]}`] : []), r[5], r[6], r[7], r[8], r[9], full ? r[14] : r[10], r[11]].map(v => `<td>${v}</td>`).join('')}</tr>`).join('')}</tbody>`;
}
function finish() {
  if (!playing) return; playing = false;
  const won = state[7] > state[8];
  $('result').textContent = `${won ? 'You win' : 'You lose'} ${state[7]}\u2013${state[8]}`;
  $('box').innerHTML = boxTable(); $('boxwrap').hidden = false; $('again').textContent = 'Rematch'; reward(); drawClips();
  $('hud').hidden = true; $('over').hidden = false; $('box').classList.toggle('tight', full); $('again').focus({ preventScroll: true });
}
/** Pay out the game just played and show what it earned. */
function reward() {
  const r = JSON.parse(game.Finish(roster5.slots[roster5.main])); roster5.slots[roster5.main] = r.spec; saveRoster();
  if (!practice) $('box').querySelectorAll('tbody tr')[r.mvp].firstElementChild.insertAdjacentHTML('beforeend', ' <b class="new">MVP</b>');
  $('gain').innerHTML = `<h2>+${r.xp} XP, level ${r.level}${r.level > r.from ? ` <span class="new">Level up: ${r.points} attribute points to spend in the Locker</span>` : ''}</h2>${xpBar(r)}${r.won.map(w => `<div class="new">New badge, ${w}</div>`).join('')}<div class="badges">${practice ? '' : r.badges.map(badge).join('')}</div>`;
}
const xpBar = r => `<div class="xp"><u style="width:${r.need ? r.into / r.need * 100 : 100}%"></u></div><p>${r.need ? `${r.into} of ${r.need} XP to the next level` : 'Top level'}</p>`;
const badge = b => `<div class="badge"><b>${b.name}</b><span>${b.next ? `${b.have} of ${b.next} ${b.unit}` : `${b.have} ${b.unit}`}</span><i>${b.tier ? b.tierName : ''}</i></div>`;
/** Leaving a game early pays nothing. Shootaround has no end, so leaving it is how it ends. */
function leave() {
  if (lesson) { taught(); start(false); return; }
  if (!practice) { start(false); return; }
  paused = false; playing = false; $('hud').hidden = true; $('over').hidden = false; $('boxwrap').hidden = $('clips').hidden = true;
  const [, m, a] = JSON.parse(game.BoxScore())[0]; $('result').textContent = `Shootaround: ${m} of ${a}`; $('again').textContent = 'Keep shooting'; reward(); paused = true; $('again').focus();
}
$('leave').onclick = leave; $('resume').onclick = () => { document.activeElement.blur(); pause(); };
function step() {
  const inp = read(); iconHeld = !!(inp[6] & 128); prevState = state; game.Tick(!demo, ...inp); state = game.State();
  const ev = game.Events(); if (ev) for (const line of ev.split('\n')) if (line) { const [t, p, w, x] = line.split('|'); if (!demo || EV[t] === 'Net') onEvent(+t, +p, +w, demo ? '' : x); }
  if (lesson) follow();
  if (state[4] === 3 && !overAt) overAt = performance.now(); 
}
// ------------------------------------------------------------------ replay and photo mode
let tape = null, grab = null;
const TIP = $('ttip').textContent, FR = 50;   // numbers per player in a recorded frame, after the ball's three
function drawClips() { const c = JSON.parse(game.Clips()); $('clips').hidden = !c.length; $('clips').innerHTML = `<span>Highlights</span>${c.map(([n], i) => `<button class="quiet" data-c="${i}">${esc(n)}</button>`).join('')}`; }
function openTape(i) {
  const data = game.Clip(i), size = 3 + FR * roster.length, n = data.length / size; if (n < 2) return;
  const [name, star] = i < 0 ? ['Last play', -1] : JSON.parse(game.Clips())[i];
  tape = { data, size, n, star, at: 0, on: true, yaw: 2.4, pitch: 0.42, dist: 7.5, x: 0, z: 0, y: 0, from: $('hud').hidden ? 'over' : 'hud' };
  $('ttip').textContent = TIP; keys.clear(); $('tapename').textContent = name; $('scrub').max = n - 1; $('tplay').textContent = 'Pause'; $('tfilter').value = 'none'; $('view').style.filter = ''; $('tspeed').value = i < 0 ? '1' : '0.5';
  $('hud').hidden = $('over').hidden = true; $('tape').hidden = false; $('tape').classList.remove('bare'); $('tplay').focus();
}
function closeTape() { const from = tape.from; tape = null; keys.clear(); $('tape').hidden = true; $('view').style.filter = ''; $(from).hidden = false; $(from === 'hud' ? 'replay' : 'again').focus({ preventScroll: true }); }
function tapeKey(e) {
  if (/^Key[WASDH]$/.test(e.code)) e.preventDefault();   // or a letter would pick an option in a list
  if (e.code === 'Escape') closeTape();
  else if (e.code === 'KeyH' && !e.repeat) $('tape').classList.toggle('bare');
  else if (['KeyW', 'KeyA', 'KeyS', 'KeyD'].includes(e.code)) keys.add(e.code);
}
/** One recorded moment in the layout the figures read, between two frames when the play is slowed down. */
function tapeFrame(dt) {
  const { data: D, size, n } = tape;
  if (tape.on) { tape.at += dt * 60 * $('tspeed').value; if (tape.at >= n - 1) tape.at = 0; $('scrub').value = tape.at; }
  const i = Math.min(n - 2, tape.at | 0), t = tape.at - i, get = k => D[i * size + k] + (D[(i + 1) * size + k] - D[i * size + k]) * t, q = new Array(HEAD + PER * roster.length).fill(0);
  for (let k = 0; k < 3; k++) q[k] = get(k);
  roster.forEach((_, p) => { const f = 3 + FR * p, o = HEAD + PER * p; q[o] = D[i * size + f]; q[o + 5] = D[i * size + f + 1]; for (let k = 0; k < 48; k++) q[o + 6 + k] = get(f + 2 + k); });
  return q;
}
/** The free camera circles the player to watch, or the ball, and can be pushed away from them. */
function tapeCam(q, dt) {
  const K = c => keys.has(c) ? 1 : 0, pad = findPad(), ax = i => pad && Math.abs(pad.axes[i]) > 0.18 ? pad.axes[i] : 0, sin = Math.sin(tape.yaw), cos = Math.cos(tape.yaw);
  const r = (K('KeyD') - K('KeyA') + ax(0)) * dt * 5, f = (K('KeyW') - K('KeyS') - ax(1)) * dt * 5;
  tape.x = Math.max(-9, Math.min(9, tape.x + r * cos - f * sin)); tape.z = Math.max(-14, Math.min(14, tape.z - r * sin - f * cos)); tape.yaw -= ax(2) * dt * 2; tape.pitch = Math.max(0.04, Math.min(1.5, tape.pitch + ax(3) * dt * 1.5));
  const k = HEAD + PER * tape.star, bx = tape.star < 0 ? q[0] : q[k + 6], bz = tape.star < 0 ? q[2] : q[k + 8], by = tape.star < 0 ? 1.4 : Math.max(1.2, q[k + 7] + 0.3);
  b.set(bx + tape.x, by, -bz + tape.z); a.set(b.x + sin * Math.cos(tape.pitch) * tape.dist, b.y + Math.sin(tape.pitch) * tape.dist, b.z + cos * Math.cos(tape.pitch) * tape.dist); a.y = Math.max(0.15, a.y);
}
$('tape').onpointerdown = e => { if (e.target.closest('.panel')) return; grab = [e.clientX, e.clientY]; $('tape').setPointerCapture(e.pointerId); };
$('tape').onpointermove = e => { if (!grab || !tape) return; tape.yaw -= (e.clientX - grab[0]) * 0.006; tape.pitch = Math.max(0.04, Math.min(1.5, tape.pitch + (e.clientY - grab[1]) * 0.005)); grab = [e.clientX, e.clientY]; };
$('tape').onpointerup = $('tape').onpointercancel = () => { grab = null; };
$('tape').onwheel = e => { if (tape) tape.dist = Math.max(1.5, Math.min(18, tape.dist * Math.exp(e.deltaY * 0.001))); };
const hold = on => { tape.on = on; $('tplay').textContent = on ? 'Pause' : 'Play'; };
$('tplay').onclick = () => hold(!tape.on); $('scrub').oninput = e => { hold(false); tape.at = +e.target.value; }; $('tdone').onclick = closeTape;
$('tfilter').onchange = e => { $('view').style.filter = e.target.value; };
$('replay').onclick = () => openTape(-1); $('clips').onclick = e => { const c = e.target.dataset.c; if (c !== undefined) openTape(+c); };
let downloads = null; $('tsnap').hidden = true;
window.claude?.use?.('downloads').then(d => { downloads = d; $('tsnap').hidden = !d; }).catch(() => {});
$('tsnap').onclick = async () => {
  renderer.render(scene, cam); const v = $('view'), c = document.createElement('canvas'), g = c.getContext('2d'); c.width = v.width; c.height = v.height; g.filter = $('tfilter').value; g.drawImage(v, 0, 0);
  try { await downloads.save({ filename: 'street-ball.png', data: await new Promise(r => c.toBlob(r, 'image/png')) }); $('ttip').textContent = 'Picture saved.'; } catch { $('ttip').textContent = 'The picture was not saved.'; }
};

// ------------------------------------------------------------------ tutorial
/** Read where the lesson is up to. Some lessons bring other players, so the figures may need building again. */
function follow() {
  lesson = game.Lesson();
  if (lesson[3]) { roster = JSON.parse(game.Players()); figs.forEach(f => f.dispose()); figs = roster.map(p => new Figure(p)); state = prevState = game.State(); }
}
const jumpKey = () => usingPad ? 'D-pad up' : K_('sup'), lowKey = () => usingPad ? P_('stance') : K_('sdown');
function drawLesson() {
  const [n, count, passed] = lesson, l = lessons[n]; if (!l) { endLessons(); return; }
  const is = [n, count, usingPad, sony].join(); if (is === lessonIs) return; lessonIs = is;
  const word = id => ({ move: usingPad ? 'LS' : K_('up') + K_('left') + K_('down') + K_('right'), moves: usingPad ? 'RS' : `${K_('sleft')} ${K_('sdown')} ${K_('sright')}`, up: usingPad ? 'RS up' : K_('sup'), jump: jumpKey(), low: lowKey() })[id] ?? hint(id), el = $('lesson').children;
  el[0].textContent = `Lesson ${n + 1} of ${lessons.length}`; el[1].textContent = passed ? 'Nice' : l.title;
  el[2].innerHTML = l.text.replace(/{(\w+)}/g, (_, id) => `<kbd>${esc(word(id))}</kbd>`); el[3].innerHTML = Array.from({ length: l.need }, (_, i) => `<i${i < count ? ' class="on"' : ''}></i>`).join('');
}
/** Remember that the tutorial was offered. True the first time. */
function taught() { const first = !store.get('sb-taught', false); store.set('sb-taught', true); return first; }
function endLessons() { const first = taught(); start(false); if (first) { fresh = true; openLocker(); } }
$('skip').onclick = () => { game.SkipLesson(); follow(); pause(); };
$('teach').onclick = $('reteach').onclick = () => { ac ??= new (window.AudioContext || window.webkitAudioContext)(); ac.resume(); start(true, true, true); };
$('noteach').onclick = () => { taught(); $('welcome').hidden = true; $('menu').hidden = false; $('play').focus(); };

let overAt = 0, iconHeld = false;
function hud(q, w, h) {
  const s = `${state[7]}-${state[8]}`; if (s !== score) { score = s; $('s0').textContent = state[7]; $('s1').textContent = state[8]; drawBoard(state[7], state[8]); }
  if (demo) return;
  if (lesson) { drawLesson(); if (demo) return; }
  const me = state[10], k = HEAD + PER * me, mine = state[5] === roster[me].team, warn = mine && state[6];
  const time = v => `${Math.floor(Math.ceil(v) / 60)}:${String(Math.ceil(v) % 60).padStart(2, '0')}`;
  const mid = full ? `${state[12] > 4 ? 'OT' : 'Q' + state[12]}  ${time(state[13])}   ${state[4] === 4 ? 'FREE THROW' : state[4] === 0 ? 'CHECK BALL' : Math.ceil(state[14])}` : practice ? 'SHOOTAROUND' : warn ? 'TAKE IT BACK' : state[4] === 0 ? 'CHECK BALL' : mine ? 'YOUR BALL' : 'DEFENSE'; $('mid').textContent = mid; $('mid').classList.toggle('warn', !!warn);
  $('myname').textContent = roster[me].name; $('mybuild').textContent = `${roster[me].label}, ${roster[me].ovr}`; $('stam').style.width = state[k + 2] * 100 + '%';
  const h_ = hint, tip = state[4] === 4 ? (state[3] === me ? `Hold ${h_('shoot')}, release in the green` : 'Free throw') : !practice && state[4] === 1 && state[17] ? `${jumpKey()} rebound, hold ${lowKey()} to box out` : practice && state[3] !== me ? `${h_('pass')} get the ball back, ${h_('pause')} pause or leave` : mine ? (state[3] === me ? `${h_('shoot')} shoot, ${h_('pass')} pass, ${usingPad ? 'RS' : 'arrows'} dribble, ${h_('sprint')} + ${usingPad ? 'RS up' : h_('sup')} dunk` : `${h_('pass')} call for ball`) : `${h_('shoot')} steal, ${h_('lob')} block, hold ${lowKey()} to stay low, ${h_('pass')} switch`;
  if ($('keys').textContent !== tip) $('keys').textContent = tip;
  const live = $('live'); if (live.hidden === boxHeld) { live.hidden = !boxHeld; if (boxHeld) live.firstElementChild.innerHTML = boxTable(); }
  // While icon pass is held, each teammate wears the button that throws to them.
  let icons = ''; if (state[3] === me && iconHeld) { let n = 0; roster.forEach((p, i) => { if (p.team !== roster[me].team || i === me) return; const j = HEAD + PER * i; a.set(q[j + 15], q[j + 16] + 0.45, -q[j + 17]).project(cam); icons += `<b style="left:${(a.x * 0.5 + 0.5) * w}px;top:${(-a.y * 0.5 + 0.5) * h}px">${hint(['pass', 'bounce', 'shoot', 'lob'][n++])}</b>`; }); }
  if (icons || $('icons').firstChild) $('icons').innerHTML = icons;
  const m = state[k + 3], el = $('meter');
  if (m > 0) {
    a.set(q[k + 6 + 9], q[k + 7 + 9], -q[k + 8 + 9]).project(cam); el.style.display = 'block'; el.style.left = (a.x * 0.5 + 0.5) * w + 34 + 'px'; el.style.top = (-a.y * 0.5 + 0.5) * h + 'px';
    const Y = v => v / 1.3 * 100, g = state[k + 4]; $('fill').style.height = Math.min(100, Y(m)) + '%'; $('green').style.bottom = Y(1 - g) + '%'; $('green').style.height = Y(2 * g) + '%';
  } else el.style.display = 'none';
  if (state[9] < 0.03) say($('say'), game.Feedback(), 1200);
}
// Behind the play, looking straight at the basket being attacked. When a full-court game changes ends, the camera
// swings round the open side instead of cutting through the players.
function baseline(x, z) {
  // Where there is no room left to back off, it rises and looks down instead.
  const lift = z => Math.max(0, Math.min(1, full ? (z - 21) / 3.5 : (z - 9) / 4));
  const near = (x, z) => { const tz = z < 9 ? z * 0.45 : z - 4.95 + (full ? 2.2 * lift(z) : 0); return [x * 0.55, tz, x * -0.2, Math.max(13.5, Math.min(full ? LEN + 4.5 : 19.5, z + 7.5)) - tz]; };
  const p = near(x, z), q = near(-x, LEN - z), k = swing * swing * (3 - 2 * swing), mix = (u, v) => u + (v - u) * k;
  const tx = mix(p[0], -q[0]), tz = mix(p[1], LEN - q[1]), ox = mix(p[2], q[2]), oz = mix(p[3], q[3]), c = Math.cos(k * Math.PI), s = Math.sin(k * Math.PI), edge = mix(lift(z), lift(LEN - z));
  b.set(tx, 1.4 - 0.5 * edge, -tz); a.set(tx + ox * c + oz * s, 5.2 + 0.6 * edge, -(tz + oz * c - ox * s));
}
function frame(now) {
  requestAnimationFrame(frame);
  const w = innerWidth, h = innerHeight, dt = Math.min(0.1, (now - last) / 1000); last = now;
  if (renderer.w !== w || renderer.h !== h) { renderer.w = w; renderer.h = h; renderer.setPixelRatio(Math.min(devicePixelRatio, 2)); renderer.setSize(w, h, false); cam.aspect = w / h; cam.fov = w < h ? 68 : 46; cam.updateProjectionMatrix(); }
  if (!state) { renderer.render(scene, cam); return; }
  pollPad();
  if (!paused && !lockOn && !tape) { acc += dt; while (acc >= 1 / 60) { step(); acc -= 1 / 60; } }
  if (overAt && !tape && now - overAt > 2600) { overAt = 0; if (demo) start(false); else finish(); }
  const t = acc * 60, q = tape ? tapeFrame(dt) : state.map((v, i) => i < 3 || i >= HEAD && (i - HEAD) % PER > 5 ? prevState[i] + (v - prevState[i]) * t : v);
  figs.forEach((f, i) => f.update(q, HEAD + PER * i, !demo && !tape && i === q[10]));
  ballMesh.position.set(q[0], q[1], -q[2]); ballMesh.rotation.x += (state[2] - prevState[2]) * 6 + 0.02; ballMesh.rotation.z -= (state[0] - prevState[0]) * 6;
  netKick *= Math.exp(-dt * 6); for (const n of [net, farNet]) { const k = (n === farNet) === kickFar ? netKick : 0; n.scale.set(1 - k * 0.12, 1 + k * 0.14, 1 - k * 0.12); n.position.y = -k * 0.14 * 3.05; }
  const lit = full ? Math.max(3, Math.min(LEN - 3, q[2])) : 5; sun.position.set(9, 16, -9 - lit); sun.target.position.set(0, 0, -lit);

  const k = HEAD + PER * (demo ? 0 : q[10]), px = q[k + 6], pz = q[k + 8], bx = q[0], bz = q[2];
  swing = swing < 0 ? state[11] ? 1 : 0 : Math.max(0, Math.min(1, swing + (state[11] ? dt : -dt) / 0.9));
  const own = HEAD + PER * q[3];
  if (camMode === 0) q[3] < 0 ? baseline(bx, bz) : baseline(q[own + 6], q[own + 8]);
  else if (camMode === 2 && full) { const z = Math.max(2.5, Math.min(LEN - 2.5, bz)); a.set(13.2, 6.4, -z); b.set(-0.6 + bx * 0.25, 1, -z); }
  else if (camMode === 2) { a.set(9.4 + bx * 0.12, 4.7, -(10.4 + bz * 0.16)); b.set(bx * 0.5 - 0.2, 1.35, -(1.5 + bz * 0.42)); }
  else {
    // Behind the player, looking at the basket the offense is attacking.
    const f = state[11] ? -1 : 1, end = v => state[11] ? LEN - v : v, x = px * f, z = end(pz), l = Math.hypot(x, z) || 1, uz = Math.max(0.25, z / l), keep = 1 - 0.65 * Math.min(1, 9 / l);
    a.set((x + x / l * 5.2) * f, 3.1, -end(z + uz * 5.2)); b.set(x * keep * f, 1.7, -end(z * keep));
  }
  a.sub(b); a.x *= set.zoom; a.z *= set.zoom; a.y *= set.high * set.zoom; a.add(b);
  if (camMode === 0) a.z = -Math.max(full ? -4.5 : 0, Math.min(full ? LEN + 4.5 : 19.5, -a.z));
  if (tape) tapeCam(q, dt);
  if (lockOn) lockCam(now, dt);
  const s = tape ? 1 - Math.exp(-dt * 12) : lockOn ? 1 - Math.exp(-dt * 7) : 1 - Math.exp(-dt * (camMode === 1 ? 5 : camMode === 0 ? swing > 0 && swing < 1 ? 7 : 4.5 : 2.6)); cam.position.lerp(a, s); look.lerp(b, s); shake *= Math.exp(-dt * 7);
  cam.lookAt(look); if (!matchMedia('(prefers-reduced-motion: reduce)').matches) cam.position.y += Math.sin(now / 17) * 0.05 * shake;
  camMode === 0 && !tape && !lockOn ? clearView(cam.position.x, -cam.position.z) : clearView(0, full ? LEN / 2 : 0);
  cam.updateMatrixWorld();
  if (!tape) hud(q, w, h); renderer.render(scene, cam);
}
requestAnimationFrame(frame);

// ------------------------------------------------------------------ Locker
roster5 = { main: 0, slots: [] };
let lockOn = false, tab = 0, sel = 0, doll = null, dollSpec = '', near = 0, aimY = 1.02, spin = null, turning = false, turn = 0, lists;
const F = { name: 1, arch: 2, body: 3, h: 4, w: 5, ws: 6, sh: 7, skin: 8, top: 9, shorts: 10, shoes: 11, band: 12 };
function loadRoster(text) { const l = game.LoadRoster(text).split('\n'); roster5 = { main: +l[0], slots: l.slice(1).map(x => x === '-' ? null : x) }; }
function saveRoster() { loadRoster([roster5.main, ...roster5.slots.map(x => x ?? '-')].join('\n')); store.set('sb-roster', [roster5.main, ...roster5.slots.map(x => x ?? '-')].join('\n')); who(); }
function who() { chem(); const f = roster5.slots[roster5.main].split(';'); $('who').textContent = `${f[1]}, ${LABELS[f[2]]}`; }
function change(field, value) { const f = roster5.slots[sel].split(';'); f[F[field]] = value; roster5.slots[sel] = game.Fix(f.join(';')); saveRoster(); }
const hex = c => '#' + c.toString(16).padStart(6, '0');
function drawLocker(keepOpts) {
  [0, 1, 2, 3].forEach(i => $('t' + i).classList.toggle('on', i === tab));
  $('slots').innerHTML = roster5.slots.map((s, i) => { const f = s?.split(';'); return `<button class="slot${i === sel ? ' on' : ''}" data-i="${i}">${s ? `${esc(f[1])}${i === roster5.main ? ' (main)' : ''}<small>${LABELS[f[2]]}, ${(x => `${x.overall} overall, level ${x.level}`)(JSON.parse(game.Describe(s)))}</small>` : 'Empty slot<small>Create a player</small>'}</button>`; }).join('');
  if (keepOpts) return;
  const s = roster5.slots[sel], f = s.split(';'), d = JSON.parse(game.Describe(s)), o = $('opts');
  const range = (id, label, [lo, hi], v, unit) => `<div class="row"><label for="r-${id}">${label}</label><span><b id="v-${id}">${v}${unit}</b><input type="range" id="r-${id}" data-f="${id}" data-u="${unit}" min="${lo}" max="${hi}" value="${v}"></span></div>`;
  const sw = (id, label, list) => `<div>${label}</div><div class="swatches">${list.map((c, i) => `<button data-s="${id}" data-v="${i}" class="${+f[F[id]] === i ? 'on' : ''}" style="background:${hex(c)}" aria-label="${label} ${i + 1}"></button>`).join('')}</div>`;
  if (tab === 0) o.innerHTML = `${fresh ? '<p class="new">Now make your player: choose a name, archetype and body. The other tabs change the build and the look.</p>' : ''}<h2>Player</h2><div class="row"><label for="nm">Name</label><input type="text" id="nm" maxlength="14" value="${esc(f[1])}"></div>
    <div class="row"><label for="ar">Archetype</label><select id="ar">${LABELS.map((l, i) => `<option value="${i}"${+f[2] === i ? ' selected' : ''}>${l}</option>`).join('')}</select></div>
    <div class="row"><label for="bt">Body</label><select id="bt"><option value="0">Male</option><option value="1"${f[3] === '1' ? ' selected' : ''}>Female</option></select></div>
    <p>Changing the archetype or body spends the points again. Level, badges and record stay.</p>
    <button id="mk"${sel === roster5.main ? ' disabled' : ''}>${sel === roster5.main ? 'This is your main player' : 'Make main player'}</button><button id="del" class="quiet"${roster5.slots.filter(Boolean).length < 2 ? ' disabled' : ''}>Delete player</button>`;
  else if (tab === 1) o.innerHTML = `<h2>${d.left} points left, ${d.overall} overall</h2>${range('h', 'Height', d.height, f[4], ' cm')}${range('w', 'Weight', d.weight, f[5], ' kg')}${range('ws', 'Wingspan', d.wingspan, f[6], ' cm')}${range('sh', 'Shoulders', [0, 100], f[7], '')}
    ${d.attributes.map((x, i) => `<div class="attr"><span>${lists.names[i]}</span><button data-a="${i}" data-by="-1" aria-label="Take a point from ${lists.names[i]}">-</button><span class="bar"><i style="width:${x[2]}%"></i><u style="width:${x[1]}%"></u></span><button data-a="${i}" data-by="1" aria-label="Add a point to ${lists.names[i]}">+</button><b>${x[1]}</b></div>`).join('')}
    <button id="auto" class="quiet">Spend points for me</button>`;
  else if (tab === 3) { const R = d.record; o.innerHTML = `<h2>Level ${d.level}</h2>${xpBar(d)}<h2>Record against the CPU</h2><table id="rec"><tr><th>Mode</th><th>W-L</th><th>PTS</th><th>REB</th><th>AST</th></tr>${['2v2', '3v3', '5v5'].map((m, i) => { const [w, l, p, r, a] = R.slice(i * 5, i * 5 + 5), n = w + l, per = v => n ? (v / n).toFixed(1) : '-'; return `<tr><td>${m}</td><td>${w}-${l}</td><td>${per(p)}</td><td>${per(r)}</td><td>${per(a)}</td></tr>`; }).join('')}</table><h2 style="margin-top:16px">Badges</h2>${d.badges.map(badge).join('')}<p style="margin-top:10px">Each tier adds 2 to the rating it belongs to, even past the cap.</p>`; }
  else o.innerHTML = `<h2>Look</h2>${sw('skin', 'Skin tone', lists.skins)}${sw('top', 'Top', lists.cloth)}${sw('shorts', 'Shorts', lists.cloth)}${sw('shoes', 'Shoes', lists.cloth)}<button id="hb" class="quiet">${f[12] === '1' ? 'Take off headband' : 'Wear headband'}</button>`;
}
$('slots').onclick = e => { const i = e.target.closest('button')?.dataset.i; if (i === undefined) return; sel = +i; if (!roster5.slots[sel]) { roster5.slots[sel] = game.NewPlayer(sel * 3 % 8, 0); saveRoster(); tab = 0; } drawLocker(); };
$('opts').onclick = e => {
  const t = e.target.closest('button'); if (!t) return; const keep = $('opts').scrollTop;
  if (t.dataset.a) { roster5.slots[sel] = game.Spend(roster5.slots[sel], +t.dataset.a, +t.dataset.by * (e.shiftKey ? 5 : 1)); saveRoster(); }
  else if (t.dataset.s) change(t.dataset.s, t.dataset.v);
  else if (t.id === 'hb') change('band', roster5.slots[sel].split(';')[12] === '1' ? 0 : 1);
  else if (t.id === 'auto') { roster5.slots[sel] = game.AutoSpend(roster5.slots[sel]); saveRoster(); }
  else if (t.id === 'mk') { roster5.main = sel; saveRoster(); }
  else if (t.id === 'del') { if (t.textContent !== 'Press again to delete') { t.textContent = 'Press again to delete'; return; } roster5.slots[sel] = null; if (roster5.main === sel) roster5.main = roster5.slots.findIndex(Boolean); sel = roster5.main; saveRoster(); }
  drawLocker(); $('opts').scrollTop = keep;
};
$('opts').oninput = e => { const t = e.target; if (t.dataset.f) { change(t.dataset.f, t.value); $('v-' + t.dataset.f).textContent = t.value + t.dataset.u; } };
$('opts').onchange = e => {
  const t = e.target;
  if (t.id === 'nm') change('name', t.value.replace(/[;\n]/g, ''));
  else if (t.id === 'ar' || t.id === 'bt') { roster5.slots[sel] = game.Rebuild(roster5.slots[sel], +$('ar').value, +$('bt').value); saveRoster(); }
  drawLocker();
};
[0, 1, 2, 3].forEach(i => $('t' + i).onclick = () => { tab = i; drawLocker(); });
$('close').onclick = () => { near = 0.8; aimY = tallness() * 0.9; }; $('full').onclick = () => { near = 0; aimY = 1.02; };
const tallness = () => +roster5.slots[sel].split(';')[4] / 100, farness = () => 4.2 - 3.3 * near;
// Drag to spin the player. Scroll to zoom on the spot under the mouse, so it stays there: face, hands or shoes.
$('view').addEventListener('pointerdown', e => { if (!lockOn) return; spin = e.clientX; turning = false; $('view').setPointerCapture(e.pointerId); });
$('view').addEventListener('pointermove', e => { if (spin === null) return; turn -= (e.clientX - spin) * 0.01; spin = e.clientX; });
for (const x of ['pointerup', 'pointercancel']) $('view').addEventListener(x, () => { spin = null; });
$('view').addEventListener('wheel', e => {
  if (!lockOn) return; e.preventDefault();
  const up = (1 - e.clientY / innerHeight * 2) * Math.tan(cam.fov * Math.PI / 360), was = farness();
  near = Math.max(0, Math.min(1, near - Math.max(-120, Math.min(120, e.deltaMode ? e.deltaY * 40 : e.deltaY)) * 0.0012));
  aimY = Math.max(1.02 - 0.94 * near, Math.min(1.02 + (tallness() * 0.93 - 1.02) * near, aimY + up * (was - farness())));
}, { passive: false }); $('rot').onclick = () => { turning = !turning; };
$('tolocker').onclick = () => openLocker();
function openLocker() { lockOn = true; tab = 0; near = 0; aimY = 1.02; sel = roster5.main; $('menu').hidden = true; $('locker').hidden = false; figs.forEach(f => f.g.visible = false); ballMesh.visible = false; drawLocker(); }
$('lockdone').onclick = () => { lockOn = fresh = false; $('locker').hidden = true; doll?.dispose(); doll = null; dollSpec = ''; ballMesh.visible = true; start(false); };
function lockCam(now, dt) {
  const s = roster5.slots[sel]; if (s !== dollSpec) { dollSpec = s; doll?.dispose(); doll = new Figure(JSON.parse(game.Describe(s)).look); }
  if (turning) turn += dt * 1.4;
  const x = 0, z = 6, sideways = innerWidth > 1000 ? 0.12 : 0.02; doll.update(game.Pose(s, x, z, 0.35 + turn, now / 1000), 0, false);
  a.set(x, aimY + 0.43 - 0.37 * near, -(z + farness())); b.set(x + sideways * (1 - 0.8 * near), aimY, -z);
}

const begin = () => { ac ??= new (window.AudioContext || window.webkitAudioContext)(); ac.resume(); start(true); };
const shoot = () => { ac ??= new (window.AudioContext || window.webkitAudioContext)(); ac.resume(); start(true, true); };
$('play').onclick = begin; $('again').onclick = () => practice ? shoot() : begin(); $('shoot').onclick = () => shoot(); $('back').onclick = () => start(false);
try {
  game = await boot(); lists = JSON.parse(game.Lists()); lessons = JSON.parse(game.Lessons()); loadRoster(store.get('sb-roster', ''));
  $('welcome').hidden = store.get('sb-taught', false);
  start(new URLSearchParams(location.search).has('play'));
  $('play').disabled = $('shoot').disabled = $('tolocker').disabled = false; $('play').textContent = 'Play';
  window.dh = { game, get state() { return state; }, keys, step };
} catch (e) { console.error(e); $('play').textContent = 'Could not load the game'; }
