import { create } from 'zustand';
import type { ItemId } from '@/backend';
import type { ItemSource } from './source';

interface ViewerStore {
  open: { source: ItemSource; index: number; id: ItemId } | null;
  details: boolean;
  /** Whether the words of the search are marked on the picture. */
  marks: boolean;
  show: (source: ItemSource, index: number) => void;
  move: (step: number) => void;
  close: () => void;
  toggleDetails: () => void;
  toggleMarks: () => void;
}

export const useViewer = create<ViewerStore>((set, get) => ({
  open: null,
  details: false,
  marks: true,
  show: (source, index) => {
    const item = source.at(index);
    if (item) set({ open: { source, index, id: item.id } });
  },
  move: (step) => {
    const { open } = get();
    if (!open) return;
    const index = open.index + step;
    // Waits when the next item has not arrived yet, rather than showing a blank frame.
    const item = open.source.at(index);
    if (item) set({ open: { ...open, index, id: item.id } });
    else if (index >= 0 && index < open.source.total) open.source.need(index, index + 1);
  },
  close: () => set({ open: null }),
  toggleDetails: () => set((s) => ({ details: !s.details })),
  toggleMarks: () => set((s) => ({ marks: !s.marks })),
}));
