# Status

Updated: 31 December 2026. Whoever finishes a task updates this page.

## Overview

| Part | State |
|---|---|
| Screens (React) | Done |
| Windows shell (Rust) | Done. Compiles for Windows, and ran on Linux. **Not yet run on Windows.** |
| Contract and database tables | Done and tested |
| Features from the Android list | Built in the screens and the engine, tested on Linux. See "Added on 31 December" below. |
| Engine (C#) | Written and tested on Linux, and most of it as a Windows program under Wine. **Not yet run on Windows.** |
| Everything together | The real app ran with the real engine on Linux: setup, indexing, search, viewer, delete, undo, quick search |
| Models | Chosen, compressed and measured. The files can be made with two scripts. **Not hosted yet, so "Download" cannot work.** |
| Search test set | Not started |
| Release work | Not started |
| Documentation | Written, with screenshots of the demo. **Take new ones when a screen changes.** |

**Next:** part 3 of [WINDOWS_SETUP.md](WINDOWS_SETUP.md), then the list "To check on a real Windows PC" below.

### Last test results

31 December 2026, on Linux:

| Checks | Result |
|---|---|
| `npm run check` | 61 passed, 7 skipped because they need an engine |
| `npm run e2e` | 70 passed |
| `cargo test` | 7 passed |
| `dotnet test` | 82 passed, 9 skipped because they need Windows |
| The same engine tests as a Windows program under Wine | 87 passed, 4 skipped because Wine is not Windows |
| Contract check with the real engine | 7 passed |
| A library made by the engine of 30 December, opened by the new one | Favourites, albums, Recently Deleted, settings and search results unchanged |

---

## Added on 31 December

| Feature | Where to find it |
|---|---|
| Recent searches | Click the empty search box, or open quick search. "Clear" forgets them. |
| Words marked on the picture | Open a result. M or the marker button hides the marks. |
| Strip of small pictures | Bottom of the viewer |
| Links, mail addresses and phone numbers | Viewer, Details, under the text |
| Place where a photo was taken | Viewer, Details, with a Copy button |
| Headings by day, month or year | The view button next to Filter, or Settings, Appearance |
| Recently added | Sidebar |
| Album covers and order | Drag an album, or right-click it. "Use as album cover" is in the menu of a picture inside an album. |
| Copy several files | Select, then Ctrl+C |
| List of internet uses | Settings, Storage and privacy |
| Search tips | Settings, Help |

The switch for crash reports is gone, because nothing sends any yet. What was left out on purpose is in [V1_PLAN.md](V1_PLAN.md), section 2.

**An existing library is upgraded at the first start.** Favourites, albums and settings stay. All pictures are read again once, because the first index holds no places and no slants.

**Two bugs were found and fixed on the way:**

- A search right after "Reset index" could fail. For a moment, the new index had a version but no tables. The same could have damaged a new `library.db` when the power failed at the very first start.
- The place of slanted text was stored as a box around the whole slanted line. Selecting text in tilted photos was therefore imprecise.

---

## Frontend tasks

| # | Task | State | Checked by |
|---|---|---|---|
| F1 | Project setup, tokens, base styles | Done | Type check, lint |
| F2 | Contract types and pretend backend | Done | 16 contract checks, 16 query cases |
| F3 | Shared controls | Done | Browser tests by keyboard |
| F4 | Grid, selection, timeline, scrubber | Done | 50,000 items: fewer than 150 tiles drawn, no slow frame at full speed |
| F5 | Library, sidebar, filters, index status | Done | Browser tests |
| F6 | Search results, chips, highlights | Done | Browser tests |
| F7 | Viewer | Done | 40 fast steps without a blank frame |
| F8 | Albums, favourites, Recently Deleted, Undo | Done | Browser tests |
| F9 | Setup | Done | Browser test with the keyboard only |
| F10 | Quick search | Done | Browser test, and in the shell on Linux |
| F11 | Settings | Done | Browser test with a restart |
| F12 | Accessibility and 200% scaling | Done | Automatic check on 14 screens. No test with a real screen reader yet. |
| F13 | Windows shell | Ran on Linux | See "To check on a real Windows PC" |
| F14 | Check against the brief: visible filters, search limited to an album, HEIC, waiting reasons, drives without a Recycle Bin, quick search into the viewer | Done | 10 new browser tests |
| F15 | Features from the Android list | Done | 10 new browser tests, and the real app on Linux |

### Known limits

- Marks are placed from the usual width of letters, because the text reader gives a box for each line and not for each word. They can be off by about a letter, or more where the spacing is very uneven.
- Scrolling was measured without a graphics card. With the processor slowed down four times, half of the frames took longer than 21 ms. A real laptop should do better, because it has a graphics chip and gets finished previews from the engine. Check it on yours.
- GIFs move only in the viewer.
- HEIC photos need Windows to have its add-ons.

---

## Backend tasks

B1 to B11 and B13 are written. The table in [BACKEND.md](BACKEND.md), section 14, has the state of each one. B12, everything together with the real app, is next.

### Known gaps

- **Description search shows something for almost every search.** Of 20 searches for things that are not in the pictures, only one showed nothing. The brief wants 8 of 10. See [RESEARCH.md](RESEARCH.md), section 2.
- The place of a video is read from iPhone videos only, not from Android ones.
- The model files are not hosted. `"address"` in `engine/src/Idigo.Engine/models.json` is empty.
- Slow PCs (the "minimum" level) are recognised, but nothing is done differently for them yet.
- If `library.db` is lost, held files are not put back automatically. `record.json` next to each one says where it belongs.
- The large forced-stop test (100,000 files, 50 stops) does not exist yet. The small one, with 250 files, passes.

---

## To check on a real Windows PC

None of this could be tested on Linux. **Do the first group before you point the app at pictures you care about.**

### Safety of files

- [ ] `Idigo.FileSafety` ends with "Passed" on the main drive (NTFS)
- [ ] The same on a USB stick (exFAT) and on an external disk
- [ ] Delete, Undo and Restore with copies of real pictures
- [ ] "Send to Recycle Bin" really puts the file there, and Windows can restore it
- [ ] On a USB stick without a Recycle Bin, the app asks and never deletes for good
- [ ] OneDrive: files that are only online are listed and never downloaded

### Features that use Windows

- [ ] HEIC photos show with the Windows add-ons, and say what to install without them
- [ ] Videos have a preview, play, and can be skipped through
- [ ] Copy works into Word, a chat app and a folder. Dragging does too.
- [ ] Several selected items can be copied into a folder and into an email
- [ ] A web address and a mail address in a picture open in the usual programs, in front of Idigo
- [ ] An old photo copied into a chosen folder shows at the top of Recently added
- [ ] Album covers can be dragged into another order with a mouse and a touchpad
- [ ] Open, Show in folder, and the Store page for HEIC. The other window comes to the front.
- [ ] Indexing waits on battery, during a full-screen game, and while you work
- [ ] A USB stick that comes back with another letter is recognised

### Window

- [ ] The app starts, and the window remembers its size and place
- [ ] Ctrl+Shift+Space opens quick search in under 300 ms
- [ ] Closing the window keeps the tray icon. Quit ends everything, also the engine.
- [ ] Folder window, start with Windows, changing the keys
- [ ] 150% and 200% display scaling, and two screens
- [ ] Narrator reads the grid, the viewer and the dialogs
- [ ] High-contrast theme

### Speed and installer

- [ ] Time and memory from [BACKEND.md](BACKEND.md), section 12, on the test laptop
- [ ] The installer contains the `engine` folder, and the installed app starts without the .NET, Node or Rust tools
- [ ] Uninstalling leaves pictures and held files alone

---

## Release tasks

R1–R7 are in [V1_PLAN.md](V1_PLAN.md), section 6. All open.
