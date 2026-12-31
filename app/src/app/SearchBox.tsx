import { History, Search, X } from 'lucide-react';
import { useState, type KeyboardEvent, type RefObject } from 'react';
import { backend } from '@/backend';
import { attempt, rememberSearch, useApp } from '@/state';
import { Button, IconButton } from '@/ui';
import s from './app.module.css';

/** The search box. While it is empty, it offers the last searches. */
export function SearchBox({ inputRef }: { inputRef: RefObject<HTMLInputElement | null> }) {
  const { search, setSearch } = useApp();
  const [recent, setRecent] = useState<string[]>([]);
  const [open, setOpen] = useState(false);
  const shown = open && !search && recent.length > 0;

  // Asked for each time, because quick search adds to them too.
  const offer = () => void backend.call('search.recent', {}).then((r) => { setRecent(r); setOpen(true); }, () => undefined);
  const clear = () => { setSearch(''); inputRef.current?.focus(); offer(); };
  const choose = (text: string) => {
    setSearch(text);
    rememberSearch(text);
    inputRef.current?.focus();
  };
  const forget = async () => {
    if ((await attempt(() => backend.call('search.clearRecent', {}))) === undefined) return;
    setRecent([]);
    inputRef.current?.focus();
  };

  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.key === 'Enter' && e.target === inputRef.current && search.trim()) return rememberSearch(search);
    if (!shown) return;
    const stops = [...e.currentTarget.querySelectorAll<HTMLElement>('input, [data-recent] button')];
    const at = stops.indexOf(document.activeElement as HTMLElement);
    if (e.key === 'ArrowDown') stops[at + 1]?.focus();
    else if (e.key === 'ArrowUp') stops[at - 1]?.focus();
    else if (e.key === 'Escape') {
      inputRef.current?.focus();
      setOpen(false);
    } else return;
    e.preventDefault();
  };

  return (
    <div
      className={s.searchBox}
      role="search"
      onKeyDown={onKeyDown}
      onFocus={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) offer(); }}
      onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) setOpen(false); }}
    >
      <Search size={16} aria-hidden />
      <input ref={inputRef} type="search" aria-label="Search your pictures" placeholder="Search words in pictures, or describe one" value={search} spellCheck={false} autoComplete="off" onChange={(e) => { setSearch(e.target.value); if (!e.target.value) offer(); }} />
      {search && <IconButton icon={X} label="Clear search" onClick={clear} />}
      {shown && (
        <div className={s.recent} data-recent role="group" aria-label="Recent searches">
          <div className={s.recentHead}><h2>Recent searches</h2><Button look="quiet" onClick={() => void forget()}>Clear</Button></div>
          <ul>{recent.map((text) => <li key={text}><button type="button" onClick={() => choose(text)}><History size={16} aria-hidden /><span>{text}</span></button></li>)}</ul>
        </div>
      )}
    </div>
  );
}
