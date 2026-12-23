# 12327 Orders whose shipped gains never arrive (ts3fixes, 13 switches)

Status: built 2026-12-23 from EA's code and the shipped tuning, not yet run in game. No tuning value changes and no number of ours.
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
| `whackwatchfun` | 117098-117100 | ON | watch Whack-a-Supernatural | fun 10 an hour | 10 for each hour watched |
| `skeletonwatchfun` | 117101-117103 | ON | watch somebody at the anatomy skeleton | fun 10, social 5 an hour | the same for each hour watched |
| `advisorgains` | 117104-117106 | ON | talk to the academic advisor (10 min) | social 50, fun 10 an hour | social 8.3, fun 1.7 |
| `gigglesfun` | 117107-117109 | ON | donate giggles (10 min) | fun 100 an hour | fun 16.7 |
| `blogphotoskill` | 117110-117112 | ON | add a photo to the blog | 420 Social Networking points | 420 for each new photo |
| `bioboostcost` | 117113-117115 | OFF | alien bio boost and bio drain | brain power -25 | -25 each time; from -75 down EA greys the power out |
| `plasmacost` | 117116-117118 | OFF | donate plasma (20 min) | energy -25 an hour | -8.3 |
| `salivacost` | 117119-117121 | OFF | donate saliva (5 min) | hunger -20 an hour | -1.7 |
| `furnituredirt` | 117122-117124 | OFF | find makeshift furniture (10 min) | hygiene -20 an hour | -3.3 |

The four switches that are OFF only cost the player something. Motives run from -100 to 100; the Sim's normal decay goes on beside
all of them. 117125-117130 are spare.

## How

One helper (`PrgBegin`, `PrgEnd`) calls EA's two methods around EA's unchanged code.

- The walk gives nothing: rabbit holes are swapped at `InRabbitHole`, the cheer at its loop step, the two watch orders begin when
  `Sim.RouteToObjectRadius` has brought the Sim to that object.
- Broken off: what runs by the hour counts for the time done, the gain "at the end" is not given (`ExitReason.Canceled`).
- Reset: EA's `InteractionInstance.Cleanup` ends what still runs, without the end gain.
- Twice: EA's begin does nothing for an output that already runs, and its end does nothing for one that has ended. An order whose
  updates run already (another mod, another hook) is left alone.
- Skill missing: hourly skill gains do nothing without the skill; influence skills are added by EA's own begin (not for a Plumbot
  without the needed chip). No service or robot rule of ours.
- Tip: EA calls the painter's `StreetArtSkill.MoneyEarned` only when the money is really paid, in the task of the giver. A giver without
  money, or a painter who has left, gives no points. `GraffitiSurface.Tip.Run` is not swapped.
- Blog: EA greys out a photo that is on the blog already. Points are given only when EA's own photo list has neither this object nor
  this picture before the order, and has it after. The list is emptied when the Sim sells the blog: then the same photo counts again,
  once a sale. New selfies can be made and posted without a limit, by EA's design.

## Known limits

- A selfie, a tip or a photo post that is called off in its last animation is done, but gives no end gain.
- The influence of the selfie also comes for a failed (blinded) photo, as in EA's selfie with another Sim.

## Looked at and dropped

- Brain Enhancing Machine, Study Brain: ends with "failed", but the shipped row of the Nerd influence (300) says
  `updateEvenOnFailure="True"`, so EA gives it anyway. No fault. Nor does the row name Handiness: that skill gets nothing by design.
- College of Arts, Attend Critiquing: later. It needs `PrgBegin`/`PrgEnd` at `CollegeOfArts+AttendCritiquing.InRabbitHole`, and first the
  skill meter fix (#1537), because up to eight skills run at once, and a look at #1805, which touches the same college. Its tuning
  gives by the hour: painting 400, guitar, drums, piano and bass 420, writing 300, street art and photography 200, academic
  performance 2.5; the class lasts 10 minutes, so a sixth of that. Painting and street art also get scripted points: both would count.

## Overlap

- `whackwatchnull` (docs/993) swaps `WhackASupernatural.Watch.Run`; this one does not.
- #1907 also swaps `StreetArtSkill.MoneyEarned`; both call the body below them, any order works.
- simler90's core changes none of these methods (`docs/data/mod-method-diff.csv`); it changes `PhoneSmart.MakeSelfPhotoOneShot`, which is not swapped here.
