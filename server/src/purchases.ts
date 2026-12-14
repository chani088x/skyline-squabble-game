import { HttpError } from './errors.js';
import { applyGrants, revokeGrants, updateProfile, type Profile } from './profile.js';
import type { Product, Rules } from './rules.js';
import { Tables, change, type Store } from './store.js';

export type Platform = 'steam' | 'google';

/**
 * One purchase as the server keeps it (C4): what was bought, on which platform, and how far it got. A purchase is
 * granted once, and only after the platform said it was paid; a refund takes the grant back.
 */
export interface Purchase {
  platform: Platform;
  orderId: string;
  productId: string;
  playerId: string;
  state: 'pending' | 'granted' | 'failed' | 'voided';
  amount: number | null;
  currency: string | null;
  createdAt: string;
  grantedAt: string | null;
  note: string | null;
}

/** The product with this ID, or a 404. */
export function findProduct(products: Product[], id: unknown): Product {
  const product = products.find((each) => each.id === id);
  if (!product) {
    throw new HttpError(404, 'no-such-product');
  }

  return product;
}

function row(platform: Platform, orderId: string): string {
  return platform + '-' + orderId;
}

/** Writes a new purchase, and the order's index so a refund can find its player. False when the order is known. */
export async function recordPurchase(store: Store, purchase: Purchase): Promise<boolean> {
  if (!(await store.insert(Tables.orders, purchase.platform, purchase.orderId, { playerId: purchase.playerId }))) {
    return false;
  }

  await store.upsert(Tables.purchases, purchase.playerId, row(purchase.platform, purchase.orderId), purchase);
  return true;
}

/** The caller's purchase, or a 404 (someone else's order is not found either). */
export async function readPurchase(store: Store, playerId: string, platform: Platform, orderId: string): Promise<Purchase> {
  const found = await store.get<Purchase>(Tables.purchases, playerId, row(platform, orderId));
  if (!found) {
    throw new HttpError(404, 'no-such-order');
  }

  return found.value;
}

/**
 * Marks a paid purchase granted and adds the product to the profile: once, however many times it is asked. The
 * purchase is marked first, so a crash in between loses a grant rather than giving it twice.
 */
export async function grantPurchase(store: Store, rules: Rules, products: Product[], playerId: string, platform: Platform, orderId: string, now: Date): Promise<{ granted: boolean; profile: Profile | null }> {
  let granted = false;
  const purchase = await change<Purchase | null>(store, Tables.purchases, playerId, row(platform, orderId), () => null, (current) => {
    granted = false;
    if (!current || current.state === 'granted' || current.state === 'voided') {
      return undefined;
    }

    current.state = 'granted';
    current.grantedAt = now.toISOString();
    granted = true;
    return current;
  });

  if (!granted || !purchase) {
    return { granted: false, profile: null };
  }

  const product = findProduct(products, purchase.productId);
  const profile = await updateProfile(store, rules, playerId, now, (current) => applyGrants(current, product.grants));
  return { granted: true, profile };
}

/** Marks a purchase failed, with why. */
export async function failPurchase(store: Store, playerId: string, platform: Platform, orderId: string, note: string): Promise<void> {
  await change<Purchase | null>(store, Tables.purchases, playerId, row(platform, orderId), () => null, (current) => {
    if (!current || current.state !== 'pending') {
      return undefined;
    }

    current.state = 'failed';
    current.note = note.slice(0, 200);
    return current;
  });
}

/** A refunded or charged-back order: the purchase is marked voided and its grant taken back. False when unknown. */
export async function voidOrder(store: Store, rules: Rules, products: Product[], platform: Platform, orderId: string, now: Date): Promise<boolean> {
  const index = await store.get<{ playerId: string }>(Tables.orders, platform, orderId);
  if (!index) {
    return false;
  }

  const playerId = index.value.playerId;
  let wasGranted = false;
  const purchase = await change<Purchase | null>(store, Tables.purchases, playerId, row(platform, orderId), () => null, (current) => {
    wasGranted = false;
    if (!current || current.state === 'voided') {
      return undefined;
    }

    wasGranted = current.state === 'granted';
    current.state = 'voided';
    current.note = 'voided ' + now.toISOString();
    return current;
  });

  if (wasGranted && purchase) {
    const product = findProduct(products, purchase.productId);
    await updateProfile(store, rules, playerId, now, (current) => revokeGrants(current, product.grants));
  }

  return true;
}
