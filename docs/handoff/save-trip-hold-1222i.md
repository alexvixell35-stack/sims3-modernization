# Handoff 9: save-trip-hold-1222 (context cap)

## Done (saveaudit run.ts: 122 PASS, 0 FAIL)
- Item 3: `buStubs` IsPlayerDesc now answers true for a null household; new case with a disposed record.
- Item 4 confirmed: `BuReattach` / `BuLastTry` called `Fixup()` on a disposed record (it sets the record valid again)
  and could count it repaired (9636). Now `BuDisposed` (no household, invalid, no genealogy) skips Fixup in both,
  keeps the urn, logs `bornurn: trip home record disposed, not repaired, urn kept` and counts 9637.
- Test-only ops `CloudedBornCheck("urnbreak"|"urnmend")`: one parked urn is not restored (never the active household's).
- ts3fixes NOT rebuilt or registered. Queue NOT touched. Code changed since e75e8e3027: CloudedBorn.cs (op),
  CloudedBornUrn.cs; needs a delta review.

## Done after this handoff (2026-12-23)
- ts3fixes `save-trip-hold-1222c` built, registered, queue repinned. Household urn case (a) and trip/hold logRequire added. Docs item 5 done.
- Test ops (urnbreak, urnmend, hhurn*) have no in-game caller: only `reflect_call` reaches them.

## Left
- Queue cases not staged: ownerless urn (e), fare refund on cancel (c), visa days (d), save copy read-back (b).
- Dry-run exit 2: `V superseded` cfold1222d-steam167 ini/agent (integration has cfold1222e); not repinned.
- Nothing run in game. Delta review of the code since e75e8e3027.
