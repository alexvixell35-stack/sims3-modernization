# 2470: destroyed sinks, graves and mood lamps leave their reaction broadcasters on the lot (bcastdispose)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switch `bcastdispose`, tuning `kBcastDispose`. All households: it acts on objects, not on Sims. Counters 13080-13081, in the block 13080-13109 reserved by hand (`kCounterSlots` 13110). Sibling of `dishbcastend` (docs/2450), found by the same sibling scan.

## 1. Scan

The sibling scan lists every class with a `ReactionBroadcaster` field that its `Dispose` / `OnDestroy` / `Cleanup` (and the helpers they call) never touch: 76 classes. Most are false leads: the broadcaster lives for one interaction and that interaction ends it (TV, stereo, instruments, hot tub, karaoke), or another method ends it on every path that turns the object off (fireplace and bonfire `StopFire`, dishwasher, gnome, `CleanableComponent`), or it sits on a buff, situation or role that ends it. Three classes keep a broadcaster that outlives any interaction and is never ended when the object goes away.

## 2. EA code [verified, decompiled]

- `Sink.mDisgustedEffectBroadcast`: the sponge bath starts it (`StartDisgustEffect`) and only `StopDisgustEffect`, at the end of the same `Run`, ends it; there is no `finally`. A bath cut short by a reset or an exception leaves it, and `Sink.Dispose` does not end it.
- `Urnstone.mHeartBrokenBroadcaster`: `CreateGrave` starts it; nothing ever disposes it.
- `MoodLamp.mMoodLampBroadcaster` and `mMoodLampZombieBroadcaster`: `TurnOn` starts both; `TurnOff` and a reset end them (`CleanupBroadcasters`). `MoodLamp` has no `Dispose`, so a lit lamp that is sold or deleted keeps both.
- `ReactionBroadcaster.Dispose` takes itself off its lot. Without it, `Lot.UpdateReactions` drops a broadcaster whose object is destroyed only on a full-lot update; a partial update walks only broadcasters with Sims in range. The broadcaster then holds the destroyed object on the lot's reaction list. Sims do not react to it (the update checks the object before it simulates), so the effect is a leak.

EA's evident intent: a destroyed object ends its broadcasters, as `PreparedFood.Dispose` does.

## 3. Fix

One hook at the top of `GameObject.Dispose`, installed only when the switch is on at load (it is the base of every object). For a sink, grave or mood lamp that still has one of these broadcasters, it ends them while the object still has its lot: EA's own `StopDisgustEffect` (sink) and `CleanupBroadcasters` (mood lamp), and a plain `Dispose` for the grave, which has no such method. The fields are then cleared. Nothing else in `Dispose` changes. A second `Dispose` of a broadcaster is a no-op.

Counters:

- 13080 objects whose broadcasters were ended at Dispose;
- 13081 errors.

Check: `BcastDisposeCheck run|result` gives the decision rows, the live objects with one of these broadcasters, and the lot reactions whose sink, grave or lamp has been destroyed. It is exempt from a forced repro in `fix-repro-check`.

## 4. Where results differ from EA

None that a player sees.

## 5. Overlap

`o2-sink-start-disgust-disposes-old-broadcaster` (ilpatch, converted) ends an old sink broadcaster when a new bath starts; it does not cover a sink that is destroyed. No NRaas, zoezoe or other third-party code was used.

**Default ON (2026-12-21).** `bcastdispose` now default to ON (`kBcastDispose` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
