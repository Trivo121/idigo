/**
 * Joins better results onto a list the user is already moving through. What they can see keeps
 * its place: known items stay where they are, vanished ones go, and new ones are added at the end.
 */
export function keepOrder<T>(shown: T[], next: T[], key: (item: T) => number): T[] {
  const fresh = new Map(next.map((n) => [key(n), n]));
  const kept: T[] = [];
  for (const old of shown) {
    const now = fresh.get(key(old));
    if (now) {
      kept.push(now);
      fresh.delete(key(old));
    }
  }
  return [...kept, ...fresh.values()];
}

/** Cuts text into plain and matching parts. */
export function splitMatches(text: string, ranges: [number, number][]): { text: string; match: boolean }[] {
  const parts: { text: string; match: boolean }[] = [];
  let at = 0;
  for (const [from, to] of [...ranges].sort((a, b) => a[0] - b[0])) {
    const start = Math.max(from, at);
    if (to <= start) continue;
    if (start > at) parts.push({ text: text.slice(at, start), match: false });
    parts.push({ text: text.slice(start, to), match: true });
    at = to;
  }
  if (at < text.length) parts.push({ text: text.slice(at), match: false });
  return parts;
}

/** The same list with one entry at another place. */
export function moved<T>(list: T[], entry: T, to: number): T[] {
  const rest = list.filter((x) => x !== entry);
  rest.splice(to, 0, entry);
  return rest;
}
