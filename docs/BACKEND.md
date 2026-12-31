# Backend design

The backend is everything the user does not see: finding files, reading the text in them, searching, and moving files safely. It is written in C# on .NET 10, in the folder `engine`. This page describes how it works and why. Section 14 lists what is built and what still has to be tried on a real Windows PC.

Numbers marked **measured** come from tests described in [RESEARCH.md](RESEARCH.md). They were run on a 4-core server processor, not on a student laptop.

---

## 1. The whole thing on one page

```mermaid
flowchart LR
  subgraph shell["idigo.exe, the shell (Rust, done)"]
    pages["Pages (React, done)"]
  end
  subgraph engine["idigo-engine.exe"]
    api[Request handlers] --> search[Search]
    api --> library[Library]
    api --> safe["Files (moves and deletes)"]
    watch[Scan and watch] --> library
  end
  subgraph indexer["idigo-engine.exe --indexer"]
    queue[Job queue] --> decode[Read picture, make preview]
    decode --> look[Picture model]
    decode --> read[Text reader]
  end
  pages <-->|"JSON lines"| api
  engine <-->|"JSON lines"| indexer
  library --> ldb[(library.db)]
  queue --> idb[(index.db)]
  decode --> t[(thumbs)]
  look --> v[(vectors)]
  search --> idb
  search --> v
  search --> ldb
```

Three processes, each with one reason to exist:

| Process | Job | If it crashes |
|---|---|---|
| **Shell** | Windows, tray icon, hotkey, drag and drop | The app closes. Windows then ends the other two. |
| **Engine** | Answers the pages. Owns the library, search and file moves. | The shell restarts it. The pages reload. |
| **Indexer** | Opens pictures and runs the models | The engine restarts it and blames the file it was reading. The user notices nothing. |

A damaged picture can crash an image decoder. That is why the indexer does all the reading. The engine opens a picture only when the user asks for it: to copy it, or to show an iPhone photo in full size.

The engine and the indexer are one program started in two ways. That keeps the installer small, because .NET and its libraries are shipped once.

### Four rules that keep it simple

1. **One writer per file.** Only the engine writes `library.db`. Only the indexer writes `index.db`, the thumbnails and the vectors. Others open them read-only. Nothing waits for a lock. What the indexer learns about a picture (date taken, place, size, colour) it writes to the table `facts` in `index.db`, and the engine copies it into `library.db`.
2. **The databases are the truth, and messages are only hints.** If a message between processes is lost, the next look at the database still finds the work.
3. **Everything can stop at any moment.** Power cuts and crashes are normal events. Each step is saved before the next one starts.
4. **Only one project may move or delete a user's file.** A test fails the build if any other project calls such a function.

---

## 2. Code layout

```
engine/
  Idigo.sln
  src/
    Idigo.Contract/   records that match app/src/backend/types.ts, error codes, log, app folder
    Idigo.Library/    library.db: folders, items, albums, scanning, watching
    Idigo.Files/      delete, restore, recycle. The only code that moves files.
    Idigo.Vision/     decoding, thumbnails, dates, picture model, word pieces, text reader
    Idigo.Index/      index.db, the job queue, the vector file
    Idigo.Search/     reading the query, text search, picture search, merging
    Idigo.Engine/     the program
      App.cs            all request handlers
      Rpc.cs            one line in, one line out
      Indexing/         starts and watches the indexer, power rules, model download
      Desktop/          copy, open, show in folder
  tests/
    Idigo.Tests/          run on every change with "dotnet test"
    Idigo.FileSafety/     the 10,000-operation test from section 9, for a real drive
```

Who may use whom. An arrow means "may use":

```mermaid
flowchart TD
  Engine --> Search & Files
  Search --> Index
  Index --> Library & Vision
  Files --> Library
  Library --> Contract
  Vision --> Contract
```

Whoever may use a project may also use everything below it.

- `Vision` knows nothing about databases. It takes a file or pixels and gives back numbers or text, so it can be tested alone and compared with Python.
- Request handlers contain little logic. They check the input, call one or two methods, and turn exceptions into error codes.
- Use plain classes and constructor parameters. No dependency-injection framework, no message bus, no repository layer over SQL.

### Libraries

