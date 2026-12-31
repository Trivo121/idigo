/** Small seeded random generator, so the pretend library is the same on every run. */
export type Random = () => number;

export function seeded(seed: number): Random {
  let a = (seed * 2654435761) >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

export const between = (r: Random, min: number, max: number) => min + r() * (max - min);
export const whole = (r: Random, min: number, max: number) => Math.floor(between(r, min, max + 1));
export const pick = <T>(r: Random, list: readonly T[]): T => list[Math.floor(r() * list.length)]!;
