# Idigo

Finds any photo or screenshot on a Windows 11 PC, by the words in it or by what it shows. Everything runs on the user's PC: no online AI, no graphics card needed.

## Never

- **Never commit, push, create branches or open pull requests.** The owner does that. Leave changes in the working folder and say what changed.
- **Never add yourself, Claude or Anthropic** as author, co-author or contributor in any file or message.
- Never write code that moves, deletes, overwrites or changes a user's picture outside `engine/src/Idigo.Files`. Read section 9 of `docs/BACKEND.md` before touching that project.
- Never test on real personal pictures. Use made-up files in a temporary folder.
- Never open a file that exists only online. It would be downloaded.
- Never put file names, paths, recognised text or searches into a log.
- Never skip, weaken or delete a test to make it pass.

## Where things are

| Folder | What | Read first |
|---|---|---|
| `app/src` | Screens: React, TypeScript | `docs/FRONTEND.md` |
| `app/src-tauri` | Windows shell: Rust | `docs/FRONTEND.md`, section 7 |
| `engine` | Engine: C#, .NET 10 | `docs/BACKEND.md` |
| `contracts`, `app/src/backend/types.ts` | What both sides agreed on | `docs/CONTRACT.md` |
| `research` | Makes the model files: Python | `docs/RESEARCH.md` |

`docs/STATUS.md` says what is done and what is open. Update it when you finish a task. `docs/V1_PLAN.md` lists decisions already made. Do not reopen them without new facts.

## Checks before saying "done"

| Changed | Run |
|---|---|
| `app/src` | `npm run check` and `npm run e2e`, in `app` |
| `app/src-tauri` | `cargo test`, in `app/src-tauri` |
| `engine` | `dotnet test`, in `engine` |
| The contract | All of the above |

Report results as they are. If something was not run or not tested, say so.

## Code

- Simple and direct. No layers, options or helpers for things that might be needed later.
- Comments say why, not what.
- Text the user sees is short and plain, says what happened and what to do, and has no exclamation marks.
- C# for the engine. The owner reads C#, Java and Python, but not Rust, so keep the shell small.
- Ask before adding a library. Its licence must allow use in a paid, closed app.
