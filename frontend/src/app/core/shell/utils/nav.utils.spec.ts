import {AppRoute} from '../../../shared/enums/app-route/app-route.enum';
import {Permission} from '../../../shared/enums/permission/permission.enum';
import {NavUtils} from './nav.utils';

describe('NavUtils', () => {
  describe('isPermitted', () => {
    it('permits an entry that needs no permission', () => {
      expect(NavUtils.isPermitted(AppRoute.Budgets, [])).toBe(true);
    });

    it('permits a gated entry when the user holds its permission', () => {
      expect(NavUtils.isPermitted(AppRoute.LedgerDecisions, [Permission.AiUse])).toBe(true);
    });

    it('hides a gated entry when the user lacks its permission', () => {
      expect(NavUtils.isPermitted(AppRoute.LedgerDecisions, [])).toBe(false);
    });
  });
});
