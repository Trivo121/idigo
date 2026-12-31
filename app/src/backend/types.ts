/**
 * The contract between the screens and the backend.
 *
 * Every request the screens can make is an entry in `Methods`. Every message the backend can
 * send without being asked is an entry in `Events`. The same names travel as JSON-RPC between
 * the app and the C# engine, so changing anything here changes both sides. See docs/CONTRACT.md.
 */
export const CONTRACT_VERSION = 2;

export type ItemId = number;
export type AlbumId = number;
export type FolderId = number;
/** Local date and time without a time zone, such as "2026-03-14T18:05:00". */
export type LocalDateTime = string;
/** Local date, such as "2026-03-14". */
export type LocalDate = string;

// ---------------------------------------------------------------- items

export type ItemKind = 'photo' | 'screenshot' | 'video';

/**
 * ok              the file can be opened
 * missing         the file or its drive cannot be found
 * cloud           the file is only online, and opening it would download it
 * unreadable      the file is there but damaged
 * needsExtension  the file is fine, but Windows needs an add-on from its Store to open this format,
 *                 as with HEIC photos from iPhones
 */
export type ItemStatus = 'ok' | 'missing' | 'cloud' | 'unreadable' | 'needsExtension';

/** Everything a tile needs. Keep it small: thousands are sent at a time. */
export interface ItemSummary {
  id: ItemId;
  name: string;
  kind: ItemKind;
  date: LocalDateTime;
  width: number;
  height: number;
  /** Main colour as "#rrggbb", shown until the thumbnail arrives. */
  colour: string;
  favourite: boolean;
  status: ItemStatus;
  /** Videos only. */
  durationMs?: number;
  /** 0 until there is a thumbnail. Goes up when it changes, so old copies are not reused. */
  thumbVersion: number;
}

export interface ItemDetails extends ItemSummary {
  path: string;
  folderName: string;
  dateSource: 'taken' | 'modified';
  sizeBytes: number;
  camera?: string;
  /** Where it was taken, if the camera noted it. In degrees: north and east are positive. */
  location?: { latitude: number; longitude: number };
  albumIds: AlbumId[];
  text: RecognisedText;
}

export interface RecognisedText {
  /** none: checked, and there is no text. skipped: this kind of file is not read. */
  status: 'waiting' | 'done' | 'none' | 'skipped';
  lines: TextLine[];
}

export interface TextLine {
  text: string;
  /** Position as fractions of the picture's width and height: left, top, width, height. */
  box: [number, number, number, number];
  /** Left out when the line is straight. Else the box is turned clockwise around its middle by this many degrees. */
  tilt?: number;
}

// ---------------------------------------------------------------- what to show

export type View =
  | { type: 'all' }
  /** What arrived in the chosen folders in the last 30 days, the latest arrival first. */
  | { type: 'recent' }
  | { type: 'favourites' }
  | { type: 'screenshots' }
  | { type: 'videos' }
  | { type: 'album'; id: AlbumId }
  | { type: 'folder'; id: FolderId };

/** All conditions apply together. Leaving one out means "any". */
export interface ItemFilter {
  view: View;
  kinds?: ItemKind[];
  folderIds?: FolderId[];
  /** Both ends are included. */
  from?: LocalDate;
  to?: LocalDate;
  favourite?: boolean;
}

export type GroupBy = 'day' | 'month' | 'year';

/**
 * Newest group first. Item 0 is the first item of the first group. A key is the beginning of a
 * date: "2026-03-14", "2026-03" or "2026". In the view "recent" it is the date of arrival.
 */
export interface Timeline {
  total: number;
  groups: { key: string; count: number }[];
}

// ---------------------------------------------------------------- search

export interface SearchRequest {
  text: string;
  filter: ItemFilter;
  /** Ids of chips the user removed. Their words are searched for instead. */
  ignoredChips: string[];
  /** fast: words only, on every keystroke. full: words and picture content. */
  mode: 'fast' | 'full';
  limit: number;
}

