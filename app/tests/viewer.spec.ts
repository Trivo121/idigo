import { expect, test } from '@playwright/test';
import { open, searchFor, tile } from './helpers';

test('shows details, selectable text and zoom', async ({ page }) => {
  await open(page);
  await searchFor(page, 'exam timetable');
  await tile(page, 0).click();
  const viewer = page.getByRole('dialog');
  await page.keyboard.press('i');
  await expect(viewer.getByRole('complementary', { name: 'Details' })).toContainText('Semester exam timetable');
  await page.keyboard.press('t');
  await expect(viewer.getByRole('button', { name: 'Select text' })).toHaveAttribute('aria-pressed', 'true');
  const picture = page.getByTestId('picture');
  const before = (await picture.boundingBox())!.width;
  await page.keyboard.press('+');
  await expect.poll(async () => (await picture.boundingBox())!.width).toBeGreaterThan(before * 1.3);
  await page.keyboard.press('0');
  await expect.poll(async () => (await picture.boundingBox())!.width).toBeCloseTo(before, 0);
});

test('never shows an empty frame while moving quickly', async ({ page }) => {
  await open(page);
  await tile(page, 3).click();
  await expect(page.getByTestId('picture')).toBeVisible();
  const empty = await page.evaluate(async () => {
    let bad = 0;
    for (let i = 0; i < 40; i++) {
      document.querySelector('[role="dialog"]')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
      await new Promise(requestAnimationFrame);
      const picture = document.querySelector('[role="dialog"] img, [role="dialog"] video');
      if (!picture || (picture instanceof HTMLImageElement && !(picture.complete && picture.naturalWidth))) bad++;
    }
    return bad;
  });
  expect(empty).toBe(0);
  await expect(page.getByRole('dialog')).toContainText('44 of');
});

test('moves to the next picture after deleting', async ({ page }) => {
  await open(page);
  await tile(page, 1).click();
  const title = page.getByRole('dialog').getByRole('heading');
  const name = await title.textContent();
  await page.keyboard.press('Delete');
  await expect(title).not.toHaveText(name!);
  await expect(page.getByRole('dialog')).toContainText('2 of');
});

test('explains files that are missing, only online or damaged', async ({ page }) => {
  await open(page, 'items=3000');
  const found = await page.evaluate(async () => {
    const scroll = document.querySelector('[data-testid="grid-scroll"]')!;
    const seen: Record<string, number> = {};
    for (let y = 0; y < scroll.scrollHeight && Object.keys(seen).length < 3; y += 700) {
      scroll.scrollTop = y;
      await new Promise((r) => setTimeout(r, 40));
      for (const t of document.querySelectorAll<HTMLElement>('[data-index]'))
        for (const kind of ['file missing', 'only online', 'cannot be opened']) if (t.ariaLabel?.includes(kind)) seen[kind] ??= t.offsetTop + y;
    }
    return Object.keys(seen);
  });
  expect(found.sort()).toEqual(['cannot be opened', 'file missing', 'only online']);
});

test('explains iPhone photos that Windows cannot show yet', async ({ page }) => {
  await open(page);
  await searchFor(page, 'heic');
  await expect(tile(page, 0)).toHaveAttribute('aria-label', /needs an add-on for Windows/);
  await tile(page, 0).click();
  await expect(page.getByRole('dialog').getByText(/The photo itself is fine/)).toBeVisible();
  await expect(page.getByRole('dialog').getByRole('button', { name: 'Open Microsoft Store' })).toBeVisible();
});
