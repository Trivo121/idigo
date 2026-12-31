import { RotateCcw, Trash2, X } from 'lucide-react';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { backend, type DeletedItem, type ItemId, type ItemSummary } from '@/backend';
import { ItemGrid } from '@/features/shared/ItemGrid';
import { count, number } from '@/lib/format';
import { attempt, ListSource, messageOf, restoreItems, useSelection } from '@/state';
import { Button, ConfirmDialog, EmptyState, IconButton, Note, toast } from '@/ui';
import s from './trash.module.css';

/** Past its 30 days, but Windows could only delete it for good. */
const isWaiting = (d: DeletedItem) => d.daysLeft === 0 && !d.recycleBin;

export function TrashPage() {
  const source = useMemo(() => new ListSource(), []);
  const [held, setHeld] = useState<DeletedItem[] | null>(null);
  const [failure, setFailure] = useState('');
  const [asking, setAsking] = useState<ItemId[] | null>(null);
  const selected = useSelection((x) => x.ids);
  const { clear, toggle } = useSelection.getState();

  const load = useCallback(async () => {
    try {
      const list = await backend.call('trash.list', {});
      source.replace(list.map((d) => d.item));
      setHeld(list);
      setFailure('');
    } catch (error) {
      setFailure(messageOf(error));
    }
  }, [source]);

  useEffect(() => {
    clear();
    // eslint-disable-next-line react-hooks/set-state-in-effect -- loads from the backend, then sets state
    void load();
    return backend.on('trash.changed', () => void load());
  }, [load, clear]);

  const byId = useMemo(() => new Map(held?.map((d) => [d.item.id, d])), [held]);
  const caption = useMemo(
    () => {
      const text = (item: ItemSummary) => { const d = byId.get(item.id); return !d ? '' : isWaiting(d) ? 'Waiting for you' : `${count(d.daysLeft, 'day')} left`; };
      return { height: 28, text, render: (item: ItemSummary) => <span className={s.days} data-soon={(byId.get(item.id)?.daysLeft ?? 0) <= 5 || undefined}>{text(item)}</span> };
    },
    [byId],
  );

  const recycle = async (ids: ItemId[]) => {
    const result = await attempt(() => backend.call('trash.recycle', { ids }));
    if (!result) return;
    clear();
    const forGood = ids.some((id) => byId.get(id)?.recycleBin === false);
    toast(`${count(result.done.length, 'item')} ${forGood ? 'deleted' : 'sent to the Windows Recycle Bin'}.${result.failed.length ? ` ${count(result.failed.length, 'item')} couldn’t be deleted.` : ''}`);
  };
  const restore = (ids: ItemId[]) => {
    clear();
    void restoreItems(ids);
  };

  const all = held?.map((d) => d.item.id) ?? [];
  const chosen = [...selected];
  const waiting = held?.filter(isWaiting).map((d) => d.item.id) ?? [];
  const forGood = asking?.filter((id) => byId.get(id)?.recycleBin === false).length ?? 0;
  return (
    <div className={s.page}>
      <div className={s.head}>
        {chosen.length > 0 && <IconButton icon={X} label="Clear selection" keys="Esc" onClick={clear} />}
        <h1>{chosen.length ? `${count(chosen.length, 'item')} selected` : 'Recently Deleted'}</h1>
        {all.length > 0 && (
          <>
            <Button icon={RotateCcw} onClick={() => restore(chosen.length ? chosen : all)}>{chosen.length ? 'Restore' : 'Restore all'}</Button>
            <Button look="danger" icon={Trash2} onClick={() => setAsking(chosen.length ? chosen : all)}>{chosen.length ? 'Delete now' : 'Delete all now'}</Button>
          </>
        )}
      </div>
      {failure ? (
        <EmptyState icon={Trash2} title="Couldn’t load Recently Deleted" actions={<Button look="primary" onClick={() => void load()}>Try again</Button>}>{failure}</EmptyState>
      ) : held && held.length === 0 ? (
        <EmptyState icon={Trash2} title="Nothing here">Pictures you delete stay here for 30 days, so you can change your mind.</EmptyState>
      ) : (
        <>
          <p className={s.about}>Restoring puts a picture back in its original folder. After 30 days it goes to the Windows Recycle Bin.</p>
          {waiting.length > 0 && (
            <div className={s.waiting}>
              <Note tone="warning" action={<><Button onClick={() => restore(waiting)}>{waiting.length === 1 ? 'Put it back' : 'Put them back'}</Button><Button look="danger" onClick={() => setAsking(waiting)}>Delete for good</Button></>}>
                The 30 days are over for {count(waiting.length, 'item')}, but {waiting.length === 1 ? 'its' : 'their'} drive has no Recycle Bin. Nothing is deleted until you decide.
              </Note>
            </div>
          )}
          <ItemGrid
            source={source}
            label="Recently Deleted"
            caption={caption}
            onOpen={(i) => { const item = source.at(i); if (item) toggle(item.id, i); }}
            onDelete={setAsking}
            menu={(ids) => [
              { label: 'Restore', icon: RotateCcw, onSelect: () => restore(ids) },
              { label: 'Delete now', icon: Trash2, danger: true, onSelect: () => setAsking(ids) },
            ]}
          />
        </>
      )}
      <ConfirmDialog
        open={asking !== null}
        onClose={() => setAsking(null)}
        title={`Delete ${count(asking?.length ?? 0, 'item')} now?`}
        text={
          !forGood
            ? `${asking?.length === 1 ? 'It goes' : 'They go'} to the Windows Recycle Bin.`
            : forGood === asking?.length
              ? 'This can’t be undone, because the drive has no Recycle Bin.'
              : `${number(forGood)} of them ${forGood === 1 ? 'is' : 'are'} on a drive without a Recycle Bin and will be deleted for good. The others go to the Windows Recycle Bin.`
        }
        confirm="Delete now"
        danger
        onConfirm={() => asking && void recycle(asking)}
      />
    </div>
  );
}
