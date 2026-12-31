import { Download, ImageOff, SearchX } from 'lucide-react';
import { useCallback, useEffect, useMemo } from 'react';
import { backend, type ItemSummary } from '@/backend';
import { FilterChips } from '@/features/shared/FilterChips';
import { ItemGrid } from '@/features/shared/ItemGrid';
import { itemMenu } from '@/features/shared/itemMenu';
import { Match, matchText } from '@/features/shared/Match';
import { SelectionBar } from '@/features/shared/SelectionBar';
import { useSearch } from '@/features/shared/useSearch';
import { count, fileSize, number } from '@/lib/format';
import { attempt, rememberSearch, useApp, useSelection, useViewer } from '@/state';
import { Button, Chip, EmptyState, Note } from '@/ui';
import s from './search.module.css';

export function SearchPage() {
  const { search, page, filter, setFilter, ignoredChips, ignoreChip, setSearch, searchAll, index, model, settings, changeSettings } = useApp();
  const view = page.name === 'items' ? page.view : ({ type: 'all' } as const);
  const { hits, chips, pictureSearch, phase, failure, source, markUsed, retry } = useSearch(search, { view, ...filter }, ignoredChips);
  const choosing = useSelection((x) => x.ids.size > 0);
  const query = search.trim();

  useEffect(() => useSelection.getState().clear(), [query]);

  const byId = useMemo(() => new Map(hits.map((h) => [h.item.id, h])), [hits]);
  const caption = useMemo(() => ({ height: 48, render: (item: ItemSummary) => { const hit = byId.get(item.id); return hit && <Match hit={hit} />; }, text: (item: ItemSummary) => { const hit = byId.get(item.id); return hit ? matchText(hit) : ''; } }), [byId]);
  // A picture opened from quick search is shown alone at first. Once the same search is done here, it
  // takes its place among the results, so that Next and Previous work.
  const openedAlone = useViewer((v) => v.open !== null && v.open.source !== source);
  useEffect(() => {
    const alone = useViewer.getState().open;
    if (!openedAlone || !alone || phase !== 'done') return;
    const at = source.positionOf(alone.id);
    if (at < 0) return;
    markUsed();
    useViewer.setState({ open: { source, index: at, id: alone.id } });
  }, [openedAlone, phase, hits, source, markUsed]);

  const open = useCallback((i: number) => { markUsed(); rememberSearch(query); useViewer.getState().show(source, i); }, [markUsed, source, query]);

  const unfinished = index.state !== 'done' && index.textReady < index.total;
  const filtered = Object.keys(filter).length > 0 || view.type !== 'all';
  const noModel = pictureSearch === 'noModel' && model.state !== 'downloading';

  const notes = (
    <>
      {unfinished && <Note>{number(index.textReady)} of {number(index.total)} pictures are ready to search so far. More results may appear.</Note>}
      {noModel && (
        <Note action={<Button icon={Download} onClick={() => void attempt(() => backend.call('model.download', {}))}>Download ({fileSize(model.sizeBytes)})</Button>}>
          Only words are searched. To find pictures by what they show, download the search model.
        </Note>
      )}
      {model.state === 'downloading' && <Note>Downloading the search model: {Math.floor((model.downloadedBytes / Math.max(1, model.sizeBytes)) * 100)}%.</Note>}
      {pictureSearch === 'turnedOff' && !settings.pictureSearch && <Note action={<Button onClick={() => void changeSettings({ pictureSearch: true }).then(retry)}>Turn on</Button>}>Search by description is turned off.</Note>}
    </>
  );
  const hasNotes = unfinished || noModel || model.state === 'downloading' || pictureSearch === 'turnedOff';

  return (
    <div className={s.body}>
      <div className={s.head}>
        {choosing ? (
          <SelectionBar />
        ) : (
          <>
            <h1>Results</h1>
            <span role="status">{phase === 'failed' ? '' : hits.length ? count(hits.length, 'item') : phase === 'searching' ? 'Searching…' : 'No matches'}</span>
          </>
        )}
      </div>
      <FilterChips searchedIn={view}>
        {chips.length > 0 && chips.map((c) => <Chip key={c.id} removeLabel={`Search for the word “${c.source}” instead`} onRemove={() => ignoreChip(c.id)}>{c.label}</Chip>)}
      </FilterChips>
      {hasNotes && <div className={s.notes}>{notes}</div>}
      {phase === 'failed' ? (
        <EmptyState icon={ImageOff} title="Search didn’t work" actions={<Button look="primary" onClick={retry}>Try again</Button>}>{failure}</EmptyState>
      ) : phase === 'done' && !hits.length ? (
        <EmptyState
          icon={SearchX}
          title={`Nothing found for “${query}”`}
          actions={
            <>
              {chips.map((c) => <Button key={c.id} onClick={() => ignoreChip(c.id)}>Remove “{c.label}”</Button>)}
              {filtered && <Button onClick={() => { setFilter({}); searchAll(); }}>Search everything</Button>}
              <Button onClick={() => setSearch('')}>Clear search</Button>
            </>
          }
        >
          {unfinished ? 'Not every picture has been read yet, so it may still turn up.' : 'Try fewer words, or describe what the picture shows.'}
        </EmptyState>
      ) : (
        <ItemGrid key={query} source={source} label={`Results for ${query}`} caption={caption} onOpen={open} onUse={markUsed} menu={(ids, item) => itemMenu(ids, item, { onOpen: () => open(source.positionOf(item.id)) })} />
      )}
    </div>
  );
}
