-- index.db: everything that can be made again from the pictures. "Reset index" deletes this file.
-- Only the indexer process writes here. Item ids come from library.db.
PRAGMA journal_mode = WAL;
PRAGMA user_version = 2;

-- What has been done for each item, and for which version of its content.
CREATE TABLE jobs (
  -- read: facts, thumbnail. picture: numbers for picture search. text: recognised text.
  -- text2: a second, more careful reading of difficult pages.
  item_id         INTEGER NOT NULL,
  stage           TEXT NOT NULL CHECK (stage IN ('read', 'picture', 'text', 'text2')),
  content_version INTEGER NOT NULL,
  -- Changes when a model changes, so only that stage runs again.
  stage_version   INTEGER NOT NULL,
  state           TEXT NOT NULL CHECK (state IN ('started', 'done', 'failed', 'skipped')),
  attempts        INTEGER NOT NULL DEFAULT 0,
  -- Seconds since 1970. A failed file is not tried again before this moment.
  retry_after     INTEGER NOT NULL DEFAULT 0,
  error           TEXT,
  PRIMARY KEY (item_id, stage)
) STRICT, WITHOUT ROWID;
CREATE INDEX jobs_unfinished ON jobs (state, stage) WHERE state <> 'done';

-- What the indexer learned by opening a file. The engine copies it into library.db.
-- seq always grows, so the engine only has to ask for rows after the last one it has seen.
CREATE TABLE facts (
  seq             INTEGER PRIMARY KEY AUTOINCREMENT,
  item_id         INTEGER NOT NULL UNIQUE,
  content_version INTEGER NOT NULL,
  status          TEXT NOT NULL,
  date_taken      TEXT,
  width           INTEGER NOT NULL DEFAULT 0,
  height          INTEGER NOT NULL DEFAULT 0,
  duration_ms     INTEGER,
  camera          TEXT,
  latitude        REAL,
  longitude       REAL,
  colour          TEXT,
  partial_hash    BLOB,
  has_thumbnail   INTEGER NOT NULL DEFAULT 0
) STRICT;

-- Recognised text, one row per line, with its place in the picture from 0 to 1. The place is that of
-- the straight line. "tilt" says how many degrees it is turned clockwise around its middle.
CREATE TABLE text_lines (
  item_id    INTEGER NOT NULL,
  line       INTEGER NOT NULL,
  text       TEXT NOT NULL,
  x REAL NOT NULL, y REAL NOT NULL, width REAL NOT NULL, height REAL NOT NULL,
  tilt       REAL NOT NULL DEFAULT 0,
  confidence REAL NOT NULL,
  PRIMARY KEY (item_id, line)
) STRICT, WITHOUT ROWID;

-- What search reads. rowid is the item id.
CREATE TABLE documents (
  item_id  INTEGER PRIMARY KEY,
  text     TEXT NOT NULL,
  name     TEXT NOT NULL,
  folder   TEXT NOT NULL,
  language TEXT
) STRICT;

-- Whole words and word beginnings. The categories keep Hindi vowel signs inside words.
CREATE VIRTUAL TABLE words USING fts5 (
  text, name, folder,
  content = 'documents', content_rowid = 'item_id',
  tokenize = "unicode61 remove_diacritics 0 categories 'L* N* Co Mn Mc'",
  prefix = '2 3'
);
-- Any three letters in a row, for the middle of words and for words that were read as one.
CREATE VIRTUAL TABLE pieces USING fts5 (
  text, name,
  content = 'documents', content_rowid = 'item_id',
  tokenize = 'trigram'
);

CREATE TRIGGER documents_added AFTER INSERT ON documents BEGIN
  INSERT INTO words (rowid, text, name, folder) VALUES (new.item_id, new.text, new.name, new.folder);
  INSERT INTO pieces (rowid, text, name) VALUES (new.item_id, new.text, new.name);
END;
CREATE TRIGGER documents_removed AFTER DELETE ON documents BEGIN
  INSERT INTO words (words, rowid, text, name, folder) VALUES ('delete', old.item_id, old.text, old.name, old.folder);
  INSERT INTO pieces (pieces, rowid, text, name) VALUES ('delete', old.item_id, old.text, old.name);
END;
CREATE TRIGGER documents_changed AFTER UPDATE ON documents BEGIN
  INSERT INTO words (words, rowid, text, name, folder) VALUES ('delete', old.item_id, old.text, old.name, old.folder);
  INSERT INTO pieces (pieces, rowid, text, name) VALUES ('delete', old.item_id, old.text, old.name);
  INSERT INTO words (rowid, text, name, folder) VALUES (new.item_id, new.text, new.name, new.folder);
  INSERT INTO pieces (rowid, text, name) VALUES (new.item_id, new.text, new.name);
END;

-- Where each picture's numbers are in the vector file.
CREATE TABLE vectors (
  item_id INTEGER PRIMARY KEY,
  slot    INTEGER NOT NULL UNIQUE
) STRICT;

-- 'vectors': name of the vector file in use. It changes when the file is rewritten without gaps.
CREATE TABLE meta (
  key   TEXT PRIMARY KEY,
  value TEXT NOT NULL
) STRICT, WITHOUT ROWID;
