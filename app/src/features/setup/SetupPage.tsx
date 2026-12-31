import { FolderPlus, HardDrive, ShieldCheck, WifiOff } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { backend, type FolderSuggestion } from '@/backend';
import { APP_NAME } from '@/brand';
import { HotkeyField } from '@/features/shared/HotkeyField';
import { ModelDownload } from '@/features/shared/ModelDownload';
import { count } from '@/lib/format';
import { attempt, useApp } from '@/state';
import { Button, Checkbox, Note, Switch } from '@/ui';
import s from './setup.module.css';

const STEPS = 4;

export function SetupPage() {
  const { model, settings, changeSettings, finishSetup } = useApp();
  const [step, setStep] = useState(0);
  const [folders, setFolders] = useState<(FolderSuggestion & { on: boolean })[]>([]);
  const [busy, setBusy] = useState(false);
  const title = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    void attempt(() => backend.call('folders.suggest', {})).then((list) => list && setFolders(list.map((f) => ({ ...f, on: f.recommended }))));
  }, []);
  // Moves screen readers and the keyboard to the new step.
  useEffect(() => title.current?.focus(), [step]);

  const chosen = folders.filter((f) => f.on);
  const total = chosen.reduce((sum, f) => sum + (f.itemCount ?? 0), 0);

  const addOther = async () => {
    const path = await attempt(() => backend.call('folders.pick', {}));
    if (!path) return;
    setFolders((list) => (list.some((f) => f.path === path) ? list.map((f) => (f.path === path ? { ...f, on: true } : f)) : [...list, { path, name: path.split('\\').pop() || path, itemCount: null, recommended: false, on: true }]));
  };
  const next = async () => {
    if (step === 1) {
      setBusy(true);
      const ok = await attempt(() => backend.call('folders.add', { paths: chosen.map((f) => f.path) }));
      setBusy(false);
      if (!ok) return;
    }
    if (step < STEPS - 1) setStep(step + 1);
    else {
      setBusy(true);
      await attempt(finishSetup);
      setBusy(false);
    }
  };

  const heading = (text: string) => <h1 ref={title} tabIndex={-1}>{text}</h1>;
  return (
    <main className={s.page}>
      <div className={s.card}>
        <div className={s.steps} role="img" aria-label={`Step ${step + 1} of ${STEPS}`}>{Array.from({ length: STEPS }, (_, i) => <i key={i} data-done={i <= step || undefined} />)}</div>

        {step === 0 && (
          <>
            {heading(`Find any picture on this PC with ${APP_NAME}`)}
            <p className={s.lead}>Search for the words inside your screenshots and photos, or describe what a picture shows.</p>
            <div className={s.content}>
              <div className={s.promise}><ShieldCheck size={20} aria-hidden /><strong>Private</strong><p>Your pictures, their text and your searches never leave this PC.</p></div>
              <div className={s.promise}><HardDrive size={20} aria-hidden /><strong>Your files stay put</strong><p>{APP_NAME} reads your folders where they are. It never edits a picture.</p></div>
              <div className={s.promise}><WifiOff size={20} aria-hidden /><strong>Works offline</strong><p>The internet is used only for one download and for updates.</p></div>
            </div>
          </>
        )}

        {step === 1 && (
          <>
            {heading('Choose folders to search')}
            <p className={s.lead}>Folders inside these are included. You can change this later in Settings.</p>
            <div className={s.content}>
              <div className={s.panel}>
                {folders.map((f) => (
                  <Checkbox key={f.path} checked={f.on} onChange={(on) => setFolders((list) => list.map((x) => (x.path === f.path ? { ...x, on } : x)))}>
                    <span className={s.folder}><span>{f.name}<small>{f.path}</small></span><span>{f.itemCount === null ? 'Not counted yet' : count(f.itemCount, 'item')}</span></span>
                  </Checkbox>
                ))}
              </div>
              <div><Button icon={FolderPlus} onClick={() => void addOther()}>Add another folder or drive</Button></div>
              {folders.length > 0 && !chosen.length && <Note tone="warning">Choose at least one folder. Without one there is nothing to search.</Note>}
            </div>
          </>
        )}

        {step === 2 && (
          <>
            {heading('Search by description')}
            <p className={s.lead}>To find “dog on the beach”, {APP_NAME} needs a search model that runs on this PC. It is downloaded once.</p>
            <div className={s.content}>
              <ModelDownload className={s.download} />
              <p style={{ color: 'var(--text-soft)' }}>You can skip this. Browsing and searching for words work without it. The download continues while you carry on.</p>
            </div>
          </>
        )}

        {step === 3 && (
          <>
            {heading('Search from anywhere')}
            <p className={s.lead}>Press these keys in any app to open a small search box.</p>
            <div className={s.content}>
              <div className={s.panel}>
                <div className={s.row}><div><strong>Quick search keys</strong></div><HotkeyField /></div>
                <div className={s.row}>
                  <div><strong>Start with Windows</strong><p>Needed for the keys to work before you open {APP_NAME}.</p></div>
                  <Switch label="Start with Windows" checked={settings.startWithWindows} onChange={(startWithWindows) => void changeSettings({ startWithWindows })} />
                </div>
              </div>
              <p style={{ color: 'var(--text-soft)' }}>{total > 0 ? `${count(total, 'picture')} will be made searchable in the background, newest first. ` : 'Your pictures will be made searchable in the background, newest first. '}You can browse them right away.</p>
            </div>
          </>
        )}

        <div className={s.actions}>
          {step > 0 ? <Button look="quiet" onClick={() => setStep(step - 1)}>Back</Button> : <span />}
          <Button look="primary" large disabled={busy || (step === 1 && !chosen.length)} onClick={() => void next()}>
            {step === 0 ? 'Choose folders' : step === 3 ? 'Show my pictures' : step === 2 && model.state === 'notInstalled' ? 'Skip for now' : 'Continue'}
          </Button>
        </div>
      </div>
    </main>
  );
}
