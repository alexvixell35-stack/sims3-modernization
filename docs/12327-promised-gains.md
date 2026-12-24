# 12327 Orders whose shipped gains never arrive (ts3fixes, 13 switches)

Status: built 2026-12-23 from EA's code and the shipped tuning, not yet run in game. No tuning value changes. One limit of our own: the blog points come once a game day (see Blog).
Code: `mods/ts3fixes/src/PromisedGains.cs`. Counters are would / fixed / errors, three slots a switch.

## Cause

EA applies the outputs in an order's tuning only between the order's own `BeginCommodityUpdates` and `EndCommodityUpdates`; outputs of
the kind "at once" also need the end call to say that the order succeeded. These orders call neither. EA's own check for this
(`ValidateCommodityUpdates`) has an empty loop body in the shipped build, so nothing reports it.

## Switches

| Switch | Counters | Default | Order | What EA's tuning gives | In total |
|---|---|---|---|---|---|
| `selfiegains` | 117086-117088 | ON | phone, take a selfie alone | fun 10 an hour, 50 Socialite influence at the end | 50 points; fun below 2 for a few minutes |
| `cheergains` | 117089-117091 | ON | practise school cheer | fun 50 an hour, 38 Socialite influence at the end | 38 points; about 0.8 fun a minute |
| `streettipgain` | 117092-117094 | ON | tip a street artist | 40 Rebel influence | 40 points for each paid tip |
| `candyfeeds` | 117095-117097 | ON | eat candy | hunger 5 | 5 |
| `whackwatchfun` | 117098-117100 | ON | watch Whack-a-Supernatural | fun 10 an hour | 10 for each hour, the walk there included |
| `skeletonwatchfun` | 117101-117103 | ON | watch somebody at the anatomy skeleton | fun 10, social 5 an hour | the same for each hour, the walk there included |
| `advisorgains` | 117104-117106 | ON | talk to the academic advisor (10 min) | social 50, fun 10 an hour | social 8.3, fun 1.7 |
| `gigglesfun` | 117107-117109 | ON | donate giggles (10 min) | fun 100 an hour | fun 16.7 |
| `blogphotoskill` | 117110-117112 | ON | add a photo to the blog | 420 Social Networking points | 420 for the first new photo of a game day |
| `bioboostcost` | 117113-117115 | OFF | alien bio boost and bio drain | brain power -25 | -25 each time; from -75 down EA greys the power out |
| `plasmacost` | 117116-117118 | OFF | donate plasma (20 min) | energy -25 an hour | -8.3 |
| `salivacost` | 117119-117121 | OFF | donate saliva (5 min) | hunger -20 an hour | -1.7 |
| `furnituredirt` | 117122-117124 | OFF | find makeshift furniture (10 min) | hygiene -20 an hour | -3.3 |

The four switches that are OFF only cost the player something. Motives run from -100 to 100; an hourly number
takes the PLACE of the motive's normal decay while the order runs (EA's `Motive.UpdateMotiveWithDecay`: decay only when nothing else changes the
motive), it is not added to it. So five minutes of donating saliva take 1.7 hunger where an idle Sim loses about 0.9 (measured: about 11 an hour).
117125-117130 are spare.

## How

One helper (`PrgBegin`, `PrgEnd`) calls EA's two methods around EA's unchanged code.

- The walk gives nothing for rabbit holes (swapped at `InRabbitHole`) and the cheer (at its loop step).
- The two watch orders are swapped at their own `Run`, which holds the walk too: **the walk to the object counts**. A walk that fails or
  is called off ends the updates as not successful; what ran until then stays.
- Broken off: what runs by the hour counts for the time done, the gain "at the end" is not given (`ExitReason.Canceled`).
- Reset: EA's `InteractionInstance.Cleanup` ends what still runs, without the end gain.
- Twice: EA's begin does nothing for an output that already runs, and its end does nothing for one that has ended. An order whose
  updates run already (another mod, another hook) is left alone.
- Skill missing: hourly skill gains do nothing without the skill; influence skills are added by EA's own begin (not for a Plumbot
  without the needed chip). No service or robot rule of ours.
- Tip: EA calls the painter's `StreetArtSkill.MoneyEarned` only when the money is really paid, in the task of the giver. A giver without
  money, or a painter who has left, gives no points. `GraffitiSurface.Tip.Run` is not swapped.
- Blog: EA greys out a photo that is on the blog already. Points are given only when EA's own photo list has neither this object nor
  this picture before the order, and has it after.
- **Once a game day is our own limit, not EA's.** Only the first new photo a Sim posts on a calendar day gives the 420 points; posting
  itself stays as it is. The day is kept in memory, per Sim, and forgotten at every load: nothing goes into the save, and a load allows
  at most one more. A post that is called off doesn't use up the day. With the switch off the "would" counter counts every new photo.

