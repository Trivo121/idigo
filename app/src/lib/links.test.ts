import { expect, it } from 'vitest';
import { findLinks } from './links';

const found = (text: string) => findLinks(text).map((l) => [l.kind, text.slice(l.from, l.to), l.target]);

it('finds web and email addresses, without the punctuation around them', () => {
  expect(found('See https://example.com/a?b=1. Or (www.shop.example).')).toEqual([
    ['web', 'https://example.com/a?b=1', 'https://example.com/a?b=1'],
    ['web', 'www.shop.example', 'https://www.shop.example'],
  ]);
  expect(found('Write to front.desk+a@hotel.example.com, please')).toEqual([['mail', 'front.desk+a@hotel.example.com', 'mailto:front.desk+a@hotel.example.com']]);
});

it('finds phone numbers, but not dates, prices or card numbers', () => {
  expect(found('Call +91 98480 12345 or (040) 2345-6789')).toEqual([
    ['phone', '+91 98480 12345', '+91 98480 12345'],
    ['phone', '(040) 2345-6789', '(040) 2345-6789'],
  ]);
  for (const text of ['2026-03-14', '14/03/2026 18:05', 'Total 1,24,480.00', '4111 1111 1111 1111', 'Room 12', 'IBAN DE89370400440532013000']) expect(found(text)).toEqual([]);
});

it('leaves text alone that only looks a little like a link', () => {
  for (const text of ['www.', 'http://', 'a@b', '@name', 'end.Next', '']) expect(found(text)).toEqual([]);
});
