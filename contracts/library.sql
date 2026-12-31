-- library.db: what the user would miss if it were lost. Never deleted by "Reset index".
-- Only the engine process writes here. Schema version is kept in PRAGMA user_version.
PRAGMA journal_mode = WAL;
PRAGMA foreign_keys = ON;
PRAGMA user_version = 2;

-- Folders the user chose. A folder may be inside another one. A file belongs to the closest.
CREATE TABLE sources (
  id        INTEGER PRIMARY KEY,
  path      TEXT NOT NULL UNIQUE COLLATE NOCASE,
  name      TEXT NOT NULL,
  volume_id TEXT NOT NULL,
  enabled   INTEGER NOT NULL DEFAULT 1,
  last_scan TEXT,
  -- 1 when the user removed the folder but Recently Deleted still holds files from it.
  removed   INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE TABLE excluded_folders (
  source_id INTEGER NOT NULL REFERENCES sources (id) ON DELETE CASCADE,
  path      TEXT NOT NULL COLLATE NOCASE,
  PRIMARY KEY (source_id, path)
) STRICT, WITHOUT ROWID;

-- One row per picture or video.
CREATE TABLE items (
  -- AUTOINCREMENT, because an id must never be used again: thumbnails and pages remember them.
  id              INTEGER PRIMARY KEY AUTOINCREMENT,
  source_id       INTEGER NOT NULL REFERENCES sources (id) ON DELETE CASCADE,
  path            TEXT NOT NULL COLLATE NOCASE,
  name            TEXT NOT NULL,
  -- Windows identity of the file. It survives renames and moves on the same drive.
  volume_id       TEXT NOT NULL,
  file_id         TEXT,
  -- Hash of the size, the first 64 KB and the last 64 KB. Finds moves where file_id is missing.
  partial_hash    BLOB,
  size_bytes      INTEGER NOT NULL,
  modified_utc    INTEGER NOT NULL,
  -- Goes up when the file's content changes. The indexer compares it with what it has done.
  content_version INTEGER NOT NULL DEFAULT 1,
  kind            TEXT NOT NULL CHECK (kind IN ('photo', 'screenshot', 'video')),
  -- Local time as written by the camera, for example 2026-12-30T10:15:00.
  date            TEXT NOT NULL,
  date_source     TEXT NOT NULL CHECK (date_source IN ('taken', 'modified')),
  -- When the file arrived in its folder, also in local time. An old photo copied today arrived today.
  added           TEXT NOT NULL DEFAULT '',
  width           INTEGER NOT NULL DEFAULT 0,
  height          INTEGER NOT NULL DEFAULT 0,
  duration_ms     INTEGER,
  camera          TEXT,
  latitude        REAL,
  longitude       REAL,
  colour          TEXT NOT NULL DEFAULT '#808080',
  favourite       INTEGER NOT NULL DEFAULT 0,
  status          TEXT NOT NULL DEFAULT 'ok' CHECK (status IN ('ok', 'missing', 'cloud', 'unreadable', 'needsExtension')),
  -- 0 shown. 1 in Recently Deleted. 2 the file is gone although its folder can be read, so it was
  -- deleted or moved outside the app. Such a row waits for 30 days: if the file turns up again,
  -- its albums and favourite come back with it.
  hidden          INTEGER NOT NULL DEFAULT 0 CHECK (hidden IN (0, 1, 2)),
  gone_utc        INTEGER,
  -- 0 until there is a thumbnail, then the content_version it was made from.
  thumb_version   INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE UNIQUE INDEX items_path ON items (path) WHERE hidden = 0;
CREATE INDEX items_file ON items (volume_id, file_id);
CREATE INDEX items_hash ON items (partial_hash) WHERE partial_hash IS NOT NULL;
CREATE INDEX items_gone ON items (path) WHERE hidden = 2;
-- Serves the timeline, paging and every filter without reading the table itself.
CREATE INDEX items_timeline ON items (hidden, date DESC, id DESC, kind, source_id, favourite);
CREATE INDEX items_added ON items (hidden, added DESC, id DESC);

CREATE TABLE albums (
  id       INTEGER PRIMARY KEY,
  name     TEXT NOT NULL UNIQUE COLLATE NOCASE,
  created  TEXT NOT NULL,
  -- The user's order, lowest first.
  position INTEGER NOT NULL DEFAULT 0,
  -- Chosen by the user. Empty means the first picture.
  cover_id INTEGER REFERENCES items (id) ON DELETE SET NULL
) STRICT;

CREATE TABLE album_items (
  album_id INTEGER NOT NULL REFERENCES albums (id) ON DELETE CASCADE,
  item_id  INTEGER NOT NULL REFERENCES items (id) ON DELETE CASCADE,
  position INTEGER NOT NULL,
  PRIMARY KEY (album_id, item_id)
) STRICT, WITHOUT ROWID;
CREATE INDEX album_items_item ON album_items (item_id);

-- Every delete and restore in progress, and every held file. See BACKEND.md, "File safety".
CREATE TABLE trash (
  item_id       INTEGER PRIMARY KEY REFERENCES items (id) ON DELETE RESTRICT,
  state         TEXT NOT NULL CHECK (state IN ('deleting', 'held', 'restoring', 'recycling')),
  original_path TEXT NOT NULL,
  held_path     TEXT NOT NULL,
  target_path   TEXT,
  volume_id     TEXT NOT NULL,
  deleted_utc   INTEGER NOT NULL
) STRICT;
