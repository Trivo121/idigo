import { Download, Pause, Play } from 'lucide-react';
import { backend } from '@/backend';
import { fileSize } from '@/lib/format';
import { attempt, useApp } from '@/state';
import { Button, Note, Progress } from '@/ui';

/** The state of the search model, with the one button that makes sense right now. */
export function ModelDownload({ className }: { className?: string }) {
  const { model } = useApp();
  const start = () => void attempt(() => backend.call('model.download', {}));
  const active = model.state === 'downloading' || model.state === 'paused' || model.state === 'checking';
  if (model.state === 'ready') return <Note>The search model is installed ({fileSize(model.sizeBytes)}).</Note>;
  if (model.state === 'failed') return <Note tone="danger" action={<Button onClick={start}>Try again</Button>}>{model.message ?? 'The download didn’t finish. Check your internet connection.'}</Note>;
  if (!active) return <div><Button icon={Download} onClick={start}>Download ({fileSize(model.sizeBytes)})</Button></div>;
  return (
    <div className={className}>
      <Progress label="Model download" value={model.downloadedBytes / Math.max(1, model.sizeBytes)} />
      <div>
        <span>{model.state === 'checking' ? 'Checking the download…' : `${fileSize(model.downloadedBytes)} of ${fileSize(model.sizeBytes)}`}</span>
        {model.state === 'paused' ? <Button icon={Play} onClick={start}>Resume</Button> : <Button icon={Pause} disabled={model.state === 'checking'} onClick={() => void attempt(() => backend.call('model.pauseDownload', {}))}>Pause</Button>}
      </div>
    </div>
  );
}
