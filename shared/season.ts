// The season pass: a 45-day track of 30 tiers. Every game, mission and daily reward earns season points (SP);
// every 150 SP opens the next tier. Each tier has a free reward and a premium one; the premium track is opened
// for the season with a Google Play purchase (299 EGP) only, and every premium reward is a skin the shop never
// sells. Seasons run 45 days from 1 December 2026 (Cairo days). The calendar month (seasonOf) is still what the
// monthly races (player of the month, leagues, titles) follow.
import { cairoDay } from './gifts';

export const SEASON_TIERS = 30;
export const SP_PER_TIER = 150;
/** How long a season-pass season lasts, in days, and the Cairo day the first 45-day season started. */
export const PASS_DAYS = 45, PASS_FROM = '2026-12-01';
/** Season points: a finished online game, a practice game, a mission, the daily reward. */
export const SP = { win: 40, loss: 15, practiceWin: 10, practiceLoss: 4, daily: 20 };
/** The premium track: bought on Google Play only (a consumable product, once per season; coins can't open it).
 * Premium unlocks skins only; ads are removed by the separate no-ads plan (NO_ADS, 199 EGP a month).
 * `coins` is kept for old settings and apps, but nothing sells premium for coins any more. */
export const SEASON_PASS = { id: 'season_pass', coins: 0, egp: 299, enabled: true };   // enabled: the dashboard can switch the season off
/** Bumped when the shipped tier rewards change: saved dashboard tiers from an older layout are dropped. */
export const SEASON_LAYOUT = 3;

/** Boosts kept in the inventory (the shop's Inventory tab) and switched on when the player wants: win2x doubles
 * the coins won in each of the next `matches` matches played for coins. */
export const BOOSTS = { win2x: { matches: 5 } } as const;
export type BoostKind = keyof typeof BOOSTS;
/** Boosts sold in the shop on Google Play (consumable products): `count` boosts of 5 matches each. */
export const BOOST_PACKS: { id: string; boost: BoostKind; count: number; egp: number }[] = [
  { id: 'boost_win2x_5', boost: 'win2x', count: 1, egp: 49 },    // double win coins for 5 matches
  { id: 'boost_win2x_10', boost: 'win2x', count: 2, egp: 89 },   // … for 10 matches
];
export const boostPackById = (id: string) => BOOST_PACKS.find(p => p.id === id);
export const isBoost = (k: unknown): k is BoostKind => typeof k === 'string' && Object.prototype.hasOwnProperty.call(BOOSTS, k);
export type Reward = { coins: number } | { skin: string } | { boost: BoostKind };
export interface Tier { free: Reward; prem: Reward }

const coinTier = (n: number): Reward => ({ coins: 5_000 + 1_000 * n });
const FREE_SKINS: Record<number, string> = { 10: 'hat_fez_white', 20: 'drink_sahlab' };
// The premium track is skins only (no coins: coins can be exchanged for prizes, so the pass must not sell them),
// and every one of them is a season-only skin (pass: true in skins.ts) that the shop never sells, dearest last;
// two tiers give a boost instead: double the coins you win for 5 matches (kept in the inventory until you use it).
const PREM_SKINS: Record<number, string> = {
  1: 'drink_mango', 2: 'dice_pearl', 3: 'hat_fez_ruby', 4: 'checkers_pharaoh', 5: 'tiles_lapis', 6: 'dice_sapphire',
  7: 'pieces_onyx', 8: 'felt_kilim', 9: 'hat_fez_royal', 10: 'tawla_pharaoh', 11: 'checkers_sapphire',
  13: 'tiles_malachite', 14: 'dice_pharaoh', 15: 'chess_lapis', 16: 'pieces_lapis', 17: 'felt_nile', 18: 'hat_fez_gold',
  19: 'dice_rosegold', 20: 'tawla_nile', 21: 'checkers_rosegold', 23: 'felt_emerald', 24: 'pieces_rosegold',
  25: 'felt_royal', 26: 'chess_malachite', 27: 'tiles_diamond', 28: 'tawla_sultan', 29: 'felt_sultan', 30: 'win_royal',
};
const PREM_BOOST_TIERS = [12, 22];   // double win coins for 5 matches
/** Tier 1‥30 (index 0‥29). */
export const TIERS: Tier[] = Array.from({ length: SEASON_TIERS }, (_, i) => {
  const n = i + 1;
  return {
    free: FREE_SKINS[n] ? { skin: FREE_SKINS[n] } : n === SEASON_TIERS ? { coins: 200_000 } : coinTier(n),
    prem: PREM_BOOST_TIERS.includes(n) ? { boost: 'win2x' } : { skin: PREM_SKINS[n] },
  };
});

/** The season a moment falls in: "2026-11". */
export const seasonOf = (ts: number) => cairoDay(ts).slice(0, 7);
/** When a season ends: the first moment of the next month in Cairo. */
export function seasonEndsAt(ts: number): number {
  const s = seasonOf(ts);
  let lo = ts, hi = ts + 32 * 86_400_000;
  while (hi - lo > 1000) { const mid = Math.floor((lo + hi) / 2); if (seasonOf(mid) === s) lo = mid; else hi = mid; }
  return Math.floor(hi / 1000) * 1000;
}
const dayNo = (day: string) => Math.round(Date.UTC(+day.slice(0, 4), +day.slice(5, 7) - 1, +day.slice(8, 10)) / 86_400_000);
const dayStr = (n: number) => new Date(n * 86_400_000).toISOString().slice(0, 10);
/** The season-pass season a moment falls in, named by the month it started in: "2026-12", "2027-01", "2027-03"…
 *  (45 days is longer than any month, so no two seasons start in the same month). The first one, from
 *  1 December 2026, keeps the name the monthly season had, so nothing earned in it is lost. */
export function passSeasonOf(ts: number): string {
  const from = dayNo(PASS_FROM), k = Math.floor((dayNo(cairoDay(ts)) - from) / PASS_DAYS);
  return dayStr(from + k * PASS_DAYS).slice(0, 7);
}
/** When the season-pass season ends: the first moment of the Cairo day the next one starts. */
export function passEndsAt(ts: number): number {
  const s = passSeasonOf(ts);
  let lo = ts, hi = ts + (PASS_DAYS + 2) * 86_400_000;
  while (hi - lo > 1000) { const mid = Math.floor((lo + hi) / 2); if (passSeasonOf(mid) === s) lo = mid; else hi = mid; }
  return Math.floor(hi / 1000) * 1000;
}
/** Tiers reached with this many season points. */
export const tierOf = (sp: number) => Math.min(SEASON_TIERS, Math.floor(sp / SP_PER_TIER));
