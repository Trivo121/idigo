// @vitest-environment node
import { spawn, type ChildProcess } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createInterface } from 'node:readline';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { CONTRACT_VERSION, type Method, type Methods } from './types';

/**
 * Talks to a real engine the way the shell does. Runs only when IDIGO_ENGINE holds its path.
 * The engine starts with an empty library, so this checks the connection and the basic answers.
 */
const program = process.env.IDIGO_ENGINE;

interface Message {
  id?: number;
  method?: string;
  params?: unknown;
  result?: unknown;
  error?: { message: string; data?: { code?: string } };
}

class Connection {
  readonly messages: Message[] = [];
  /** Lines that were not valid messages. There must be none. */
  readonly noise: string[] = [];
  readonly exited: Promise<number | null>;
  private readonly process: ChildProcess;
  private readonly waiting = new Map<number, (m: Message) => void>();
  private next = 1;

  constructor(data: string) {
    this.process = spawn(program!, ['--data', data], { stdio: ['pipe', 'pipe', 'inherit'] });
    this.exited = new Promise((done) => this.process.on('exit', done));
    createInterface({ input: this.process.stdout! }).on('line', (line) => {
      try {
        const m = JSON.parse(line) as Message;
        if (m.id === undefined) this.messages.push(m);
        else this.waiting.get(m.id)?.(m);
      } catch {
        this.noise.push(line);
      }
    });
  }

  async call<M extends Method>(method: M, params: Methods[M]['params']): Promise<Methods[M]['result']> {
    const id = this.next++;
    const answer = new Promise<Message>((done) => this.waiting.set(id, done));
    this.process.stdin!.write(`${JSON.stringify({ jsonrpc: '2.0', id, method, params })}\n`);
    const { result, error } = await answer;
    if (error) throw Object.assign(new Error(error.message), { code: error.data?.code });
    return result as Methods[M]['result'];
  }

  close() {
    this.process.stdin!.end();
  }
}

describe.runIf(program)('The engine', () => {
  let data: string;
  let engine: Connection;
  beforeEach(() => {
    data = mkdtempSync(join(tmpdir(), 'idigo-'));
    engine = new Connection(data);
  });
  afterEach(async () => {
    engine.close();
    await engine.exited;
    rmSync(data, { recursive: true, force: true });
    expect(engine.noise).toEqual([]);
  });

  it('states its contract version and starts with Setup', async () => {
    expect(await engine.call('app.getState', {})).toMatchObject({ contractVersion: CONTRACT_VERSION, setupDone: false });
  });

  it('answers for an empty library', async () => {
    const filter = { view: { type: 'all' } } as const;
    expect(await engine.call('timeline.get', { filter, groupBy: 'day' })).toEqual({ total: 0, groups: [] });
    expect(await engine.call('items.list', { filter, offset: 0, limit: 200 })).toEqual([]);
    expect(await engine.call('trash.list', {})).toEqual([]);
    expect((await engine.call('search.run', { text: 'exam', mode: 'fast', ignoredChips: [], filter, limit: 10 })).hits).toEqual([]);
  });

  it('answers many requests at once, each with its own answer', async () => {
    const names = Array.from({ length: 20 }, (_, i) => `Album ${i}`);
    const albums = await Promise.all(names.map((name) => engine.call('albums.create', { name })));
    expect(albums.map((a) => a.name)).toEqual(names);
  });

  it('explains errors with a code', async () => {
    await engine.call('albums.create', { name: 'Trip' });
    await expect(engine.call('albums.create', { name: 'trip' })).rejects.toMatchObject({ code: 'nameTaken' });
    await expect(engine.call('items.get', { id: 12345 })).rejects.toMatchObject({ code: 'notFound' });
  });

  it('keeps recent searches and the order of albums after a restart', async () => {
    const [a, b] = [await engine.call('albums.create', { name: 'A' }), await engine.call('albums.create', { name: 'B' })];
    expect((await engine.call('albums.reorder', { ids: [a.id, b.id] })).map((x) => x.name)).toEqual(['A', 'B']);
    expect(await engine.call('search.remember', { text: 'exam' })).toEqual(['exam']);
    engine.close();
    await engine.exited;
    engine = new Connection(data);
    expect((await engine.call('albums.list', {})).map((x) => x.name)).toEqual(['A', 'B']);
    expect(await engine.call('search.recent', {})).toEqual(['exam']);
    expect(await engine.call('search.clearRecent', {})).toBeNull();
    expect(await engine.call('search.marks', { id: 1, text: 'exam', ignoredChips: [] })).toEqual([]);
    await expect(engine.call('app.openLink', { url: 'file:///C:/a.exe' })).rejects.toMatchObject({ code: 'notSupported' });
  });

  it('tells the page when something changed', async () => {
    await engine.call('settings.update', { theme: 'dark' });
    await expect.poll(() => engine.messages.map((m) => m.method)).toContain('settings.changed');
  });

  it('keeps settings and albums after a restart, and quits when its input closes', async () => {
    await engine.call('settings.update', { theme: 'dark' });
    await engine.call('albums.create', { name: 'Trip' });
    engine.close();
    expect(await engine.exited).toBe(0);
    engine = new Connection(data);
    expect((await engine.call('app.getState', {})).settings.theme).toBe('dark');
    expect((await engine.call('albums.list', {})).map((a) => a.name)).toEqual(['Trip']);
  });
});
