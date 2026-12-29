# Idigo Version 1: detailed plan

Status: draft for review, 29 December 2026. Planning only, no code yet.

Version 1 finds any photo or screenshot on a Windows 11 PC by the words in it or by what it shows. Everything runs on the user's PC, on the processor alone, on ordinary student laptops.

This plan builds on the product brief. It adds the model choice, performance budgets, detailed design and milestones, and lists the places where the brief needs to change (section 2).

How far to trust the numbers:

- **Measured** means timed on 29 December 2026 on a 4-core, 2.1 GHz server processor with no GPU, using 2 threads. That chip has AI instructions (VNNI, AMX) that many student laptops lack, so compressed-model timings will be slower on real laptops. Milestone 0 repeats them on real ones.
- **Estimate** means calculated or from general knowledge, and not tested.

---

## 1. Main decisions

| Question | Decision |
|---|---|
| Do we need an LLM? | No. V1 needs two small models: one that matches pictures to words, and one that reads text in pictures. Neither writes text, and neither needs a GPU. |
| Picture search model | **SigLIP 2 B/32 (256 px)**, compressed to int8. Fallback: OpenCLIP ViT-B/32. |
| Text recognition model | **PP-OCRv6** through ONNX Runtime, bundled in the installer. Windows OCR is tested against it in Milestone 1. |
| Fine-tuning | Not for V1, unless the search test fails. Compressing the model and trimming its vocabulary matter more (section 4.4). |
| GPU or NPU support | None in V1. One processor-only path means one thing to test. |
| App stack | C#, .NET 10 LTS, WinUI 3, SQLite, ONNX Runtime. |
| Search experiments | Python, thrown away after Milestone 1. |
| Windows version | Windows 11 only, as you decided. |
| Launch language | English text recognition. The database is ready for Hindi from day one. |

**The most important finding: reading text is the slow part, not picture search.** On the test machine the picture model took 0.03 s per image. Text recognition took 1 to 11 s per image at its default settings. Most of the speed work in this plan is therefore about text recognition.

---

## 2. Changes to the brief

These are problems in the brief that would cost data, time or trust later.

1. **Deleted files could be lost on uninstall.** Windows removes an MSIX app's private data folder when the app is uninstalled. If Recently Deleted keeps files there, uninstalling destroys the user's photos. Held files must live outside the app's data folder (section 7).
2. **"Reset index" could erase albums.** Albums and favourites are the user's work, while the index can be rebuilt. They go in two separate database files.
3. **The 80% gate is too noisy.** With 20 description searches, one search is worth 5 points. The test set grows to 160 searches (section 9).
4. **The crash target cannot be measured** with crash reports off by default. Beta testers will be asked to opt in explicitly. The public release stays off by default.
5. **The 500 MB memory target needs a partner.** It covers browsing. The indexer is a separate process and gets its own limit of 700 MB.
6. **Full hashing of videos is slow.** Use file size plus a hash of the first and last 64 KB.
7. **The name is close to an Adobe product.** Adobe has a camera app called Project Indigo, one letter away and in the same category. Run the trademark search before paying for a logo or domain. Keep the name in one place in the code. The Store package identity is hard to change later, so do not register it until the name is cleared.

---

## 3. Target laptops

"Student laptop" covers a wide range, so V1 defines three levels and tests on one real machine of each.

| Level | Example | What V1 promises |
|---|---|---|
| Comfortable | Core i5 12th gen or Ryzen 5 5000, 8–16 GB | Everything, at full speed |
| **Design target** | Core i3 or i5 8th–11th gen, or Ryzen 3, 8 GB | Everything. Indexing may need a night. |
| Minimum | Celeron or Pentium N-series, 4 GB | Browsing, name and date search. Text recognition runs only when idle and plugged in. Description search is off by default. |

Some Windows 11 Celeron laptops have no AVX2 instructions, which these models depend on for speed. At setup the app checks the processor and times 10 images. It then picks a level and tells the user plainly. The user can override it in Settings.

---

## 4. The models

### 4.1 Picture search

The model turns each picture into 768 numbers once, during indexing. A search turns the typed words into 768 numbers and finds the closest pictures. No picture is reprocessed at search time.

Measured speed and size. These used the real model structures with random weights, which gives valid speed and size but says nothing about accuracy.

