// What the shop sells for real money on Google Play besides the season pass and the boosts (shared/season.ts):
// one-time packs (the starter pack, themed skin sets, sticker packs) and the VIP membership. Coins are never sold.
// The product ids here are the ids in Play Console.

/** A one-time pack: skins (never sold for coins), double-win boosts, and/or a sticker pack's stickers. */
export interface ItemPack { id: string; egp: number; skins?: string[]; boosts?: number; stickers?: string[]; once?: boolean }

/** The starter pack: cheap, once per player, offered after the first few matches. */
export const STARTER: ItemPack = { id: 'starter_pack', egp: 35, skins: ['tiles_latte'], boosts: 1, once: true };
/** Themed sets: matching looks that coins can't buy. */
export const BUNDLES: ItemPack[] = [
  { id: 'bundle_andalus', egp: 129, skins: ['felt_andalus', 'tiles_andalus', 'dice_andalus', 'checkers_andalus'] },
];
/** Sticker packs: extra drawn stickers (each with its phrase) for the table chat. */
export const STICKER_PACKS: ItemPack[] = [
  { id: 'stickers_cafe', egp: 29, stickers: ['c_shay', 'c_maalem', 'c_dorak', 'c_gada3', 'c_feen', 'c_ezzay'] },
];
export const ITEM_PACKS: ItemPack[] = [STARTER, ...BUNDLES, ...STICKER_PACKS];
export const itemPackById = (id: string) => ITEM_PACKS.find(p => p.id === id);
/** The pack a paid sticker belongs to (null: a free one). */
export const stickerPackOf = (k: string) => STICKER_PACKS.find(p => p.stickers?.includes(k)) ?? null;

/** VIP: a monthly subscription. No full-screen ads, a double-win boost every week, and the VIP title by your name. */
export const VIP = { id: 'vip_monthly', egp: 249, title: 'vip', weekDays: 7 };
