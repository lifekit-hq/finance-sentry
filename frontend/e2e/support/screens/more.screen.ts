import {expect} from '@playwright/test';

import {mockRecommendations} from '../recommendation-mocks';
import type {VisualScreen} from '../visual-baseline';
import {BUDGETS_SCREEN} from './budgets.screen';
import {SUBSCRIPTIONS_SCREEN} from './subscriptions.screen';
import {WATCHLIST_SCREEN} from './watchlist.screen';

// Each page past the phone tabs says one fact read from the same fixtures its own screen shows:
// Transport past its estimate, the subscriptions' monthly total, three watched names, and two
// proposals plus one thesis change waiting.
export const MORE_SCREEN: VisualScreen = {
  name: 'more',
  title: 'More',
  path: '/more',
  mocks: async page => {
    await BUDGETS_SCREEN.mocks(page);
    await SUBSCRIPTIONS_SCREEN.mocks(page);
    await WATCHLIST_SCREEN.mocks(page);
    await mockRecommendations(page);
  },
  ready: async page => {
    await expect(page.locator('[data-more-version]')).toBeVisible();
    await expect(page.getByText('3 to review')).toBeVisible();
  },
};
