/** Picture zoom. `scale` 1 means "fits the window"; x and y move the picture from the centre. */
export interface Zoom {
  scale: number;
  x: number;
  y: number;
}

interface Sizes {
  view: { width: number; height: number };
  /** Size of the picture when it fits the window. */
  fitted: { width: number; height: number };
  /** Scale at which one picture pixel is one screen pixel. */
  actual: number;
}

export const FIT: Zoom = { scale: 1, x: 0, y: 0 };

export function fitSize(picture: { width: number; height: number }, view: { width: number; height: number }) {
  const scale = Math.min(view.width / picture.width, view.height / picture.height, 1);
  return { width: picture.width * scale, height: picture.height * scale, actual: 1 / scale };
}

/** Stops the picture from being dragged out of the window. */
function hold({ scale, x, y }: Zoom, { view, fitted }: Sizes): Zoom {
  const limit = (size: number, room: number) => Math.max(0, (size * scale - room) / 2);
  const lx = limit(fitted.width, view.width);
  const ly = limit(fitted.height, view.height);
  return { scale, x: Math.max(-lx, Math.min(lx, x)), y: Math.max(-ly, Math.min(ly, y)) };
}

/** Zooms around a point, given from the centre of the window, so that point stays still. */
export function zoomTo(z: Zoom, scale: number, point: { x: number; y: number }, sizes: Sizes): Zoom {
  const next = Math.max(1, Math.min(Math.max(8, sizes.actual * 2), scale));
  if (next === 1) return FIT;
  const k = next / z.scale;
  return hold({ scale: next, x: point.x - (point.x - z.x) * k, y: point.y - (point.y - z.y) * k }, sizes);
}

export const pan = (z: Zoom, dx: number, dy: number, sizes: Sizes) => hold({ ...z, x: z.x + dx, y: z.y + dy }, sizes);
