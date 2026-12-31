import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';
import { open, searchFor, tile } from './helpers';

const PAGES: Record<string, (page: Page) => Promise<void>> = {
  library: async () => undefined,
  search: (page) => searchFor(page, 'receipt march'),
  viewer: async (page) => { await tile(page, 1).click(); await page.keyboard.press('i'); await expect(page.getByRole('complementary')).toBeVisible(); },
  'search result': async (page) => { await searchFor(page, 'boarding pass'); await tile(page, 0).click(); await page.keyboard.press('i'); await expect(page.getByTestId('marks').locator('i').first()).toBeVisible(); await expect(page.getByRole('complementary').locator('mark').first()).toBeVisible(); },
  'recent searches': async (page) => { await searchFor(page, 'receipt'); await page.getByRole('searchbox').press('Enter'); await page.getByRole('searchbox').fill(''); await expect(page.getByRole('group', { name: 'Recent searches' })).toBeVisible(); },
  'recently added': async (page) => page.getByRole('button', { name: 'Recently added' }).click(),
  help: async (page) => { await page.getByRole('button', { name: 'Settings', exact: true }).click(); await page.getByRole('tab', { name: 'Help' }).click(); },
  filters: async (page) => { await page.getByRole('button', { name: /^Filter/ }).click(); await page.getByRole('checkbox', { name: 'Photos' }).click(); await page.keyboard.press('Escape'); await expect(page.getByRole('group', { name: 'Filters in use' })).toBeVisible(); },
  albums: async (page) => page.getByRole('button', { name: 'All albums' }).click(),
  deleted: async (page) => { await page.getByRole('button', { name: /^Recently Deleted/ }).click(); await expect(tile(page, 0)).toBeVisible(); },
  settings: async (page) => page.getByRole('button', { name: 'Settings', exact: true }).click(),
  storage: async (page) => { await page.getByRole('button', { name: 'Settings', exact: true }).click(); await page.getByRole('tab', { name: 'Storage and privacy' }).click(); },
};

for (const theme of ['light', 'dark'] as const)
  for (const [name, go] of Object.entries(PAGES))
    test(`${name} passes the accessibility check in ${theme}`, async ({ page }) => {
      await page.emulateMedia({ colorScheme: theme, reducedMotion: 'reduce' });
      await open(page);
      await expect(tile(page, 0)).toBeVisible();
      await go(page);
      await page.waitForTimeout(300);
      const { violations } = await new AxeBuilder({ page }).analyze();
      expect(violations.map((v) => `${v.id}: ${v.nodes.slice(0, 3).map((n) => `${n.target.join(' ')} ${n.any[0]?.message ?? ''}`).join(' | ')}`)).toEqual([]);
    });

for (const [name, address] of [['setup', '?setup=new'], ['quick search', '?setup=done&window=quick']] as const)
  test(`${name} passes the accessibility check`, async ({ page }) => {
    await page.goto(`/${address}`);
    if (name === 'quick search') await page.getByRole('combobox').fill('receipt');
    await page.waitForTimeout(400);
    const { violations } = await new AxeBuilder({ page }).analyze();
    expect(violations.map((v) => `${v.id}: ${v.nodes.slice(0, 3).map((n) => n.target.join(' ')).join(' | ')}`)).toEqual([]);
  });

// A 1280 x 800 screen at 200% Windows scaling leaves 640 x 400 for the page.
test('nothing is cut off at 200% scaling', async ({ page }) => {
  await page.setViewportSize({ width: 640, height: 400 });
  await open(page);
  for (const [name, go] of Object.entries(PAGES)) {
    await page.goto('/?setup=done');
    await expect(tile(page, 0)).toBeVisible();
    await go(page);
    const over = await page.evaluate(() => document.documentElement.scrollWidth - innerWidth);
    expect(over, name).toBeLessThanOrEqual(0);
  }
});

test('50,000 pictures: only what is on screen is drawn', async ({ page }) => {
  await open(page, 'items=50000');
  await expect(tile(page, 0)).toBeVisible();
  const most = await page.evaluate(async () => {
    const scroll = document.querySelector('[data-testid="grid-scroll"]')!;
    let top = 0;
    for (let i = 0; i <= 30; i++) {
      scroll.scrollTop = (scroll.scrollHeight / 30) * i;
      await new Promise(requestAnimationFrame);
      top = Math.max(top, document.querySelectorAll('[data-index]').length);
    }
    return top;
  });
  expect(most).toBeLessThan(150);
  await expect(page.getByRole('gridcell').last()).toBeVisible();
  await tile(page, Number(await page.locator('[data-index]').last().getAttribute('data-index'))).focus();
  await page.keyboard.press('End');
  await expect(page.locator('[data-index]:focus')).toHaveAttribute('aria-label', /\d{4}/);
});
