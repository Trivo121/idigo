# Use cases

Most people remember a picture by what was in it, not by its file name or date. Idigo searches the way people remember.

The pictures on this page come from the demo, so everything in them is made up. For a list of everything the app can do, see [FEATURES.md](FEATURES.md).

| # | Use case |
|---|---|
| 1 | [Find a screenshot by the words in it](#1-find-a-screenshot-by-the-words-in-it) |
| 2 | [Find a photo by what it shows](#2-find-a-photo-by-what-it-shows) |
| 3 | [Narrow a search by time or kind](#3-narrow-a-search-by-time-or-kind) |
| 4 | [Use the text inside a picture](#4-use-the-text-inside-a-picture) |
| 5 | [Search while working in another app](#5-search-while-working-in-another-app) |
| 6 | [Bring order into years of pictures](#6-bring-order-into-years-of-pictures) |
| 7 | [Clean up without losing a photo](#7-clean-up-without-losing-a-photo) |

---

## 1. Find a screenshot by the words in it

**Situation.** Someone sent you the wifi password in a chat, and you took a screenshot. That was weeks ago, and the file is called `Screenshot 2026-12-20 101500.png`.

**What you do.** Type `wifi password`.

**What you get.** Every picture with both words in it. The line that matched is shown under each one, with the words marked, so you can often read the answer without opening anything.

![Results for "wifi password", each with the matching line and the words marked](images/search-text.png)

Also good for: error messages, order numbers, timetables, lecture slides, receipts.

---

## 2. Find a photo by what it shows

**Situation.** You want a photo of your dog. Nobody ever typed "dog" anywhere near it.

**What you do.** Describe it: `dog`, or `dog on a beach`.

**What you get.** Pictures that show it, labelled **Picture match**. Videos are not searched this way in the real app. The demo below includes a few.

![Results for "dog", labelled "Picture match"](images/search-description.png)

This needs a search model of about 253 MB, which is downloaded once and then works offline. Everything else works without it.

> **Not ready yet:** the model is not hosted for download so far. [WINDOWS_SETUP.md](WINDOWS_SETUP.md), part 4, shows how to make it yourself. Description search also shows weak matches for things that are in none of your pictures.

---

## 3. Narrow a search by time or kind

**Situation.** You need a receipt for a pizza order. It was some time in March.

**What you do.** Type it as you would say it: `pizza receipt march`.

**What you get.** Idigo understands that "march" is a date and turns it into a filter, shown as a chip above the results. If you meant the word itself, remove the chip, and it is searched as a word.

![Results for "pizza receipt march", with the chip "March, any year"](images/search-filters.png)

| Type | Understood as |
|---|---|
| `march`, `march 2025`, `2025` | That month or year |
| `today`, `yesterday`, `last week`, `last month`, `this year`, `last year` | That time |
| `photos`, `screenshots`, `videos`, `favourites` | Only those |
| `"exam timetable"` | Exactly these words, next to each other |

---

## 4. Use the text inside a picture

**Situation.** You have a screenshot of a boarding pass and need the check-in page and the phone number.

**What you do.** Open the picture and press **I** for details.

**What you get.** All the text in the picture, ready to copy. Web and mail addresses open with a click, and phone numbers are copied. The words you searched for are marked on the picture itself.

![A boarding pass with the searched words marked, and its text, links and phone number beside it](images/viewer-links.png)

Press **T** to select text directly on the picture, or **Ctrl+Shift+T** to copy all of it.

---

## 5. Search while working in another app

**Situation.** You are writing a report or a chat message and need a picture in it.

**What you do.** Press **Ctrl+Shift+Space** in any app. Type, and choose with the arrow keys.

**What you get.** A small search window over your work. **Ctrl+C** copies the picture and closes the window, so you can paste it straight away. You can also drag a result into the other app.

<img src="images/quick-search.png" width="680" alt="The quick search window with results for wifi password">

---

## 6. Bring order into years of pictures

**Situation.** Thousands of pictures are spread over Pictures, Downloads and a phone backup on another drive.

**What you do.** Add these folders. Scroll the timeline, mark favourites, and collect pictures in albums.

**What you get.** One library for all folders, while every file stays where it is. An album is only a list, so a picture can be in several albums and takes up no extra space.

![The albums page with three albums](images/albums.png)

**Recently added** shows what arrived in the last 30 days. An old photo that you copied today is at the top there.

---

## 7. Clean up without losing a photo

**Situation.** You want to get rid of old screenshots, but not of something important by accident.

**What you do.** Select pictures and press **Delete**.

**What you get.** An **Undo** button right away. After that, the files wait for 30 days in Recently Deleted, from where you can put them back into their original folder.

![Recently Deleted, with the days left under each picture](images/recently-deleted.png)

After 30 days, a file goes to the Windows Recycle Bin. Some drives, such as most USB sticks, have none. There, nothing is deleted until you decide.
