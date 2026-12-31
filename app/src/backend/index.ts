import { createMockBackend } from './mock';
import { betweenTabs } from './mock/tabs';
import { createTauriBackend, withShell } from './tauri';
import type { Backend } from './types';

export * from './types';

function choose(): Backend {
  // Tauri sets this while it builds the Windows app. In a normal browser everything is pretend.
  if (!import.meta.env.TAURI_ENV_PLATFORM) return betweenTabs(createMockBackend());
  // `npm run app:mock` asks for pretend pictures, which works until the engine exists.
  return import.meta.env.MODE === 'mock' ? withShell(createMockBackend()) : createTauriBackend();
}

export const backend: Backend = choose();
