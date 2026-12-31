import { expect, test } from '@playwright/test';
import { open, tile } from './helpers';

test('setup works from the keyboard alone', async ({ page }) => {
  await page.goto('/?setup=new');
  const press = async (name: string) => { await page.getByRole('button', { name }).focus(); await page.keyboard.press('Enter'); };
  await press('Choose folders');
  await expect(page.getByRole('heading', { name: 'Choose folders to search' })).toBeFocused();
  for (const f of ['Pictures', 'Screenshots', 'Downloads']) { await page.getByRole('checkbox', { name: new RegExp(`^${f}`) }).focus(); await page.keyboard.press('Space'); }
  await expect(page.getByRole('button', { name: 'Continue' })).toBeDisabled();
  await page.getByRole('checkbox', { name: /^Pictures/ }).focus();
  await page.keyboard.press('Space');
  await press('Continue');
  await press('Skip for now');
  await press('Show my pictures');
  await expect(tile(page, 0)).toBeVisible();
});

test('settings are kept, and all data can be deleted', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: 'Settings', exact: true }).click();
  await page.getByRole('tab', { name: 'Appearance' }).click();
  await page.getByRole('radio', { name: 'Dark' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');

  await page.getByRole('button', { name: 'Settings', exact: true }).click();
  await page.getByRole('tab', { name: 'Storage and privacy' }).click();
  await page.getByRole('button', { name: 'Delete all data' }).click();
  await expect(page.getByRole('dialog')).toContainText('5 pictures in Recently Deleted');
  await page.getByRole('dialog').getByRole('button', { name: 'Delete all data' }).click();
  await expect(page.getByRole('button', { name: 'Choose folders' })).toBeVisible();
});

test('the list of shortcuts can be found in Settings', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: 'Settings', exact: true }).click();
  await page.getByRole('button', { name: 'Keyboard shortcuts' }).click();
  await expect(page.getByRole('dialog', { name: 'Keyboard shortcuts' })).toContainText('Ctrl+Shift+T');
});

test('says when the library cannot be opened', async ({ page }) => {
  await page.goto('/?setup=done&fail=app.getState');
  await expect(page.getByText('Couldn’t open your library')).toBeVisible();
});
