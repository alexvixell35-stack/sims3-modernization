# 12331: rewards of four skill challenges that do not do what their text says

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SkillRewards.cs`, checks `SkillRewardsChecks.cs`,
repros `ForceSkillRewardsHandlers.cs`. All always patched, the switches are read per call. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `alchemistmind` | on | 117261 / 117262 / 117263 | with Alchemists Anonymous a harmful elixir thrown at a Sim costs no friendship |
| `hazmattraps` | on | 117264 / 117265 / 117266 | Hazmat Sim: EA's 0.8 is applied to the chance to fail |
| `gooddreamstart` | on | 117267 / 117268 / 117269 | Digital Dreamer: a dream never starts below EA's limit for a good dream |
| `botplumber` | on | 117270 / 117271 / 117272 | plumbing repaired by a Plumbot with the Plumber reward never breaks again |

117273-117300 are spare. No numbers of our own.

## alchemistmind

- Text: "other Sims will not mind if you throw a harmful elixir at them, and they like you even more if you throw a beneficial elixir".
- Cause: `AlchemyPotion.ThrowAtSim.RunCommon` multiplies the friendship change by one of two values. The one for harmful elixirs ships as
  2.0, so the loss doubles. EA's code default is 0, which is what the text means. The value for good elixirs is a separate one (also 2.0).
- Fix: `AlchemyRecipe.BenefitValue` answers 0 when the thrower's own order asks, the elixir is harmful and he has the reward. EA then
  leaves the friendship alone. The tuning value is not changed. Good elixirs keep their double gain.
- Left as EA has it: the Jar of Discord (-20) and the Jar of Potent Discord (-200). Ruining a friendship is what they are for ("Instantly
  destroys any Sim's relationship with another"); with 0 they would do nothing but a moodlet. That exception is our choice.
- Callers of `BenefitValue`: this order and the recipe list of the alchemy station (window; asks only whether it is below 0). The two
  getters of the multipliers are bodies the game inlines, so they cannot be hooked.
- The elixir's own effect (moodlet, bees, sleep) stays. The order itself plays no angry reaction; a grumpy or mean Sim still reacts
  angrily to a Curious Dew thrown by a Sim on its own.

## hazmattraps

- Text: "80% higher chance of successfully disarming". The value is 0.8 and its tuning comment says that the chance of setting off a trap
  is multiplied by it, so it means 20% fewer failures. The text prints the 0.8 as "80%"; we follow the value and its comment.
- Cause: `TombTrap.Disarm.Run` multiplies `mTimeBeforeStoppingDisarm`, which is still 0 and is set again on every path.
- Fix: `Run` asks `IsHazmatSim` and reads its two chances right after, without a pause. The hook on `IsHazmatSim` lowers the two
  chances by EA's 0.8 for that moment; a task puts them back as soon as the Sim's task pauses. Another Sim's order asks first as well and
  starts from EA's numbers. The other caller of `IsHazmatSim` is the journal, which is left alone.
- How much: EA's failure chance is about 16% (every Sim counts as handiness 2, see docs/2062); with the reward it is about 13%.
- With `disarmskill` (#1139, docs/2062): that fix computes the chance of the Sim's own level from its copy of EA's two chances, after our
  hook, and writes it into the tunables. `hazmattraps` finds that copy by name and lowers it for the same moment, so both count.
  Any merge order works. If #1139 renames `sTb15Orig0`, `sTb15Orig10` or `sTb15HaveOrig`, the reward is lost while `disarmskill` is on.

## gooddreamstart

- Text: "Dream Pod dreams will always begin with a Good Dream."
- Cause: `BedDreamPod.BeginDream` sets the score to the limit (100), adds up to 40 for the skill and multiplies by the mood after that.
  Angry (0.5): at most 70. Stressed (0.75): below 100 up to skill level 8.
- Fix: after `BeginDream` the score is at least the limit. During the dream it rises and falls as before.
- A Sim who joins another's dream gets the dreamer's score, as EA has it: that dream has begun already.

## botplumber

- Text: "plumbing objects repaired by them never break again".
- Cause: `Handiness.ObjectRepaired` answers whether the repair lasts for good. `RepairableComponent.StopRepair` (repair by hand) stores the
  answer, `ServoBotRepair.Run` (a Plumbot's order) throws it away. These are its only two callers.
- Fix: when the answer is yes and the Sim runs the Plumbot's order at this object, EA's `ForceSetUnbreakable` is called.
- Reach: a Plumbot with the Ability to Learn chip and enough plumbing repairs. As by hand, the repair that completes the challenge does
  not count yet.
- Not done: `ObjectRepaired` answers yes for electrical objects of an Electrician too, but that text promises only protection from shocks.

## Repros

`<switch>-force`, queues `force-<switch>-1223`. Two test Sims each, only the first has the reward. SIMULATED for
`alchemistmind`, `hazmattraps` and `botplumber`: nobody walks, throws, disarms or repairs. On the Sim's own task EA's order stands in his queue
as the one that runs, and only EA's lines around the reward are run (the friendship after the throw; the chance to fail before and after EA's
question for the reward, and that EA's number is back later; the question at the end of the Plumbot's repair, a human Sim stands in for it). `gooddreamstart` runs EA's `BeginDream` without the walk to the pod.
Not covered: save and load, a switch changed in the middle of an order, a dream shared by two Sims, the Jars of Discord (only in the check).
