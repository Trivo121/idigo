import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { backend, type ItemFilter, type SearchHit, type SearchResponse } from '@/backend';
import { keepOrder } from '@/lib/results';
import { ListSource, messageOf } from '@/state';

/** Words are searched on every keystroke. Picture content waits for a short break in typing. */
const PAUSE = 150;
const LIMIT = 300;

interface SearchState {
  hits: SearchHit[];
  chips: SearchResponse['chips'];
  pictureSearch: SearchResponse['pictureSearch'];
  phase: 'searching' | 'done' | 'failed';
  failure: string;
}

const START: SearchState = { hits: [], chips: [], pictureSearch: 'notAsked', phase: 'searching', failure: '' };

export function useSearch(text: string, filter: ItemFilter, ignoredChips: string[], limit = LIMIT) {
  const [state, setState] = useState(START);
  const [round, setRound] = useState(0);
  const source = useMemo(() => new ListSource(), []);
  const shown = useRef<SearchHit[]>([]);
  /** True once the user has moved through these results. They must not jump around after that. */
  const used = useRef(false);
  const key = JSON.stringify({ text: text.trim(), filter, ignoredChips });

  useEffect(() => {
    used.current = false;
  }, [key]);

  // Searches again when pictures are added, removed or changed.
  useEffect(() => {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const stop = backend.on('library.changed', ({ reason }) => {
      clearTimeout(timer);
      timer = setTimeout(() => { used.current = true; setRound((r) => r + 1); }, reason === 'added' ? 800 : 0);
    });
    return () => {
      stop();
      clearTimeout(timer);
    };
  }, []);

  useEffect(() => {
    const query = JSON.parse(key) as { text: string; filter: ItemFilter; ignoredChips: string[] };
    if (!query.text) return;
    let current = true;
    let complete = false;
    const run = async (mode: 'fast' | 'full') => {
      // The engine answers in any order. A late answer with words only must not replace the full one.
      const late = () => !current || (mode === 'fast' && complete);
      try {
        const r = await backend.call('search.run', { ...query, mode, limit });
        if (late()) return;
        complete = mode === 'full';
        const hits = used.current ? keepOrder(shown.current, r.hits, (h) => h.item.id) : r.hits;
        // While words alone find nothing, say so only after picture content was checked too.
        shown.current = hits;
        source.search = { text: query.text, ignoredChips: query.ignoredChips };
        source.replace(hits.map((h) => h.item));
        setState({ hits, chips: r.chips, pictureSearch: r.pictureSearch, phase: mode === 'full' ? 'done' : 'searching', failure: '' });
      } catch (error) {
        if (late()) return;
        complete = mode === 'full';
        setState((s) => ({ ...s, phase: 'failed', failure: messageOf(error) }));
      }
    };
    if (round === 0 || !used.current) void run('fast');
    const timer = setTimeout(() => void run('full'), PAUSE);
    return () => {
      current = false;
      clearTimeout(timer);
    };
  }, [key, round, source, limit]);

  const markUsed = useCallback(() => {
    used.current = true;
  }, []);
  const retry = useCallback(() => setRound((r) => r + 1), []);
  return { ...state, source, markUsed, retry };
}
