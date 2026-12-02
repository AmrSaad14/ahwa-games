// Core domino rules shared by the server, the practice mode and the client UI.
// Double-six set: 28 tiles, identified by index 0..27.

export const TILES: ReadonlyArray<readonly [number, number]> = (() => {
  const t: [number, number][] = [];
  for (let a = 0; a <= 6; a++) for (let b = a; b <= 6; b++) t.push([a, b]);
  return t;
})();

/**
 * Every way to play, across all games, following how they are played in Egypt.
 * Domino: ffa2 (فردي), ffa3, ffa4, team (زوجي).
 * Tawla: tawla (عادة, regular backgammon), mahbousa (محبوسة), tawla31 (٣١).
 * Chess: one standard game, 5 minutes each plus 2 seconds a move.
 * Ludo: classic rules for 2, 3 or 4 players.
 * Plus جلبهار, chess at 1/3/10 minutes, and quick and master ludo.
 */
export type Mode = 'ffa2' | 'ffa3' | 'ffa4' | 'team'
  | 'tawla' | 'mahbousa' | 'tawla31' | 'gulbahar'
  | 'chess1' | 'chess3' | 'chess' | 'chess10'
  | 'ludo2' | 'ludo3' | 'ludo4' | 'ludoq2' | 'ludoq4' | 'ludom2' | 'ludom4'
  | 'basra2' | 'basra4' | 'tarneeb' | 'konkan2' | 'konkan3' | 'konkan4' | 'konkanT' | 'estimation';
export type GameId = 'domino' | 'tawla' | 'chess' | 'ludo' | 'estimation' | 'basra' | 'tarneeb' | 'konkan';
/** The games the app offers. Basra, tarneeb and konkan were taken out (their rules stay for old records). */
export const GAMES: GameId[] = ['domino', 'tawla', 'chess', 'ludo', 'estimation'];
/** The ways to play that the app offers, per game. */
export const GAME_MODES: Partial<Record<GameId, Mode[]>> & Record<'domino' | 'tawla' | 'chess' | 'ludo' | 'estimation', Mode[]> = {
  domino: ['ffa2', 'ffa3', 'ffa4', 'team'],
  tawla: ['tawla', 'mahbousa', 'tawla31', 'gulbahar'],
  chess: ['chess1', 'chess3', 'chess', 'chess10'],
  ludo: ['ludo2', 'ludo3', 'ludo4', 'ludoq2', 'ludoq4', 'ludom2', 'ludom4'],
  estimation: ['estimation'],
};
/** Every mode the rules engines understand (including ones no longer offered). */
const ALL_MODES: Record<GameId, Mode[]> = {
  domino: ['ffa2', 'ffa3', 'ffa4', 'team'],
  tawla: ['tawla', 'mahbousa', 'tawla31', 'gulbahar'],
  chess: ['chess1', 'chess3', 'chess', 'chess10'],
  ludo: ['ludo2', 'ludo3', 'ludo4', 'ludoq2', 'ludoq4', 'ludom2', 'ludom4'],
  basra: ['basra2', 'basra4'],
  tarneeb: ['tarneeb'],
  konkan: ['konkan2', 'konkan3', 'konkan4', 'konkanT'],
  estimation: ['estimation'],
};
export const MODES: Mode[] = GAMES.flatMap(g => GAME_MODES[g] ?? []);
export const MODE_PLAYERS: Record<Mode, number> = {
  ffa2: 2, ffa3: 3, ffa4: 4, team: 4,
  tawla: 2, mahbousa: 2, tawla31: 2, gulbahar: 2,
  chess1: 2, chess3: 2, chess: 2, chess10: 2,
  ludo2: 2, ludo3: 3, ludo4: 4, ludoq2: 2, ludoq4: 4, ludom2: 2, ludom4: 4,
  basra2: 2, basra4: 4,   // basra4: two teams, partners opposite
  tarneeb: 4,             // two teams, partners opposite
  konkan2: 2, konkan3: 3, konkan4: 4, konkanT: 4,   // konkanT: two teams, partners opposite
  estimation: 4,          // each for themselves
};
export const gameOf = (m: Mode): GameId => ((Object.keys(ALL_MODES) as GameId[]).find(g => ALL_MODES[g].includes(m)) ?? 'domino');
/** Tawla variants. */
export type TawlaVariant = 'aada' | 'mahbousa' | 'tawla31' | 'gulbahar';
export const tawlaVariant = (m: Mode): TawlaVariant => (m === 'tawla' ? 'aada' : (m as TawlaVariant));
/** Ludo variants: classic, quick (first pawn home wins, one pawn starts out), master (capture before going home). */
export type LudoVariant = 'classic' | 'quick' | 'master';
export const ludoVariant = (m: Mode): LudoVariant => (m.startsWith('ludoq') ? 'quick' : m.startsWith('ludom') ? 'master' : 'classic');
/** Chess clock per mode: minutes per player and seconds added per move. */
export const CHESS_TIME: Partial<Record<Mode, { min: number; inc: number }>> = { chess1: { min: 1, inc: 0 }, chess3: { min: 3, inc: 2 }, chess: { min: 5, inc: 2 }, chess10: { min: 10, inc: 5 } };
/** Domino plays to 51/101/151 points; tawla to 3/5/7 points (31 to 31); chess and ludo are one game. */
export const TARGETS = [51, 101, 151] as const;
export function targetOptions(m: Mode): readonly number[] {
  const g = gameOf(m);
  if (g === 'domino') return TARGETS;
  if (g === 'tawla') return m === 'tawla31' ? [31] : [3, 5, 7];
  return [1];
}
/** Egyptian defaults: 1 vs 1 and free-for-all to 101, partners to 151, tawla sets to 3, ٣١ to 31. */
export function defaultTarget(m: Mode): number {
  const g = gameOf(m);
  if (g === 'domino') return m === 'team' ? 151 : 101;
  if (g === 'tawla') return m === 'tawla31' ? 31 : 3;
  return 1;
}
export const HAND_SIZE = 7;