/** A filter the backend found in the typed words, such as "March". */
export interface SearchChip {
  id: string;
  kind: 'date' | 'type' | 'folder' | 'favourite';
  label: string;
  /** The words it came from. */
  source: string;
}

export type MatchReason = 'text' | 'picture' | 'both' | 'name';

export interface SearchHit {
  item: ItemSummary;
  reason: MatchReason;
  /** Text around the match, with the matching parts as [start, end] positions. */
  snippet?: { text: string; ranges: [number, number][] };
}

/** Which parts of a line in `ItemDetails.text.lines` match a search, as [start, end] positions. */
export interface Mark {
  line: number;
  ranges: [number, number][];
}

export interface SearchResponse {
  hits: SearchHit[];
  chips: SearchChip[];
  /** Whether picture content was used, and if not, why. */
  pictureSearch: 'used' | 'notAsked' | 'noModel' | 'turnedOff' | 'loading';
}

// ---------------------------------------------------------------- folders

export interface Folder {
  id: FolderId;
  path: string;
  name: string;
  enabled: boolean;
  /** Folders inside this one that are not indexed. */
  excluded: string[];
  itemCount: number;
  status: 'ok' | 'scanning' | 'unavailable';
  lastScan?: LocalDateTime;
}

export interface FolderSuggestion {
  path: string;
  name: string;
  /**
   * Null while counting. Pictures inside another suggested folder are left out: Screenshots is
   * usually inside Pictures, and no file may be counted twice. The same goes for Folder.itemCount.
   */
  itemCount: number | null;
  recommended: boolean;
}

// ---------------------------------------------------------------- albums and deleted items

export interface Album {
  id: AlbumId;
  name: string;
  itemCount: number;
  cover?: { id: ItemId; thumbVersion: number; colour: string };
}

export interface DeletedItem {
  item: ItemSummary;
  originalPath: string;
  deletedAt: LocalDateTime;
  /** Days until it goes to the Windows Recycle Bin. */
  daysLeft: number;
  /**
   * False when its drive has no Recycle Bin, as with most USB sticks. Windows would then delete it
   * for good, so it stays here after its 30 days, with `daysLeft` 0, until the user decides.
   */
  recycleBin: boolean;
}

/** Used by every action on several items, because some can fail while others succeed. */
export interface ActionResult {
  done: ItemId[];
  failed: { id: ItemId; reason: ErrorCode; message: string }[];
  /**
   * Something the user should know although it worked. For example, the first time a file leaves
   * a OneDrive folder: it also disappears from their other devices until it is restored.
   */
  notice?: string;
}

// ---------------------------------------------------------------- indexing and model

export interface IndexStatus {
  state: 'scanning' | 'working' | 'paused' | 'done' | 'stopped';
  /** Set while the state is paused. Only a pause by the user can be ended with `index.setPaused`. */
  pausedBy?: 'user' | 'battery' | 'fullscreen' | 'diskFull';
  total: number;
  /** How many items can be found by their words, and by their content. */
  textReady: number;
  pictureReady: number;
  skipped: number;
  /** Null until there is enough history to estimate. */
  minutesLeft: number | null;
}

export interface SkippedFile {
  id: ItemId;
  path: string;
  stage: 'read' | 'thumbnail' | 'picture' | 'text';
  message: string;
}

export interface ModelStatus {
  state: 'notInstalled' | 'downloading' | 'paused' | 'checking' | 'ready' | 'failed';
  sizeBytes: number;
  downloadedBytes: number;
  message?: string;
}

// ---------------------------------------------------------------- settings

export interface Settings {
  theme: 'system' | 'light' | 'dark';
  tileSize: 'small' | 'medium' | 'large';
  tileFit: 'fill' | 'whole';
  groupBy: GroupBy;
  indexSpeed: 'quiet' | 'normal' | 'fast';
  indexOnBattery: boolean;
  pictureSearch: boolean;
  hotkey: string;
  startWithWindows: boolean;
}

