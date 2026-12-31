/**
 * The group a category's transactions can be refiled within without moving a money figure: `fixed`
 * (income, transfers, loan payments, rent and utilities, family support) never, `daily` (the
 * day-to-day spend set) and `other` (everything else, uncategorised included) each only among
 * themselves. The server decides the groups and refuses any other move.
 */
export type CategoryChangeGroup = 'fixed' | 'daily' | 'other';

/**
 * A canonical spending category, resolved server-side from the reference tables.
 * The single source of truth for category keys + display labels on the frontend.
 */
export interface CategoryModel {
  readonly key: string;
  readonly label: string;
  readonly sortOrder: number;
  readonly changeGroup: CategoryChangeGroup;
}
