# Version 1 plan

Version 1 finds any photo or screenshot on a Windows 11 PC, by the words in it or by what it shows. Everything runs on the user's own PC, without a graphics card and without an online AI service.

This page says **what** is built, in which order, and when it is good enough. Other pages hold the details:

| Page | Holds |
|---|---|
| [STATUS.md](STATUS.md) | What is done, and what comes next |
| [FRONTEND.md](FRONTEND.md) | Screens, design, keyboard |
| [BACKEND.md](BACKEND.md) | Engine design and its tasks |
| [CONTRACT.md](CONTRACT.md) | How the two talk to each other |
| [RESEARCH.md](RESEARCH.md) | Test results behind the numbers here |

---

## 1. Decisions

Do not reopen these without a new reason. The last column says what would be one.

| Question | Decision | Why | Look again if |
|---|---|---|---|
| Is an LLM needed? | No. Two small models: one matches pictures to words, one reads text. | Neither writes text, and both run on a plain processor | |
| Picture model | SigLIP 2 B/32, 256 px | Right photo in the top 10 for 98% of test searches, against 95% and 93% for the smaller ones | The laptop test shows more than 150 ms per picture |
| Text reader | PP-OCRv6 tiny first, small for difficult pages | 3–8 times faster than small alone | Real screenshots show many mistakes |
| Fine-tuning | No | Careful compression gave more, for less work | Description search misses its pass mark |
| Graphics card or AI chip | Not used | One way to run means one thing to test | After Version 1 |
| Screens | React in a Tauri window | Your choice. Built and testable without Windows. | |
| Engine | C# on .NET 10 | You can read and fix C# | |
| Database | SQLite, and a plain file of numbers | Fast enough at 100,000 pictures | A library of a million pictures |
| Windows version | Windows 11 only | Your choice | |
| Language | English text. The database is ready for Hindi. | Your choice | After launch |
| Name | Idigo, as a working name in one place in the code | Adobe has a camera app called Project Indigo | The trademark search says no |

---

## 2. Changes to the brief

These points in the brief would have cost files, time or trust.

1. **Held files live outside the app's data.** Otherwise uninstalling the app could delete the user's photos.
2. **Albums and the search index are separate files.** Otherwise "Reset index" could erase albums.
3. **The test set grows from 50 to 160 searches.** With 20 searches, a single one is worth 5 points.
4. **Beta testers are asked to send crash reports.** With reports off by default, the 99.5% target cannot be measured. They stay off in the public version.
5. **The indexer gets its own memory limit** of 700 MB, next to the 500 MB for browsing.
6. **Videos are recognised by size and two small parts,** because reading whole videos takes too long.
7. **WinUI became Tauri, and MSIX became a normal installer.** Section 6 explains what that changes.
8. **Features from the Android list that also fit a PC are in Version 1:** recent searches, words marked on the picture, the strip in the viewer, album covers and order, links and places, groups by day, Recently added, copying several files, and help. The Android app itself comes later.
9. **There is no switch for crash reports yet,** because nothing sends any. A switch without an effect would be a false promise. R6 adds both together.

Left out on purpose:

| Feature | Why |
|---|---|
| Share window of Windows | Copy and dragging already reach every program. It can only be built and tested on a real PC. |
| Download only over Wi-Fi | A laptop has one connection for everything. The user starts the download, and its size is shown first. |
| Pause when the PC gets hot | Quiet mode and the battery rules cover most of it, and a hot processor slows itself down. |
| Selfies, panoramas and motion photos as own types | Phones know this from their own camera app. A file on a PC often does not say so. |
| Map | After Version 1. The place in Details can be copied into any map. |
| Contact address in Help | Needs an address from you |

---

## 3. Laptops

| Level | Example | What Version 1 promises |
|---|---|---|
| Comfortable | Core i5 12th generation or Ryzen 5 5000, 8–16 GB | Everything, fast |
| **Main target: your test laptop** | Core i3/i5 or Ryzen 3, 8 GB, no graphics card | Everything. A large library may need a night. |
| Minimum | Celeron or Pentium N, 4 GB | Browsing, names and dates. Text is read only when idle and plugged in. Description search starts switched off. |

The engine picks the level at every start, from the memory, the number of processor threads and AVX2. Some Celeron processors lack AVX2, which the models need for speed. So far the level is only reported to the page: what the last row promises for the minimum level is **not built yet**.

**The first index of 20,000 items** should take one to three hours on the main target (an estimate, see [RESEARCH.md](RESEARCH.md)). The user can browse after minutes. New screenshots become searchable first.

---

## 4. When it is good enough

### Search test set

Built in milestone 1, and run after every change to a model or to ranking.

- **5,000 pictures:** about 2,000 screenshots, 2,000 photos, and 1,000 downloads, receipts, memes and scans. Your own and openly licensed ones. Private pictures never go into the repository.
- **160 searches:** 50 for text, 50 descriptions, 50 mixed, 10 for things that are not there.
- **Write the searches first.** Ask three or four people what they would type to find a picture they remember. Searches written while looking at the picture are too easy.
- **Split in half.** Tune on one half and report the other.

