# Frontend plan

The frontend is everything the user sees: screens, buttons, keyboard control and themes. It is written in React and TypeScript, and runs inside a small Windows app made with Tauri.

It never touches files, databases or models. It asks the backend through one interface, the **contract** ([CONTRACT.md](CONTRACT.md)). A pretend backend (the **mock**) implements the same contract with made-up pictures, so every screen can be built and tested before the real backend exists.

---

## 1. Rules that shape every screen

1. **Pictures supply the colour.** The interface is neutral grey with one indigo accent. The accent marks the selected item, the main button and keyboard focus, and nothing else.
2. **Never block.** Browsing works while files are found, while the model downloads and while indexing runs.
3. **Say what is happening.** Every waiting, empty and error state has a sentence and, where possible, a button that fixes it.
4. **Deleting can be undone.** Every delete shows an Undo message, and Recently Deleted holds files for 30 days.
5. **Everything works from the keyboard,** with a visible focus ring and screen-reader names.
6. **Windows habits win.** Ctrl+click and Shift+click select, Delete deletes, right-click opens a menu, Esc goes back.

---

## 2. Screens

| Screen | Contains | Empty and error states |
|---|---|---|
| **Setup** | Privacy promise, folder choice with counts, model download with size, hotkey and start-up choice | No folder chosen, download failed, no internet |
| **Library** | Sidebar, search box with recent searches, filters, a chip for each filter in use, timeline with a heading for each day, month or year, date scrubber, index status and why it waits |
| **Recently added** | What arrived in the last 30 days, by day of arrival. An old photo that was copied today is at the top. | No folders, nothing found yet, no match for filters |
| **Search results** | Ranked grid, "Text match", "Picture match" or "Name match" label, matching words, removable chips. One chip says when only an album or folder is searched. | No match, indexing unfinished, description search off |
| **Viewer** | Picture or video, zoom, the words of the search marked on the picture, a strip of small pictures, details with links and place, selectable text, favourite, add to album, delete | File missing, drive unplugged, cloud-only, damaged, HEIC without the Windows add-on |
| **Quick search** | Small window: search box, recent searches, top results, copy, open, show in folder | Same as search results |
| **Settings** | Folders, indexing, search, quick search, appearance, skipped files, storage and privacy with a list of every use of the internet, help | Folder unavailable, hotkey already taken |
| **Albums** | All albums, one album, create, rename, delete, choose the cover, change the order | No albums, empty album |
| **Recently Deleted** | Days left, restore, delete now | Nothing here, original location taken, 30 days over on a drive without a Recycle Bin |

---

## 3. Design system

**Type.** Segoe UI Variable, the Windows 11 font, with Inter as the fallback elsewhere. No font files are shipped.

**Spacing.** Steps of 4 px. Controls are 32 px high, and 36 px in the search box.

**Colour.** Defined once as CSS variables in `app/src/styles/tokens.css`, with a light set, a dark set and support for Windows high-contrast mode. Components never contain raw colours.

**Icons.** Lucide, an open-source set (ISC licence).

**Motion.** 120–180 ms, only to show where something came from. Off when Windows asks for reduced motion.

**Wording.** Short, plain and specific. "Couldn't read this file" and not "Error 0x8004". No blame, no exclamation marks.

---

## 4. Keyboard

| Keys | Action |
|---|---|
| Ctrl+F or / | Go to search |
| Arrow keys, Home, End, Page Up, Page Down | Move through pictures |
| Enter | Open |
| Space | Select or unselect |
| Shift+arrow, Shift+click | Select a range |
| Ctrl+A | Select everything in this view |
| F | Favourite |
| Delete | Move to Recently Deleted |
| Ctrl+C | Copy the picture, or all selected ones as files |
| Ctrl+Shift+T | Copy recognised text |
| Esc | Clear selection, then close, then leave search |
| In viewer: Left, Right | Previous, next |
| In viewer: +, −, 0, 1 | Zoom in, out, fit, actual size |
| In viewer: I | Details panel |
| In viewer: T | Select text in the picture |
| In viewer: M | Show or hide the marks on the words that were searched for |
| ? | List of shortcuts |

---

## 5. How it is built

```
app/
  src/
    backend/      contract types, mock backend, Tauri backend
    state/        what the interface remembers (selection, view, theme)
    lib/          pure logic: grid geometry, dates, selection, formatting
    ui/           buttons, dialogs, menus, toasts: no knowledge of photos
    features/     one folder per screen
    styles/       design tokens and base styles
  src-tauri/      the small Windows shell (Rust)
  tests/          browser tests
```

Rules:

