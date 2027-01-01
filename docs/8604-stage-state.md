# 8604. Show stages between and after shows (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StageState.cs`, checks in `StageStateChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `stageabort` | on | 73120 / 73121 / 73122 | after a show that was cut off, lights, effects, props and jukeboxes end as after a normal one |
| `djshowmusic` | on | 73123 / 73124 / 73125 | after a DJ's mini show the jukeboxes play again |
| `stagelightrandom` | on | 73126 / 73127 / 73128 | stage lights keep Random, Disco and Automatic through a show |
| `stagelayoutedit` | on | 73129 / 73130 / 73131 | props and chairs changed in Build/Buy stay after the next show |
| `stageindoorroute` | on | 73132 / 73133 / 73134 | Sims find a way off an indoor stage when the first route fails |
| `stagepropsback` | on | 73135 / 73136 / 73137 | a stage gets its own props and chairs back after the show, also where no venue closes |
| `houselights` | on | 73138 / 73139 / 73140 | lamps the player had switched keep their state after a show |

73141-73149 are spare.

## stageabort

- Cause: a stage that is reset in the middle of a show tells its objects "error reset". Only the audience, the waiting host and the crowd dummies know that event; lights, smoke, rigs, stage kits and props do not.
- When: The performer is reset, or a script error ends the show: light towers, smoke and the rig stay on with their repeating alarms, the magic box, ring or ball cannot be picked up until another show has ended, props that were disabled at the start stay so, and the jukeboxes stay off. `showstagerelease` gives the stage back in this case, but sends the same event.
- Fix: after EA's "error reset" the objects of the stage also get "show end", disabled props are enabled, and the jukeboxes get EA's step for the end of a show. It hangs on the event itself, so it helps both for EA's own reset of a stage and for `showstagerelease`, in either merge order.

## djshowmusic

- Cause: the setup of the stage switches the jukeboxes off for every kind of show; only the shows of performers switch them on again.
- When: A DJ plays a mini show in a club with a jukebox: after it the club stays silent.
- Fix: at the end of a DJ's show the jukeboxes get the same step as after a performer's show.

## stagelightrandom

- Cause: every event of a show makes a stage light save its settings, and saving switches Random, Disco and Automatic off. They are put back only after a one-time effect, and by then a later event has usually saved the changed values over the good ones.
- When: New stage lights are set to Random. At the start of the first show they take one fixed colour, keep it, and are no longer automatic afterwards.
- Fix: the settings are saved only when a one-time effect starts, and once for each. Lights that lost Random in an old save have to be set again by hand; what they were before is not stored anywhere.

## stagelayoutedit

- Cause: the props of a stage and the chairs of a show floor are taken down once, at the first show, and that picture is used for ever.
- When: Buy new chairs for the show floor of a venue that has had a show: at the next gig they are moved out of the world and forgotten, and the old ones come back. An old one that was sold leaves an empty reference that EA uses all the same.
- Fix: leaving Build/Buy renews the picture of stage and floor, if no show is running, being prepared or due within the hour. What a show has put away stays remembered. As EA does for the stage, the chairs a show has put away are shown again while the lot is edited. Entries whose object is gone are dropped before EA uses them. What the player placed always wins; a chair of the household that loses its place this way goes to the family inventory.

## stageindoorroute

- Cause: the second try to leave a stage may use only the rooms in a list, and the list is filled with the room of the lot, which is the outdoors, instead of the rooms of the show floors.
- When: A performer or a Sim on an indoor stage cannot reach the chosen spot on a show floor: the second try can never succeed indoors, and the Sim stays on the stage.
- Fix: when EA's method has failed and a show floor lies in a room, the same second try is made with the rooms of the show floors. No Sim is moved without walking.

## stagepropsback

- Cause: the props of the stage and the chairs of the show floor are put away for a show and come back only when the venue closes.
- When: Parks, festival grounds and home stages never close: after their first show the stage stays bare, and after a singer's show the chairs are gone too.
- Fix: an hour after a show (the time EA leaves between preparing a venue and its show) the stage and its floors get EA's own closing step, if no show is running or due. The same check runs an hour after a load, for stages that are bare in old saves.

## houselights

- Cause: a show switches off every lamp of the lot and at the end switches all of them on and to automatic, whatever they were before.
- When: Hold a show on the stage at home: afterwards all lamps are lit, also those the player had switched off.
- Fix: lamps under the player's control are noted at the start of the show and set back at its end. Automatic lamps are not handled here: after a show the game leaves them switched on and marked as set by hand, so they no longer switch themselves (corrected 1 Jan 2027; `showlamps`, docs/12711, #2425, puts that right). The note is not saved: a show that goes on after a load ends with EA's lights.

## Overlap

- `showstagerelease` gives a held stage back and sends the "error reset" that `stageabort` answers. `showstagefxend` ends a one-time effect that is running at the end of a show; both swap `FXObject.ProcessEvent` and stack.
- `stagelightstuck` and `stagefootprintfail` (open) touch other methods of the same classes.
- docs/data/mod-method-diff.csv: simler90's core mod changes three other methods of `ShowStage`, none of them swapped here.

## Looked at and left alone

- Chairs and props that earlier shows left outside the world without any reference stay in old saves. Telling them from objects that mods keep there is not safe.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

A repro that needs a show stage and finds none gets it from its agent step: made by its key
(the buy catalogue does not list it), on the home lot; undo removes it.

`stageindoorroute` has none (exempt in fix-repro-check): it needs an indoor stage whose show floors the first route does not reach; the would and fixed counters show in normal play each time an indoor stage meets this case.
