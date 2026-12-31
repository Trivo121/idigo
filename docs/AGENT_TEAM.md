# Working with a Claude agent team

An agent team is several Claude Code sessions that work at the same time. One is the **lead**: you talk to it, and it gives out the work. The others are **teammates**. They share one task list and can send each other messages.

Agent teams are experimental in Claude Code. They need a paid plan or a Console account, and every teammate uses up your limits like a session of its own.

---

## 1. Set up once

1. Finish parts 1 to 3 of [WINDOWS_SETUP.md](WINDOWS_SETUP.md).

2. Install Claude Code:

```powershell
winget install Anthropic.ClaudeCode
```

   If you already have it, update it:

```powershell
winget upgrade Anthropic.ClaudeCode
```

3. In the project folder, create the file `.claude\settings.json` with this content:

```json
{
  "env": {
    "CLAUDE_CODE_EXPERIMENTAL_AGENT_TEAMS": "1"
  },
  "attribution": { "commit": "", "pr": "", "sessionUrl": false },
  "permissions": {
    "deny": [
      "Bash(git commit *)",
      "Bash(git push *)",
      "PowerShell(git commit *)",
      "PowerShell(git push *)"
    ]
  }
}
```

It does three things:

| Part | Effect |
|---|---|
| `env` | Turns on agent teams |
| `attribution` | Claude adds no line about itself to commits or pull requests |
| `deny` | Claude may not commit or push. You do that yourself. |

The `deny` rules stop the normal commands. They are not a lock, because the same command can be written in other ways. That is why `CLAUDE.md` also says it. **Look at `git log` before you push.**

---

## 2. How the sessions share what they know

| What | Where | Who writes it |
|---|---|---|
| Rules for everyone | `CLAUDE.md`. Every session reads it by itself at the start. | You |
| Design and decisions | `docs/` | The lead |
| What is done and open | `docs/STATUS.md` | Whoever finishes a task |
| What both sides agreed on | `types.ts`, `CONTRACT.md`, `contracts/` | Only the lead |
| Who does what right now | The shared task list | The team |
| Questions and warnings | Messages between teammates | Everyone |

**A teammate does not see your conversation with the lead.** What you only say in the chat is lost to the others. Ask the lead to write decisions into `docs/`.

---

## 3. Roles

Each role has a file in `.claude/agents/` that says what it reads, owns and must not touch.

| Role | Owns | Tasks |
|---|---|---|
| **Lead** | `docs/`, the contract, `CLAUDE.md` | Gives out work, decides, merges knowledge |
| `library` | `Idigo.Contract`, `Idigo.Library`, `Idigo.Files`, `Idigo.Engine` | Files, folders, deleting, copy and open |
| `vision` | `Idigo.Vision`, `Idigo.Index` | Reading pictures, the models, the indexer |
| `search` | `Idigo.Search`, `research/` | Search, and the search test set |
| `frontend` | `app/` | Problems found on Windows, B12, release |
| `reviewer` | Nothing. Reads and tests only. | Checks each finished piece of work |

**Two sessions must never change the same file.** Claude Code does not prevent it, and the later one overwrites the earlier one. The folders above are cut so that it does not happen.

---

## 4. The work that is left

The engine and the screens are written. What is left is one round to make it work on Windows, and then work that splits well.

```mermaid
flowchart LR
  A["Round 1: real Windows PC<br/>one session"] --> B["Round 2: team"]
  B --> C["Round 3: release<br/>one or two sessions"]
```

| Round | Sessions | Work |
|---|---|---|
| 1 | One, no team | Run the app on your laptop, go through "To check on a real Windows PC" in [STATUS.md](STATUS.md), and fix what fails. Problems here cross all borders, so one mind is better. |
| 2 | Lead, `search`, `library`, `vision`. Later `reviewer`. | `search`: the search test set and tuning. `library`: putting held files back when `library.db` is lost. `vision`: the large forced-stop test, and the minimum level. |
| 3 | Lead and `frontend` | B12: every "Done when" in the product brief, then the release tasks R1–R5 |

**On your 8 GB laptop, start with two teammates, not four.** Each one runs its own builds and tests. If Windows gets slow, use one less.

Commit after each round, when you have looked at the changes. Then a bad round can be undone.

---

## 5. What to type

Open Windows Terminal in the project folder and type `claude`.

### Round 1

```text
Read CLAUDE.md, docs/STATUS.md and docs/WINDOWS_SETUP.md. Help me run the app on this
PC, step by step. Start with the group "Safety of files" and use only made-up
files. When something fails, find the cause, fix it, add a test, and run the checks in
CLAUDE.md. Tick what passes in docs/STATUS.md. Do not commit.
```

### Round 2

```text
Create an agent team for round 2 in docs/AGENT_TEAM.md. Start two teammates, using
the agent types "search" and "library". Search makes the search test set from
docs/V1_PLAN.md section 4 and then tunes on one half of it. Library builds the first
known gap in docs/BACKEND.md section 14. You are the lead: do not write engine code
yourself. Tell me when a teammate is stuck or wants to change the contract. Nobody
commits.
```

When `library` is finished:

```text
Start a teammate with the agent type "reviewer". It checks the new code against section 9
of docs/BACKEND.md. After that, start "vision" for the large forced-stop test in
section 13, and then for the minimum level in docs/V1_PLAN.md section 3.
```

### Round 3

```text
Read docs/STATUS.md. Do B12 with one "frontend" teammate. Go through every
"Done when" in the product brief one by one, with the real app. Make a table of what
passes, what fails and what you could not test.
```

### At the end of each day

```text
Update docs/STATUS.md with what is really finished, what is half done and what is
broken. List every changed file in one line each. Then shut down the teammates.
```

---

## 6. Good to know

- **A closed session loses its teammates.** `claude --resume` brings back the lead, but not them. Keep the state in `docs/STATUS.md`, and start new teammates.
- **Give a teammate five or six tasks at most,** and split large ones.
- **The task list can lag behind.** If a task looks stuck, ask the lead whether it is really unfinished.
- **Permissions:** teammates start with the lead's permission mode. Do not switch permission questions off while someone works on `Idigo.Files`, because that is the code that moves files.
- **Builds can get in each other's way.** Let each teammate build only its own project and test project, not the whole solution. If files are locked, use a separate output folder: `dotnet build --artifacts-path artifacts/library`.
- **One team per session,** and teammates cannot start teams of their own.

### When one session is better

For a small fix, for work in a single folder, or when every step needs the one before it. A team costs more and needs more attention.
