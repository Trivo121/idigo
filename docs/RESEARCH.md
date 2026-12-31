# Research results

What was tested, what came out, and how far to trust it. All tests ran on 29 and 30 December 2026.

**The test machine** was a 4-core Xeon server (2.1 to 2.3 GHz) without a graphics card. It has special instructions for AI (VNNI and AMX) that many student laptops lack. Expect a real laptop to be slower, perhaps twice as slow. Nothing here has run on a real Windows laptop yet.

---

## 1. The short version

| Question | Answer |
|---|---|
| Can it run without a graphics card? | Yes. One picture takes 23–49 ms, and one search under 200 ms at 100,000 pictures. |
| Which picture model? | **SigLIP 2 B/32, 256 px.** It finds clearly more than the smaller ones and is hardly slower. |
| Can it be made small? | Yes, from 1,508 MB to a **253 MB** download, with no measurable loss. The usual way of compressing it breaks it. |
| Which text reader? | **PP-OCRv6 tiny** for the first pass, 3 to 8 times faster than small and just as good on these tests. |
| Is fine-tuning needed? | Not now. Compressing well mattered far more. |
| Is a vector database needed? | No. Comparing with all 100,000 pictures takes 10–37 ms. |

---

## 2. Finding pictures by description

### How it was tested

Flickr30k is a public collection of photos with captions that people wrote. The test used 1,000 of its photos and one caption for each. The caption is the search, and its own photo is the only right answer among the 1,000.

"Top 10" means: how often was the right photo among the first ten results?

### Results

| Model | Top 1 | Top 5 | Top 10 | Size, uncompressed |
|---|---|---|---|---|
| **SigLIP 2 B/32, 256 px** | **81.2%** | **96.1%** | **97.6%** | 1,508 MB |
| OpenCLIP ViT-B/32 (DataComp) | 70.0% | 90.6% | 94.9% | 605 MB |
| TinyCLIP 40M/32 | 67.8% | 88.4% | 93.4% | 337 MB |

### Compression can break it

The usual method (int8 for everything) made these models much worse:

| Compressed the usual way | Top 10 before | Top 10 after |
|---|---|---|
| SigLIP 2, picture part | 97.6% | **62.8%** |
| OpenCLIP, text part | 94.9% | **84.9%** |
| TinyCLIP, text part | 93.4% | **83.2%** |

**Why.** In SigLIP 2, one layer out of about fifty does nearly all of the damage: the second linear layer of block 5. The table shows how close the result stays to the original (1 is identical) when only one layer is compressed:

| Layer compressed | Similarity to the original |
|---|---|
| Second linear layer of block 5 | **0.7605** |
| The same layer in block 0 | 0.9972 |
| The same layer in blocks 6 and 9 | 0.9985 |
| Every other layer | 0.9998 or higher |

**What works:**

| Part | Method | Size | Top 1 / 5 / 10 |
|---|---|---|---|
| Picture | int8, except that one layer | 110 MB | 81.5 / 95.0 / 97.9 |
| Picture, for older processors | int8 with a safety margin, except four layers | 131 MB | 80.6 / 95.5 / 97.7 |
| Words | 4-bit in blocks of 32, word table int8 | 251 MB | 81.2 / 95.1 / 97.4 |
| Words, shorter word list | The same, with 106,027 of 256,000 pieces | **136 MB** | Identical answers |

Differences under about 1.5 points are chance with 1,000 photos.

The shorter word list keeps every lower-case English piece. Searches are made lower case first, so the rest can never be reached. In 60 searches the answers were identical to the last digit. For Hindi, only about 1,500 more pieces are needed, so adding it later costs about 1 MB.

The download holds the picture part (110 MB), the words part (136 MB) and the word list (8 MB). Processors without VNNI get the larger picture part, which makes it 275 MB.

[`research/make_models.py`](../research/make_models.py) does all of this and checks itself. The files it makes were scored again on the 1,000 photos.

### Speed

| Step | 1 thread | 2 threads |
|---|---|---|
| Picture part, compressed | 49 ms | 23 ms |
| Picture part, uncompressed | 124 ms | 67 ms |
| Words part, compressed (4-bit) | 126 ms | 70 ms |
| Loading the picture part | 0.2–0.4 s | |
| Loading the words part | 0.3–0.4 s | |

Other models were timed with random weights, which gives true speeds but says nothing about quality (int8, 2 threads):

| Model | Per picture |
|---|---|
| TinyCLIP 40M/32 | 17 ms |
| TinyCLIP 8M/16 | 18 ms |
| OpenCLIP ViT-B/32 | 22 ms |
| MobileCLIP2-S0 | 50 ms, and its licence does not allow this use |
| Perception Encoder T/16, 384 px | 67 ms |
| Perception Encoder S/16, 384 px | 144 ms |

### Hiding weak results

