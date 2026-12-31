# Documentation

Idigo finds any photo or screenshot on a Windows PC, by the words in it or by what it shows. Everything stays on the PC.

## Where to start

| You want to | Read |
|---|---|
| Know what Idigo is for | [USE_CASES.md](USE_CASES.md) |
| Understand how it works | [ARCHITECTURE.md](ARCHITECTURE.md) |
| See the app now | [WINDOWS_SETUP.md](WINDOWS_SETUP.md), part 1 |
| Know what is done and what is next | [STATUS.md](STATUS.md) |
| Know the plan and the decisions behind it | [V1_PLAN.md](V1_PLAN.md) |
| Start several Claude sessions on it | [AGENT_TEAM.md](AGENT_TEAM.md) |

## All pages

| Page | Answers |
|---|---|
| [USE_CASES.md](USE_CASES.md) | What is it for, shown with pictures? |
| [FEATURES.md](FEATURES.md) | What can it do, and what not? |
| [ARCHITECTURE.md](ARCHITECTURE.md) | How do the parts fit together? |
| [V1_PLAN.md](V1_PLAN.md) | What are we building, in which order, and when is it good enough? |
| [STATUS.md](STATUS.md) | What is done? What is open? |
| [FRONTEND.md](FRONTEND.md) | How do the screens look and behave, and how is their code organised? |
| [BACKEND.md](BACKEND.md) | How does the engine work, and why? |
| [CONTRACT.md](CONTRACT.md) | How do the screens and the engine talk to each other? |
| [RESEARCH.md](RESEARCH.md) | What was measured, and how sure are we? |
| [WINDOWS_SETUP.md](WINDOWS_SETUP.md) | How do I run this on my laptop? |
| [AGENT_TEAM.md](AGENT_TEAM.md) | How do several Claude sessions work on this together? |

## Folders

```
app/            the frontend
  src/          screens (React and TypeScript)
  src-tauri/    the Windows shell (Rust)
  tests/        browser tests
contracts/      database tables and shared search examples
docs/           these pages
  images/       screenshots of the demo, with made-up pictures
engine/         the backend (C#)
research/       the script that makes the model files
```

## Words used here

| Word | Meaning |
|---|---|
| **Shell** | The small Windows program that holds the window, the tray icon and the hotkey |
| **Engine** | The C# program that finds, stores and searches |
| **Indexer** | The part of the engine that opens pictures and runs the models |
| **Contract** | The list of requests and answers between screens and engine |
| **Mock** | A pretend engine with made-up pictures, for building and testing the screens |
| **Model** | A file of numbers that turns a picture or words into something comparable |
| **OCR** | Reading the text in a picture |
