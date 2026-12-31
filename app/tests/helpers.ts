import { expect, type Page } from '@playwright/test';

/** Opens the app with the mock backend, and fails the test on any browser error. */
export async function open(page: Page, options = '', { errors = true } = {}) {
  if (errors) {
    page.on('pageerror', (e) => { throw e; });
    page.on('console', (m) => { if (m.type() === 'error') throw new Error(m.text()); });
  }
  await page.goto(`/?setup=done&${options}`);
  if (!options.includes('window=quick') && !options.includes('setup=new')) await expect(page.getByRole('navigation', { name: 'Library' })).toBeVisible();
}

export const tile = (page: Page, index: number) => page.locator(`[data-index="${index}"]`);
export const nameOf = async (page: Page, index: number) => (await tile(page, index).getAttribute('aria-label'))!;
export const searchFor = async (page: Page, text: string) => {
  await page.getByRole('searchbox').fill(text);
  await expect(page.getByRole('status').filter({ hasText: /item|No matches/ })).toBeVisible();
};