| Need | Library | Licence | Note |
|---|---|---|---|
| Database | `Microsoft.Data.Sqlite` | MIT | Brings its own SQLite with full-text search |
| Models | `Microsoft.ML.OnnxRuntime` | MIT | The plain processor version |
| Decoding, WebP | `SkiaSharp` | MIT | Can decode a JPEG at reduced size. Making pictures smaller is own code (`Pixels.cs`), because the models need exactly the method they were trained with. |
| HEIC | Windows Imaging Component | Part of Windows | Needs two add-ons from the Microsoft Store: HEIF, which is free, and HEVC, which usually costs about US$1. Many laptops already have both. Do not ship a HEIC decoder until its patent licence is cleared. |
| Dates, camera, video length | `MetadataExtractor` | Apache 2.0 | |
| Word pieces | Own code, `WordPieces.cs` | | About 100 lines. It gives the same pieces as the original for every known answer. |
| JSON messages | `System.Text.Json` | Part of .NET | The protocol is one line in, one line out. A library adds more than it saves. |
| Tests only | `MSTest` | MIT | Not part of the app |

The code around the two PP-OCR models is also our own: finding boxes (`TextAreas.cs`), cutting out lines and decoding letters (`OcrReader.cs`). It was compared with the Python version in RapidOCR. [RESEARCH.md](RESEARCH.md) has the numbers.

Calls into Windows are written by hand, without a library. All 12 interfaces and 34 functions were compared with Microsoft's own description files, without a difference.

---

## 3. Where data lives

Everything is in `%LOCALAPPDATA%\Idigo`, except held files (section 9).