export interface StorageUse {
  thumbnailsBytes: number;
  indexBytes: number;
  modelBytes: number;
  deletedItemsBytes: number;
  deletedItemsCount: number;
}

export interface AppState {
  contractVersion: number;
  appVersion: string;
  setupDone: boolean;
  /** How capable this PC is. Decides the defaults for description search. */
  pcLevel: 'comfortable' | 'standard' | 'minimum';
  settings: Settings;
}

// ---------------------------------------------------------------- errors

export type ErrorCode =
  | 'notFound'
  | 'fileMissing'
  | 'fileInUse'
  | 'noPermission'
  | 'nameTaken'
  | 'pathTaken'
  | 'driveUnavailable'
  | 'cloudOnly'
  | 'diskFull'
  | 'offline'
  | 'notSupported'
  | 'engineStopped'
  | 'internal';

export class BackendError extends Error {
  readonly code: ErrorCode;
  constructor(code: ErrorCode, message: string) {
    super(message);
    this.name = 'BackendError';
    this.code = code;
  }
}

// ---------------------------------------------------------------- requests

type Nothing = Record<string, never>;

export interface Methods {
  'app.getState': { params: Nothing; result: AppState };
  'app.completeSetup': { params: Nothing; result: null };
  /** Held files are restored or sent to the Recycle Bin first. They are never lost. */
  'app.deleteAllData': { params: { heldFiles: 'restore' | 'recycle' }; result: null };
  /** Opens the Microsoft Store at the add-on that is missing for `needsExtension` pictures. */
  'app.openStore': { params: Nothing; result: null };
  /** Opens a web or email address found in a picture. Any other kind of address is refused. */
  'app.openLink': { params: { url: string }; result: null };

  'folders.suggest': { params: Nothing; result: FolderSuggestion[] };
  /** Opens the Windows folder window. Null when the user cancels. */
  'folders.pick': { params: Nothing; result: string | null };
  'folders.list': { params: Nothing; result: Folder[] };
  'folders.add': { params: { paths: string[] }; result: Folder[] };
  'folders.update': { params: { id: FolderId; enabled?: boolean; excluded?: string[] }; result: Folder };
  /** Forgets the folder. The files in it are not touched. */
  'folders.remove': { params: { id: FolderId }; result: null };

  'timeline.get': { params: { filter: ItemFilter; groupBy: GroupBy }; result: Timeline };
  'items.list': { params: { filter: ItemFilter; offset: number; limit: number }; result: ItemSummary[] };
  /** Ids only, for selecting a range or everything. `to` is not included. */
  'items.ids': { params: { filter: ItemFilter; from: number; to: number }; result: ItemId[] };
  'items.get': { params: { id: ItemId }; result: ItemDetails };
  'items.setFavourite': { params: { ids: ItemId[]; value: boolean }; result: null };
  'items.delete': { params: { ids: ItemId[] }; result: ActionResult };
  /** One item is copied as a picture and as a file. Several are copied as files. */
  'items.copy': { params: { ids: ItemId[] }; result: ActionResult };
  'items.open': { params: { id: ItemId }; result: null };
  'items.reveal': { params: { id: ItemId }; result: null };
  /** Starts a Windows drag, so files can be dropped into other apps. */
  'items.drag': { params: { ids: ItemId[] }; result: null };

  'trash.list': { params: Nothing; result: DeletedItem[] };
  /** Never overwrites. A taken path fails with `pathTaken` unless `keepBoth` is true. */
  'trash.restore': { params: { ids: ItemId[]; keepBoth?: boolean }; result: ActionResult };
  /** Deletes for good where the drive has no Recycle Bin. The page has asked the user first. */
  'trash.recycle': { params: { ids: ItemId[] }; result: ActionResult };

