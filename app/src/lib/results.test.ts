import { expect, it } from 'vitest';
import { keepOrder, splitMatches } from './results';

it('keeps what is on screen in place and adds new results at the end', () => {
  const id = (n: number) => n;
  expect(keepOrder([3, 1, 2], [9, 2, 3, 8], id)).toEqual([3, 2, 9, 8]);
  expect(keepOrder([], [5, 4], id)).toEqual([5, 4]);
  expect(keepOrder([1], [], id)).toEqual([]);
});

it('splits text around matches, even when they overlap', () => {
  expect(splitMatches('Exam timetable', [[0, 4]])).toEqual([{ text: 'Exam', match: true }, { text: ' timetable', match: false }]);
  expect(splitMatches('abcdef', [[1, 4], [2, 5]])).toEqual([{ text: 'a', match: false }, { text: 'bcd', match: true }, { text: 'e', match: true }, { text: 'f', match: false }]);
  expect(splitMatches('abc', [])).toEqual([{ text: 'abc', match: false }]);
});