| Model | Picture part, int8 | Text part, int8 | Per picture, int8 | Per picture, uncompressed | Per search |
|---|---|---|---|---|---|
| TinyCLIP 8M/16 | 9 MB | 15 MB | 18 ms | 34 ms | 2 ms |
| TinyCLIP 40M/32 | 68 MB | 45 MB | 17 ms | 57 ms | 9 ms |
| OpenCLIP ViT-B/32 | 95 MB | 64 MB | 22 ms | 77 ms | 18 ms |
| **SigLIP 2 B/32, 256 px** | 102 MB | 283 MB | **27 ms** | 104 ms | 23 ms |
| Perception Encoder S/16, 384 px | 33 MB | 64 MB | 144 ms | 277 ms | 8 ms |
| MobileCLIP2-S0 | 38 MB | 64 MB | 50 ms | 50 ms | 16 ms |

Why SigLIP 2 B/32:

- It is only about 10 ms per picture slower than the TinyCLIP models, so choosing a weaker model saves little time.
- Its authors report that small sizes got extra training to close the gap with large ones.
- It was trained on many languages, so Hindi description search may work without a second model. This needs testing.
- The weights are published under Apache 2.0.
- Its scores are trained as independent yes/no matches, which suits hiding weak results.

Its weakness is the 283 MB text part. About 70% of that is a table of 256,000 word pieces covering languages V1 does not need. **Keeping about 48,000 of them cuts the text part to roughly 125 MB and the whole download from 385 MB to about 225 MB** (estimate).

MobileCLIP2 stays out because of its licence, as the brief says. It was also not faster here.

### 4.2 Text recognition

Measured with the PP-OCRv6 small model (31 MB in total) on made-up screenshots with known text:

| Image | Default settings | Smaller detection size | Words found |
|---|---|---|---|
| Phone screenshot, chat text | 2.4 s | **1.1 s** | 125 of 125 |
| Laptop screenshot, normal text | 4.9 s | **2.2 s** | 378 of 380 |
| Laptop screenshot, very dense small text | 11.0 s | **4.7 s** | 883 of 960 |
| Photo with no text | 1.3 s | **0.26 s** | none, correct |

Made-up screenshots are cleaner than real ones, so expect lower accuracy on real files. Compressing the recognition model to int8 did not help.

How V1 makes this fast enough:

1. **Skip pictures without text.** A small classifier on the picture model's output decides whether text is likely. It costs almost nothing because that output already exists. Unlikely pictures get the text check last, not never.
2. **Two passes.** The first uses the smaller detection size. Images with a lot of tiny text get a careful second pass when the PC is idle.
3. **Right order.** Screenshots first, then downloads, then photos, newest first within each.
4. **Try faster engines.** Milestone 1 compares PP-OCRv6 small, PP-OCRv6 tiny and Windows OCR. The PP-OCRv6 authors report tiny is 3.9 times faster than the previous mobile model on an Intel processor.

Windows OCR depends on installed language packs, and Microsoft documents it for packaged apps only. It can be an accelerator, but not the only engine. Microsoft's newer text recognition needs an NPU, so it is out for V1.

### 4.3 What a first index looks like

Estimate for 20,000 items (5,000 screenshots and 15,000 photos), from the measured speeds above:

| Stage | Time | What the user gets |
|---|---|---|
| Find files, read dates | Minutes | Timeline, name and date search |
| Picture model and thumbnails | 20–45 minutes | Description search |
| Text in 5,000 screenshots | 1.5–3 hours | Text search, newest screenshots first |
| Text check on 15,000 photos | About 1 hour | Text inside photos |

Real laptops could take about twice as long, and longer again on battery. This is why order matters: recent screenshots become searchable in the first few minutes.

### 4.4 Compression and fine-tuning

**Compression (do this):**

1. Export the picture and text parts to ONNX as separate files.
2. Trim the vocabulary, then compress to int8 with per-channel scaling.
3. Accept the result only if search quality drops by no more than 1 point in the top 10, against the uncompressed model.
4. Repeat the check on a laptop without VNNI. Int8 arithmetic can overflow on those processors and silently reduce accuracy. If it does, use reduced-range compression.

**Fine-tuning (only if needed):** if description search misses its gate, try these in order: better query wording, the next model in the table, then fine-tuning. Fine-tuning would train a small add-on layer on public or self-made screenshots with captions, never on users' pictures. It must beat the original on searches it has not seen.

---

## 5. Architecture

```mermaid
flowchart LR
  subgraph App["Idigo.App (what the user sees)"]
    UI[Screens] --> Search[Search service]
    Hotkey[Quick search] --> Search
    UI --> Files[File safety module]
  end
  subgraph Indexer["Idigo.Indexer (separate, low priority)"]
    Scan[Scan and watch] --> Queue[Job queue]
    Queue --> Decode[Decode once]
    Decode --> Thumb[Thumbnail]
    Decode --> Embed[Picture model]
    Embed --> OCR[Text recognition]
  end
  Scan --> Lib[(library.db)]
  Thumb --> Cache[(Thumbnail cache)]
  Embed --> Vec[(Vector file)]
  OCR --> Idx[(index.db)]
  Files --> Lib
  Search --> Lib
  Search --> Idx
  Search --> Vec
  App <-->|named pipe: pause, progress, look at this first| Indexer
```