| Measure | Pass |
|---|---|
| Text: right picture in the top 3 | 90% |
| Description: right picture in the top 10 | 80% |
| Mixed: right picture in the top 10 | 80% |
| Impossible searches that show nothing | 8 of 10 |

The last one will be the hardest. In a first test with 20 impossible searches, only one showed nothing (see [RESEARCH.md](RESEARCH.md), section 2).

### Speed and size, on the main target laptop

| Area | Limit |
|---|---|
| Timeline visible after start | 2 s |
| Text results after a key press | 100 ms |
| All results after typing stops | 500 ms at 100,000 items |
| Quick search opens | 300 ms |
| Memory while browsing, shell and engine together | 500 MB |
| Indexer memory | 700 MB |
| Picture model, per picture | 150 ms |
| Reading a normal screenshot | 2 s |
| Processor use while the user works | 25% |
| Installer | 150 MB, with the text reader inside |
| Model download | 280 MB. Now 253 MB, or 275 MB for older processors. |

---

## 5. Milestones

The engine (milestone 2) was written before milestones 0 and 1. That worked out for speed on the test server, but both are still needed: only they show whether it is fast enough on your laptop, and whether description search is good enough for real pictures.

| # | Milestone | Contents | Passed when |
|---|---|---|---|
| ✓ | **Frontend and shell** | All screens, pretend backend, Windows shell | Done. See [STATUS.md](STATUS.md) for what is not tested yet. |
| **0** | **Laptop check** | Run the app with pretend pictures on your laptop. Time both models there. Start the trademark search. | Picture model under 150 ms, normal screenshot under 2 s |
| **1** | **Search lab** (Python) | Build the test set. Score the models. Tune ranking and the limit for weak matches. | Every pass mark above, on the half that was not used for tuning |
| **2** | **Engine** (C#). Written, and tested on Linux. | Tasks B1–B11 in [BACKEND.md](BACKEND.md) | 100,000 files are indexed correctly although the indexer is stopped 50 times. No online-only file is downloaded. Both on a real PC. |
| **3** | **Everything together** | B12, and every feature test in the brief | You use it as your main photo app for two weeks |
| **4** | **Release work** | R1–R7 below | It installs, updates and uninstalls cleanly on a fresh Windows 11 |
| **5** | **Private beta** | 20–30 people, at least 10 with laptops like yours, who agree to send crash reports | No file lost, 99.5% of sessions without a crash, half still search weekly after a month |
| **6** | **Early access** | Website, privacy policy, feedback channel | 10 pre-orders for Version 2 |

---

## 6. Release

Tauri makes a normal installer (`.exe`), which fits "mostly direct download". It also means:

- **You need your own signing certificate,** for the Store as well. The Store signs only MSIX packages for free, and Tauri does not make those.
- **Which certificate depends on your country.** Microsoft's cheap service, about US$10 a month, takes individuals only from the USA and Canada. Elsewhere, expect US$150–300 a year from a certificate company. Check the current rules before paying.
- **The Windows warning will still appear at first.** It goes away after enough people have installed the app. Tell beta testers to expect it.
- **Always sign with the same certificate,** because trust collects on it.

| # | Task | Note |
|---|---|---|
| R1 | Sign the app, the engine and the installer | All three files, not only the installer |
| R2 | Installer stops the running app and engine before it replaces them | Tauri has a known problem here |
| R3 | Automatic updates | Add them to the list of internet uses in Settings. Tauri has a plugin. Updates are signed with a second key: **back it up**, because without it no installed app can be updated again. |
| R4 | Uninstaller asks about held files | Deleted photos that are still waiting must be offered back |
| R5 | List of licences inside the app | Required by the Apache and MIT licences |
| R6 | Crash reports for the beta, with a switch that starts off | Needed to measure the 99.5% target. Only after asking, never with names, text or pictures. Add them to the list of internet uses in Settings. |
| R7 | Contact address in Settings, Help | Needs an address from you |

---

## 7. Risks

| Risk | We notice in | Then |
|---|---|---|
| The models are too slow on your laptop | Milestone 0 | Index more slowly in the background, or use the smaller OpenCLIP model |
| Compression loses quality on older processors | Milestone 0 | A second model file for them already exists. The last resort is the uncompressed one. |
| Description search misses 80% | Milestone 1 | Another model, then fine-tuning. Better wording of the query was tried and did not help. |
| Real screenshots are read worse than made-up ones | Milestone 1 | Use the small model more often |
| C# results differ from Python | Did not happen | The known answers are part of the tests |
| A mistake in the code loses a photo | Task B4 | The rules and the 10,000-operation test |
| Cloud files get downloaded | Task B3 | Test with OneDrive, iCloud and Google Drive on a real PC |
| The name is taken | Milestone 0 | Change `app/src/brand.ts` and `tauri.conf.json` before the website exists |

---

## 8. What only you can do

1. **Run the app on your laptop.** [WINDOWS_SETUP.md](WINDOWS_SETUP.md) goes through it step by step.
2. **Have the name checked.** A search in the trademark registers of the countries you want to sell in.
3. **Collect searches** from three or four people, before anyone builds the test set.
4. **Decide about signing** once you know which country and which name (your own or a company's) it will be under.
