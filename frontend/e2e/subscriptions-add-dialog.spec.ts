import {expect, test} from '@playwright/test';

import {SUBSCRIPTIONS_SCREEN} from './support/screens/subscriptions.screen';
import {holdGet, mockShell} from './support/visual-baseline';

// The owner's report: in Add subscription on a phone, the Subscription or Installment switch sits flush
// on the Transaction field's label. The form spaces its blocks with a top margin, which only shows when
// the field below the switch lays out as a block.
const PHONE = {width: 390, height: 844};

test.use({viewport: PHONE});

test('the add dialog keeps the form gap between the type switch and the transaction field', async ({
  page,
}) => {
  await mockShell(page);
  await SUBSCRIPTIONS_SCREEN.mocks(page);
  await holdGet(page, 'accounts/transactions**', {});
  await page.goto(SUBSCRIPTIONS_SCREEN.path);
  await SUBSCRIPTIONS_SCREEN.ready(page);
  await page
    .getByRole('button', {name: /add subscription/i})
    .first()
    .click();

  const form = page.locator('form').filter({hasText: 'Transaction'});
  await expect(form.locator('lk-segmented').first()).toBeVisible();
  await expect(form.locator('cmn-form-field').first()).toBeVisible();

  // The sheet slides up as it opens: both edges are read in one frame once its motion has finished.
  // The skeleton's sweep repeats forever, so only animations that end are awaited.
  const reading = await form.evaluate(async el => {
    const ending = document
      .getAnimations()
      .filter(animation => animation.effect?.getComputedTiming().iterations !== Infinity);
    await Promise.all(ending.map(animation => animation.finished));
    const typeSwitch = el.querySelector('lk-segmented');
    const field = el.querySelector('cmn-form-field');
    if (!typeSwitch || !field) {
      throw new Error('The add form lost its type switch or its transaction field');
    }
    return {
      gap: field.getBoundingClientRect().top - typeSwitch.getBoundingClientRect().bottom,
      formGap: parseFloat(getComputedStyle(field).marginTop),
    };
  });
  expect(reading.formGap).toBeGreaterThan(0);
  expect(reading.gap).toBeCloseTo(reading.formGap, 0);
});