- `ui/` and `lib/` never import from `features/` or `backend/`.
- Only `backend/tauri/` may import Tauri. Everything else must run in a normal browser.
- A feature folder never imports from another feature folder. Shared parts move to `ui/`, `lib/` or `features/shared/`.

**The 100,000-picture grid.** Drawing 100,000 tiles would freeze any app, so the grid only draws what is on screen. The backend sends one small summary first: each group (day, month or year) and how many items it has. From that, simple arithmetic gives the position of every tile. Item details are then fetched in pages of 200 as they scroll into view. Until a page arrives, tiles show a plain colour.

**Marks on the picture.** The text reader gives a box for each line, not for each word. So the page works out where a word is inside its line, from how wide its letters usually are (`lib/marks.ts`). In normal text that is right to within about a letter. With very uneven spacing it can be off by more.

**Links.** `lib/links.ts` finds web addresses, mail addresses and phone numbers in recognised text. Web and mail addresses open in the user's own programs. Phone numbers are copied, because few PCs can call. The full address is always shown, so nobody opens something other than what they read.

**Recent searches.** A search is remembered when it led somewhere: a result was opened, or Enter was pressed. Half-typed words are not.

**Album order.** Dragging uses pointer events, not the drag and drop of the browser, because that is used for dragging files out to other programs. The menu of each album has the same moves for the keyboard.

---

## 6. Tasks

| # | Task | Done when |
|---|---|---|
| F1 | Project setup, tokens, base styles | Builds with no type or lint errors |
| F2 | Contract types and mock backend | Contract tests pass against the mock |
| F3 | Shared controls | Each works by keyboard, in both themes |
| F4 | Grid geometry, selection, timeline, scrubber | 50,000 items scroll smoothly in a browser test |
| F5 | Library, sidebar, filters, index status | Filters combine with each other |
| F6 | Search results, chips, highlights, empty states | Text and picture matches are labelled |
| F7 | Viewer: zoom, video, text selection, details | Next and previous show no blank frame |
| F8 | Albums, favourites, Recently Deleted, Undo | Each action can be reversed |
| F9 | Setup | A new user reaches the library from the keyboard alone |
| F10 | Quick search window | Opens, searches and copies without a mouse |
| F11 | Settings | Every setting survives a restart |
| F12 | Accessibility and 200% scaling | No serious problem in the automated check |
| F13 | Windows shell | Compiles for Windows |
| F14 | Check against the brief, and close the gaps | Each gap has a test |
| F15 | Features added from the Android list | Each feature has a test |

Status of each task is in [STATUS.md](STATUS.md).

---

## 7. The Windows shell

The shell in `app/src-tauri` is small on purpose. It holds no product logic, only what a web page cannot do.

| File | Does |
|---|---|
| `main.rs` | Start-up, tray icon, one running copy only |
| `windows.rs` | Main window and quick search window |
| `engine.rs` | Starts the engine, passes messages, restarts it after a crash. It gives up after repeated crashes, until the user presses "Try again". |
| `job.rs` | Makes Windows end the engine together with the app |
| `files.rs` | Gives previews and videos to the page |
| `commands.rs` | Folder window, hotkey, start with Windows, dragging files out |

The engine is a folder, not a single file: `engine\` next to `idigo.exe`, about 155 MB, with .NET and the text models inside. `npm run engine` builds it into `app\src-tauri\engine`, and `tauri.engine.conf.json` puts it into the installer. The variable `IDIGO_ENGINE` makes the shell start another one.

How it behaves:

- Closing the main window keeps the app in the tray, so quick search still works. **Quit** in the tray menu ends everything.
- Quick search closes when the user clicks elsewhere.
- Starting the app a second time brings the first one to the front.
- When Windows starts the app at sign-in, only the tray icon appears.

---

## 8. Running and testing

All commands run in the `app` folder. [WINDOWS_SETUP.md](WINDOWS_SETUP.md) explains how to get there.

| Command | Does |
|---|---|
| `npm run dev` | The app in a browser, with pretend pictures |
| `npm run app:mock` | The Windows app, with pretend pictures |
| `npm run app` | Builds the engine, then starts the Windows app with it |
| `npm run app:build` | Builds the engine and the installer |
| `npm run build:demo` | One HTML file with the whole demo inside |
| `npm run check` | Types, code style and fast tests |
| `npm run e2e` | Browser tests of every screen |

Address options for special cases, such as `?setup=new`, are listed at the top of `app/src/backend/mock/index.ts`.

**A change is finished when** `npm run check` and `npm run e2e` pass, the screen was looked at in light and dark, and it works with the keyboard alone.
