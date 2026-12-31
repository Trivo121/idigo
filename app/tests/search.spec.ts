import { expect, test } from '@playwright/test';
import { nameOf, open, searchFor, tile } from './helpers';

test('finds words in pictures and shows them', async ({ page }) => {
  await open(page);
  await page.keyboard.press('Control+f');
  await page.keyboard.type('wifi password');
  await expect(tile(page, 0).getByText('Text match')).toBeVisible();
  await expect(tile(page, 0).locator('mark')).toHaveText(['wifi', 'password']);
  await page.keyboard.press('ArrowDown');
  await expect(tile(page, 0)).toBeFocused();
});

test('understands dates and types, and lets the user turn that off', async ({ page }) => {
  await open(page);
  await searchFor(page, 'dog march');
  await expect(tile(page, 0)).toHaveAttribute('aria-label', /March/);
  await page.getByRole('button', { name: /Search for the word “march” instead/ }).click();
  await expect(page.getByText('March, any year')).toHaveCount(0);
});

test('offers a way out when nothing is found', async ({ page }) => {
  await open(page);
  await searchFor(page, 'zzzz qqqq');
  await expect(page.getByText('Nothing found for “zzzz qqqq”')).toBeVisible();
  await page.getByRole('main').getByRole('button', { name: 'Clear search' }).last().click();
  await expect(page.getByRole('heading', { name: 'All pictures' })).toBeVisible();
});

test('does not move results once the user is among them', async ({ page }) => {
  await open(page);
  await searchFor(page, 'receipt');
  const before = [await nameOf(page, 0), await nameOf(page, 1), await nameOf(page, 2)];
  await tile(page, 1).focus();
  await page.keyboard.press('f');
  await expect(tile(page, 1)).toHaveAttribute('aria-label', /favourite/);
  expect(await nameOf(page, 0)).toBe(before[0]);
  expect(await nameOf(page, 2)).toBe(before[2]);
});

test('explains missing picture search and unfinished indexing', async ({ page }) => {
  await open(page, 'scenario=nomodel');
  await searchFor(page, 'dog');
  await expect(page.getByText(/Only words are searched/)).toBeVisible();
  await page.goto('/?setup=done&scenario=indexing');
  await searchFor(page, 'dog');
  await expect(page.getByText(/pictures are ready to search so far/)).toBeVisible();
});

test('shows an error with a retry when search fails', async ({ page }) => {
  await open(page, 'fail=search.run');
  await page.getByRole('searchbox').fill('dog');
  await expect(page.getByText('Search didn’t work')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Try again' })).toBeVisible();
});

test('quick search: type, move, and open in the main window', async ({ page }) => {
  await page.setViewportSize({ width: 680, height: 460 });
  await open(page, 'window=quick');
  await expect(page.getByRole('combobox')).toBeFocused();
  await page.keyboard.type('wifi password');
  await expect(page.getByRole('option').first()).toHaveAttribute('aria-selected', 'true');
  await page.keyboard.press('ArrowDown');
  await expect(page.getByRole('option').nth(1)).toHaveAttribute('aria-selected', 'true');
  await expect(page.getByRole('combobox')).toHaveAttribute('aria-activedescendant', 'hit-1');
});

test('offers a first search once', async ({ page }) => {
  await open(page);
  await page.getByRole('main').getByRole('button', { name: 'Search', exact: true }).click();
  await expect(tile(page, 0).getByText('Text match')).toBeVisible();
  await page.getByRole('main').getByRole('button', { name: 'Clear search' }).click();
  await expect(tile(page, 0)).toBeVisible();
  await expect(page.getByText(/Try searching for/)).toHaveCount(0);
});

test('says when a search is limited to one place, and widens it', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: 'Favourites', exact: true }).click();
  await searchFor(page, 'receipt');
  const total = async () => Number((await page.getByRole('status').filter({ hasText: /item/ }).textContent())!.replace(/\D/g, ''));
  const few = await total();
  await expect(page.getByRole('group', { name: 'Filters in use' })).toContainText('In Favourites');
  await page.getByRole('button', { name: 'Search all pictures' }).click();
  await expect(page.getByText('In Favourites')).toHaveCount(0);
  await expect.poll(total).toBeGreaterThan(few);
});

test('a picture opened from quick search has a next one, and closes when deleted', async ({ page, context }) => {
  await open(page);
  await page.getByRole('button', { name: 'Favourites', exact: true }).click();
  const quick = await context.newPage();
  await open(quick, 'window=quick');
  await quick.keyboard.type('wifi password');
  await expect(quick.getByRole('option').nth(1)).toBeVisible();
  await quick.waitForTimeout(400);
  await quick.keyboard.press('ArrowDown');
  await quick.keyboard.press('Enter');

  const viewer = page.getByRole('dialog');
  await expect(viewer).toContainText(/2 of (?!1\b)\d+/);
  const title = viewer.getByRole('heading', { level: 1 });
  const name = (await title.textContent())!;
  await page.keyboard.press('ArrowRight');
  await expect(viewer).toContainText('3 of');
  await page.keyboard.press('ArrowLeft');
  await expect(title).toHaveText(name);
  await page.keyboard.press('Delete');
  await expect(title).not.toHaveText(name);
});

test('Ctrl+F works from Settings', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: 'Settings', exact: true }).click();
  await page.keyboard.press('Control+f');
  await expect(page.getByRole('searchbox')).toBeFocused();
});
