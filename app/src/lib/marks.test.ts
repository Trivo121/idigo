import { expect, it } from 'vitest';
import { wordPlaces } from './marks';

it('places words inside their line', () => {
  const places = wordPlaces('exam timetable', [[0, 4], [5, 14]], (text) => text.length);
  expect(places.map(({ left, width }) => [+(left * 14).toFixed(4), +(width * 14).toFixed(4)])).toEqual([[0, 4], [5, 9]]);
  expect(wordPlaces('', [[0, 0]], () => 0)).toEqual([{ left: 0, width: 0 }]);
});
