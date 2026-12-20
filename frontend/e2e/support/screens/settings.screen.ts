import {expect} from '@playwright/test';

import {mockGet, type VisualScreen} from '../visual-baseline';

export const SETTINGS_SCREEN: VisualScreen = {
  name: 'settings',
  title: 'Settings',
  path: '/settings',
  desktopHeight: 2400,
  phoneHeight: 3300,
  mocks: async page => {
    await mockGet(page, 'account/closure', {canClose: true, reason: null, graceDays: 30});
  },
  ready: async page => {
    await expect(page.getByRole('heading', {name: 'Appearance'})).toBeVisible();
    await expect(page.getByRole('heading', {name: 'Security'})).toBeVisible();
  },
};