| Path | Contents | Written by | "Reset index" | Size at 100,000 items |
|---|---|---|---|---|
| `library.db` | Folders, items, favourites, albums, deleted items | Engine | Kept | About 20 MB (measured) |
| `settings.json` | Settings, the last eight searches, and whether Setup is done | Engine | Kept | |
| `index.db` | Recognised text, search index, job status | Indexer | Deleted | 200–400 MB |
| `vectors-<number>.bin` | 772 bytes per picture | Indexer | Deleted | 77 MB |
| `thumbs\<id ÷ 1000>\<id>.webp` | Previews, 224 px on the short side | Indexer | Deleted | 1–1.5 GB: 10 KB each in the test library, up to 15 KB for photos |
| `converted\` | Copies of iPhone photos for viewing. Emptied at every start. | Engine | Kept | A few MB |
| `models\` | The downloaded search model | Engine | Kept | 253 MB, or 275 MB on older processors |
| `logs\` | Last 7 days, no names or text | Both | Kept | |

The models that read text are not here. They ship with the app, in `engine\models`.

The tables are in [`contracts/library.sql`](../contracts/library.sql) and [`contracts/index.sql`](../contracts/index.sql), with a comment on every column that needs one. Both were loaded into SQLite and tested with 100,000 rows:

| Query on 100,000 items | Time (measured) |
|---|---|
| Months and counts for the timeline | 24 ms |
| 200 items at the start | 0.6 ms |
| 200 items at position 95,000 | 3.5 ms |
| Every id, for Ctrl+A | 27 ms |

### Upgrades

`PRAGMA user_version` holds the version. At start the engine runs each missing upgrade step inside one transaction, after copying `library.db` to `library.db.bak`. If `index.db` has an unknown version, delete it and build it again.

**Version 2** of both databases came with the features from the Android list: when an item arrived (`added`), its place, the order and covers of albums, and the slant of each text line. A `library.db` of version 1 is upgraded. Its albums are put in order by name, and its items count as added on their own date. The index is built again, because the first one holds no places and no slants.

A new database gets its version and all its tables in one transaction. Without that, the program could be stopped in between, and the next start would find a database that looks complete but has no tables.

### Settings file

Write to `settings.json.new`, flush, then replace the old file. If it cannot be read, use the defaults and keep the broken file as `settings.json.bad`. Setup then counts as done, so the user does not have to go through it again.

### Virus scanners

On Windows, another program may hold a file open for a moment after it was written. So the app tries to replace or delete **its own** files for up to a second before it gives up. Users' files are never handled this way.

---

## 4. Finding files

Scanning reads only what Windows already knows about a file: name, size, dates and attributes. It never opens a file, so it is fast, safe, and never downloads anything from the cloud.

### First scan

1. Go through each folder with `FileSystemEnumerable`, at low priority.
2. Skip hidden and system folders, folders the user left out, links to other folders, and `.idigo-deleted`.
3. Keep files ending in `.jpg .jpeg .png .webp .gif .bmp .heic .heif .mp4 .mov`.
4. Add new items in groups of 500, then send `library.changed`. The timeline fills up while the scan is still running.

At this point an item has a name, a size and a date (the changed date). The indexer later fills in the date taken, the picture size and the main colour.

**When did it arrive?** `added` is the date the file was created on this PC, or now if that date lies in the future. Windows gives a copied file a new creation date but keeps the changed date, so an old photo that was copied today arrived today. A file moved within the same drive keeps both dates and does not count as new.

**A folder inside another chosen folder:** each file belongs to the closest one and is stored once. Adding or removing the inner folder only changes `source_id`.

**What is a screenshot?** A file in a folder called `Screenshots`, or with a name that starts like `Screenshot`, `Screen Shot` or `Screen Recording`. Phones and Windows both name them that way. It is a guess, and the rule stays in one function.

### Noticing changes

| Way | Catches | When |
|---|---|---|
| `FileSystemWatcher` for each chosen folder, 64 KB buffer | Changes while the app runs, within seconds | Always on |
| Quick comparison of name, size and date | Changes while the app was closed | At start |
| The same comparison for one folder | Lost notifications | When the watcher reports an error |

Watcher messages arrive in bursts and before a file is fully written. They are collected until it is quiet for one second, but for at most four. Then the engine looks at the file itself, and ignores what the message said. After more than 2,000 messages it compares the whole folder instead.

### Is it a new file or an old one that moved?

When a path is new, look for an existing item in this order:

1. Same `volume_id` and `file_id`, and the size matches: it was **renamed or moved**. Keep the item, and change its path. Albums and favourites survive.
2. No `file_id` on this drive, but the same `partial_hash` as an item whose file is gone: **moved**.
3. Otherwise it is **new**.

When the path is known but the size or date differs, the content changed. Add one to `content_version`, and the indexer will do it again.

Many programs save by writing a new file and swapping it in, which changes the `file_id`. The path stays the same, so the item stays the same.

### Drives that come and go

Remember each folder's volume id, not just its letter. When a drive is missing, mark the folder as unavailable and its items as `missing`. Never delete their records because a file cannot be found. When the drive returns under another letter, change the paths.

### Files that exist only online

Check these attributes on every file. Any of them means "do not open":

| Attribute | Value |
|---|---|
| `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS` | `0x400000` |
| `FILE_ATTRIBUTE_RECALL_ON_OPEN` | `0x40000` |
| `FILE_ATTRIBUTE_OFFLINE` | `0x1000` |

Such an item gets the status `cloud`. It shows with its name and date, and can be found by them. The indexer checks the attributes again just before opening a file, because they may have changed since the scan. When the user opens a file and it is downloaded, the watcher reports the change and it is indexed like any other.

### Photos that need an add-on

When Windows cannot open HEIC, the item gets the status `needsExtension`. That is not a failed attempt, and it does not go to the list of skipped files. The photo shows without a preview, and can be found by name and date.

The indexer checks at every start whether Windows can open HEIC now. When it can, it reads these items again, and they become `ok`. `app.openStore` opens the Store at the add-on that is missing. **Check on a real PC that the two product ids still lead there:** `9PMMSR1CGPWG` (HEIF) and `9NMZLZ57R3T7` (HEVC).

### Which cloud services

These attributes are documented for OneDrive. iCloud and Google Drive must be tested on a real PC.

---

## 5. The indexer

### Stages

Each item goes through these stages. Each one is saved on its own in `jobs`.

| Stage | Does | Result | Time per picture (measured) |
|---|---|---|---|
| `read` | Opens the file once, at reduced size. Reads date, camera, place, size and main colour, and makes the preview: 224 px on the short side, WebP with quality 60. | `facts`, copied into `items` by the engine. `thumbs\…`, about 10 KB. | 24 ms for a 12 MP JPEG, and 15 ms for the preview |
| `picture` | Runs the picture model | 768 numbers in the vector file | 23–49 ms |
| `text` | Reads text with the small, fast model | `text_lines`, `documents` | 50 ms without text, 270–680 ms with |
| `text2` | Reads difficult pages again with the careful model | Replaces the text if it found more | 1–10 s |

`read` and `picture` share one decode, so they run together. `text` needs more detail (1,600 px on the short side) and decodes again. Videos get `read` only, with the preview Windows itself makes.

The names of files and folders go into the search index before any picture is opened, so searching by name works after seconds.

### Which job is next

1. What the user is looking at now
2. `read` and `picture` for all new items, newest first
3. `text` for screenshots, newest first
4. `text` for everything else, newest first
5. `text2`, only when the PC was not used for 2 minutes and is plugged in

Steps 2 and 3 take turns: 200 pictures, then 20 seconds of text. So a new user can search for text within the first minutes.

### How the queue works

There is no list of waiting jobs to keep in order. The queue asks one question: which items have a stage that is not done for the current `content_version` and `stage_version`? That is why a reset, a new model, a changed file and a lost message all need no special code.

For each file:

1. Write `started` for the stage.
2. Do the work.
3. Write the result and `done` in one transaction, together with other items from the last second.

If the stage throws an error, write `failed`, the reason, and add one to `attempts`. After three attempts it is `skipped` and appears in Settings. A file that another program has open is tried again after some seconds. When nothing else is left to do, the indexer sleeps exactly until the next try is due.

**After a crash**, a row that still says `started` names the file that was open. It counts as a failed attempt. Without this rule, one bad file could crash the indexer forever. If the indexer ends 12 times within 10 minutes, the engine stops starting it, and the page shows "stopped" with a button to try again.

### Being a good guest on a student laptop

| Situation | Behaviour |
|---|---|
| Normal | 2 threads, or 1 on a processor with fewer than 4 cores. `BELOW_NORMAL` priority, Windows efficiency mode on. |
| Quiet | 1 thread, and a pause as long as each job |
| Fast | Up to half the cores, but only when plugged in and not used for 2 minutes. Otherwise like Normal. |
| On battery | Off, unless the setting allows it. Then the same as Quiet. |
| Battery saver, or a full-screen app | Paused, with the reason shown |
| Less than 1 GB of memory free | Finishes the job, unloads the models, waits. Not shown, because it passes by itself. |
| Less than 2 GB of disk free | Paused as `diskFull`. The page says how much to free. |

The rules are in `Indexing/IndexingRules.cs`, in one function. Changing one is a change of one line.

Efficiency mode is `SetProcessInformation` with `ProcessPowerThrottling` and `PROCESS_POWER_THROTTLING_EXECUTION_SPEED`. It is off in Fast mode. `PROCESS_MODE_BACKGROUND_BEGIN` is not used. It is reported to limit a process to very little memory, which would make the models crawl.

**Memory:** only one model is loaded at a time. Loading takes 0.2–0.4 s (measured), so switching is cheap. Limit: 700 MB.

---

## 6. The models

The search model comes from [`research/make_models.py`](../research/make_models.py). It also writes `golden.json`, with known answers that the C# version is tested against: the word pieces and numbers of some searches, and all 768 numbers of a picture that both sides compute themselves. The text models come from [`research/get_text_models.py`](../research/get_text_models.py), straight from their makers.

### Picture model (SigLIP 2 B/32, 256 px)

| Step | Exactly |
|---|---|
| Turn upright | Apply the EXIF orientation |
| Transparent areas | Put on white |
| Resize | Straight to 256 × 256, bicubic, without keeping the shape, and with smoothing when it gets smaller. This is what `Pixels.cs` does. |
| Numbers | `value / 255`, minus 0.5, divided by 0.5, so from −1 to 1 |
| Order | 1 × 3 × 256 × 256: red, green, blue |
| Output | 768 numbers with a length of 1 |

There are two files. `picture.onnx` is for processors with VNNI, and `picture-older.onnx` for the others. Eight-bit sums can overflow on older ones and quietly spoil the results. Only the right one is downloaded.

### Words of a search

1. Lower case, remove punctuation, join spaces.
2. Cut into word pieces with `tokenizer.json`.
3. Add the end mark (id 1). Fill up with 0 to 64 pieces. Cut off anything longer.
4. Run `words.onnx`. The output has 768 numbers with a length of 1.

It lives in the engine, not in the indexer. The first letter typed starts loading it in the background. Text results do not wait for it. The full search does. It is unloaded after 5 minutes without a search.

### Text reader (PP-OCRv6)

| Step | Exactly |
|---|---|
| Find text | Longest side at most 736 px for the first look and 1,280 px for the careful one, rounded to multiples of 32. Very wide pictures may be larger. |
| What counts as text | Points above 0.2. A box needs an average of 0.4 (careful: 0.45), and is then made larger by a factor of 1.4. |
| Cut out lines | From the full-size picture, not the small one, turned straight |
| Read lines | 48 px high, sorted by width, 6 at a time |
| Drop | Lines with a confidence under 0.5 |
| Order | Top to bottom, then left to right |
| Second look | Only when the first found more than 60 lines, or an average confidence under 0.8 |

The first look uses the **tiny** model (6 MB) and the second uses **small** (31 MB). Both ship in the installer, so text search works before any download.

Tall screenshots, more than three times as high as wide, are cut into overlapping parts first. In one piece, the fast model found none of the 650 words in a long chat. In parts it found all of them.

Each line is stored as a straight box and an angle, so that marks and selectable text can lie exactly on slanted text.

### Vector file

```
header, 64 bytes:  "IDIGOVEC", version of the format, numbers per picture (768), version of the model
record, 772 bytes: scale (4-byte float), then 768 signed bytes
```

`scale` is the largest number in the record divided by 127. Storing one byte per number instead of four costs nothing that could be measured: 97.8% against 97.9% of pictures found in the top 10.

The indexer only adds records at the end, and then writes the slot number into `vectors`. The engine reads up to the highest slot listed there, so it never sees half a record. When a picture changes, its new record goes at the end. When a quarter of the file is unused, it is written again under the next number, and `index.db` names the one that counts.

### Changing a model later

`SearchModels.Version` and `OcrReader.Version` are stored with every result. Raise the number when a model changes, and the queue does all pictures again by itself. Until a picture is done again, description search does not find it. That is fine for Version 1, which has only one model. Filling a second file while the first still answers can come with the second model.

---

## 7. Search

One request, `search.run`, goes through these steps.

### Step 1. Read filters from the words

Plain rules, no AI, in `QueryReader.cs`. The mock has its own copy in `app/src/backend/mock/query.ts`. Both must pass the cases in [`contracts/query-cases.json`](../contracts/query-cases.json).

| User types | Becomes |
|---|---|
| `march`, `march 2025`, `2025`, `yesterday`, `last week` | A date filter |
| `screenshots`, `videos`, `photos` | A type filter |
| `favourites` | A favourite filter |
| `"exact words"` | A phrase, searched in text only |
| Everything else | Words |

Each filter is sent back as a chip. If the user removes the chip, its id comes back in `ignoredChips` and the word is searched as a word.

### Step 2. Search the text

- Each word must appear, as a whole word or as the beginning of one: `words MATCH '"exam" * AND "timet" *'`.
- For words of three letters or more, also look in `pieces`, which finds the middle of words. Text readers often join two words, so "wifipassword" must be found by "password".
- Rank with `bm25`. Recognised text counts fully, file names double, folder names half.
- **Always put the user's words in double quotes, and double any quote inside.** Otherwise a word like `AND` or `-` breaks the query.
- `CROSS JOIN` makes SQLite start with the words. Without it, a search with a date took 1.8 seconds instead of 6 ms.

### Step 3. Search the pictures

Only in `full` mode. Turn the words into 768 numbers and multiply with every record. The best 300 go on.

This is a plain loop with `Vector256`, in parts of 4,096 records on two threads. It took 30 ms for 100,000 pictures (measured). No special database is needed.

Then hide weak matches. A picture counts only if its similarity is **at least 0.065, and at most 0.04 below the best one.** Both numbers are at the top of `SearchEngine.cs`. The first plan was a single limit of 0.10. That is right for whole sentences, but most people type one or two words, and those score lower: "dog" then found 1 of 6 dogs. [RESEARCH.md](RESEARCH.md) has the measurements. Good and bad matches overlap, so no numbers are perfect. Tune them with the search test set.

### Step 4. Merge

Reciprocal rank fusion: each list gives an item `1 ÷ (60 + its place)`, and the points are added. Then:

- Items with the exact phrase go first.
- Text matches are never hidden by the picture limit.
- The date, type, folder and album filters apply to both lists before merging.

The answer says why each item is there: `text`, `picture`, `both` or `name`. For text it includes the line that matched and where to highlight it. The line starts shortly before the match, because a result shows only about 25 letters.

### Marking words on the picture

`search.marks` answers for one picture when it is opened from a search. It reads the search the same way, looks for each word in the recognised lines, and gives back line numbers and ranges. Like the search, it takes the middle of a word only if no word begins with the search word. If a word is in neither the text nor the name, the picture was found by what it shows, and nothing is marked.

### Time budget at 100,000 items

| Step | Measured |
|---|---|
| Text search, with reading the items | 1–140 ms |
| Words to numbers | 70 ms with 2 threads |
| All pictures | 30 ms |
| **Total** | **80–265 ms. The target is 500 ms on a student laptop.** |
| Once, at the first search: loading the word model and all vectors | 1.2 s |

The page ignores answers to older searches, so the engine does not need to stop them.

---

## 8. Model download

1. The address, size and SHA-256 of each file are built into the app, from `engine/src/Idigo.Engine/models.json`. Nothing is asked from a server first.
2. Before starting, check that there is room for twice the size.
3. Download to `models\<file>.part`. After a break, ask for the rest with a `Range` header. After a short loss of the connection, try again by itself.
4. Check the SHA-256. If it is wrong, delete the file and report `failed`.
5. Rename to the final name. So a file with its final name is always complete.

**`"address"` in `models.json` is still empty, because the files are not hosted yet.** Until then, "Download" says that the model is not available in this version. To try description search now, copy `picture.onnx`, `words.onnx` and `tokenizer.json` from `research\models` to `%LOCALAPPDATA%\Idigo\models` and start the app again. On a processor without VNNI, copy `picture-older.onnx` as well. [WINDOWS_SETUP.md](WINDOWS_SETUP.md) has the commands.

Host the files somewhere stable that supports `Range`, such as GitHub Releases. Set the address to the folder, with a slash at the end. This download is the only time the app itself goes online. Later the update check joins it. The page "Storage and privacy" in Settings lists every use of the internet, so **add a line there when that changes**.

---

## 9. File safety

Losing a photo is the worst thing this app can do. Everything here is in `Idigo.Files`.

### Rules

1. Originals are opened read-only, and with sharing on, so other programs can still move or delete them.
2. The app never edits, converts or re-saves an original.
3. A file only ever moves **within its own drive**. That is a rename: it happens completely or not at all. Use `MoveFileExW` without `MOVEFILE_COPY_ALLOWED` and without `MOVEFILE_REPLACE_EXISTING`.
4. Every move is written down before it happens.
5. Nothing is ever overwritten.
6. The app itself never deletes a picture for good. The last step is always the Windows Recycle Bin.

### Where held files wait

| The file is | It waits in |
|---|---|
| Inside the user's own folder | `C:\Users\<name>\.idigo-deleted\` |
| On another drive | `<drive>:\.idigo-deleted\<user SID>\`, readable only by that user where the drive supports it |
| On a drive where that folder cannot be made | `.idigo-deleted\` inside the chosen folder |

These folders are hidden. They are outside the app's data on purpose: uninstalling the app or deleting its data must not delete photos.

Each file gets its own folder, `<time>-<item id>\`, and keeps its real name, so it is recognisable in the Recycle Bin later. The time is there because item ids start again from 1 when the database is new. Next to the file is `record.json` with the original path, the date and the size. With it, a photo can be put back by hand even if the database is gone. **The app does not do that by itself yet.**

### Deleting, restoring, and crashes in between

| Step | Delete | Restore | Send to Recycle Bin |
|---|---|---|---|
| 1 | Save state `deleting` with both paths | Save state `restoring` with the target path | Save state `recycling` |
| 2 | Write `record.json`, flush | Make the original folder if it is gone | |
| 3 | Move the file | Move the file | `IFileOperation` with `FOFX_RECYCLEONDELETE` |
| 4 | Save state `held`, hide the item | Remove the row, show the item | Remove the row and the item |

At every start, before anything else, look at each row that is not `held`. **Where the held file is decides what happens:**

| State | Held file is there | Held file is not there |
|---|---|---|
| `deleting` | The move worked. Finish as `held`. | The move did not happen. Undo. |
| `restoring` | The move did not happen. Back to `held`. | The move worked. Finish. |
| `recycling` | It was not sent. Back to `held`. | It was sent. Finish. |

The test program `tests/Idigo.FileSafety` does random deletes, restores and recycles, while its process is ended by force at random moments. Afterwards every file must still be there once, with the same content, in the right place.

| Where | Operations | Forced ends | Files lost, copied or overwritten |
|---|---|---|---|
| Linux | 12,667 | 137 | 0 |
| The Windows program under Wine | 10,065 | 414 | 0 |
| **A real Windows PC, on NTFS and on a USB stick (exFAT)** | **Still to do** | | |

Wine is a program that runs Windows programs on Linux. It is a good first check, but not Windows. The Recycle Bin was a stand-in in all of these runs.

### Special cases

| Case | What to do |
|---|---|
| The original place is taken | Fail with `pathTaken`. The page offers "Keep both", which adds ` (2)` to the name. |
| The file is open in another program | Fail with `fileInUse`. Nothing has changed. |
| Online-only file | Refuse with `cloudOnly`. Moving it would download it first. |
| File in OneDrive | Allowed. Moving it out also removes it from the user's other devices, so send `notice` with the answer the first time. |
| The drive has no Recycle Bin, as with most USB sticks | Windows would delete for good. `trash.list` says so with `recycleBin: false`, and the page warns before "Delete now". The automatic step after 30 days leaves the file held, and the page asks. |
| Windows would delete for good for another reason, such as a full or switched-off Recycle Bin | While Windows works, `RecycleBin.cs` is told what will happen to the file, and stops it if it would not go to the bin. The file stays held. |
| 30 days passed while the app was closed | Handle it at the next start |
| The folder was removed from the library | Its held files stay. Keep the row in `sources` with `removed = 1` until they are gone. |
| "Delete all data" with held files | The user chooses to restore or recycle them. Do that first, and stop if any file fails. |

---

## 10. Copy, open, show in folder

| Request | How |
|---|---|
| `items.copy` | Puts the picture on the clipboard twice: as an image (`CF_DIB`, and PNG for PNG files) for chat apps and Word, and as a file (`CF_HDROP`) for folders. The clipboard needs a window as its owner, so there is a hidden one. |
| `items.copy` with several ids | As files only (`CF_HDROP`). Files that are only online or gone are left out and reported. |
| `app.openLink` | Opens an address from the text of a picture in the usual browser or mail program. Only `http`, `https` and `mailto`. Anything else could start a program, and anyone can put text into a picture. |
| `items.open` | Opens the file with its usual program. For online-only files this downloads them, which the user has asked for. |
| `items.reveal` | `SHOpenFolderAndSelectItems` |
| `shell.getMedia` | The file for the viewer. iPhone photos (HEIC) become a WebP copy of up to 2,160 px in `converted\`, because the page cannot show them. |

---

## 11. Errors and logs

- Throw `IdigoException(code, message)` for anything the user should read. Everything else becomes `internal`, with the details in the log.
- Messages follow the wording rules in [FRONTEND.md](FRONTEND.md): what happened, and what to do.
- **Never write file names, paths, recognised text or searches to a log.** Use item ids. `Log.Error` writes the kind of an error and where it happened, but not its message, because Windows puts paths into messages. A test searches the logs for the names of the test pictures.
- Nothing is written to standard output except messages (see [CONTRACT.md](CONTRACT.md)).

---

## 12. Budgets for each part

| Part | Budget on the 8 GB test laptop | On the test server |
|---|---|---|
| Engine start until `app.getState` is answered | 700 ms | 160–260 ms |
| Engine memory, 100,000 items, no search in the last 5 minutes | 150 MB | 126 MB |
| Engine memory, word model loaded and 100,000 pictures | 400 MB | 350 MB after the first search, about 400 MB after twenty |
| Indexer memory, at most | 700 MB | 610 MB |
| `timeline.get` at 100,000 items | 100 ms | 24 ms |
| `items.list` | 20 ms | 2–8 ms |
| `search.run` fast / full | 100 ms / 500 ms | 1–140 ms / 80–265 ms |
| The first full search, which loads the model | | 1.2 s at 100,000 pictures, 0.5 s in a small library |
| New file shown in the library | 10 s | 1–5 s |

A fast search goes over 100 ms only for a single letter that starts very many words. The two numbers with the word model leave out about 160 MB of files that Windows keeps in memory while there is room, and can drop at any time. Windows itself, a slower processor and a virus scanner will all add to these. Measure them on the laptop.

Both programs clean up their memory when a model is closed. .NET would otherwise keep it, because it only cleans when it needs more.

---

## 13. Tests

`dotnet test`, in the folder `engine`, takes about two minutes. Tests that need the model files are skipped when `research/models` is empty.

| Test | What it proves | Runs |
|---|---|---|
| Contract check (`npm test -- engine`, in `app`) | The engine speaks the protocol and answers correctly | Every change |
| Query cases | C# and the mock read searches the same way | With `dotnet test` |
| Golden numbers | C# models match Python: similarity of at least 0.999, and equal word pieces | With `dotnet test` |
| Only `Idigo.Files` moves files | No other project calls a move or delete function. The only exception is `AppFolder.cs`, which refuses every path outside the app's own folder. | With `dotnet test` |
| Nothing private in logs | See section 11 | With `dotnet test` |
| Forced stops, small | 250 pictures, the indexer ended 10 times | With `dotnet test` |
| File safety | 10,000 random operations with forced stops, on NTFS and exFAT | Before every release: `dotnet run --project tests/Idigo.FileSafety -- <empty folder>` |
| Forced stops, large | 100,000 files, the indexer ended 50 times at random moments, and the index is complete at the end | Before every release. **No program for it yet.** |
| No downloads | A folder of online-only OneDrive files is still online-only after indexing | Before every release, by hand |
| Search quality | The pass marks in [V1_PLAN.md](V1_PLAN.md) | After every change to a model or to ranking. **Needs the search test set.** |

---

## 14. Tasks

B1 to B11 and B13 are written and tested on Linux, and most of it also as a Windows program under Wine. [STATUS.md](STATUS.md) lists what could not be tested there.

| # | Task | Owns | Done when | State |
|---|---|---|---|---|
| **B1** | Solution, contract records, message loop, `app.getState`, settings | `Idigo.Contract`, `Idigo.Engine` | The contract check passes for settings and errors | Done |
| **B2** | `library.db`, timeline, items, albums | `Idigo.Library` | The whole contract check passes. Timeline times are as in section 3. | Done |
| **B3** | Scanning, watching, moved files, drives, cloud files | `Idigo.Library/Scanning` | Added, renamed, moved and deleted files show within 10 s | Done. Cloud files and changing drive letters need a real PC. |
| **B4** | Delete, restore, recycle, recovery | `Idigo.Files` | The 10,000-operation test passes | Done on Linux and Wine. **Must run on real drives.** |
| **B5** | Decoding, thumbnails, dates | `Idigo.Vision` | Every supported format gives an upright thumbnail | Done, except that HEIC and video previews were never seen working |
| **B6** | Picture model and word pieces | `Idigo.Vision` | Golden numbers match | Done |
| **B7** | Text reader | `Idigo.Vision` | Finds at least 98% of the words the Python version finds | Done: 99% or more on every test picture |
| **B8** | Query reading, text search, picture search, merging | `Idigo.Search` | Query cases pass. Time budgets are met with 100,000 made-up items. | Done |
| **B9** | Job queue, `index.db`, vector file, power rules, crash rules | `Idigo.Index` | The forced-stop test passes | Done with 250 files. The large test is open. |
| **B10** | Starting and watching the indexer, status messages, model download | `Idigo.Engine/Indexing` | The app shows progress and survives an ended indexer | Done. The files are not hosted yet. |
| **B11** | Copy, open, show in folder, `shell.getPaths`, `shell.getMedia` | `Idigo.Engine/Desktop` | Copy works into Word, a chat app and a folder | Written. **Needs a real PC.** |
| **B12** | Everything together with the real app | All | Every "Done when" in the product brief passes | The app ran with the real engine on Linux: setup, indexing, search, viewer, delete, quick search. Next: the same on Windows. |
| **B13** | Features from the Android list: arrival date, places, day and year groups, album order and covers, marks, recent searches, links, several files on the clipboard | All | Each has a test, and an old library is upgraded without loss | Done. The parts that need Windows are in [STATUS.md](STATUS.md). |

### Known gaps

- Held files are not put back automatically when `library.db` is lost. `record.json` has everything that is needed for it.
- The large forced-stop test and the search test set do not exist yet.
- The minimum level is only reported. On such a PC, reading text only when idle and plugged in, and description search switched off at first, are not built.
