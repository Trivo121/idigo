import { describe, expect, it } from 'vitest';
import shared from '../../../../contracts/query-cases.json';
import { parseQuery } from './query';

interface Case {
  text: string;
  ignored?: string[];
  words: string[];
  phrases?: string[];
  chips: { id: string; kind: string; label: string }[];
}

describe('reading filters from typed words', () => {
  it.each(shared.cases as Case[])('$text', ({ text, ignored, words, phrases, chips }) => {
    const parsed = parseQuery(text, shared.today, ignored);
    expect(parsed.words).toEqual(words);
    expect(parsed.phrases).toEqual(phrases ?? []);
    expect(parsed.chips.map(({ id, kind, label }) => ({ id, kind, label }))).toEqual(chips);
  });

  it('applies date chips to dates', () => {
    const at = (text: string) => parseQuery(text, '2026-12-30').matchesDate;
    expect(at('march')('2023-03-09T10:00:00')).toBe(true);
    expect(at('march 2025')('2024-03-09T10:00:00')).toBe(false);
    expect(at('yesterday')('2026-12-29T23:59:00')).toBe(true);
    expect(at('last month')('2026-11-30T08:00:00')).toBe(true);
    expect(at('last month')('2026-12-01T08:00:00')).toBe(false);
  });
});