| Project | Job |
|---|---|
| `Idigo.App` | WinUI 3 screens, viewer, tray icon, hotkey |
| `Idigo.Indexer` | Background process. A crash here never closes the app, and the app restarts it. |
| `Idigo.Core` | Databases, data types, search and ranking. No interface code. |
| `Idigo.Vision` | Image decoding, both models, vector comparison |
| `Idigo.Files` | The only code allowed to move, delete or restore a user's file |
| `Idigo.Tests` | Unit, file-safety and search-quality tests |

### Indexer rules

- **Decode once.** One reduced-size decode feeds the thumbnail, the picture model and the text check. For a 12-megapixel JPEG this took 24 ms against 92 ms for a full decode (measured). Only the text reader goes back to full resolution, and only when text is found.
- **Two threads** by default, at background priority, with Windows' efficiency mode on. Settings offers Quiet, Normal and Fast. Fast applies only when plugged in and idle.
- **Pause** on battery saver, in full-screen apps and when the user asks. Slow down on battery.
- **One model at a time in memory** on 8 GB PCs. A test run with everything loaded peaked at 785 MB, which is over the limit.
- **Status saved per file and per stage.** After a crash, unfinished jobs return to the queue.
- **Three attempts**, then the file is listed as skipped in Settings. A file that was open when the indexer crashed counts as a failed attempt, so one bad file cannot cause a crash loop.
- **Cloud files.** Check the file's attributes before opening. Cloud-only files appear with name and date and a cloud icon, and are never opened.

### Noticing changes

1. Windows folder notifications while the app or indexer is running. This meets the 10-second target.
2. A quick comparison of name, size and date at every start, and whenever notifications overflow.
3. Windows' file ID recognises renames and moves. Where a drive has no stable IDs, such as many USB sticks, use the size and partial hash.
4. If a drive is unplugged, mark its items missing. Never delete their records automatically.

---

## 6. Data and search

### Storage

| File | Contents | Reset index |
|---|---|---|
| `library.db` | sources, items, favourites, albums, album_items, trash | **Kept** |
| `index.db` | recognised text, full-text index, jobs, model versions | Rebuilt |
| `vectors-<model>.bin` | 768 bytes per picture | Rebuilt |
| `thumbs/` | 256 px WebP files | Rebuilt |

Changes to the brief's tables: `items` gains `volume_id`, `partial_hash`, `cloud_only`, `is_screenshot` and `last_seen`. `trash` gains `state`, `held_path` and `volume_id`. `jobs` gains `priority`.

Disk space for 100,000 items (estimate): thumbnails 0.5–1 GB, vectors 77 MB, databases 200–400 MB, models about 250 MB. Setup shows the expected total.

### How a search runs

Example: `pizza receipt March`

1. **Read filters with plain rules, not AI.** Months, years, "yesterday", "last week", "screenshots", "videos" and folder names become chips the user can remove. Removing the chip searches for the word instead.
2. **Text search** over recognised text, file names and folder names, on each keystroke.
3. **Picture search** starts 150 ms after typing stops.
4. **Merge** with reciprocal rank fusion (k = 60).
5. **Boost** exact phrases to the top. Text in quotation marks searches text only.
6. **Cut** picture matches below a tuned score. Text matches are never cut.
7. **Label** each result "Text" or "Looks like". Do not reorder results once the user has moved through them.

Measured at 100,000 items:

| Step | Time |
|---|---|
| Text search | Under 1 ms for rare words, 4–70 ms for common ones |
| Words to numbers | 23 ms |
| Compare with every picture | 10–37 ms |
| **Total** | **About 130 ms at worst, against a 500 ms target** |

The brief is right that no vector database is needed. A plain scan is fast enough.

Two details to get right early:

- **Partial words.** Use a normal word index for word beginnings, and a three-letter index for the middle of words. The second also helps when text recognition joins two words together. It needs at least three letters.
- **Hindi.** SQLite's default word splitter breaks Hindi words apart. In a test, "परीक्षा" became three fragments. Adding the vowel-sign categories to the tokenizer fixed it. Set this at the start, because changing it later means rebuilding every index.

