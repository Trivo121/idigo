# Run Idigo on your laptop

For someone who has never worked on a desktop app. Do part 1 first: it takes a few minutes and shows every screen.

Nothing on this page has been run on a Windows PC yet. If a step does not match what you see, note it down, because it is a mistake in this page.

---

## Part 1. See the app in a browser

1. Install Node.js. Open **Windows Terminal** from the Start menu, and paste:

```powershell
winget install OpenJS.NodeJS.LTS
```

2. Close Windows Terminal and open it again, so that it finds Node.js.

3. Go to the project folder. Use your own path here:

```powershell
cd C:\path\to\idigo\app
```

4. Download the parts the app is built from. This is needed only once:

```powershell
npm install
```

5. Start it:

```powershell
npm run dev
```

6. Open <http://localhost:5173> in Edge or Chrome.

The first time, you go through Setup. After that you see Idigo with 3,000 made-up pictures. Everything works, but nothing touches your real files. Press Ctrl+C in the terminal to stop it.

**Things to try:** type `wifi password` or `screenshots march`, open a picture and press the arrow keys, delete something and press Undo, and switch to dark in Settings.

### See the special cases

Add these to the address:

| Address | Shows |
|---|---|
| `http://localhost:5173/?setup=new` | The first start |
| `http://localhost:5173/?scenario=empty` | A library without folders |
| `http://localhost:5173/?scenario=indexing` | Pictures still being read |
| `http://localhost:5173/?scenario=nomodel` | Description search not downloaded |
| `http://localhost:5173/?scenario=battery` | Indexing waits for the charger |
| `http://localhost:5173/?scenario=diskfull` | Indexing waits for free disk space |
| `http://localhost:5173/?items=100000` | A very large library |
| `http://localhost:5173/?window=quick` | The quick search window |

---

## Part 2. Run it as a Windows app

This needs three more programs. Together they take several gigabytes.

1. **C++ tools from Microsoft.** Windows apps written in Rust need them.

```powershell
winget install Microsoft.VisualStudio.BuildTools
```

   Then open **Visual Studio Installer** from the Start menu, choose **Modify**, tick **Desktop development with C++**, and install.

2. **Rust.** Choose the standard installation when it asks:

```powershell
winget install Rustlang.Rustup
```

3. Close Windows Terminal and open it again. Then go to the `app` folder and start the app:

```powershell
npm run app:mock
```

The first start takes several minutes, because Rust builds everything once. Later starts are quick.

You now have a real Windows app with pretend pictures. Go through the list "Still to check on a real Windows PC" in [STATUS.md](STATUS.md).

### Make an installer to try

```powershell
npm run app:build:mock
```

The installer appears in `app\src-tauri\target\release\bundle\nsis`. It is not signed, so Windows shows a warning. Do not give it to others.

---

## Part 3. Run it with the real engine

This is the real app: it reads the pictures in the folders you choose. **For the first tries, choose a folder with copies of pictures, not your only ones.** The delete and restore code has been tested hard on Linux, but never on a real Windows drive.

1. Install the .NET 10 tools and Python. Then close and reopen Windows Terminal.

```powershell
winget install Microsoft.DotNet.SDK.10
```

```powershell
winget install Python.Python.3.13
```

2. Fetch the models that read text, about 36 MB. They become part of the app. This is needed only once, from the project folder:

```powershell
python research\get_text_models.py
```

3. Start the app, from the `app` folder:

```powershell
npm run app
```

This builds the engine and then the app. Finding files, previews, dates, text search, deleting and restoring all work now. Description search needs part 4.

Everything the app knows is in `%LOCALAPPDATA%\Idigo`. To start again from nothing, use **Settings**, then **Delete all data**. Your pictures stay where they are. The models from part 4 are deleted too, so copy them again afterwards.

### Make an installer to try

```powershell
npm run app:build
```

It appears in `app\src-tauri\target\release\bundle\nsis`. It is not signed, so Windows shows a warning.

### Test the engine

In the `engine` folder. It takes a few minutes and uses only made-up files in a temporary folder:

```powershell
dotnet test
```

Tests that need a model you have not made yet are skipped, and say so.

**Then test deleting on real drives.** This program makes 200 small files, deletes and restores them at random, and is stopped by force again and again. In the end, every file must still exist exactly once. Give it a new folder on your main drive:

```powershell
dotnet run -c Release --project tests\Idigo.FileSafety -- C:\IdigoSafetyTest
```

Then do the same on a USB stick or an external disk. Use its own letter in place of `E:`:

```powershell
dotnet run -c Release --project tests\Idigo.FileSafety -- E:\IdigoSafetyTest
```

It must end with "Passed". It uses a folder of its own in place of the Recycle Bin, so test the real one by hand in the app. Delete the test folders afterwards.

---

## Part 4. Add description search

The two models for this are not on the internet yet, so you make them yourself once. It was tested with Python 3.13 on Linux, downloads about 1.5 GB, and then runs for a few minutes. Close other programs first if your laptop has 8 GB.

In the `research` folder:

```powershell
python -m venv venv
```

```powershell
.\venv\Scripts\python -m pip install -r requirements.txt
```

```powershell
.\venv\Scripts\python make_models.py --out models
```

Quit Idigo from the tray icon. Then copy the files to where the app looks for them:

```powershell
New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\Idigo\models"
```

```powershell
Copy-Item models\*.onnx, models\tokenizer.json "$env:LOCALAPPDATA\Idigo\models"
```

Start the app again. It now reads every picture a second time, for description search.

---

## Checks to run after a change

In the `app` folder:

| Command | Checks | Takes |
|---|---|---|
| `npm run check` | Types, code style, fast tests | Under a minute |
| `npm run e2e` | Every screen in a real browser | A few minutes |

Before the first `npm run e2e`, install its browser once:

```powershell
npx playwright install chromium
```

In the other folders:

| Folder | Command | Checks | Takes |
|---|---|---|---|
| `app\src-tauri` | `cargo test` | The shell | A few minutes the first time |
| `engine` | `dotnet test` | The engine | A few minutes |

To check that the engine and the screens agree, build the engine with `npm run engine`, and then in the `app` folder:

```powershell
$env:IDIGO_ENGINE = "$PWD\src-tauri\engine\idigo-engine.exe"; npm test -- engine
```

Close the terminal afterwards, or `npm run app` keeps using that engine.

---

## When something goes wrong

| You see | Do this |
|---|---|
| `npm is not recognized` | Close and reopen Windows Terminal |
| `npm.ps1 cannot be loaded because running scripts is disabled` | Type `npm.cmd` instead of `npm` |
| `link.exe not found` | The C++ tools from part 2, step 1 are missing |
| `Port 5173 is already in use` | Idigo already runs in another terminal. Press Ctrl+C there. |
| "Couldn’t open your library" | The engine did not start. Run `npm run engine` and look for an error. The newest file in `%LOCALAPPDATA%\Idigo\logs` may say more. |
| `The models that read text are missing` | Do part 3, step 2 |
| `Access is denied` or `used by another process` while building | Idigo is still running. Quit it from the tray icon. |
| "The search model isn’t available for download in this version yet" | The model files are not hosted yet. Do part 4. |
