# 12385. Who and what suits a Sim in story progression (townmatch, townjobs, 2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TownMatch.cs`, checks `TownMatchChecks.cs`. Both
switches default ON. This goes beyond a slip of EA: EA draws at random on purpose or for lack of time, and the user asked
for a better choice. What is EA's data and what is our choice is listed below.

## What EA does [verified, decompiled]

- `ChangeRelationship` (befriend, antagonize, romance, each also "existing") picks a first Sim, then draws the second one
  with `SelectRandomSimDescription` or `SelectRandomSimDescriptionWithRelationship` from everybody `SimSearchContext.IsValid`
  accepts. Every accepted Sim has the same chance.
- `Relationship.CalculateAttractionScore` would know better, but it needs a Relationship object, returns at once unless
  one of the two is a played Sim, stores its result for good and shows effects, balloons and a message. It cannot be
  used for looking.
- `GetJob.ChooseRandomCareer` weighs a career by 1 / workers and 1 / old level. The Sim's skills and traits are not asked.

## townmatch

The pickers and the rules run as installed. The Sims the rules accept are noted while the picker asks; no second pass
over the town. EA's pick and up to three more of them get a score, the highest is taken.

| Part | From |
|---|---|
| random part `kBaseRandomAttraction` (shipped 0 to 100) | EA |
| `kTraitModifier` (shipped 30) up per shared trait, down per conflicting pair | EA |
| `kMatchingSignsBonus` (shipped 30) for the same star sign | EA |
| four candidates | ours |
| antagonize: the match counts against the pair | ours |
| job level, skills, fame, money, looks and moodlets of EA's score left out | ours: they make one Sim attractive to everybody, not two Sims suited |

Only between people. When EA's pick is a pet, or the first Sim is a pet or a Plumbot, the pick stays EA's. When the first
Sim already has a partner, a romance action accepts the partner only, so nothing changes. The number of actions stays EA's.
Commitment Issues is tested later, in `Execute`, untouched.

Cost: per story action at most four scores (each compares two trait lists) and one list of the accepted Sims.

A calculation with the shipped numbers for an invented town (100 people, 5 of 60 traits, 20 conflicting pairs) gives, for
the share of pairs with more in common than against: EA 33 %, befriend and romance 62 %, antagonize 9 %. Not a measurement
in the game.

## townjobs

While `ChooseRandomCareer` draws, `CandidateJob.Weight` (read by the draw only) returns EA's weight times a factor. The
candidates and every test on them stay those of the installed method, and `CandidateJob.Quality` keeps EA's value.

factor = (base + best skill + 3 per suited trait) x 0.5 per unsuited trait

| Part | From |
|---|---|
| which skills a career measures (`MetricSkillX` of its levels) | EA |
| base 1, skill 1 + 1 per level (`kWeightBase`, `kWeightSkill`, `kWeightSkillPerLevel`) | EA's numbers for choosing a degree by skill |
| which traits suit or hinder a field, which careers belong to it, which degree leads there (`AcademicDegrees`) | EA |
| traits every field lists (Ambitious, Genius, Workaholic; Absent-Minded, Loser) left out | ours, worked out from the table |
| a suited trait counts like three skill levels, an unsuited one halves | ours |
| a finished degree counts like a skill on level 10 | ours |
| using EA's degree numbers for jobs | ours |

The factor is never 0, so every job stays possible, and 1 / workers still pulls towards the empty ones. Careers outside
the degree table (part-time jobs for example) are weighed by skill only. EA has no favourite job of a Sim; the lifetime
wish is not used (see below). Jobs NPCs already have are not touched. Cost: one factor per career and draw.

## Other mods

- simler90's core mod replaces `ChangeRelationship`'s constructor, both `IsValid` rules and `ChooseRandomCareer`. Both
  switches work with it: its bodies, its rules (long-distance partners, Plumbot chips, roles, the future world) run
  and only what they accept is chosen from. The four methods hooked or read here that it does not change (the two pickers,
  `CandidateJob.Weight`, the search context's fields) are the same in both versions, so the same code runs on EA's bare
  version. The check line says which one is installed.
- NRaas StoryProgression has its own story progression: both switches stand down when it is loaded (119096, 119105).

## Our other changes

- `spcareerskill` (#1567, docs/4006) draws twice and keeps the career that fits the skills better, but stands down with
  simler90's core. Where it is active, townjobs leaves the skills to it and adds degree and traits. Any merge order.
- `sppickfast` (#1568) replaces the three-argument picker; townmatch hooks the two-argument one that calls it.
- #1870, #1869, #1871 and #1735 do not touch these methods. With #1871 a quarrel can split a couple: badly matched ones
  come up more often.

## Played household

Both pickers skip the active household before the rules are asked; the choice is made only among what they return.

## Not built

- The lifetime wish as a reason for a job: the wish is a dream node whose career sits in its input data; not worked out.
- A better choice of the first Sim, or more actions.

## Proof status

Repros `townmatch-force` and `townjobs-force`, queue `townmatch-1223`. Both compare draws with the mean of all valid
choices in the same arm: off no gain, on a gain in the right direction; the control counts refused picks, played Sims, new
relationships and changed jobs. They show the choice, not a town after weeks. repro built, not yet run in game.
