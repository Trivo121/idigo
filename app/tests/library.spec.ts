import { expect, test } from '@playwright/test';
import { nameOf, open, tile } from './helpers';

test('moves with the keyboard, opens, and returns to the same picture', async ({ page }) => {
  await open(page);
  await tile(page, 0).focus();
  await page.keyboard.press('ArrowRight');
  await page.keyboard.press('ArrowDown');
  await expect(page.locator('[data-index]:focus')).toHaveCount(1);
  const at = Number(await page.locator('[data-index]:focus').getAttribute('data-index'));
  await page.keyboard.press('Enter');
  await expect(page.getByRole('dialog')).toBeVisible();
  await page.keyboard.press('ArrowRight');
  await page.keyboard.press('Escape');
  await expect(tile(page, at + 1)).toBeFocused();
});

test('selects a range, makes an album from it, then renames and deletes the album', async ({ page }) => {
  await open(page);
  await tile(page, 1).click({ modifiers: ['Control'] });
  await tile(page, 4).click({ modifiers: ['Shift'] });
  await expect(page.getByText('4 items selected')).toBeVisible();
  await page.getByRole('button', { name: 'Add to album' }).click();
  await page.getByRole('menuitem', { name: /New album/ }).click();
  await page.getByRole('textbox', { name: 'Album name' }).fill('Dogs');
  await page.keyboard.press('Enter');
  await page.getByRole('button', { name: /^Dogs/ }).click();
  await expect(page.getByRole('main').getByText('4 items', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: 'Album options' }).click();
  await page.getByRole('menuitem', { name: 'Rename' }).click();
  await page.getByRole('textbox', { name: 'Album name' }).fill('receipts');
  await page.keyboard.press('Enter');
  await expect(page.getByText('You already have an album called “Receipts”.')).toBeVisible();
  await page.getByRole('textbox', { name: 'Album name' }).fill('Good dogs');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { name: 'Good dogs' })).toBeVisible();

  await page.getByRole('button', { name: 'Album options' }).click();
  await page.getByRole('menuitem', { name: 'Delete album' }).click();
  await page.getByRole('button', { name: 'Delete album' }).click();
  await expect(page.getByRole('heading', { name: 'Albums', level: 1 })).toBeVisible();
  await expect(page.getByRole('button', { name: /^Good dogs/ })).toHaveCount(0);
});

test('deletes with undo, and restores from Recently Deleted', async ({ page }) => {
  await open(page);
  const first = await nameOf(page, 0);
  await tile(page, 0).focus();
  await page.keyboard.press('Delete');
  await expect(tile(page, 0)).not.toHaveAttribute('aria-label', first);
  await page.getByRole('button', { name: 'Undo' }).click();
  await expect(tile(page, 0)).toHaveAttribute('aria-label', first);

  await tile(page, 0).focus();
  await page.keyboard.press('Delete');
  await expect(tile(page, 0)).not.toHaveAttribute('aria-label', first);
  await page.getByRole('button', { name: /^Recently Deleted/ }).click();
  await tile(page, 0).click();
  await page.getByRole('button', { name: 'Restore', exact: true }).click();
  await page.getByRole('button', { name: 'All pictures' }).click();
  await expect(tile(page, 0)).toHaveAttribute('aria-label', first);
});

test('asks before deleting now', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: /^Recently Deleted/ }).click();
  await page.getByRole('button', { name: 'Delete all now' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Cancel' }).click();
  await expect(tile(page, 0)).toBeVisible();
  await page.getByRole('button', { name: 'Delete all now' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Delete now' }).click();
  await expect(page.getByText('Nothing here')).toBeVisible();
});

test('says why a delete failed and keeps the picture', async ({ page }) => {
  await open(page, 'fail=items.delete');
  const first = await nameOf(page, 0);
  await tile(page, 0).focus();
  await page.keyboard.press('Delete');
  await expect(page.locator('[role="status"], [role="alert"]').filter({ hasText: /\S/ }).last()).toBeVisible();
  await expect(tile(page, 0)).toHaveAttribute('aria-label', first);
});

test('filters and clears filters', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: /^Filter/ }).click();
  await page.getByRole('checkbox', { name: 'Videos' }).click();
  await expect(tile(page, 0)).toHaveAttribute('aria-label', /^Video/);
  await page.getByLabel('To', { exact: true }).fill('2001-01-01');
  await page.keyboard.press('Escape');
  await expect(page.getByText('Nothing matches these filters')).toBeVisible();
  await page.getByRole('main').getByRole('button', { name: 'Clear filters' }).click();
  await expect(tile(page, 0)).toBeVisible();
});

