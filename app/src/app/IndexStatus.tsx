import { CircleCheck, CircleAlert, LoaderCircle, Pause, Play } from 'lucide-react';
import { backend, type IndexStatus as Status } from '@/backend';
import { count, number, timeLeft } from '@/lib/format';
import { attempt, useApp } from '@/state';
import { Button, Popover, Progress } from '@/ui';
import s from './app.module.css';

const PAUSED = { user: 'Paused', battery: 'Paused to save battery', fullscreen: 'Paused while another app is full screen', diskFull: 'Paused: disk almost full' };

/** What ends a pause that the user did not ask for. */
function whatHelps(i: Status, indexOnBattery: boolean) {
  if (i.state !== 'paused') return undefined;
  if (i.pausedBy === 'battery') return indexOnBattery ? 'It continues when battery saver is off.' : 'It continues when your laptop is plugged in.';
  if (i.pausedBy === 'fullscreen') return 'It continues when you leave the full-screen app.';
  if (i.pausedBy === 'diskFull') return 'Free at least 2 GB on the drive that Windows is on. It then continues by itself.';
  return undefined;
}

function headline(i: Status, engineRunning: boolean) {
  if (!engineRunning || i.state === 'stopped') return 'Search engine stopped';
  if (i.state === 'paused') return PAUSED[i.pausedBy ?? 'user'];
  if (i.state === 'scanning') return 'Finding pictures…';
  if (i.state === 'working') return `Getting ready: ${Math.floor((i.textReady / Math.max(1, i.total)) * 100)}%`;
  return 'Everything is searchable';
}

export function IndexStatus() {
  const { index, engineRunning, model, settings, changeSettings, go } = useApp();
  const title = headline(index, engineRunning);
  const busy = index.state === 'working' || index.state === 'scanning';
  const Icon = !engineRunning || index.state === 'stopped' ? CircleAlert : index.state === 'paused' ? Pause : busy ? LoaderCircle : CircleCheck;
  const help = whatHelps(index, settings.indexOnBattery);
  const done = index.total ? index.textReady / index.total : 1;

  return (
    <Popover
      align="start"
      label="Index status"
      trigger={
        <button type="button" className={s.index} aria-label={`Index status: ${title}`}>
          <span className={s.indexLine} style={index.state === 'done' ? { marginBottom: 0 } : undefined}><Icon size={14} aria-hidden /><span>{title}</span></span>
          {index.state !== 'done' && <Progress label="Pictures ready to search" value={done} />}
        </button>
      }
    >
      <div className={s.panel}>
        <h3>{title}</h3>
        {busy && <p>You can browse and search now. The newest pictures are done first.{index.minutesLeft !== null && ` This should take ${timeLeft(index.minutesLeft).replace(' left', '')} more.`}</p>}
        {help && <p>{help} You can browse and search meanwhile.</p>}
        <dl className={s.facts}>
          <dt>Pictures and videos</dt><dd>{number(index.total)}</dd>
          <dt>Searchable by words</dt><dd>{number(index.textReady)}</dd>
          <dt>Searchable by description</dt>
          <dd>{model.state === 'ready' && settings.pictureSearch ? number(index.pictureReady) : 'Off'}</dd>
        </dl>
        {index.skipped > 0 && <Button look="quiet" onClick={() => go({ name: 'settings', section: 'skipped' })}>{count(index.skipped, 'file')} couldn’t be read</Button>}
        {index.pausedBy === 'battery' && !settings.indexOnBattery && <Button icon={Play} onClick={() => void changeSettings({ indexOnBattery: true })}>Continue on battery</Button>}
        {index.state !== 'done' && !help && engineRunning && (
          <Button icon={index.state === 'paused' ? Play : Pause} onClick={() => void attempt(() => backend.call('index.setPaused', { paused: index.state !== 'paused' }))}>
            {index.state === 'paused' ? 'Resume' : 'Pause'}
          </Button>
        )}
      </div>
    </Popover>
  );
}
