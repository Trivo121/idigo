<p align="center"><img src="docs/images/logo.png" width="80" alt="Idigo logo"></p>

<h1 align="center">Idigo</h1>

<p align="center">Finds any photo or screenshot on a Windows 11 PC, by the words in it or by what it shows.<br>Everything runs on your PC. No online AI, no account, no graphics card needed.</p>

![The Idigo library: a sidebar with albums and folders, and a timeline of pictures](docs/images/library.png)

> **Idigo is still being built.** The screens and the engine are written and tested on Linux. They have not yet run on a real Windows PC, and there is no public installer. [Status](docs/STATUS.md) has the details.

## What you can do with it

| You want to | You type or press | More |
|---|---|---|
| Find a screenshot by the words in it | `wifi password` | [Use case 1](docs/USE_CASES.md#1-find-a-screenshot-by-the-words-in-it) |
| Find a photo by what it shows | `dog on a beach` | [Use case 2](docs/USE_CASES.md#2-find-a-photo-by-what-it-shows) |
| Narrow a search by time or kind | `pizza receipt march` | [Use case 3](docs/USE_CASES.md#3-narrow-a-search-by-time-or-kind) |
| Use the text, links and numbers in a picture | Open it, then **I** for details | [Use case 4](docs/USE_CASES.md#4-use-the-text-inside-a-picture) |
| Search without leaving the app you are in | **Ctrl+Shift+Space** | [Use case 5](docs/USE_CASES.md#5-search-while-working-in-another-app) |
| Bring order into years of pictures | Timeline, albums, favourites | [Use case 6](docs/USE_CASES.md#6-bring-order-into-years-of-pictures) |
| Clean up without fear of losing a photo | **Delete**, then **Undo** if needed | [Use case 7](docs/USE_CASES.md#7-clean-up-without-losing-a-photo) |

## How it works

```mermaid
flowchart LR
  folders["Your folders"] -->|"found, left in place"| engine["Engine"]
  engine --> indexer["Indexer<br/>reads text, looks at pictures"]
  indexer --> index[("Search index<br/>on your PC")]
  you["You type a search"] --> engine
  index --> engine
  engine --> results["Results, with the reason<br/>why each one matches"]
```

1. You choose folders. Idigo lists the pictures in them and leaves the files where they are.
2. In the background, two small AI models go through the pictures. One reads text, the other recognises what a picture shows.
3. A search looks in both results at once and says why each picture was found.

[Architecture](docs/ARCHITECTURE.md) explains this in full.

## What you can rely on

- **Private.** Pictures, their text and your searches never leave the PC.
- **Originals are not edited.** Idigo opens them for reading only.
- **Deleting is reversible.** Files wait 30 days, then go to the Windows Recycle Bin.
- **Quiet.** By default, indexing waits while the laptop is on battery or an app is full screen.

## Try it

The demo runs in a browser with made-up pictures and touches none of your files. It needs [Node.js](https://nodejs.org).

```bash
cd app
npm install
npm run dev
```

Then open <http://localhost:5173>. To run the real Windows app, follow [WINDOWS_SETUP.md](docs/WINDOWS_SETUP.md).

## Built with

| Part | Technology | Folder |
|---|---|---|
| Screens | React, TypeScript | `app/src` |
| Windows shell | Tauri, Rust | `app/src-tauri` |
| Engine and indexer | C#, .NET 10, SQLite, ONNX Runtime | `engine` |
| Model preparation | Python | `research` |

## Documentation

| Page | Answers |
|---|---|
| [Use cases](docs/USE_CASES.md) | What is it for? |
| [Features](docs/FEATURES.md) | What can it do, and what not? |
| [Architecture](docs/ARCHITECTURE.md) | How does it work? |
| [Status](docs/STATUS.md) | What is done, and what is open? |
| [All pages](docs/README.md) | Setup, plans, contract and research |
