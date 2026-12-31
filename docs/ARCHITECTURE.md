# Architecture

How Idigo is built, in one page. It is the overview: [BACKEND.md](BACKEND.md), [FRONTEND.md](FRONTEND.md) and [CONTRACT.md](CONTRACT.md) hold the details.

**On this page:** [The big picture](#the-big-picture) · [Three processes](#three-processes) · [How a picture becomes searchable](#how-a-picture-becomes-searchable) · [How a search works](#how-a-search-works) · [Where data lives](#where-data-lives) · [Keeping files safe](#keeping-files-safe) · [Privacy](#privacy) · [Code map](#code-map) · [Main decisions](#main-decisions)

---

## The big picture

```mermaid
flowchart TB
  subgraph pc["Your PC"]
    subgraph shell["Shell: idigo.exe"]
      ui["Screens<br/>React"]
      win["Window, tray icon, keys<br/>Tauri, Rust"]
      ui <--> win
    end
    engine["Engine: idigo-engine.exe<br/>library, search, file moves<br/>C#"]
    indexer["Indexer: idigo-engine.exe --indexer<br/>opens pictures, runs the models<br/>C#"]
    pictures[/"Your pictures"/]
    data[("Idigo data<br/>library, index, previews")]
  end
  win <-->|"JSON messages"| engine
  engine <-->|"JSON messages"| indexer
  engine -->|"lists, moves when you delete"| pictures
  indexer -->|"reads only"| pictures
  engine <--> data
  indexer <--> data
```

There is no server. The three programs talk to each other through their standard input and output, one line of JSON per message, and open no network port.

---

## Three processes

| Process | Job | If it crashes |
|---|---|---|
| **Shell** | Shows the screens. Owns the window, the tray icon and the quick search keys. | The app closes, and Windows ends the other two |
| **Engine** | Answers the screens. Owns the library, search and every file move. | The shell restarts it. After repeated crashes it asks the user to try again. |
| **Indexer** | Opens pictures and runs the AI models | The engine restarts it and counts a failed attempt for the file it was reading |

**Why separate the indexer?** A damaged picture can crash an image decoder. In a process of its own, that does not affect browsing or searching.

---

## How a picture becomes searchable

```mermaid
flowchart LR
  scan["Scan<br/>name, size, dates"] --> read["Read<br/>date taken, place, preview"]
  read --> look["Picture model<br/>768 numbers"]
  read --> text["Text reader<br/>lines of text"]
  text -->|"difficult pages only"| again["Careful<br/>second reading"]
  scan -.-> name(["Found by name"])
  look -.-> desc(["Found by description"])
  text -.-> words(["Found by words"])
```

1. **Scan.** The engine lists the chosen folders without opening any file. The timeline fills within minutes, even for a large library. After that, it notices new, renamed and moved files by itself.
2. **Read.** The indexer opens each picture once, reads its details and makes a small preview.
3. **Look.** The picture model (SigLIP 2) turns the picture into 768 numbers that describe what it shows.
4. **Read text.** The text reader (PP-OCRv6) finds lines of text and their place in the picture. Difficult pages are read again by a more careful model when the PC is idle and plugged in.

Videos stop after step 2. They get a preview, but their contents are not searched.

Each step is saved on its own. After a crash or power cut, work continues where it stopped. A file that fails three times is skipped and listed in Settings.

---

## How a search works

```mermaid
sequenceDiagram
  actor U as You
  participant P as Screens
  participant E as Engine
  U->>P: types "dog march"
  P->>E: fast search, on every key press
  E-->>P: matches by words and names
  Note over P: 150 ms after the last key
  P->>E: full search
  E->>E: "march" becomes a date filter
  E->>E: searches the text
  E->>E: compares "dog" with every picture
  E->>E: merges both lists
  E-->>P: results, each with its reason
```

| Step | How |
|---|---|
| Read filters | Plain rules find dates, kinds and quotes. No AI is involved. |
| Search text | SQLite full-text search, for whole words, beginnings and middles of words |
| Search pictures | The same model turns the words into 768 numbers and compares them with every picture. Weak matches are hidden. |
| Merge | A picture that is high in both lists comes first. Exact phrases go to the top. |

A full search of 100,000 pictures took 80–265 ms on a 4-core server. The target on a student laptop is 500 ms, which has not been measured yet.

---

## Where data lives

Everything is in `%LOCALAPPDATA%\Idigo`, apart from deleted files that are still waiting.

| Data | Holds | Written by | After "Reset index" |
|---|---|---|---|
| `library.db` | Folders, items, favourites, albums, deleted items | Engine | Kept |
| `settings.json` | Settings and recent searches | Engine | Kept |
| `models\` | The downloaded search model | Engine | Kept |
| `index.db` | Recognised text and the state of each job | Indexer | Made again |
| `vectors-<number>.bin` | The 768 numbers of each picture | Indexer | Made again |
| `thumbs\` | Previews | Indexer | Made again |
| `logs\` | The last 7 days, without names, paths, text or searches | Both | Kept |

Two rules keep this simple:

- **One writer per file.** The engine and the indexer never write to the same database, so neither waits for the other.
- **What the user made is separate from what can be made again.** Resetting the index can therefore never erase an album.

---

## Keeping files safe

Losing a photo is the worst thing this app could do. All code that moves a user's file is in one small project, `Idigo.Files`, and a test fails if any other project does it.

```mermaid
stateDiagram-v2
  state "In its folder" as shown
  state "Held for 30 days" as held
  state "Windows Recycle Bin" as bin
  [*] --> shown
  shown --> held: Delete
  held --> shown: Undo or Restore
  held --> bin: After 30 days, or Delete now
```

| Rule | Why |
|---|---|
| Originals are opened for reading only | Idigo cannot damage a picture |
| A file only moves within its own drive | Such a move happens completely or not at all |
| Every move is written down first | After a crash, the next start finishes it or takes it back |
| Nothing is overwritten | If the original place is taken, the app asks |
| The last step is the Recycle Bin | On drives without one, nothing is deleted until the user decides |
| Held files are outside the app's data | Deleting that data does not delete them |

**Tested with** more than 10,000 random deletes and restores while the program was ended by force, on Linux and as a Windows program under Wine. No file was lost. The same test on real Windows drives is **still to do**.

---

## Privacy

- Both AI models run on the PC's own processor.
- The app itself goes online for one thing: downloading the search model, when the user asks for it.
- Files that exist only online, for example in OneDrive, are never opened by the indexer, because that would download them.
- Links found in pictures open only if they are web or mail addresses. Anything else could start a program.

---

## Code map

```
app/
  src/            screens (React, TypeScript)
    features/       one folder per screen
    backend/        the contract, the real connection and the demo
  src-tauri/      Windows shell (Rust)
engine/
  src/            engine and indexer (C#)
  tests/          engine tests and the file safety test
contracts/        database tables, and search examples both sides must pass
research/         scripts that make the model files (Python)
```

The projects inside the engine. An arrow means "uses":

```mermaid
flowchart TD
  Engine["Engine<br/>requests, indexer control"] --> Search["Search<br/>query, ranking"]
  Engine --> Files["Files<br/>delete, restore"]
  Search --> Index["Index<br/>job queue, index.db"]
  Index --> Library["Library<br/>folders, items, albums"]
  Index --> Vision["Vision<br/>decoding, AI models"]
  Files --> Library
  Library --> Contract["Contract<br/>shared types"]
  Vision --> Contract
```

**The contract** is the list of requests and answers between the screens and the engine, in [`types.ts`](../app/src/backend/types.ts). A demo backend with made-up pictures follows the same contract. That is why every screen can be built and tested in a browser, without Windows and without the engine.

---

## Main decisions

| Decision | Why |
|---|---|
| Two small models instead of a large language model | Nothing has to be written, only matched and read. Both run without a graphics card. |
| SQLite and a plain file instead of a vector database | Comparing a search with 100,000 pictures takes about 30 ms |
| A small Rust shell, everything else in C# and TypeScript | The shell does only what a web page cannot |
| Windows 11 only | One system to build for and test |

[V1_PLAN.md](V1_PLAN.md) lists all decisions and what would change them. [RESEARCH.md](RESEARCH.md) has the measurements behind them.
