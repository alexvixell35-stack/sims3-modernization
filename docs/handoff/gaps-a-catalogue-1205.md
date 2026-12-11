# Handoff: gaps A, lot-load creator catalogue (2026-12-05)

Branch `gaps/a-catalogue-1205` (worktree `.claude/worktrees/gaps-a-1205`), from `gaps/clouded-1205`. Static only, no ts3fixes change.

Done: docs/370 §36 (hook -> rule table §36.0, native creators §36.1, script creators §36.2, hidden objects §36.3, open §36.4),
`docs/data/clouded-lot-load-creators.json` (`hooks` + `classes` with a `hook` column), docs/51 V-660-10..12, I-660-17..21
(I-660-13 verified), docs/index.md line.

Tooling note: REA's Ghidra client failed to start ("Ghidra client is already started"); use
`bash tools/ghidra/run-headless.sh DecompileTo.java <out> <depth> <0xaddr>...` from the main checkout (project in game-copy/ghidra).

Left (coordinator ask 2026-12-05, not done for context):
1. Per-pack pass by world type, each mapped to a hook H1..H8: Into the Future (Oasis Landing, hover tubes / monorail, plumbots,
   `CauseEffectService`, `FutureDescendantService`), University (dorms, greek houses, campus rabbit holes, university-world flag
   paths), Seasons festival lots, Supernatural (graveyard, ley line, fairy/gnome spawners), Pets (wild horse / animal spawners),
   Showtime venues/stages, Late Night (apartments, penthouses, subway), Island Paradise (resorts, mermaid caves, hidden islands,
   lighthouse), World Adventures tombs, Ambitions service / NPC lots, mailbox-like world-start re-creates.
2. Pull the `PostWorldInitializers` XML from the game package (I-660-20) to make H3 exact.
3. Read the page-in script init path (I-660-21) to confirm H4 is self-replaying.
4. Native: confirm I-660-17 (layer twin id == pre-create record id) by reading `0xB23080` record build (`0xB1DBC0`), and whether
   `0xB1EC90` destroys the layer helper of a dropped record (I-660-18); who appends to `lot +0x14` (I-660-19).