### Why a limit (shipped tuning)

| Order | Social Networking points | How often |
|---|---|---|
| Browse the Web | 600 an hour | without limit |
| Stream Video | 400 an hour | without limit |
| Ask Followers for Help with School / for More Donations | 420 at once | again after 480 Sim minutes |
| write a blog post | 250 (`kSkillGainForPostingBlogs`) | without a wait; each post can bring the "blogged out" moodlet |
| a text message | 100 at once | without limit |
| **add a photo to the blog** | **420 at once** | EA sets no wait |

Level 1 needs 600 points. The skill's row has no other values; if the table's first row fills them, as we read it, level 2 needs 1350
more, level 3 2400, level 5 5700 and level 10 27000. One selfie and one post beat Browse the Web when both together take less than 42 Sim
minutes. Each is a few animations, so endless photos would be the fastest way by far; the real time is not measured yet, the forced repro
prints it. EA lets its other 420-point orders be used once in 8 hours, so a photo a day is on the strict side.

## Known limits

- Watching: fun (and social at the skeleton) also runs while the Sim walks there. At 10 fun an hour a walk of 6 Sim minutes is 1 point of
  fun and half a point of social. A narrow start after the walk would need a hook on `Sim.RouteToObjectRadius`, which about 153 places call.
- A selfie, a tip or a photo post that is called off in its last animation is done, but gives no end gain.
- A Sim who tips, also a townie on his own, gets the Rebel influence skill if he didn't have it: EA's begin adds it.
- The influence of the selfie also comes for a failed (blinded) photo, as in EA's selfie with another Sim.

## Saves

Our frame stands on the Sim's stack only while one of these orders runs (for the watch orders also on the walk to the object). A save made
then holds it; `SavedStacks.cs` points it back at EA's code at the load. That needs the save test `cheergains-saveload` in the game before a merge.

## Repros

`<switch>-force` for all 13 (agent command `promisedgains_force`), one queue `force-promisedgains-1223`; the save test alone in
`promisedgains-saveload-1223`. Motives start at 0 and are compared with the same Sim's idle rate over 10 Sim minutes (our number).
Controls: selfie and cheer called off after a minute, a giver without money, a second photo on the same day and one the next day, and ten
minutes after the order for every motive (nothing may go on). The five orders of university buildings run only EA's `InRabbitHole`, without the walk,
from an order in the Sim's own queue: EA applies hourly gains only from the Sim's current order (`Motive.UpdateMotiveWithDecay`), so a call from outside the
queue shows no gain. Objects come from the catalog or by their shipped key. When an object can't be made the verdict is VOID: no result.

Saliva, furniture and the two watchers are SIMULATED: while the real order is the Sim's current one, EA's own `Motive.Update` is asked for a
quarter of an hour (our number); the result has to be EA's own number with the switch on and the idle Sim's number with it off. An earlier version
took the idle decay off the result and asked for more than half of EA's number: saliva then showed -8.8 of -20 (load r35-big01), although the Sim
lost the full 20, because EA's number replaces the decay (about -11). The test was wrong, not the fix. The two watchers: EA's `Run` is called
directly beside the object, inside a stand-in order; the queue is not asked (it refused the skeleton order once, reason not known). The bio boost counts only
when EA's order came to its end (its buff is on the alien); one that is broken off costs nothing with the fix either.

## Looked at and dropped

- Brain Enhancing Machine, Study Brain: ends with "failed", but the shipped row of the Nerd influence (300) says
  `updateEvenOnFailure="True"`, so EA gives it anyway. No fault. Nor does the row name Handiness: that skill gets nothing by design.
- College of Arts, Attend Critiquing: later. It needs `PrgBegin`/`PrgEnd` at `CollegeOfArts+AttendCritiquing.InRabbitHole`, and first the
  skill meter fix (#1537), because up to eight skills run at once, and a look at #1805, which touches the same college. Its tuning
  gives by the hour: painting 400, guitar, drums, piano and bass 420, writing 300, street art and photography 200, academic
  performance 2.5; the class lasts 10 minutes, so a sixth of that. Painting and street art also get scripted points: both would count.

## Overlap

- `whackwatchnull` (docs/993) swaps `WhackASupernatural.Watch.Run` too. It goes in first and ours calls it, so both work; when it ends
  the order for a player who has left, the order counts as successful, as in EA's own loop end.
- #1907 also swaps `StreetArtSkill.MoneyEarned`; both call the body below them, any order works.
- simler90's core changes none of these methods (`docs/data/mod-method-diff.csv`); it changes `PhoneSmart.MakeSelfPhotoOneShot`, which is not swapped here.
