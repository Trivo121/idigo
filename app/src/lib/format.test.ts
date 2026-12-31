import { expect, it } from 'vitest';
import { count, duration, fileSize, groupName, monthName, place, timeLeft } from './format';

it('writes sizes, times and counts the way people read them', () => {
  expect(fileSize(420)).toBe('420 bytes');
  expect(fileSize(1500)).toBe('1.5 KB');
  expect(fileSize(999_999)).toBe('1.0 MB');
  expect(fileSize(214_000_000)).toBe('214 MB');
  expect(duration(65_000)).toBe('1:05');
  expect(duration(3_725_000)).toBe('1:02:05');
  expect(count(1, 'item')).toBe('1 item');
  expect(count(12400, 'item')).toBe('12,400 items');
  expect(timeLeft(1)).toBe('about 1 minute left');
  expect(timeLeft(150)).toBe('about 3 hours left');
  expect(monthName('2026-03')).toBe('March 2026');
  expect(['2026', '2026-03'].map(groupName)).toEqual(['2026', 'March 2026']);
  // Whether there is a comma after the day of the week depends on the browser.
  expect(groupName('2026-03-14')).toMatch(/^Saturday,? 14 March 2026$/);
  expect(place({ latitude: 17.385, longitude: -78.4867 })).toBe('17.38500° N, 78.48670° W');
});
