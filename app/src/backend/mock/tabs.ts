import type { Backend } from '../types';

/** Lets quick search in one browser tab open a picture in another, as the two windows do in the app. */
export function betweenTabs(mock: Backend): Backend {
  if (typeof BroadcastChannel === 'undefined') return mock;
  const channel = new BroadcastChannel('idigo-mock');
  channel.onmessage = ({ data }: MessageEvent<{ itemId?: number; search?: string }>) => void mock.call('window.showMain', data);
  return {
    ...mock,
    call: (method, params) => {
      if (method === 'window.showMain') channel.postMessage(params);
      return mock.call(method, params);
    },
  };
}
