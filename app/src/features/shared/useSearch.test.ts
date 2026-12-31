import { act, renderHook } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import { backend, type SearchResponse } from '@/backend';
import { useSearch } from './useSearch';

it('keeps the full answer when the quick one arrives after it', async () => {
  vi.useFakeTimers();
  const answer: Record<string, (r: SearchResponse) => void> = {};
  vi.spyOn(backend, 'call').mockImplementation(((_: string, { mode }: { mode: string }) => new Promise((done) => { answer[mode] = done; })) as never);
  const everything = { view: { type: 'all' as const } };
  const none: string[] = [];
  const { result } = renderHook(() => useSearch('dog', everything, none));
  await act(() => vi.advanceTimersByTimeAsync(200));
  await act(async () => answer.full!({ hits: [], chips: [], pictureSearch: 'used' }));
  await act(async () => answer.fast!({ hits: [], chips: [], pictureSearch: 'notAsked' }));
  expect(result.current).toMatchObject({ phase: 'done', pictureSearch: 'used' });
});
