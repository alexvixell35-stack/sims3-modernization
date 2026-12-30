# proof-lines-far-1231: log lines for the 6 far-Sim switches

Base `3319d80fcf`. Logging only. Code read, compile and selftests; nothing run in game. Zero means no line.

| switch | line pattern | where (mods/ts3fixes/src) | what makes it appear | new | acts as shipped |
|---|---|---|---|---|---|
| kCloudedDesimStub | `clouded-desim: fade sim=` | UnloadDesim.cs UdFade (UdLog, first 200 `UdLog` lines of a session, shared) | a non-household Sim is faded off so its lot can unload | no | yes |
| kCloudedDesimReturn | `desimreturn: made sim=` | DesimReturn.cs (first 400 `desimreturn` lines) | an NPC the stub removed is made again | no | yes |
| kCloudedDesimTied | `farrebuild: tied lot=0x.* why=` | FarSimRebuild.cs UdTieCount (once per lot and reason) | a tied NPC keeps a lot loaded | no | yes |
| kCloudedSaveLoadNpc | `cloudedsaveload: mark source=save .*npc-homes=[1-9]` | CloudedSaveLoad.cs mark summary | a save marks at least one NPC home | no | yes, when the far gate is open (`far state ... gate=`) |
| kUnloadDesimFarSave | `farsimt4: [1-9]\d* clouding take\(s\) kept held .*\(unloaddesimfarsave\)` | FarSimT4.cs Ft4Flush (20 lines, shared with the flush errors) | a save or travel flush with clouding takes held | yes (was ds trace only) | yes, once a clouding take is held |
| kFarSimNraas | `farsimnraas: .*leaves the park first \(farsimnraas n=\d+\)` | FarSimNraas.cs FsnTouch (first 20 wakes) | a story entry point (age up, or NRaas StoryProgression) touches a parked Sim | yes (was ds trace only) | yes with `farfirst`; needs a parked Sim |

All six can act in the shipped configuration (tunables true, `kFarFirst` true); each needs its in-game event.

## kCloudedCensus (ships ON, logs only)

Cost: one pass at world load finished, `CldFacts` on every lot plus one `DiagLine` per lot and a summary (about 100 to 200 lines). Time not measured; the line carries no ms. No proof line added here needs it. Harness: only `tools/harness/queues/clouded-census-1204.json` and `-rerun1-1204.json` require its lines; grep shows no switch setting for it in the rerun queue, so it relies on the default. `tools/harness/sets/proven-fixes.txt` records that Rodney's 12-10 "all clouding switches ON" list included it.

Recommendation: keep it ON. No fault found; the only gap is that its cost is not measured. Proposed fix (not done): put `ms=` on the `cloudedcensus summary:` line, read it from the next game run, and if it is large, keep the summary and write the per-lot lines only for a harness run. Open for Rodney: the 12-13 rule keeps measurement switches OFF, while the 12-10 list turned this one ON.
