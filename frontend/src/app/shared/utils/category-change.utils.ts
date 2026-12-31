import {type Nullable} from '@lifekit-hq/ui';

import {UNCATEGORIZED_KEY} from '../constants/category/category.constants';
import {type CategoryModel} from '../models/category/category.model';

export class CategoryChangeUtils {
  /**
   * The categories a transaction filed under `current` can move to: the others of its change
   * group, in list order. None for a fixed category, or while the list has not loaded. Uncategorised
   * is where a row starts, never a choice; Undo still files a row back there.
   */
  public static choices(categories: CategoryModel[], current: Nullable<string>): CategoryModel[] {
    const key = current ?? UNCATEGORIZED_KEY;
    const group = categories.find(c => c.key === key)?.changeGroup;
    if (!group || group === 'fixed') {
      return [];
    }
    return categories.filter(
      c => c.changeGroup === group && c.key !== key && c.key !== UNCATEGORIZED_KEY
    );
  }
}
