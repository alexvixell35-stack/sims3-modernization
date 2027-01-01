# 2307: a save file held by another program is not a missing one (`[MetaRetry]`)

2027-01-01, Steam 1.67. Switch `[MetaRetry] Enabled=1` in `ts3native.ini`. EA app and disc builds: no addresses yet, off there.

## 1. The fault [verified: disassembly, EA script, in game]
- Before a trip, `GameStates.GetLoadFileName` asks `GameUtils.IsValidSavegame` whether the vacation world is in the save already. On "no" it
  loads the world's original file, as on a first visit.
- `IsValidSavegame` (`0xEC0F70` to `0xAAEC10` to `0xAABEE0`) reads `Meta.data` through `0xAAB820`. The file is opened once, sharing reads only,
  with no second try. When another program holds it in a way that does not allow that, the answer is "no" too.
- The family then arrives in a new copy of China, Egypt, France or the university world. The trip home writes that copy over the visited one,
  and the next save keeps it: vacation home, its contents and the residents are gone. [inferred from the scripts, no trip was made]
- The main menu asks the same question for its list of saves, and marks such a save as incompatible.

## 2. The fix
Both calls of `0xAAB820` go through a wrapper. If the read fails and the file is there but cannot be opened the way the game opens it (sharing or
lock violation), it waits and reads again, for up to 5 seconds. A missing or damaged file gives EA's answer at once. After one full wait the
next 60 seconds bring no more waits, so a menu list of many held saves waits once.

## 3. Proof
Self-test `TestMetaRetry` with a real held file. In game at the main menu, `IsValidSavegame` for the university world of a save that has been there,
while a script holds that save's `Meta.data` without sharing:

| | switch off | switch on |
|---|---|---|
| file free | yes | yes |
| held for 1.5 s | **no**, at once | yes, after 1.5 s |
| held for 8 s | not run | no, after 5.0 s |
| file free again | yes | yes |

## 4. Open
- A file held for more than 5 seconds still gives a new vacation world.
- How often another program holds the file like this is not known. Virus scanners and cloud sync normally allow others to read.
