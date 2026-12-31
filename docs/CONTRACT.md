# The contract between the frontend and the engine

The contract is the list of requests, answers and messages that the screens and the engine agree on. It lets several people or agents work at the same time: as long as both sides follow it, their work fits together.

**The source of truth is [`app/src/backend/types.ts`](../app/src/backend/types.ts).** This page explains the rules around it. If the two disagree, the file wins and this page has a mistake.

---

## 1. How a request travels

```mermaid
sequenceDiagram
  participant P as Page (React)
  participant S as Shell (Rust)
  participant E as Engine (C#)
  P->>S: call("albums.create", { name: "Trips" })
  S->>E: one line of JSON on the engine's input
  E-->>S: one line of JSON on its output
  S-->>P: the album, or an error
  E-->>S: message: albums.changed
  S-->>P: albums:changed, to both windows
```

The engine is a console program. It reads requests from standard input and writes answers to standard output, in the [JSON-RPC 2.0](https://www.jsonrpc.org/specification) format.

| Rule | Detail |
|---|---|
| One message per line | UTF-8, no byte order mark, ended by `\n`. No line breaks inside a message. |
| Only messages on standard output | Logs go to a file. A stray `Console.WriteLine` breaks the connection. |
| Answers may come in any order | The `id` connects an answer to its request. A slow search must not hold up others. |
| Messages from the engine have no `id` | For example `{"jsonrpc":"2.0","method":"index.changed","params":{…}}` |
| The engine quits when its input closes | It finishes what it is writing first. After 4 seconds the shell ends it by force. |
| The data folder is given at start | `idigo-engine.exe --data "C:\Users\…\AppData\Local\Idigo"` |

Request, answer and error look like this:

```json
{"jsonrpc":"2.0","id":7,"method":"albums.create","params":{"name":"Trips"}}
{"jsonrpc":"2.0","id":7,"result":{"id":3,"name":"Trips","itemCount":0}}
{"jsonrpc":"2.0","id":7,"error":{"code":-32000,"message":"You already have an album called “Trips”.","data":{"code":"nameTaken"}}}
```

---

## 2. Who answers what

| Request | Answered by | Why |
|---|---|---|
| `folders.pick` | Shell | Opens the Windows folder window |
| `hotkey.check` | Shell | Only the shell can register keys |
| `window.showMain`, `window.hideQuick` | Shell | Windows belong to the shell |
| `items.drag` | Shell, after asking the engine for paths | The drag must start in the window |
| `items.open`, `items.reveal`, `app.openStore`, `app.openLink` | Engine. The shell first lets the program that opens come to the front. | Windows blocks that otherwise |
| `settings.update`, `app.getState` | Engine, then the shell applies the keys and "Start with Windows" | The engine stores settings |
| Everything else | Engine | |

The engine must also answer two requests that only the shell sends. They are not in `types.ts`, because pages must never see file paths they did not ask for.

| Request | Parameters | Answer |
|---|---|---|
| `shell.getPaths` | `{ ids: number[] }` | `string[]`, full paths of the files that exist now |
| `shell.getMedia` | `{ id: number }` | `{ path: string, mime: string }`. For a format the page cannot show, such as HEIC, the path of a converted copy. |

**Pictures do not travel as JSON.** A page asks for `http://thumb.localhost/<id>` or `http://media.localhost/<id>`, and the shell reads the file itself:

- **Thumbnails:** `<data>\thumbs\<id ÷ 1000, rounded down>\<id>.webp`. The engine writes them there, so the shell never has to ask.
- **Full files:** the path from `shell.getMedia`. Videos are sent in pieces.

---

## 3. Rules for the data

| Topic | Rule |
|---|---|
| Item ids | A positive whole number that stays the same after a rename or a move, and is never used again |
| Dates | Local time without a time zone, such as `2026-12-30T10:15:00`. The time on the wall when the picture was taken. |
| Order | Newest first. Items with the same date are ordered by id, highest first. The view `recent` uses the date an item arrived instead of the date it was taken. |
| `timeline.get` and `items.list` | Must agree. If the timeline says 65 items in December, positions 0 to 64 are those items. |
| `groupBy` | `day`, `month` or `year`. The keys of the groups are `2026-12-30`, `2026-12` and `2026`. It never changes the order, only where the headings are. |
| The view `recent` | Items that arrived in a chosen folder in the last 30 days. "Arrived" is when the file was created on this PC, so an old photo that was copied today counts as new. |
| `albums.list` | In the user's order. A new album goes first. `albums.reorder` takes the ids in the new order and answers with the list. |
| Cover of an album | The picture chosen with `albums.setCover`. Without one, or when that picture is no longer in the album, the first one in it. |
| `location` | Latitude and longitude in degrees, or left out. Comes from the file and is never looked up anywhere. |
| Item counts of folders | A file in two chosen folders counts only for the closest one |
| `date` in the future or before 1980 | Treated as wrong. The engine uses the file's changed date. |
| `thumbVersion` | 0 until the thumbnail exists, which shows the plain `colour`. Goes up when the thumbnail changes, so old copies are not shown. |
| `status` of an item | `needsExtension` is for files that are fine but need an add-on for Windows, such as HEIC. `unreadable` is only for damaged files. |
| `pausedBy` | Always set while paused. `index.setPaused` ends only a pause by the user. The other reasons end by themselves. |
| `recycleBin` of a deleted item | False when its drive has none. The engine then never recycles it by itself. After 30 days `daysLeft` stays 0 and the page asks. |
| Text positions | Fractions from 0 to 1 of the picture as shown, after it is turned upright. A line that is not level also has `tilt`: draw the box as if it were straight, then turn it clockwise around its middle by that many degrees. |
| Highlight ranges | `[start, end]` counted in UTF-16 units, as C# and JavaScript both do |

### Actions on many items

`items.delete`, `trash.restore`, `trash.recycle` and `items.copy` never fail as a whole because of one file. They answer with the ids that worked and the ones that did not:

```json
{ "done": [4, 9], "failed": [{ "id": 12, "reason": "fileInUse", "message": "Another app is using this file." }] }
```

An answer may also hold `notice`: one sentence the user should read although it worked. The page adds it to its message. The engine uses it the first time a file leaves a OneDrive folder, because the file then also disappears from the user's other devices.

`items.copy` with a single id is different: it copies the picture as well as the file, and an error is thrown as usual. Several items are copied as files only.

### Searching

`search.run` has two modes:

- **`fast`** runs on every key press. Words only. It must answer within 100 ms.
- **`full`** runs 150 ms after typing stops. Words and picture content together, within 500 ms.

`search.marks` says which words of a picture to mark for a search. Each answer names a line of the item's text and the ranges in it. It is empty when the picture was found only by what it shows or by its name.

`search.recent` holds up to eight searches, newest first. The page decides what counts as a search and sends it with `search.remember`: one whose result was opened, or that ended with Enter. The engine keeps them on this PC only.

**The engine works on several requests at once and answers in any order.** So the page ignores answers to older searches, and also a `fast` answer that comes after the `full` one.

### Links

Text in a picture can hold a web or mail address, and anyone can make a picture. So the page only shows links it found by plain rules, and the engine checks again: `app.openLink` opens `http`, `https` and `mailto`, and refuses everything else with `notSupported`.

---

## 4. Errors

Every error has a code, for the program, and a message, for the person. Write the message so it can be shown as it is: what happened, and what to do. No file paths, no error numbers.

| Code | When |
|---|---|
| `notFound` | The item, album or folder no longer exists |
| `fileMissing` | The file is not where it was |
| `fileInUse` | Another app has it open |
| `noPermission` | Windows refuses access |
| `nameTaken` | An album has this name, or the name is empty |
| `pathTaken` | Another file is at the place to restore to |
| `driveUnavailable` | The drive is not connected |
| `cloudOnly` | The file is online only, and this action would download it |
| `diskFull` | No room left |
| `offline` | No internet, for the model download |
| `notSupported` | This PC or drive cannot do it |
| `engineStopped` | Sent by the shell when the engine is not running |
| `internal` | A bug. The page shows a general message. The details go to the log. |

---

## 5. Messages from the engine

| Message | Send it when | The page then |
|---|---|---|
| `library.changed` | Items were added, removed or changed. At most twice a second. | Reloads what is on screen |
| `folders.changed`, `albums.changed`, `trash.changed` | The list or a count in it changed | Uses the new list |
| `index.changed` | Progress moved or the state changed. At most once a second. | Updates the status |
| `model.changed` | Download progress or state. At most four times a second. | Updates the status |
| `settings.changed` | A setting changed | Uses the new settings |
| `engine.changed` | Sent by the shell after a crash | Loads everything again, or shows a banner |

---

## 6. Changing the contract

1. Change `types.ts` and this page together.
2. Change the mock in `app/src/backend/mock/`, and the checks in `app/src/backend/contract.test.ts`.
3. Tell everyone who works on the other side. In an agent team, only the lead may do this (see [AGENT_TEAM.md](AGENT_TEAM.md)).
4. If an old engine could not work with the new page, raise `CONTRACT_VERSION` in `types.ts` and in `Types.cs`. It is now 2. The page refuses to run with an engine of another version.

## 7. Checking an engine

The same checks run against the mock and against a real engine:

```bash
npm test
```

```bash
IDIGO_ENGINE=/path/to/idigo-engine npm test -- engine
```

On Windows, in PowerShell:

```powershell
$env:IDIGO_ENGINE = "C:\path\to\idigo-engine.exe"; npm test -- engine
```

`npm run engine` (in `app`, on Windows) builds the engine into `app\src-tauri\engine`. The check starts it with an empty data folder and talks to it the way the shell does. `contracts/query-cases.json` holds the search phrases that both the mock and the C# parser must read the same way.
