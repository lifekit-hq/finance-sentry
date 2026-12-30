import {type Page} from '@playwright/test';

/** Opens an alert's detail by pressing its row; the row's own name also holds its text and time. */
export async function openAlert(page: Page, title: string): Promise<void> {
  await page.getByTestId('alert-title').filter({hasText: title}).click();
}