/** A hand dealt with 6 or more tiles of one number (a double counts once) isn't allowed: the tiles are dealt again. */
export const MAX_OF_A_NUMBER = 5;
/** The most doubles one player may be dealt: a hand with five or more doubles is dealt again (café rule). */
export const MAX_DOUBLES = 4;
export function crowdedHand(hand: number[]): boolean {
  if (hand.filter(i => TILES[i][0] === TILES[i][1]).length > MAX_DOUBLES) return true;
  for (let v = 0; v <= 6; v++) if (hand.filter(i => TILES[i][0] === v || TILES[i][1] === v).length > MAX_OF_A_NUMBER) return true;
  return false;
}

const shares = (a: number, b: number) => {
  const [x, y] = TILES[a], [u, v] = TILES[b];
  return x === u || x === v || y === u || y === v;
};
/** How many neighbours in the hand share a number (two 2s side by side, …). */
export function sameNeighbours(hand: number[]): number {
  let n = 0;
  for (let i = 1; i < hand.length; i++) if (shares(hand[i - 1], hand[i])) n++;
  return n;
}
/** The hand in a mixed order: tiles that share a number are kept apart as far as the tiles allow,
 * so a player's 2s (or 5s…) are never handed to them grouped together. */
export function spreadHand(hand: number[], rnd: () => number = Math.random): number[] {
  let best = hand.slice(), bestN = sameNeighbours(best);
  for (let t = 0; t < 40 && bestN > 0; t++) {
    const pool = shuffled(hand, rnd), out: number[] = [];
    while (pool.length) {
      const prev = out[out.length - 1];
      let k = prev === undefined ? 0 : pool.findIndex(x => !shares(prev, x));
      if (k < 0) k = 0;
      out.push(pool.splice(k, 1)[0]);
    }
    const n = sameNeighbours(out);
    if (n < bestN) { best = out; bestN = n; }
  }
  return best;
}
/** Where a drawn tile goes: a gap whose neighbours share no number with it (the end when none is free). */
export function insertSpread(hand: number[], id: number, rnd: () => number = Math.random): void {
  const ok: number[] = [];
  for (let i = 0; i <= hand.length; i++) {
    if ((i === 0 || !shares(hand[i - 1], id)) && (i === hand.length || !shares(hand[i], id))) ok.push(i);
  }
  const at = ok.length ? ok[Math.floor(rnd() * ok.length)] : hand.length;
  hand.splice(at, 0, id);
}

export type End = 'L' | 'R' | 'C';
/** One tile on an arm of the line: [tileId, inner value (touching), outer value (open)]. */
export type ArmTile = [number, number, number];

export interface Line {
  f: number | null;              // first tile id (the spinner in the middle)
  fo: [number, number] | null;   // its orientation: fo[0] faces left, fo[1] faces right
  L: ArmTile[];
  R: ArmTile[];
}

export const newLine = (): Line => ({ f: null, fo: null, L: [], R: [] });
export const isDouble = (id: number) => TILES[id][0] === TILES[id][1];
export const pips = (id: number) => TILES[id][0] + TILES[id][1];
export const pipSum = (ids: readonly number[]) => ids.reduce((s, id) => s + pips(id), 0);

export function leftVal(l: Line): number {
  return l.L.length ? l.L[l.L.length - 1][2] : (l.fo as [number, number])[0];
}
export function rightVal(l: Line): number {
  return l.R.length ? l.R[l.R.length - 1][2] : (l.fo as [number, number])[1];
}

/** Which ends a tile can be placed on. Empty array means it doesn't fit. */
export function endsFor(l: Line, id: number): End[] {
  if (l.f === null) return ['C'];
  const [a, b] = TILES[id];
  const lv = leftVal(l), rv = rightVal(l);
  const out: End[] = [];
  if (a === lv || b === lv) out.push('L');
  if (a === rv || b === rv) out.push('R');
  return out;
}

export const canPlay = (l: Line, hand: readonly number[]) => hand.some(id => endsFor(l, id).length > 0);

/** Places a tile. Throws if the move is illegal. */
export function place(l: Line, id: number, end: End): void {
  const ends = endsFor(l, id);
  if (!ends.includes(end)) throw new Error('illegal_move');
  const [a, b] = TILES[id];
  if (end === 'C') { l.f = id; l.fo = [a, b]; return; }
  const v = end === 'L' ? leftVal(l) : rightVal(l);
  l[end].push([id, v, a === v ? b : a]);
}

/** Every tile id currently on the table. */
export function lineTiles(l: Line): number[] {
  if (l.f === null) return [];
  return [l.f, ...l.L.map(x => x[0]), ...l.R.map(x => x[0])];
}

export function shuffled<T>(arr: T[], rnd: () => number = Math.random): T[] {
  const a = arr.slice();
  for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(rnd() * (i + 1)); [a[i], a[j]] = [a[j], a[i]]; }
  return a;
}

/** Partners: the domino team game, four-player basra and tarneeb (seats 0 and 2 against 1 and 3). */
export const isTeamMode = (mode: Mode) => mode === 'team' || mode === 'basra4' || mode === 'tarneeb' || mode === 'konkanT';
export const teamOf = (mode: Mode, seat: number) => (isTeamMode(mode) ? seat % 2 : seat);
export const teamCount = (mode: Mode) => (isTeamMode(mode) ? 2 : MODE_PLAYERS[mode]);
