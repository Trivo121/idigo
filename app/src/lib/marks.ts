/**
 * Where words are in a line, as parts of its width. The text reader gives a box for each line, not
 * for each word, so this is worked out from how wide the letters before a word usually are.
 */
export function wordPlaces(text: string, ranges: [number, number][], widthOf: (text: string) => number): { left: number; width: number }[] {
  const whole = widthOf(text) || 1;
  return ranges.map(([from, to]) => {
    const left = widthOf(text.slice(0, from)) / whole;
    return { left, width: widthOf(text.slice(0, to)) / whole - left };
  });
}

let pen: CanvasRenderingContext2D | null | undefined;

export function letterWidth(text: string): number {
  if (pen === undefined) {
    pen = document.createElement('canvas').getContext('2d');
    if (pen) pen.font = '32px "Segoe UI", Arial, sans-serif';
  }
  return pen ? pen.measureText(text).width : text.length;
}
