/** Turns a key press into text such as "Ctrl+Shift+Space". Null until a real key joins a modifier. */
export function hotkeyFrom(e: { key: string; code: string; ctrlKey: boolean; altKey: boolean; shiftKey: boolean; metaKey: boolean }): string | null {
  if (['Control', 'Shift', 'Alt', 'Meta', 'AltGraph'].includes(e.key)) return null;
  const parts = [e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', e.metaKey && 'Win'].filter((p): p is string => Boolean(p));
  // Shift alone would swallow normal typing.
  if (!parts.some((p) => p !== 'Shift')) return null;
  const key = e.code === 'Space' ? 'Space' : /^Key[A-Z]$/.test(e.code) ? e.code.slice(3) : /^Digit\d$/.test(e.code) ? e.code.slice(5) : /^F\d{1,2}$/.test(e.code) ? e.code : null;
  return key && [...parts, key].join('+');
}
