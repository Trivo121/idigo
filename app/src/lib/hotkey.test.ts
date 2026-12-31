import { expect, it } from 'vitest';
import { hotkeyFrom } from './hotkey';

const press = (key: string, code: string, mods: Partial<Record<'ctrlKey' | 'altKey' | 'shiftKey' | 'metaKey', boolean>> = {}) =>
  hotkeyFrom({ key, code, ctrlKey: false, altKey: false, shiftKey: false, metaKey: false, ...mods });

it('needs a modifier and a normal key', () => {
  expect(press(' ', 'Space', { ctrlKey: true, shiftKey: true })).toBe('Ctrl+Shift+Space');
  expect(press('p', 'KeyP', { altKey: true })).toBe('Alt+P');
  expect(press('Control', 'ControlLeft', { ctrlKey: true })).toBeNull();
  expect(press('a', 'KeyA')).toBeNull();
  expect(press('A', 'KeyA', { shiftKey: true })).toBeNull();
});
