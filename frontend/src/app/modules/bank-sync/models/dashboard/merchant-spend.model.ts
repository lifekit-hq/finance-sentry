/**
 * What one merchant took from (`out`) or paid into (`in`) the owner's accounts from a day through
 * today, in the profile's base currency: the rows the outflow or the money in counts, at the merchant
 * of a chosen transaction. `count` includes that transaction.
 */
export interface MerchantSpend {
  direction: 'in' | 'out';
  amount: number;
  currency: string;
  count: number;
  /** The first day counted, `YYYY-MM-DD`. */
  from: string;
}