test('jumps to a year with the scrubber', async ({ page }) => {
  await open(page);
  await page.getByRole('slider').focus();
  await page.keyboard.press('End');
  await expect(page.getByRole('rowheader').last()).not.toContainText('2026');
});

test('leaves a margin beside the pictures when they are all from one month', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: /^Filter/ }).click();
  await page.getByLabel('From', { exact: true }).fill('2025-05-01');
  await page.getByLabel('To', { exact: true }).fill('2025-05-31');
  await page.keyboard.press('Escape');
  await expect(page.getByRole('rowheader')).toHaveCount(1);
  await expect(page.getByRole('slider')).toHaveCount(0);
  const [grid, row] = [(await page.getByTestId('grid-scroll').boundingBox())!, (await page.getByRole('row').nth(1).boundingBox())!];
  expect(grid.x + grid.width - row.x - row.width).toBeGreaterThanOrEqual(12);
});

test('helps when there are no folders', async ({ page }) => {
  await open(page, 'scenario=empty');
  await page.getByRole('main').getByRole('button', { name: 'Add a folder' }).click();
  await expect(tile(page, 0)).toBeVisible();
});

test('shows each filter in use, and removes them one by one', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: /^Filter/ }).click();
  await page.getByRole('checkbox', { name: 'Videos' }).click();
  await page.getByRole('checkbox', { name: 'Favourites only' }).click();
  await page.getByLabel('From', { exact: true }).fill('2025-01-01');
  await page.keyboard.press('Escape');
  const inUse = page.getByRole('group', { name: 'Filters in use' });
  await expect(inUse).toContainText('Videos');
  await expect(inUse).toContainText('From 1 Jan 2025');
  await expect(tile(page, 0)).toHaveAttribute('aria-label', /^Video.*favourite/);
  await inUse.getByRole('button', { name: 'Remove filter: Videos' }).click();
  await expect(inUse).not.toContainText('Videos');
  await expect(inUse).toContainText('Favourites');
  await inUse.getByRole('button', { name: 'Remove filter: Favourites' }).click();
  await inUse.getByRole('button', { name: /^Remove filter: From/ }).click();
  await expect(inUse).toHaveCount(0);
});

test('says why indexing waits, and what helps', async ({ page }) => {
  await open(page, 'scenario=diskfull');
  await page.getByRole('button', { name: /^Index status/ }).click();
  await expect(page.getByText(/Free at least 2 GB/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Resume' })).toHaveCount(0);

  await page.goto('/?setup=done&scenario=battery');
  await page.getByRole('button', { name: /^Index status/ }).click();
  await page.getByRole('button', { name: 'Continue on battery' }).click();
  await expect(page.getByRole('button', { name: /Getting ready/ })).toBeVisible();
});

test('asks what to do with files that have no Recycle Bin', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: /^Recently Deleted/ }).click();
  await expect(page.getByText(/The 30 days are over for 1 item/)).toBeVisible();
  await page.getByRole('button', { name: 'Delete for good' }).click();
  await expect(page.getByRole('dialog')).toContainText('This can’t be undone');
  await page.getByRole('dialog').getByRole('button', { name: 'Cancel' }).click();
  await page.getByRole('button', { name: 'Delete all now' }).click();
  await expect(page.getByRole('dialog')).toContainText('1 of them is on a drive without a Recycle Bin');
  await page.getByRole('dialog').getByRole('button', { name: 'Cancel' }).click();
  await page.getByRole('button', { name: 'Put it back' }).click();
  await expect(page.getByText(/The 30 days are over/)).toHaveCount(0);
});
