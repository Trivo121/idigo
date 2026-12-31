import { expect, test, type Page } from '@playwright/test';
import { nameOf, open, searchFor, tile } from './helpers';

const link = (page: Page, name: string) => page.getByRole('navigation', { name: 'Library' }).getByRole('button', { name, exact: true });

test('groups by day, month or year, and stays at the same picture', async ({ page }) => {
  await open(page);
  const heading = page.getByRole('grid').getByRole('heading').first();
  await expect(heading).toHaveText(/^[A-Z][a-z]+ 20\d\d$/);
  await page.getByTestId('grid-scroll').evaluate((el) => (el.scrollTop = 9000));
  const atTop = () => page.evaluate(() => {
    const top = document.querySelector('[data-testid="grid-scroll"]')!.getBoundingClientRect().top;
    return [...document.querySelectorAll<HTMLElement>('[data-index]')].filter((t) => t.getBoundingClientRect().bottom > top).map((t) => Number(t.dataset.index)).sort((a, b) => a - b)[0]!;
  });
  await expect.poll(atTop).toBeGreaterThan(20);
  const before = await atTop();
  await page.getByRole('button', { name: 'View options' }).click();
  await page.getByRole('radio', { name: 'Day' }).click();
  await expect(heading).toHaveText(/day,? \d+ [A-Z][a-z]+ 20\d\d$/);
  // The tiles at the new place are drawn a frame after the headings.
  await expect.poll(async () => Math.abs((await atTop()) - before)).toBeLessThan(15);
  await page.getByRole('radio', { name: 'Year' }).click();
  await expect(heading).toHaveText(/^20\d\d$/);
  await page.keyboard.press('Escape');
  await page.reload();
  await expect(heading).toHaveText(/^20\d\d$/);
});

test('lists what arrived lately, also when the picture is old', async ({ page }) => {
  await open(page);
  await link(page, 'Recently added').click();
  await expect(page.getByRole('heading', { name: 'Recently added' })).toBeVisible();
  await expect(page.getByRole('grid').getByRole('heading').first()).toHaveText(/day,? \d+ December 2026$/);
  await expect(tile(page, 0)).toBeVisible();
});

test('offers recent searches, and forgets them when asked', async ({ page }) => {
  await open(page);
  const box = page.getByRole('searchbox');
  const recent = page.getByRole('group', { name: 'Recent searches' });
  await box.click();
  await expect(recent).toHaveCount(0);
  await searchFor(page, 'exam timetable');
  await tile(page, 0).click();
  await page.keyboard.press('Escape');
  await searchFor(page, 'pizza receipt');
  await box.press('Enter');
  await page.getByRole('button', { name: 'Clear search' }).first().click();
  await expect(recent.getByRole('listitem')).toHaveText(['pizza receipt', 'exam timetable']);

  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect(box).toHaveValue('exam timetable');
  await expect(recent).toHaveCount(0);

  await box.fill('');
  await expect(recent.getByRole('listitem').first()).toHaveText('exam timetable');
  await page.keyboard.press('Escape');
  await expect(recent).toHaveCount(0);
  await page.getByRole('heading', { name: 'All pictures' }).click();
  await box.click();
  await recent.getByRole('button', { name: 'Clear' }).click();
  await expect(recent).toHaveCount(0);
});

test('quick search offers recent searches too', async ({ page }) => {
  await open(page);
  await searchFor(page, 'exam timetable');
  await page.getByRole('searchbox').press('Enter');
  // The page is left right after this, so the made-up engine must have saved it.
  await expect.poll(() => page.evaluate(() => localStorage.getItem('idigo-mock'))).toContain('exam timetable');
  await open(page, 'window=quick');
  await expect(page.getByRole('option', { name: 'exam timetable' })).toBeVisible();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('combobox')).toHaveValue('exam timetable');
  await expect(page.getByRole('option').first()).toContainText('Text match');
});

