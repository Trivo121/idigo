import { Search, X } from 'lucide-react';
import { useEffect, useState } from 'react';
import { backend } from '@/backend';
import { useApp } from '@/state';
import { Button, IconButton, Note } from '@/ui';

const DONE = 'idigo-first-search-done';
const finished = () => {
  try {
    return localStorage.getItem(DONE) !== null;
  } catch {
    return true;
  }
};

/** Offers one search that is sure to find something. Shown until the first search, then never again. */
export function FirstSearch() {
  const enough = useApp((a) => a.index.textReady >= 200);
  const search = useApp((a) => a.search);
  const [words, setWords] = useState<string | null>(null);
  const [done, setDone] = useState(finished);

  const finish = () => {
    localStorage.setItem(DONE, '1');
    setDone(true);
  };
  useEffect(() => {
    if (done || !enough) return;
    let current = true;
    backend.call('search.suggest', {}).then((w) => current && setWords(w), () => undefined);
    return () => {
      current = false;
      // This page goes away when a search starts.
      if (useApp.getState().search.trim()) localStorage.setItem(DONE, '1');
    };
  }, [enough, done]);

  if (done || !words || search) return null;
  return (
    <Note
      action={
        <>
          <Button icon={Search} onClick={() => useApp.getState().setSearch(words)}>Search</Button>
          <IconButton icon={X} label="Dismiss" onClick={finish} />
        </>
      }
    >
      Your first pictures are ready. Try searching for “{words}”.
    </Note>
  );
}
