import type { ItemKind, ItemStatus, LocalDateTime } from '../types';
import { between, seeded, whole } from './random';
import { SCENES, sceneFacts } from './scenes';

export interface MockItem {
  id: number;
  scene: number;
  seed: number;
  kind: ItemKind;
  date: LocalDateTime;
  /** When the file arrived in its folder. */
  added: LocalDateTime;
  name: string;
  folderId: number;
  favourite: boolean;
  status: ItemStatus;
  durationMs?: number;
  sizeBytes: number;
}

export const TODAY: LocalDateTime = '2026-12-30T10:00:00';

export const FOLDERS = [
  { id: 1, name: 'Pictures', path: 'C:\\Users\\You\\Pictures' },
  { id: 2, name: 'Screenshots', path: 'C:\\Users\\You\\Pictures\\Screenshots' },
  { id: 3, name: 'Downloads', path: 'C:\\Users\\You\\Downloads' },
  { id: 4, name: 'Phone backup', path: 'E:\\Phone backup' },
] as const;

const pad = (n: number, size = 2) => String(n).padStart(size, '0');
const stamp = (d: Date) =>
  `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`;

const photoScenes = SCENES.map((s, i) => (s.kind === 'photo' ? i : -1)).filter((i) => i >= 0);
const shotScenes = SCENES.map((s, i) => (s.kind === 'screenshot' ? i : -1)).filter((i) => i >= 0);

/** Builds the pretend library, newest first. The same count always gives the same library. */
export function buildLibrary(count: number): MockItem[] {
  const r = seeded(7);
  const items: MockItem[] = [];
  const spanMinutes = 4 * 365 * 24 * 60;
  let t = new Date(TODAY).getTime();
  // Each trip or event is a run of similar pictures taken close together.
  let run = { left: 0, scene: 0 };
  for (let i = 0; i < count; i++) {
    const gap = (spanMinutes / count) * (r() < 0.75 ? between(r, 0.02, 0.4) : between(r, 1, 6.2));
    t -= gap * 60_000;
    const shot = r() < 0.42;
    if (!shot && run.left-- <= 0) run = { left: whole(r, 0, 3), scene: photoScenes[whole(r, 0, photoScenes.length - 1)]! };
    const scene = shot ? shotScenes[whole(r, 0, shotScenes.length - 1)]! : run.scene;
    const video = !shot && r() < 0.07;
    const date = new Date(t);
    const s = stamp(date);
    const id = count - i;
    const phone = SCENES[scene]!.sizes[0]![1] > SCENES[scene]!.sizes[0]![0];
    const odd = r();
    const kind: ItemKind = shot ? 'screenshot' : video ? 'video' : 'photo';
    const status: ItemStatus = i <= 12 ? 'ok' : odd < 0.004 ? 'missing' : odd < 0.01 ? 'cloud' : odd < 0.012 ? 'unreadable' : odd < 0.018 && kind === 'photo' ? 'needsExtension' : 'ok';
    items.push({
      id,
      scene,
      seed: id * 7 + scene,
      kind,
      date: s,
      // Now and then an old file is copied into a folder.
      added: i % 97 === 60 ? `2026-12-${pad(28 - (i % 9))}T12:00:00` : s,
      name: shot
        ? phone
          ? `Screenshot_${s.slice(0, 10).replaceAll('-', '')}_${s.slice(11).replaceAll(':', '')}.png`
          : `Screenshot ${s.slice(0, 10)} ${s.slice(11).replaceAll(':', '')}.png`
        : video
          ? `VID_${pad(id, 5)}.mp4`
          : `IMG_${pad(id, 5)}.${status === 'needsExtension' ? 'heic' : 'jpg'}`,
      folderId: shot ? (phone ? 4 : 2) : r() < 0.6 ? 4 : r() < 0.7 ? 1 : 3,
      favourite: r() < 0.06,
      status,
      ...(video ? { durationMs: whole(r, 4, 180) * 1000 } : {}),
      sizeBytes: Math.round(video ? between(r, 8e6, 2.4e8) : shot ? between(r, 1.2e5, 1.6e6) : between(r, 1.8e6, 7.5e6)),
    });
  }
  return items;
}

export const factsOf = (item: MockItem) => sceneFacts(item.scene, item.seed);