| | Similarity, middle 90% |
|---|---|
| The right picture | 0.10 – 0.21 |
| The best wrong picture out of 999 | 0.09 – 0.15 |

These overlap, so a limit always hides some right answers or shows some wrong ones. And the table above is for whole sentences. **Most people type one or two words, and those score lower.** So the finished engine was tested again with 40 short searches such as "dog", "snow" and "red shirt", on the same 1,000 photos. A photo counts as right when one of its five captions mentions the thing. Another 20 searches were for things that are not in the photos, such as "giraffe".

| Rule | Shown photos that are right | Right photos that are shown | Searches with no result at all | Photos shown for a thing that is not there |
|---|---|---|---|---|
| At least 0.10 (the first plan) | 88% | 20% | 8 of 40 | 0 (middle value), at most 2 |
| At least 0.08 | 69% | 50% | 1 of 40 | 1, at most 4 |
| At least 0.06 | 37% | 73% | 0 of 40 | 14, at most 78 |
| **At least 0.065, and at most 0.04 below the best** | **59%** | **57%** | **0 of 40** | **4, at most 33** |

The last rule is built in. For whole sentences it shows the right photo in 98% of searches, and usually only two photos in all. Nothing is perfect here: only 1 of the 20 impossible searches shows nothing. The brief wants 8 of 10. **This is the weakest point of description search,** and it needs the search test set with real pictures and real searches.

Two more things came out of this test:

- Of the first 12 results for a short search, 75% are right.
- Putting words around the search, such as "a photo of a dog", made it slightly worse (0.59 against 0.62 on a scale to 1). So the typed words are used as they are.

### What this test does not show

- Flickr30k is photos of people and places. Your users have many screenshots, receipts and memes.
- Captions are longer than what people type in a search box.
- SigLIP 2 may have seen some of these photos during its training.

The search test set in [V1_PLAN.md](V1_PLAN.md) is still needed before launch.

---

## 3. Reading text in pictures

### How it was tested

Four made-up pictures with known text. Made-up screenshots are cleaner than real ones, so real accuracy will be lower. Times are for 2 threads, with the longest side reduced to 736 px for finding text.

| Picture | tiny (6 MB) | small (31 MB) | small, default settings |
|---|---|---|---|
| Phone chat | **0.24 s**, 125 of 125 words | 1.16 s, 125 of 125 | 2.4 s |
| Laptop, normal text | **0.69 s**, 375 of 380 | 2.59 s, 378 of 380 | 4.9 s |
| Laptop, very dense text | **1.52 s**, 908 of 960 | 5.23 s, 883 of 960 | 11.0 s |
| Photo without text | **0.04 s** | 0.32 s | 1.3 s |

**The finished engine** has its own code around these models. It was compared with the Python version (RapidOCR) on ten made-up pictures, with the fast model:

| Picture | Words found by the engine | Words found by Python | Time in the engine |
|---|---|---|---|
| Laptop, very dense text | 955 of 960 | 793 | 1.1 s |
| Laptop, dark | 380 of 380 | 379 | 0.5 s |
| Phone chat | 125 of 125 | 125 | 0.3 s |
| Long chat, 9,000 px high | 650 of 650 | **0** | 1.4 s |
| Small laptop screen, small text | 530 of 532 | 531 | 0.7 s |
| Two screens side by side, 3,840 px wide | 1,259 of 1,260 | **0** | 1.5 s |
| Photo of a page, turned by 7° and by 20° | 208 of 208 | 208 | 0.2 s |
| Sign with large letters | 6 of 6 | 6 | 0.1 s |

It finds more because it cuts very long pictures into parts, keeps very wide ones larger, and uses the limits that the makers of the models recommend. The careful model took 3 to 5 times as long and found every word on all ten.

The authors' own scores on hard real pictures are 73.5 for tiny, 81.3 for small and 83.2 for medium. So small should do better on photos of signs and papers, which is why it does the second pass.

- Compressing the reading model to int8 made it no faster.
- The whole Python pipeline used up to 785 MB of memory. The C# version must load one model at a time.
- The small v6 model could not read a line of Hindi. Hindi later needs its own model, PP-OCRv5 Devanagari, about 8 MB.

### Why not the text reader in Windows?

Microsoft documents it for apps with a package identity, which a normal installer does not give. It also depends on which languages the user has installed. Microsoft's newer reader needs a special AI chip.

---

## 4. Time for the first index

An estimate for 20,000 items: 5,000 screenshots and 15,000 photos, calculated from the speeds above.

| Stage | On the test machine | If a laptop is twice as slow |
|---|---|---|
| Timeline and names | Minutes | Minutes |
| Previews and picture search | 20–45 minutes | 40–90 minutes |
| Text in screenshots | 20–60 minutes | 40 minutes – 2 hours |
| Text in photos | About 10 minutes, more if many have text | About 20 minutes or more |

The first plan said 3 to 5 hours. The tiny text model made the difference.

