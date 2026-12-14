import rulesJson from '../rules.json' with { type: 'json' };
import productsJson from '../products.json' with { type: 'json' };

/** The game values the server checks with; see rules.json. */
export interface Rules {
  experience: { forPlaying: number; forWinning: number; perHit: number; perSlap: number; most: number };
  roundCountCap: number;
  maxRecord: number;
  achievementMaxCount: number;
  achievementKinds: string[];
  rounds: { minPlayers: number; maxPlayers: number; reportWindowSeconds: number; minAgreeingReports: number; rewardedPerDay: number };
  solo: { rewarded: boolean; roundsPerDay: number };
  import: { experienceMost: number; recordMost: number; achievementMost: number };
  requestBodyMost: number;
}

/** What a product gives once it is paid for. */
export interface Grants {
  entitlements?: string[];
  currency?: Record<string, number>;
}

/** One thing for sale; see products.json. */
export interface Product {
  id: string;
  example?: boolean;
  steamItemId: number;
  googleProductId: string;
  description: string;
  prices: Record<string, number>;
  consumable: boolean;
  grants: Grants;
}

/** The rules as shipped in rules.json. */
export const defaultRules: Rules = rulesJson as Rules;

/** The products as shipped in products.json. */
export const defaultProducts: Product[] = (productsJson as { products: Product[] }).products;

/** The index of an achievement kind in the counts, as the game's AchievementKind enum numbers it. */
export function kindIndex(rules: Rules, kind: string): number {
  const index = rules.achievementKinds.indexOf(kind);
  if (index < 0) {
    throw new Error('unknown achievement kind ' + kind);
  }

  return index;
}

/** A whole number from a request, or undefined when it is not one. */
export function wholeNumber(value: unknown): number | undefined {
  return typeof value === 'number' && Number.isInteger(value) ? value : undefined;
}

/** A number kept within 0 and `most`. */
export function within(value: number, most: number): number {
  return Math.min(Math.max(0, value), most);
}