The bundled PP-OCRv6 model could not read a Hindi test line. Adding Hindi later means shipping a separate PP-OCRv5 Devanagari model, about 8 MB, and a way to choose between models.

---

## 7. File safety

Losing a photo is the worst thing this app can do, so these rules apply everywhere.

1. Originals are opened read-only. The app never edits or re-saves them.
2. Only `Idigo.Files` can move or delete. An automated check fails the build if any other project calls a move or delete function.
3. **Held files stay on the same drive**, in a hidden `.idigo-deleted` folder outside the app's data. The move is then an instant rename with no copy that could fail halfway.
4. A small text file beside each held photo records its original path. Restore still works if the database is lost or the app is reinstalled.
5. Every delete has three steps: record the intention, move the file, confirm. At start, unfinished deletes are completed or undone.
6. If the original location is taken at restore, ask. Never overwrite. If the folder is gone, recreate it.
7. After 30 days files go to the Windows Recycle Bin, never straight to permanent deletion. The countdown runs only while the app is installed, and overdue files are handled at the next start.
8. Drives with no Recycle Bin, such as most USB sticks, need a clear warning before the final delete.
9. **OneDrive:** moving a file out of a OneDrive folder also removes it from the user's other devices. Warn the first time. For cloud-only files, V1 does not offer delete, because moving one would download it first.

**Test:** 10,000 random deletes, restores, renames and forced shutdowns on copies. Every file's hash must match at the end.

---

## 8. Screens

The six screens stay as in the brief. These are the points that need a decision before building.

| Screen | Detail |
|---|---|
| Setup | Four steps: privacy, folders, model download with size, done. Text recognition is bundled, so skipping the download still leaves text search. The download can pause and resume, and its checksum is verified. |
| Library | A virtual grid that loads only visible thumbnails. Placeholders use each picture's main colour, so scrolling never shows blank squares. |
| Search results | While indexing is unfinished, show "12,400 of 20,000 searchable so far" beside the results. |
| Viewer | Load the next and previous picture ahead. Recognised text can be selected on the image. |
| Quick search | The window is created hidden at start, so opening it only shows it. Default hotkey Ctrl+Shift+Space. If another app owns it, ask for a different one. |
| Settings | As in the brief, plus skipped files and the laptop level from section 3. |

- **Quick search needs the app running in the tray.** Setup asks whether to start with Windows, and the answer defaults to no.
- **Loading the text part took 413 ms** (measured, before trimming), which misses the 300 ms target if done on demand. The window opens at once with text results while the model loads. The model is released after 5 idle minutes.
- **HEIC** matters because iPhone photos use it. V1 uses the Windows decoder. If it is missing, show the file with a link to Microsoft's extension. Do not bundle a decoder until its patent licence is cleared.

---

## 9. Search test set

Built in Milestone 1 and run after every change to a model or to ranking.

- **5,000 pictures:** about 2,000 screenshots, 2,000 photos, and 1,000 downloads, receipts, memes and scans. Use your own files plus openly licensed ones. Keep private pictures out of the repository.
- **160 searches:** 50 text, 50 description, 50 mixed, and 10 for things that are not there.
- **Split in half.** Tune on one half and report the other. Otherwise the score measures the tuning.
- **Write searches first.** Ask three or four people what they would type to find a picture they remember. Searches written while looking at the picture are too easy.

| Measure | Pass |
|---|---|
| Text: right picture in the top 3 | 90% |
| Description: right picture in the top 10 | 80% |
| Mixed: right picture in the top 10 | 80% |
| Impossible searches showing nothing | 8 of 10 |

---

## 10. Performance budgets

Confirmed on the design-target laptop from section 3. A build that misses one does not ship.

| Area | Budget |
|---|---|
| Timeline visible after start | 2 s |
| Text results after a keystroke | 100 ms |
| Full results after typing stops | 500 ms at 100,000 items |
| Quick search opens | 300 ms |
| App memory while browsing | 500 MB |
| Indexer memory | 700 MB |
| Picture model per picture | 150 ms |
| Text recognition, normal screenshot | 3 s |
| Indexer processor use while the user works | 25% |
| Installer size | 150 MB, including text recognition |
| Model download | 250 MB |

---

## 11. Milestones

Search quality comes first, as in the brief. Do not start a milestone until the previous gate passes.

### Milestone 0: laptop check (small)
- Borrow one laptop per level in section 3, including one without VNNI.
- Time SigLIP 2, OpenCLIP, PP-OCRv6 small and tiny, and Windows OCR with real weights.
- Start the trademark search.
- **Gate:** picture model under 150 ms and a normal screenshot under 3 s on the design-target laptop. If not, use a smaller model before building anything.

