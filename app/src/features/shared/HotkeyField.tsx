import { useState } from 'react';
import { backend } from '@/backend';
import { hotkeyFrom } from '@/lib/hotkey';
import { attempt, useApp } from '@/state';
import { Button } from '@/ui';

/** Shows the quick search keys. After pressing the button, the next key combination is used. */
export function HotkeyField() {
  const { settings, changeSettings } = useApp();
  const [recording, setRecording] = useState(false);
  const [problem, setProblem] = useState('');
  const choose = async (hotkey: string) => {
    setRecording(false);
    const answer = await attempt(() => backend.call('hotkey.check', { hotkey }));
    if (!answer) return;
    if (answer.available) void changeSettings({ hotkey });
    else setProblem(`${hotkey} is already used by Windows or another app. Try a different one.`);
  };
  return (
    <div style={{ textAlign: 'right' }}>
      <Button
        aria-label={recording ? 'Press the new keys' : `Quick search keys: ${settings.hotkey}. Change`}
        onClick={() => { setProblem(''); setRecording(true); }}
        onBlur={() => setRecording(false)}
        onKeyDown={(e) => {
          if (!recording || e.key === 'Tab') return;
          e.preventDefault();
          e.stopPropagation();
          if (e.key === 'Escape') return setRecording(false);
          const hotkey = hotkeyFrom(e);
          if (hotkey) void choose(hotkey);
        }}
      >
        {recording ? 'Press keys…' : settings.hotkey}
      </Button>
      {problem && <p role="alert" style={{ color: 'var(--danger)', marginTop: 4, maxWidth: 260 }}>{problem}</p>}
    </div>
  );
}
