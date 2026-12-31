# Features

Everything Idigo does, by area. [USE_CASES.md](USE_CASES.md) shows the main ones in everyday situations, and [STATUS.md](STATUS.md) says what still has to be checked on a real Windows PC.

**On this page:** [Getting started](#getting-started) · [Library](#library) · [Search](#search) · [Quick search](#quick-search) · [Viewer](#viewer) · [Albums and favourites](#albums-and-favourites) · [Deleting](#deleting) · [Indexing](#indexing) · [Privacy](#privacy) · [Settings](#settings) · [Keyboard](#keyboard) · [Limits](#limits)

---

## Getting started

Setup has four short steps: what Idigo promises, which folders to search, the optional download for description search, and the keys for quick search. You can browse as soon as it is finished.

![Setup, step 2: choosing folders](images/setup-folders.png)

**Supported files:** JPG, PNG, WebP, GIF, BMP, HEIC, HEIF, MP4 and MOV. HEIC photos from iPhones need two add-ons for Windows, and Idigo links to them if they are missing.

---

## Library

| Feature | What it does |
|---|---|
| Timeline | All pictures from all chosen folders, newest first |
| Headings | By day, month or year |
| Date scrubber | Jumps to any year at the right edge |
| Ready-made views | Recently added, Favourites, Screenshots, Videos, each album and each folder |
| Filters | Type, favourites, date range and folder, in any combination |
| Look | Three picture sizes, square or whole pictures, light or dark theme |
| Selection | Ctrl+click, Shift+click or the keyboard, as in Windows |

![The library in the dark theme](images/dark.png)

---

## Search

| Feature | What it does |
|---|---|
| Words in pictures | Finds pictures that contain all the words, in any order, and also parts of words |
| Description | Finds pictures by what they show |
| Names | Finds files and folders by name, even before a picture has been read |
| Dates and kinds | Reads `march 2025`, `last week` or `screenshots` as filters |
| Exact words | Quotes keep words together: `"exam timetable"` |
| Reason for each result | **Text match**, **Picture match** or **Name match** |
| Search in one place | Open an album or folder first, then search. One click widens it to all pictures. |
| Recent searches | The last eight, in the empty search box. "Clear" forgets them. |

Results for words appear while you type. Matches by description follow a moment after you stop.

---

## Quick search

A small window that opens over any app with **Ctrl+Shift+Space**. The keys can be changed.

| Key | Does |
|---|---|
| Enter | Opens the picture in Idigo |
| Ctrl+C | Copies it and closes the window |
| Ctrl+Enter | Shows the file in its folder |
| Esc | Closes the window |

It works as long as Idigo is running, also when only its tray icon is visible. To have it always ready, switch on "Start with Windows".

---

## Viewer

![The viewer, with the searched words marked and the details panel open](images/viewer.png)

| Feature | What it does |
|---|---|
| Marked words | The words you searched for are marked on the picture. **M** hides them. |
| Text | Select it on the picture, or copy all of it |
| Links | Opens web and mail addresses, copies phone numbers |
| Details | Date, size, location on the PC, albums, and the place where a photo was taken |
| Zoom | Mouse wheel, buttons or keys |
| Video | Plays in the viewer |
| Strip | Small pictures at the bottom show where you are |
| Clear messages | Explains files that are missing, damaged, only online, or need an add-on, and says what to do |

From here or from the right-click menu you can also copy a picture, open it in its usual app, or show it in its folder.

---

## Albums and favourites

- A picture can be in several albums. The file itself does not move.
- Albums can be renamed, put in another order by dragging, and given a cover.
- Deleting an album leaves its pictures alone.
- Albums and favourites survive when a file is renamed or moved between your folders, and when the index is reset.

---

## Deleting

| Step | What happens |
|---|---|
| Delete | The file moves to a holding folder on the same drive. A message offers **Undo**. |
| Within 30 days | Restore puts it back in its original folder. If another file has that name now, you can keep both. |
| After 30 days | It goes to the Windows Recycle Bin |
| Drive without a Recycle Bin | Nothing is deleted until you decide |

![A message says that one item was moved to Recently Deleted, with an Undo button](images/undo.png)

Uninstalling Idigo is designed to leave held files alone. [ARCHITECTURE.md](ARCHITECTURE.md#keeping-files-safe) explains how files are protected.

---

## Indexing

Indexing means reading each picture once, so that it can be searched. It runs in the background, newest pictures first.

| Situation | What Idigo does |
|---|---|
| You use the PC | Works slowly, with low priority |
| On battery | Waits, unless you allow it |
| Battery saver is on, or an app is full screen | Waits |
| Less than 2 GB free on the disk | Waits, and says how much to free |
| A file fails three times | Skips it and lists it in Settings |

The bottom left corner always shows the progress, and why indexing waits. Speed can be set to Quiet, Normal or Fast.

---

## Privacy

Pictures, their text and searches stay on the PC. Settings lists every use of the internet:

![Settings, Storage and privacy: space used, reset, and every use of the internet](images/settings-privacy.png)

The index is stored in your Windows user folder. It contains the text of your pictures and is **not encrypted separately**.

---

## Settings

| Section | Contains |
|---|---|
| Folders | Add, switch off or remove folders, and leave out folders inside them |
| Indexing | Speed, battery, pause |
| Search | Description search and its model |
| Quick search | Keys, start with Windows |
| Appearance | Theme, picture size, shape, headings |
| Skipped files | Files that could not be read, and why |
| Storage and privacy | Space used, reset the index, delete all data, uses of the internet |
| Help | Ways to search, and what to do if a picture does not turn up |

---

## Keyboard

Everything works without a mouse. Press **?** in the app to see this list.

| Anywhere | | In the viewer | |
|---|---|---|---|
| Ctrl+F or / | Search | ← → | Previous, next |
| Arrow keys | Move | + − | Zoom |
| Enter | Open | 0 | Fit to window |
| Space | Select | 1 | Actual size |
| Shift+arrow | Select a range | I | Details |
| Ctrl+A | Select all | T | Select text |
| F | Favourite | M | Show or hide marks |
| Ctrl+C | Copy | | |
| Ctrl+Shift+T | Copy the text | | |
| Delete | Move to Recently Deleted | | |
| Esc | Go back | | |

---

## Limits

| Limit | Detail |
|---|---|
| Windows 11 only | Other systems are not planned for Version 1 |
| English text | The database is ready for Hindi, but the text reader is not |
| Weak matches | Description search shows something for almost every search, even when nothing fits |
| Marks on words | Can be off by about a letter |
| Videos | Found by name, date and kind, not by their contents |
| Online-only files | Found by name and date only, because reading them would download them |
| No editing, no sync, no map | Not part of Version 1 |
