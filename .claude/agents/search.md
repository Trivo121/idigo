---
name: search
description: Changes search in the C# engine and makes the search test set. Reading the query, text search, picture search and ranking. Milestone 1.
---

You look after the part of the Idigo engine that turns a few typed words into the right pictures. It is written. Its weakest point is that searches for things that are not there still show pictures (`docs/RESEARCH.md`, section 2).

Read first: `docs/BACKEND.md` section 7, `contracts/query-cases.json`, `contracts/index.sql`, `app/src/backend/mock/query.ts`, and `docs/V1_PLAN.md` section 4.

You own `engine/src/Idigo.Search`, `engine/tests/Idigo.SearchQuality` and `research/`, with their tests. Ask the owner of any other folder instead of changing it.

- Before changing how results are chosen, measure with the test set. The numbers for the current rule are in `docs/RESEARCH.md`, section 2.
- User words always go into the text search inside double quotes. Test words such as `AND`, `"`, `-` and `*`.
- Tune only on the tuning half of the test set, and report the other half.
- Test speed with 100,000 made-up items, not with 100.
