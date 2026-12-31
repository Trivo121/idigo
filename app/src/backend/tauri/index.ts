import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { BackendError, type Backend, type ErrorCode, type EventName, type Events, type Method } from '../types';

/**
 * Talks to the Windows shell in src-tauri, which answers some requests itself and passes the
 * rest to the C# engine. See docs/CONTRACT.md, "Who answers what".
 */
export function createTauriBackend(): Backend {
  return {
    async call(method, params) {
      try {
        return await invoke('call', { method, params });
      } catch (error) {
        const { code, message } = (typeof error === 'object' && error !== null ? error : {}) as { code?: ErrorCode; message?: string };
        throw new BackendError(code ?? 'internal', message ?? String(error));
      }
    },
    on(event, handler) {
      // Tauri event names cannot contain dots.
      const listening = listen(event.replace('.', ':'), ({ payload }) => handler(payload as never));
      // The main window may have been opened to show something, before this page could listen.
      if (event === 'main.show')
        void listening.then(() => invoke<Events['main.show'] | null>('take_pending')).then((target) => {
          if (target) (handler as (payload: Events['main.show']) => void)(target);
        });
      return () => void listening.then((stop) => stop());
    },
    // On Windows, Tauri serves a custom address scheme as http://<scheme>.localhost.
    thumbUrl: ({ id, thumbVersion }) => `http://thumb.localhost/${id}?v=${thumbVersion}`,
    mediaUrl: ({ id, thumbVersion }) => `http://media.localhost/${id}?v=${thumbVersion}`,
  };
}

const SHELL_METHODS: Method[] = ['folders.pick', 'hotkey.check', 'window.showMain', 'window.hideQuick'];
const SHELL_EVENTS: EventName[] = ['main.show', 'quick.shown'];

/** The real windows with pretend pictures. For trying the Windows app before the engine exists. */
export function withShell(mock: Backend): Backend {
  const shell = createTauriBackend();
  return {
    ...mock,
    call: (method, params) => (SHELL_METHODS.includes(method) ? shell : mock).call(method, params),
    on: (event, handler) => (SHELL_EVENTS.includes(event) ? shell : mock).on(event, handler),
  };
}
