import { History, Search } from 'lucide-react';
import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { backend, type ItemFilter } from '@/backend';
import { Match } from '@/features/shared/Match';
import { Thumb } from '@/features/shared/Thumb';
import { useSearch } from '@/features/shared/useSearch';
import { shortDate } from '@/lib/format';
import { attempt, copyPicture, rememberSearch, revealFile, useApp } from '@/state';
import { Chip } from '@/ui';
import s from './quick.module.css';

const EVERYTHING: ItemFilter = { view: { type: 'all' } };

/** The small window that opens over other apps. The shell creates it at start and keeps it hidden. */
export function QuickSearch() {
  const [text, setText] = useState('');
  const [ignored, setIgnored] = useState<string[]>([]);
  const [at, setAt] = useState(0);
  const index = useApp((a) => a.index);
  const { hits, chips, pictureSearch, phase, failure, markUsed } = useSearch(text, EVERYTHING, ignored, 30);
  const input = useRef<HTMLInputElement>(null);
  const list = useRef<HTMLDivElement>(null);
  const searching = text.trim() !== '';
  const shown = searching ? hits : [];
  const [recent, setRecent] = useState<string[]>([]);
  const offered = searching ? [] : recent;
  const rows = searching ? shown.length : offered.length;
  const current = Math.min(at, rows - 1);
  const item = shown[current]?.item;

  useEffect(() => {
    const offer = () => void backend.call('search.recent', {}).then(setRecent, () => undefined);
    offer();
    input.current?.focus();
    // Opens with the last search selected, so typing replaces it and Enter repeats it.
    return backend.on('quick.shown', () => {
      offer();
      input.current?.focus();
      input.current?.select();
    });
  }, []);
  useEffect(() => {
    list.current?.querySelector(`#hit-${current}`)?.scrollIntoView({ block: 'nearest' });
  }, [current]);

  const hide = () => void attempt(() => backend.call('window.hideQuick', {}));
  const openMain = (itemId: number) => {
    rememberSearch(text);
    void attempt(() => backend.call('window.showMain', { itemId, search: text })).then(hide);
  };
  const choose = (words: string) => {
    setText(words);
    setAt(0);
    input.current?.focus();
  };

  const onKeyDown = (e: KeyboardEvent) => {
    const ctrl = e.ctrlKey || e.metaKey;
    let used = true;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      markUsed();
      setAt(Math.max(0, Math.min(rows - 1, current + (e.key === 'ArrowDown' ? 1 : -1))));
    } else if (e.key === 'Escape') hide();
    else if (e.key === 'Enter' && item && ctrl) revealFile(item.id);
    else if (e.key === 'Enter' && item) openMain(item.id);
    else if (e.key === 'Enter' && offered[current] !== undefined) choose(offered[current]);
    else if (ctrl && e.key.toLowerCase() === 'c' && item && input.current?.selectionStart === input.current?.selectionEnd) void copyPicture(item).then(hide);
    else used = false;
    if (used) e.preventDefault();
  };

  return (
    <main className={s.window} onKeyDown={onKeyDown}>
      <div className={s.box}>
        <Search size={20} aria-hidden />
        <input ref={input} role="combobox" aria-expanded={rows > 0} aria-controls="quick-hits" aria-activedescendant={rows > 0 ? `hit-${current}` : undefined} aria-label="Quick search" placeholder="Search your pictures" value={text} spellCheck={false} autoComplete="off" onChange={(e) => { setText(e.target.value); setAt(0); setIgnored([]); }} />
        <div className={s.chips}>{searching && chips.map((c) => <Chip key={c.id} removeLabel={`Search for the word “${c.source}” instead`} onRemove={() => setIgnored((x) => [...x, c.id])}>{c.label}</Chip>)}</div>
      </div>
      <h1 className="sr-only">Quick search</h1>
      <div className={s.results}>
        {offered.length > 0 && <h2 className={s.title}>Recent searches</h2>}
        <div id="quick-hits" role="listbox" aria-label={searching ? 'Results' : 'Recent searches'} className={s.list} ref={list}>
          {offered.map((words, i) => (
            <div key={words} id={`hit-${i}`} role="option" aria-selected={i === current} className={s.hit} onPointerMove={() => setAt(i)} onClick={() => choose(words)}>
              <History size={16} aria-hidden />
              <div className={s.words}>{words}</div>
            </div>
          ))}
          {shown.map((hit, i) => (
            <div
              key={hit.item.id}
              id={`hit-${i}`}
              role="option"
              aria-selected={i === current}
              className={s.hit}
              draggable={hit.item.status === 'ok'}
              onPointerMove={() => { if (i !== current) { markUsed(); setAt(i); } }}
              onClick={() => openMain(hit.item.id)}
              onDragStart={(e) => { e.preventDefault(); void attempt(() => backend.call('items.drag', { ids: [hit.item.id] })); }}
            >
              <Thumb item={hit.item} className={s.picture} />
              <div className={s.words}><Match hit={hit} dateShown /></div>
              <small>{shortDate(hit.item.date)}</small>
            </div>
          ))}
        </div>
        {!searching && !offered.length && <p className={s.message}>Type words from a picture, or describe what it shows.</p>}
        {searching && phase === 'failed' && <p className={s.message} role="alert">{failure}</p>}
        {searching && phase === 'done' && !shown.length && <p className={s.message} role="status">Nothing found for “{text.trim()}”.{index.state !== 'done' && ' Some pictures haven’t been read yet.'}{pictureSearch === 'noModel' && ' Only words were searched, because the search model isn’t downloaded.'}</p>}
      </div>
      <footer className={s.foot} aria-hidden>
        <span><kbd>Enter</kbd>Open</span><span><kbd>Ctrl+C</kbd>Copy</span><span><kbd>Ctrl+Enter</kbd>Show in folder</span><span><kbd>Esc</kbd>Close</span>
      </footer>
    </main>
  );
}
