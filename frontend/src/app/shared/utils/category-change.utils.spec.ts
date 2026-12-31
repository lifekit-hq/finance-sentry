import {describe, expect, it} from 'vitest';

import {type CategoryModel} from '../models/category/category.model';
import {CategoryChangeUtils} from './category-change.utils';

const category = (key: string, changeGroup: CategoryModel['changeGroup']): CategoryModel => ({
  key,
  label: key,
  sortOrder: 0,
  changeGroup,
});

const CATEGORIES: CategoryModel[] = [
  category('INCOME', 'fixed'),
  category('TRANSFER_OUT', 'fixed'),
  category('FOOD_AND_DRINK', 'daily'),
  category('ENTERTAINMENT', 'daily'),
  category('TRAVEL', 'other'),
  category('UNCATEGORIZED', 'other'),
  category('MEDICAL', 'other'),
];

const keys = (list: CategoryModel[]): string[] => list.map(c => c.key);

describe('CategoryChangeUtils.choices', () => {
  it('offers the other categories of the same group, in list order', () => {
    expect(keys(CategoryChangeUtils.choices(CATEGORIES, 'FOOD_AND_DRINK'))).toEqual([
      'ENTERTAINMENT',
    ]);
    expect(keys(CategoryChangeUtils.choices(CATEGORIES, 'TRAVEL'))).toEqual(['MEDICAL']);
  });

  it('never offers uncategorised as a category to choose', () => {
    expect(keys(CategoryChangeUtils.choices(CATEGORIES, 'MEDICAL'))).toEqual(['TRAVEL']);
  });

  it('files a transaction with no category as uncategorised', () => {
    expect(keys(CategoryChangeUtils.choices(CATEGORIES, null))).toEqual(['TRAVEL', 'MEDICAL']);
  });

  it('offers nothing for a fixed category', () => {
    expect(CategoryChangeUtils.choices(CATEGORIES, 'INCOME')).toEqual([]);
    expect(CategoryChangeUtils.choices(CATEGORIES, 'TRANSFER_OUT')).toEqual([]);
  });

  it('offers nothing for a category the list does not know, or before it has loaded', () => {
    expect(CategoryChangeUtils.choices(CATEGORIES, 'SOMETHING_NEW')).toEqual([]);
    expect(CategoryChangeUtils.choices([], 'FOOD_AND_DRINK')).toEqual([]);
  });
});