  /** In the user's order. A new album comes first. */
  'albums.list': { params: Nothing; result: Album[] };
  'albums.create': { params: { name: string; itemIds?: ItemId[] }; result: Album };
  'albums.rename': { params: { id: AlbumId; name: string }; result: Album };
  /** Deletes the album. The pictures in it are not touched. */
  'albums.delete': { params: { id: AlbumId }; result: null };
  'albums.addItems': { params: { id: AlbumId; itemIds: ItemId[] }; result: Album };
  'albums.removeItems': { params: { id: AlbumId; itemIds: ItemId[] }; result: Album };
  /** The first picture is the cover until the user chooses another, or takes that one out. */
  'albums.setCover': { params: { id: AlbumId; itemId: ItemId }; result: Album };
  /** All albums in their new order. */
  'albums.reorder': { params: { ids: AlbumId[] }; result: Album[] };

  'search.run': { params: SearchRequest; result: SearchResponse };
  /** A first search to try, taken from text already found. Null when too little is ready. */
  'search.suggest': { params: Nothing; result: string | null };
  /** Where the words are in one picture. Empty unless all of them are in its text or name. */
  'search.marks': { params: { id: ItemId; text: string; ignoredChips: string[] }; result: Mark[] };
  /** The last searches that led somewhere, newest first. At most 8. They never leave this PC. */
  'search.recent': { params: Nothing; result: string[] };
  'search.remember': { params: { text: string }; result: string[] };
  'search.clearRecent': { params: Nothing; result: null };

  'index.getStatus': { params: Nothing; result: IndexStatus };
  'index.setPaused': { params: { paused: boolean }; result: IndexStatus };
  'index.listSkipped': { params: Nothing; result: SkippedFile[] };
  'index.retrySkipped': { params: Nothing; result: null };
  /** Rebuilds text, thumbnails and picture search. Albums and favourites are kept. */
  'index.reset': { params: Nothing; result: null };

  'model.get': { params: Nothing; result: ModelStatus };
  'model.download': { params: Nothing; result: null };
  'model.pauseDownload': { params: Nothing; result: null };
  'model.remove': { params: Nothing; result: null };

  'settings.update': { params: Partial<Settings>; result: Settings };
  /** Whether another app already uses these keys. */
  'hotkey.check': { params: { hotkey: string }; result: { available: boolean } };
  'storage.get': { params: Nothing; result: StorageUse };

  /** Brings the main window forward, showing one item or a search. */
  'window.showMain': { params: { itemId?: ItemId; search?: string }; result: null };
  'window.hideQuick': { params: Nothing; result: null };
}

// ---------------------------------------------------------------- messages from the backend

export interface Events {
  /** Items were added, removed or changed. Reload what is on screen. */
  'library.changed': { reason: 'added' | 'removed' | 'updated' };
  'folders.changed': Folder[];
  'albums.changed': Album[];
  'trash.changed': { count: number };
  'index.changed': IndexStatus;
  'model.changed': ModelStatus;
  'settings.changed': Settings;
  /** Sent to the main window by `window.showMain`. */
  'main.show': { itemId?: ItemId; search?: string };
  /** Sent each time the quick search window opens. */
  'quick.shown': Record<string, never>;
  /**
   * True: the engine came back after a crash, so load everything again.
   * False: it kept crashing or is missing. `app.getState` tries to start it once more.
   */
  'engine.changed': { running: boolean };
}

export type Method = keyof Methods;
export type EventName = keyof Events;

export interface Backend {
  call<M extends Method>(method: M, params: Methods[M]['params']): Promise<Methods[M]['result']>;
  on<E extends EventName>(event: E, handler: (payload: Events[E]) => void): () => void;
  /** Address of a 256 px thumbnail. */
  thumbUrl(item: { id: ItemId; thumbVersion: number }): string;
  /** Address of the full picture or video. */
  mediaUrl(item: { id: ItemId; thumbVersion: number }): string;
}