test('marks the words of the search on the picture', async ({ page }) => {
  await open(page);
  await searchFor(page, 'exam timetable');
  await tile(page, 0).click();
  const marks = page.getByTestId('marks').locator('i');
  await expect(marks).toHaveCount(2);
  const picture = (await page.getByTestId('picture').boundingBox())!;
  const mark = (await marks.first().boundingBox())!;
  expect(mark.x).toBeGreaterThanOrEqual(picture.x - 1);
  expect(mark.width).toBeLessThan(picture.width / 2);
  await page.keyboard.press('i');
  await expect(page.getByRole('complementary', { name: 'Details' }).locator('mark').first()).toHaveText(/exam/i);
  await page.keyboard.press('m');
  await expect(marks).toHaveCount(0);
  await page.keyboard.press('ArrowRight');
  await page.getByRole('button', { name: 'Mark the words you searched for' }).click();
  await expect(marks.first()).toBeVisible();
});

test('links in the text of a picture can be used', async ({ page }) => {
  await open(page);
  await searchFor(page, 'boarding pass');
  await tile(page, 0).click();
  await page.keyboard.press('i');
  const details = page.getByRole('complementary', { name: 'Details' });
  await expect(details.getByTitle('Open in your browser')).toHaveText('www.airline.example/check-in');
  await expect(details.getByTitle('Write an email')).toHaveText('help@airline.example');
  await page.context().grantPermissions(['clipboard-write']);
  await details.getByTitle('Copy this number').click();
  await expect(page.getByText('Number copied.')).toBeVisible();
});

test('the strip shows where you are and goes to another picture', async ({ page }) => {
  await open(page);
  const names = [await nameOf(page, 0), await nameOf(page, 3)];
  await tile(page, 0).click();
  const strip = page.getByTestId('strip');
  await expect(strip.locator('[data-open]')).toHaveCount(1);
  await strip.locator('button').nth(3).click();
  await expect(page.getByRole('dialog')).toContainText('4 of');
  expect(names[0]).not.toBe(names[1]);
  await page.keyboard.press('ArrowRight');
  await expect(page.getByRole('dialog')).toContainText('5 of');
});

test('albums can be moved by dragging and with the menu, and get another cover', async ({ page }) => {
  await open(page);
  await link(page, 'All albums').click();
  const names = page.getByRole('main').getByRole('listitem').locator('strong');
  const before = await names.allTextContents();
  const [first, second] = [page.locator('[data-album]').nth(0), page.locator('[data-album]').nth(1)];
  const [from, to] = [(await first.boundingBox())!, (await second.boundingBox())!];
  await page.mouse.move(from.x + 60, from.y + 60);
  await page.mouse.down();
  await page.mouse.move(to.x + 60, to.y + 60, { steps: 6 });
  await page.mouse.up();
  await expect(names).toHaveText([before[1]!, before[0]!, ...before.slice(2)]);
  await expect(page.getByRole('heading', { name: 'Albums' }).first()).toBeVisible();
  await page.getByRole('button', { name: `Move ${before[0]}` }).click();
  await page.getByRole('menuitem', { name: 'Move to the front' }).click();
  await expect(names).toHaveText(before);

  await page.getByRole('main').getByRole('button', { name: before[0]! }).first().click();
  await tile(page, 1).click({ button: 'right' });
  await page.getByRole('menuitem', { name: 'Use as album cover' }).click();
  await expect(page.getByText(`This picture is now the cover of ${before[0]}.`)).toBeVisible();
});

test('copies several items as files and says what stayed behind', async ({ page }) => {
  await open(page);
  await tile(page, 0).focus();
  await page.keyboard.press('Space');
  await page.keyboard.press('Shift+ArrowRight');
  await expect(page.getByText('2 items selected')).toBeVisible();
  await page.keyboard.press('Control+c');
  await expect(page.getByText(/2 items copied as files/)).toBeVisible();
  await page.getByRole('toolbar').getByRole('button', { name: 'Copy' }).click();
  await expect(page.getByText(/copied as files/).last()).toBeVisible();
});

test('Settings has help and the full list of internet use, and no crash report switch', async ({ page }) => {
  await open(page);
  await link(page, 'Settings').click();
  await page.getByRole('tab', { name: 'Storage and privacy' }).click();
  await expect(page.getByRole('heading', { name: /uses the internet/ })).toBeVisible();
  await expect(page.getByRole('switch')).toHaveCount(0);
  await page.getByRole('tab', { name: 'Help' }).click();
  await expect(page.getByRole('heading', { name: 'Ways to search' })).toBeVisible();
});