---

## 5. The rest of the backend

| Test | Result |
|---|---|
| 100,000 comparisons, 768 numbers each | 10 ms at 4 bytes per number, 37 ms at 1 byte |
| Storing 1 byte per number instead of 4 | Top 10 of 97.8% against 97.9%: no real loss |
| Full-text search in 100,000 documents of 80 words | Under 1 ms for rare words, up to 70 ms for common ones |
| Size of that database, with both indexes | 413 MB |
| Timeline of 100,000 items | 24 ms |
| Hindi words in SQLite | The default splitter breaks "परीक्षा" into three pieces. The setting in `contracts/index.sql` keeps it whole. |
| Decoding a 12-megapixel JPEG | 92 ms in full, 24 ms at reduced size |
| Preview, 224 px on the short side | About 10 KB as WebP with quality 60, up to 15 KB for photos |
| Delete and restore steps, as a model in Python | 10,000 operations with 2,736 crashes: no file lost |
| The same with the finished engine, its process ended by force | Linux: 12,667 operations, 137 ends. The Windows program under Wine: 10,065 operations, 414 ends. No file lost, copied or overwritten. |
| Indexing 120 photos and 10 screenshots with the finished engine | 16 s in all, so about 0.1 s for each |
| The picture model on 120 photos, C# against Python | Similarity of 0.97 to 1, usually 0.99. Shrinking the photo in two steps makes the difference. With the same small picture it is above 0.999. |

---

## 6. Windows and Tauri

| Topic | Finding | Consequence |
|---|---|---|
| Tauri version | 2.13 is stable. A version 3 exists only as an early test. | Stay on 2.x |
| Installer | Tauri makes normal installers (NSIS, MSI), not MSIX | No package identity, so no Windows text reader, and no free signing by the Store |
| Engine left running | Tauri does not end helper programs by itself | Done in the shell: Windows ends the engine together with the app |
| Updating while the engine runs | The installer can fail to replace a running engine, and says nothing | The installer must stop the engine first (task R2) |
| HEIC photos from iPhones | Windows needs two add-ons: HEIF is free, HEVC usually costs about US$1. Many laptops come with both. | The app explains it and opens the Store. Shipping a decoder needs a patent licence. |

### Signing the installer

Microsoft's documentation lists these ways to avoid the "Windows protected your PC" warning:

| Way | Cost | Who |
|---|---|---|
| Microsoft's Artifact Signing | About US$10 a month | Companies in the USA, Canada, EU and UK. Individuals only in the USA and Canada. |
| Certificate (OV) from a certificate company | About US$150–300 a year | Worldwide |
| Certificate (EV) | US$400 or more a year | Worldwide. It no longer removes the warning at once. |
| Microsoft Store, as MSIX | Free | Needs a different kind of package than Tauri makes |

Even a signed app shows the warning until enough people have downloaded it.

---

## 7. Licences

| Part | Licence | Fine for a paid app? |
|---|---|---|
| SigLIP 2 weights | Apache 2.0 | Yes, with the licence text included |
| PP-OCRv6 | Apache 2.0 | Yes, with the licence text included |
| OpenCLIP DataComp, TinyCLIP | MIT | Yes |
| MobileCLIP2 weights | Apple's own | No, unless a lawyer agrees |
| React, Radix, Zustand, Tauri | MIT, some also Apache 2.0 | Yes |
| Lucide icons | ISC | Yes |

The licences of the models were read on their Hugging Face pages. This is not legal advice.

---

## 8. Not tested

- Anything on a real student laptop, or on any Windows PC
- Real screenshots and photos of real people
- Speed on a processor without VNNI
- OneDrive, iCloud and Google Drive files
- The parts of the engine that need real Windows. [STATUS.md](STATUS.md) has the list.

---

## Sources

- SigLIP 2: [model page](https://huggingface.co/google/siglip2-base-patch32-256), [version used here](https://huggingface.co/timm/ViT-B-32-SigLIP2-256)
- PP-OCRv6: [paper](https://arxiv.org/abs/2606.13108) (known only through extracts, because the site was blocked), [RapidOCR](https://github.com/RapidAI/RapidOCR)
- Windows: [text reader](https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr), [code signing](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options), [file attributes](https://learn.microsoft.com/en-us/windows/win32/fileio/file-attribute-constants), [HEIF](https://learn.microsoft.com/en-us/windows/win32/wic/heif-codec), [HEIC add-ons and their price](https://www.windowscentral.com/software-apps/windows-11/how-to-add-support-for-heic-and-hevc-files-on-windows-11)
- [Tauri helper programs](https://v2.tauri.app/develop/sidecar/), [Tauri installers](https://v2.tauri.app/distribute/windows-installer/)
- [MobileCLIP licence](https://github.com/apple/ml-mobileclip), [Adobe Project Indigo](https://research.adobe.com/articles/indigo/indigo.html)
