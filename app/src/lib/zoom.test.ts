import { expect, it } from 'vitest';
import { FIT, fitSize, pan, zoomTo } from './zoom';

const view = { width: 1000, height: 800 };
const { width, height, actual } = fitSize({ width: 4000, height: 3000 }, view);
const sizes = { view, fitted: { width, height }, actual };

it('fits large pictures and never enlarges small ones', () => {
  expect([width, height, actual]).toEqual([1000, 750, 4]);
  expect(fitSize({ width: 300, height: 200 }, view)).toEqual({ width: 300, height: 200, actual: 1 });
});

it('keeps the point under the pointer still while zooming', () => {
  const p = { x: 200, y: -100 };
  const z = zoomTo(FIT, 2, p, sizes);
  // The spot at p before zooming is drawn at scale * p + offset after it.
  expect(z.scale * p.x + z.x).toBeCloseTo(p.x);
  expect(z.scale * p.y + z.y).toBeCloseTo(p.y);
});

it('goes back to fit, and stops at the limits', () => {
  expect(zoomTo({ scale: 2, x: 90, y: 90 }, 0.5, { x: 0, y: 0 }, sizes)).toEqual(FIT);
  expect(zoomTo(FIT, 999, { x: 0, y: 0 }, sizes).scale).toBe(8);
  expect(pan({ scale: 2, x: 0, y: 0 }, 99999, 0, sizes).x).toBe(500);
  expect(pan(FIT, 50, 50, sizes)).toEqual(FIT);
});
