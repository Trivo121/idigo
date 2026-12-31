import { useEffect } from 'react';
import { QuickSearch } from '@/features/quick/QuickSearch';
import { useApp } from '@/state';
import { Toasts } from '@/ui';

export function QuickApp() {
  const { start, settings } = useApp();
  useEffect(() => void start(), [start]);
  useEffect(() => {
    if (settings.theme === 'system') delete document.documentElement.dataset.theme;
    else document.documentElement.dataset.theme = settings.theme;
  }, [settings.theme]);
  return (
    <>
      <QuickSearch />
      <Toasts />
    </>
  );
}
