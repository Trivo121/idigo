import { backend, type ActionResult, type AlbumId, type ItemId, type ItemSummary } from '@/backend';
import { count } from '@/lib/format';
import { toast } from '@/ui';
import { attempt, useApp, useSelection } from './app';
import { ListSource } from './source';
import { useViewer } from './viewer';

const FAILED: Partial<Record<ActionResult['failed'][number]['reason'], string>> = {
  cloudOnly: 'only online',
  fileMissing: 'missing',
  fileInUse: 'open in another app',
  noPermission: 'protected by Windows',
};

/** "2 couldn't be deleted (only online)." or nothing when all went well. */
function describeFailures({ failed }: ActionResult, verb: string): string {
  if (!failed.length) return '';
  const reasons = [...new Set(failed.map((f) => FAILED[f.reason] ?? 'an error'))].join(', ');
  return ` ${count(failed.length, 'item')} couldn’t be ${verb} (${reasons}).`;
}

export async function deleteItems(ids: ItemId[]) {
  if (!ids.length) return;
  const result = await attempt(() => backend.call('items.delete', { ids }));
  if (!result) return;
  useSelection.getState().clear();
  const { done } = result;
  const problems = describeFailures(result, 'deleted');
  const source = useViewer.getState().open?.source;
  if (source instanceof ListSource) source.remove(done);
  if (done.length)
    toast(`${count(done.length, 'item')} moved to Recently Deleted.${problems}${result.notice ? ` ${result.notice}` : ''}`, {
      label: 'Undo',
      run: () => void restoreItems(done),
    });
  else toast(problems.trim());
}

export async function restoreItems(ids: ItemId[]) {
  const result = await attempt(() => backend.call('trash.restore', { ids }));
  if (!result) return;
  const taken = result.failed.filter((f) => f.reason === 'pathTaken').map((f) => f.id);
  if (taken.length)
    toast(`${count(taken.length, 'item')} couldn’t go back because another file has the same name.`, {
      label: 'Keep both',
      run: () => void attempt(() => backend.call('trash.restore', { ids: taken, keepBoth: true })),
    });
  else toast(`${count(result.done.length, 'item')} restored.${describeFailures(result, 'restored')}`);
}

export async function setFavourite(ids: ItemId[], value: boolean) {
  const ok = await attempt(() => backend.call('items.setFavourite', { ids, value }));
  if (ok !== undefined && ids.length > 1) toast(value ? `${count(ids.length, 'item')} added to Favourites.` : `${count(ids.length, 'item')} removed from Favourites.`);
}

export async function addToAlbum(album: { id: number; name: string }, itemIds: ItemId[]) {
  const ok = await attempt(() => backend.call('albums.addItems', { id: album.id, itemIds }));
  if (ok) toast(`${count(itemIds.length, 'item')} added to ${album.name}.`);
}

export async function removeFromAlbum(id: number, itemIds: ItemId[]) {
  const ok = await attempt(() => backend.call('albums.removeItems', { id, itemIds }));
  if (!ok) return;
  useSelection.getState().clear();
  toast(`${count(itemIds.length, 'item')} removed from ${ok.name}.`, {
    label: 'Undo',
    run: () => void attempt(() => backend.call('albums.addItems', { id, itemIds })),
  });
}

export async function setAlbumCover(id: AlbumId, itemId: ItemId) {
  const ok = await attempt(() => backend.call('albums.setCover', { id, itemId }));
  if (ok) toast(`This picture is now the cover of ${ok.name}.`);
}

export async function reorderAlbums(ids: AlbumId[]) {
  const albums = await attempt(() => backend.call('albums.reorder', { ids }));
  if (albums) useApp.setState({ albums });
}

/** Called when a search was useful: a result was opened, or Enter was pressed. */
export const rememberSearch = (text: string) => void backend.call('search.remember', { text }).catch(() => undefined);

export async function copyItems(ids: ItemId[]) {
  const result = await attempt(() => backend.call('items.copy', { ids }));
  if (!result) return;
  const problems = describeFailures(result, 'copied');
  const { done } = result;
  if (!done.length) toast(problems.trim());
  else toast(`${count(done.length, 'item')} copied${ids.length > 1 ? ' as files. Paste them into a folder or a chat.' : '.'}${problems}`);
}

export async function copyPicture(item: Pick<ItemSummary, 'id' | 'kind'>) {
  const ok = await attempt(() => backend.call('items.copy', { ids: [item.id] }));
  if (ok !== undefined) toast(item.kind === 'video' ? 'Video copied as a file.' : 'Picture copied.');
}

export async function copyText(id: ItemId) {
  const details = await attempt(() => backend.call('items.get', { id }));
  if (!details) return;
  const { status, lines } = details.text;
  if (!lines.length) {
    toast(status === 'waiting' ? 'This picture hasn’t been read yet.' : 'No text found in this picture.');
    return;
  }
  await copyWords(lines.map((l) => l.text).join('\n'), 'Text copied.');
}

export async function copyWords(text: string, done: string) {
  try {
    await navigator.clipboard.writeText(text);
    toast(done);
  } catch {
    toast('Windows didn’t allow copying. Try again.');
  }
}

export const openLink = (url: string) => void attempt(() => backend.call('app.openLink', { url }));
export const openFile = (id: ItemId) => void attempt(() => backend.call('items.open', { id }));
export const revealFile = (id: ItemId) => void attempt(() => backend.call('items.reveal', { id }));
