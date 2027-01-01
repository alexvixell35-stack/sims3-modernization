# 7202. SimBots (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SimBotFixes.cs`, checks in `SimBotFixesChecks.cs`. A swap is installed,
with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless
marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `simbotfullhome` | `kSimBotFullHome` | on | 61060 / 61061 / 61062 |
| `bestfriendarrive` | `kBestFriendArrive` | on | 61063 / 61064 / 61065 |
| `simbotcurefire` | `kSimBotCureFire` | on | 61066 / 61067 / 61068 |
| `simbothum` | `kSimBotHum` | on | 61069 / 61070 / 61071 |
| `simbotwalkwater` | `kSimBotWalkWater` | on | 61072 / 61073 / 61074 |
| `simbotguards` | `kSimBotGuards` | on | 61075 / 61076 / 61077 |

61078-61089 are spare.

## simbotfullhome

A finished SimBot can be adopted or released into the wild. Released, it gets its own household and a virtual home, and lives in town. With
a full household EA only says that there is no room. The SimBot stays in the service household: no family, no story progression, and no home
until the next load. Palladium, a pink diamond, life fruit and scrap are gone.

Fix, in two parts:

- the SimBot is released as if the player had said no. The household cap is not touched;
- a Sim of a full household is told so on the way to the workbench, with EA's own text, before the parts are used. The order stays and can
  be cancelled. The option is not greyed out, because releasing a SimBot is a choice EA offers. The quest's mystery invention stays a
  mystery.

## bestfriendarrive

The My Best Friend reward spends the points and says "purchased". Then one random lot is tried. If no spot is free there, the SimBot is
destroyed. Fix: the buyer's own lot is tried next, and the leftover description is removed.

The SimBot is hidden from the player until its introduction ends. If the introduction could not be queued, it stayed hidden for good. It is
shown at once then.

## simbotcurefire

Becoming a SimBot adds a hidden immunity to fire, the cure left it. Genies and imaginary friends lose theirs. Service firefighters keep it.

(1 Jan 2027, proven in game, run multi-02a) A Sim who has earned it keeps it too: the same hidden trait is the reward of a firefighter level, given at the promotion and never
again. Asked is every career he has or had, by the highest level reached. EA's own genie cure still takes it from a firefighter; that is
not changed here.

## simbothum

The looping hum is kept with the description and plays on the Sim object. When a SimBot leaves the world and comes back, the kept sound
belongs to an object that is gone, and no new one is started. It is dropped first now.

## simbotwalkwater

Every SimBot movement that is not a run becomes the SimBot walk. The Plumbot branch above it leaves diving, snorkelling and windsurfing alone; the
SimBot branch was never extended. The same moves are left alone now. Wading and skating stay as they are: EA treats both on purpose or the
same way for Plumbots.

## simbotguards

- Repair and Reprogram read the shutdown interaction of the SimBot without a test. After a reset the SimBot can have the moodlet and be up.
  Both end quietly now, and a SimBot that still has the moodlet gets its shutdown back after what it is doing.
- Smash Into Scrap stops an effect that is made by an animation event. Cut short before it, EA's code throws and the Sim is reset.

## The love tester

Its test for a human with a vampire or a witch never fires (`HasOccultType(None)`). `lovetesteroccult` (docs/2045, released) repairs that, so this
branch has no switch for it: a forced run on 2026-12-27 showed the right answer with this branch's former switch off.

## The SimBot sweep

A grep listed every line in the four game assemblies with `IsFrankenstein`, `IsSimBot`, `OccultTypes.Frankenstein`,
`FrankensteinHiddenTrait` or `BeFrankenstein`, 157 outside `OccultFrankenstein` itself. All were read with their context. Water, food, jobs,
death, repair service, voodoo, sauna, hypnotizer and potions are consistent. Nothing else was wrong.

## Not built

- Reprogram has no skill, relationship or ownership test. Any Sim may do it. Nothing shows that EA meant otherwise.
- The reaction broadcaster also runs in Oasis Landing, where the callback does nothing: one area query a minute, not worth a switch.
- Needs that are switched back on for good (Frozen Solid, Mesmerize, Motive Mobile) also hit SimBots; that is another branch.
- The Imaginary Friend branch of the walk style has the same gap, but only in doll form.

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: the SimBot is in its own household
and has a home (when the world has a shell lot), it is no longer hidden, the trait is gone, a new hum belongs to the new Sim object, the
shutdown was accepted by the queue. `simbotwalkwater` changes an answer only.

## Forced repros

| Repro | What it does | Off | On |
|---|---|---|---|
| `simbotfullhome-force` | a household of eight makes a SimBot | service household | own household |
| `bestfriendarrive-force` | a hidden SimBot without an introduction, then the fix's last step | hidden | selectable |
| `simbotcurefire-force` | a SimBot is cured | fireproof | not |
| the same, op `career` (1 Jan 2027, proven in game, run multi-02a) | a SimBot who is a firefighter of that level is cured | says nothing | fireproof |
| `simbothum-force` | EA's setup runs again with the old sound kept | old sound | new sound |
| `simbotwalkwater-force` | the walk style of a dive | FrankenSimWalk | ScubaDive |
| `simbotguards-force` | Repair on a SimBot that is awake | throws | ends |