### Milestone 1: search lab (medium, Python)
- Build the test set in section 9 and a script that scores any model and setting.
- Compare picture models, compressed and uncompressed. Then compare text recognition engines.
- Trim the vocabulary. Tune ranking and the score cut-off.
- Build a plain page to type searches and see results.
- **Gate:** every pass mark in section 9, on the half not used for tuning.
- **Output:** final model files with checksums, settings and a one-page results note.

### Milestone 2: reliable indexer (large, C#)
- Databases with versioned upgrades, folder scan and watch, job queue, thumbnails.
- Bring both models to C#. Results must match the Python version, with a similarity of at least 0.999. The text tokenizer is the most likely place for differences.
- Crash recovery, battery rules, cloud-file checks.
- **Gate:** 100,000 files index correctly while the process is killed 50 times at random. No cloud file is downloaded.

### Milestone 3: usable library (large)
- Setup, timeline, search, filters, viewer.
- Keyboard use, screen readers, dark theme and 200% scaling built in from the start, not added later.
- **Gate:** you use it as your main photo app for two weeks. 50,000 items scroll without stutter on the design-target laptop.

### Milestone 4: complete Version 1 (medium)
- File safety module and its 10,000-operation test before any delete button exists.
- Recently Deleted, albums, favourites, quick search, settings, delete all app data.
- **Gate:** every test in the brief's Features table passes.

### Milestone 5: private beta (medium)
- 20–30 people, at least 10 on design-target laptops, with opt-in crash reports.
- **Gate:** no file lost, 99.5% of sessions without a crash, and at least half still search weekly after a month.

### Milestone 6: early access (small)
- Signed MSIX for direct download and the Store, updates, website, privacy policy, feedback channel, open-source licence list.
- **Gate:** 10 pre-orders for Version 2.

---

## 12. Release and signing

- **One MSIX package serves both channels.** It also gives the app the package identity that Windows OCR requires.
- **Direct download will show a Windows warning at first.** Microsoft says a newly signed app is warned about until it builds a download history.
- **Signing options depend on your country.** Microsoft's own signing service is limited to the USA and Canada for individual developers. Elsewhere, expect to buy a certificate for about US$150–300 a year.
- **Publish the Store version at the same time**, even though direct download is the main channel. Microsoft signs Store apps, so cautious users get a route without the warning.

---

## 13. Main risks

| Risk | How we find out early | Response |
|---|---|---|
| Text recognition is too slow on student laptops | Milestone 0 | PP-OCRv6 tiny, or Windows OCR as the first pass |
| Compressed model loses accuracy on older processors | Milestone 0 | Reduced-range compression, then an uncompressed option |
| Description search misses 80% | Milestone 1 | Query wording, next model, then fine-tuning |
| Trimming the vocabulary hurts search | Milestone 1 | Keep more word pieces, or accept the larger download |
| C# results differ from Python | Milestone 2 | Compare 1,000 fixed examples in automated tests |
| A bug loses a photo | Milestone 4 | Section 7 rules and test |
| The name is blocked | Milestone 0 | Rename before Store registration |

---

## 14. Decisions needed from you

1. **Who is building it, and do they know C#?** This plan assumes C#. If the builder knows only web technology, Tauri is the realistic alternative, but Windows features then take more work.
2. **English only at launch?** This plan assumes yes. Hindi text adds a model, a way to choose between models, and about 50 more test searches.
3. **Which laptops can you borrow for Milestone 0?** One older 8 GB laptop matters most.

---

## Sources

- [SigLIP 2 paper](https://arxiv.org/abs/2502.14786), [B/32 model card](https://huggingface.co/google/siglip2-base-patch32-256), [Apache 2.0 statement for the weights](https://huggingface.co/keras/siglip2_base_patch16_224)
- [PP-OCRv6 paper](https://arxiv.org/abs/2606.13108), [Devanagari model size](https://docs.rs/crate/oar-ocr/0.8.1/source/docs/models.md)
- [Windows OCR and package identity](https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr), [newer text recognition and NPU requirement](https://learn.microsoft.com/windows/ai/apis/text-recognition)
- [Code signing options](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options)
- [HEIF codec on Windows](https://learn.microsoft.com/en-us/windows/win32/wic/heif-codec)
- [Adobe Project Indigo](https://research.adobe.com/articles/indigo/indigo.html)
- [Apple MobileCLIP licence](https://github.com/apple/ml-mobileclip)

These were read as search extracts, not full pages, because the sites were blocked while this was written. Check the signing rules and model licences on the original pages before relying on them.
