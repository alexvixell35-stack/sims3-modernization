# 924. Wish engine modernization: how wishes are made, and a plan to fix the root

2026-12-07. Plan, from the decompiled game code (patch 1.67) and docs/619, docs/623, docs/654, docs/923. Step 1 (the
census, §4) is built, NOT RUN (queue `wish-census-1207`). Nothing else is built. Claim marks: **[verified]** = read in the
decompiled code; **[measured]** = seen in a run; **[inferred]** = our reading, not checked yet. Line numbers are those of
an ILSpy export of `DreamsAndPromisesManager` ("M") in `Sims3GameplaySystems`.

docs/923 fixes single wishes, and docs/619 / docs/623 fix single engine bugs. This doc is about the shape of the engine:
why wishes feel random and out of context, and how to rebuild that part the way other subsystems were rebuilt here
(census, then a shadow path beside EA's, then a live path behind a switch, then an A/B).

## 1. How EA makes a wish

1. **Trees.** Each Sim gets every tree its species and install allow. A tree is a graph of node instances; each points at
   a primitive (the wish: its trigger event, check function, completion function). Roots and most logic nodes are hidden.
2. **One listener per node [verified].** Each active node registers its own `EventTracker` listener for its trigger
   (`ActiveDreamNode.ActivateListener`). A household Sim holds 1000-3000 of them [measured, docs/654 §2].
3. **A completion rolls alone [verified, M 1403-1450, 1050-1085].** When a node completes (its trigger event fired and
   its completion function said yes), `ScoreChildren` makes a node for each child, throws away one that is already active
   (`IsNodeAlreadyActive`) before its check runs, runs the check, and weighs the visible ones. `SelectDreamsToDisplay` then
   makes one weighted pick per completed event. Unpicked children without children are removed; unpicked ones with
   children stay as hidden listeners.
4. **The panel shows the oldest three [verified, M 1582-1609].** Candidates go into `mDreamNodes`, sorted by
   `SortDisplayedDreams` (`b.TimeActive.CompareTo(a.TimeActive)`: the longest-active first), and the first three are
   displayed. A wish born now waits until an older one leaves the panel (completed, promised, dismissed, or purged at its
   `DisplayTime`), so it often shows hours after the moment that made it. Fit plays no part in which three show.
5. **The purge keeps the listener [verified, M 926-935].** A wish older than its `DisplayTime` (6 h by default) leaves
   the panel and `mDreamNodes`, but not `mActiveNodes`: it keeps listening. With the default `SatisfactionTime` 0 it never
   times out. If its event happens days later, it completes unseen and its children are rolled.
6. **Repeats.** The only dedup is per node instance (`IsNodeAlreadyActive`) and per equivalent wish on the same Sim
   (`NodeIsAlreadyDisplayed`). The same primitive in another tree, or for another Sim of the household, passes.

## 2. The root causes

| # | Root cause | What the player sees, or what it costs |
|---|---|---|
| R1 | A listener per node, owned by the node, for the node's whole life | A whole class of leaks: `dreamrootorphan`, `blogorphan`, `dnpdisposelistener` (docs/545, on), the 1180 orphan listeners of docs/654 §2 (cause not found). A node that left its manager can still fire. |
| R2 | Hidden nodes never die: a purged wish keeps its listener, and so do the shadow nodes of docs/619 finding 10 | Wishes that come out of nowhere: a silent completion days later rolls children. The hidden copy also blocks the same wish from being offered again (`IsNodeAlreadyActive`). |
| R3 | Each completion decides alone, with no view of the Sim's other wishes | No budget: every tree's morning node rolls at `kSimWokeUp`. The panel shows the oldest candidates, so a new wish waits hours behind them and shows after its moment has passed. |
| R4 | No memory across trees, or across the Sims of a household | The same wish again from another tree, or for each Sim of the house. |
| R5 | Scoring and selection run inside whatever event completed the node | An exception surfaces in the event's sender (`dnpupdateguard`, docs/623). The cost lands in an unrelated frame. |
| R6 | Content bugs are found one at a time | docs/923 found seven by hand. Three of its patterns can be searched for mechanically (§3 M6). |

Wish work is about 0.3% of managed samples (docs/73, docs/619 (b)). This plan is about behaviour, memory and leaks, not
speed.

## 3. Target shape

What stays EA's: the trees and primitives (the content), the check and completion functions, the panel and promise UI,
rewards, lifetime wishes, and saves. Each step below has its own default-off switch. A step that changes which wishes
a household Sim sees gets a switch name ending in `hh` (household rule).

- **M1, manager-owned dispatch (R1).** One listener per (manager, event type). On the event, the manager calls its own
  active nodes for that event from an index. A node that is not in its manager cannot fire, so orphans are gone by
  construction, and a Sim goes from thousands of listeners to tens. Listeners are not saved, so this is save-safe.
  Third-party nodes (`IsSatisfiableByThirdParty`, owner key 0, docs/580 §17) go into one shared index per event.
  Parity: with M1 on, the nodes called for an event are EA's held nodes for it, in the order they were added.
  What M1 gains [verified, `EventTracker.ProcessEvent`]: EA already files listeners by (event id, actor key), plus key 0
  for third-party listeners, so an event reaches only its own Sim's listeners. M1 does not save a scan of other Sims'
  wishes. It removes the orphans (called for nothing), one `EventListener` object per node, and the list edits on every
  add and remove. An exception in a listener makes `ProcessEvent` drop it for good; for wish nodes `wishfeedbackkeep`
  (docs/623 §2) already keeps the listener of a live wish, and M1 must keep that rule.
- **M2, node lifecycle (R2).** A wish purged from the panel without being promised retires (listener and node removed)
  unless it has children. A hidden node with children stays: that is a chain EA meant. docs/619 finding 10's shadow nodes
  get the same rule. Changes visible wishes: `hh` switch.
  A second effect of R2 [verified]: while the purged node lives, its tree cannot offer that wish again.
  `ScoreChildren` skips a child when `IsNodeAlreadyActive` finds the same node instance with an equal subject
  (`NodeSubject ==` compares by value) in `mReferenceList`, and the purged node is still there. So a wish that timed out
  of the panel blocks itself until it completes unseen. `SelectDreamsToDisplay` has the same hole: when a new wish is an
  exact match of one still offered (`NodeIsAlreadyDisplayed`), EA takes the old one off `mDreamNodes` and leaves its node
  active. Built as `wishretirehh` (below, Status).
  A third case, a wish that is never offered [verified, decompiled 1.67]. `ScoreChildren` makes every child it scores
  above 0 an active node with its listener before the pick. `SelectDreamsToDisplay` then draws one per event; when
  `NodeIsAlreadyDisplayed` finds an equivalent wish promised or shown, it drops the drawn wish, takes it out of the scored
  list and draws again. Its cleanup after the pick (`RemoveActiveNode` for every unselected wish with no children) walks
  that list, so the dropped wish is skipped: it stays active and listening, never offered, until it completes unseen and
  rolls its children. While it lives, `IsNodeAlreadyActive` also blocks its tree from that wish. The same path runs for
  promise-link children in `PromiseDream`. `wishretirehh` covers it: a dropped wish with no children is removed the way
  EA removes its unselected siblings.
- **M3, the wish slate (R3), the root fix for generation.** Completions add their scored children to a per-Sim slate
  instead of each rolling alone. The slate is picked once per window, with a view of the whole panel and of the Sim's
  history (M4), and a fresh pick can take a panel slot from a stale one instead of queueing behind it. EA's weights, `null_dream` siblings and checks stay the base. With every rule off, a slate of one
  completion picks exactly as EA does (the parity test). Changes visible wishes: `hh` switch.
- **M4, wish history (R4).** Per Sim and per household: offered, shown, dismissed, completed, by primitive and subject,
  in wish days. M3 reads it; mods read it instead of keeping their own memories. Log-only first.
- **M5, off the event stack (R5).** Scoring and selection move to the manager's own update. EA already queues the manager
  (`sNeedToUpdateList`) but drains the queue inside `EventTracker.SendEvent`. Timing changes, so this step comes last.
- **M6, tree audit (R6).** An offline tool that reads the installed game's trees and primitives and the decompiled
  function bodies on the machine that runs it, and lists candidates by pattern:
  - trigger events that no code sends (`kGaveFashionAdvice`, docs/923 §5);
  - a check function that tests the wish's subject while its completion function does not (golf, docs/923 §6);
  - nodes no Sim can ever be offered (weight 0 for every Sim, zero-check with weight 0);
  - mood ranges that can never score (min = max = 0 with only negative mood flavors);
  - visible nodes on primitives the game never shows.

  Each candidate is still checked by hand before it becomes a switch (docs/923 pattern). Only the tool, ids and names
  are committed: no game data.

- **M7, compiled trees (§5).** At load, EA's trees are compiled once into a runtime graph: one wish identity across
  trees, shared trigger subscriptions, glue nodes folded into edges, subjects made on demand, timers on one per-Sim
  scheduler. The tree files stay as they are, and mods that add or replace trees keep working: they are compiled too.

What stays out: taste. Personality weights, variety windows and appetite belong to wish mods. Modernization ships
EA-parity defaults, plus M4 and M3's rule seam for mods to plug into.

## 4. Order and gates

| Step | What | Gate to the next step |
|---|---|---|
| 0 | Census (built): orphans by primitive and cause, nodes per manager (`leak_census` `events.dream_listeners`) | Orphan causes split into "twin held" (duplicates, re-made nodes) and "no twin" (left without listener) |
| 1 | M6 audit tool (built, §5.1) | Candidate list; each verified finding goes to docs/923 as its own switch |
| 2 | M1 shadow: the index is built beside EA's listeners; per event, compare the nodes EA called with the nodes the index would call | Every difference has a cause (an orphan, a duplicate); 0 unexplained |
| 3 | M1 live, switch default off | In-load A/B on/off: same wishes offered and completed (counters); listener count drops |
| 4 | M4 history, log only | A day of play: offered / shown / dismissed / completed per Sim |
| 5 | M2 live, `hh` switch | Census: purged nodes retire; no chain lost (hidden nodes with children kept) |
| 6 | M3 shadow: the slate pick is computed and logged next to EA's pick | Agreement rate, and the top disagreements with reasons |
| 7 | M3 live, `hh` switch, default off | Player-visible: the owner's call |
| 8 | M5 | A/B on timing and errors |
| 9 | M7, one item at a time (identity, shared triggers, glue, timers, subjects, shared sub-chains); each with a shadow compare of the nodes made and the wishes offered | Same offers as EA with its rules off; fewer nodes and listeners (census) |

## 5. Tree structure: what the data shows, and how to handle it at the root

Counted by `tools/wish-tree-audit.ts` (M6) from the installed game: EA's 492 tree resources, 2,877 primitives (patch
1.67, all packs) [measured, offline].

| Fact | Count | What it does at run time |
|---|---|---|
| Nodes | 15,274 in 492 trees: 8,386 visible wishes, 5,836 hidden logic nodes (all with children), 1,052 timers | Each active one is a node object with its own listener (R1) |
| The same wish in many trees | 1,668 visible primitives. 6,198 of the 8,386 visible nodes (74%) use a primitive that is in 2 or more trees; 3,578 (43%) one in 5 or more. Top: "Learn $skill" 104 trees / 334 nodes, "Improve at $skill" 64 / 387, "Master $skill" 63 / 128, "Buy first $category" 56 / 264, "Join $career" 32 / 249 | `IsNodeAlreadyActive` keys on the tree too, so each tree offers its own copy (R4) |
| Copied sub-chains | 231 non-root subtrees appear in more than one place with every field equal: 639 copies (712 / 2,573 when only primitives and shape are compared) | The same chain runs once per copy |
| Wake-up triggers | 368 hidden `kSimWokeUp` nodes in 206 trees | Every morning, each active one completes and rolls its children: the morning flood (R3) |
| Other shared triggers | Hidden nodes on `kSkillLevelUp` 554, `kCareerDataChanged` 381, `kDnPSynchronizeEvent` 357, `kRelationshipLTRChanged` 211, `kSimHeartbeat` 180 | One listener and one check per node, for the same event |
| Glue | 357 "Satisfy on Next Heart Beat" nodes | A hidden node whose only job is to pass the decision one step on |
| Subject fan-out | 895 potential start nodes: `HaveACareerLevelStartFunction` 357, `HaveASkillLevelStartFunction` 302, `LearnSkillStartFunction` 83 | One node per subject the function returns (per skill, career level, known Sim), made up front |
| Lifetimes | 8,321 of 8,386 visible nodes have `SatisfactionTime` 0 (never time out); 9,429 have `DisplayTime` 6 | Without M2, a purged wish keeps listening for good (R2) |
| Silence | `null_dream` siblings in 55 of 492 trees (188 nodes) | Volume is only controlled where a tree author remembered |
| Shape | Depth up to 12 or more under 66 of the 492 roots; up to 30 or more children under one parent | Long chains are EA's intent: they stay |

Handled at the root (M7), with the content untouched:

1. **One wish identity across trees.** A live wish is (primitive, subject, number). When a second tree proposes a wish
   that is already live, it adds its weight and context to the live one instead of a second node. This is the
   structural fix for repeats (R4), and it is why M3's slate and M4's history can work per wish, not per tree node.
2. **Shared triggers.** Hidden nodes that wait for the same event with the same check (the 368 wake-up nodes, the skill
   and career level nodes) become one subscription per Sim, fanning out to their places in the trees. With M1 this is
   one listener per (Sim, event).
3. **Glue folded into edges.** A "Satisfy on Next Heart Beat" node becomes a deferred edge: its children are scored on
   the Sim's next update (M5), with no node or listener of its own.
4. **Subjects on demand.** A potential start node keeps its function but makes the node for a subject when an event
   names that subject (a skill level-up, a career change), not one node per subject up front. Parity needs care: an
   up-front node also gates whether the wish shows at all. [inferred; Q4 below]
5. **Timers on one scheduler.** The 1,052 timer nodes become entries in one per-Sim schedule run by the manager's
   update, instead of one game alarm each (docs/623 fixed their leak; this removes the alarms).
6. **Shared sub-chains.** Identical subtrees, once M6 shows that their parameters match, are compiled once and
   referenced from each parent.
7. **One weight scale (§5.1).** A gate flag with zero weights must not change a wish's odds.
8. **Lifetimes and volume move to the engine.** "Never times out" stays the data's answer for logic nodes. For a
   visible wish, the engine decides how long it stays (M2) and how many show (M3), instead of 6 h for every wish and
   `null_dream` in a quarter of the trees.

### 5.1 First M6 run: what it found

`node tools/wish-tree-audit.ts --code <ILSpy export>`. Patterns C0 (missing primitive), C2 (`MaxAdvertisement` 0) and C4
(visible node on a primitive that is never shown): none.

- **C5, trigger events no code sends: 3, all known.** `kGaveFashionAdvice` (docs/923 §5, fixed), `kInvitedSimToStay`
  and `kPerformSweetMove` (docs/923 "Not built here"). The tool finds the hand findings, and no others.
- **C6, the check function reads the subject and the completion function does not.** EA's framework does no subject
  test of its own (`FeedBackFunctionWrapper` only stores the subject a completion returns) [verified], so the completion
  function alone decides. With the helpers each function calls followed three levels deep (`BaseSocialFunction`,
  `SimDescriptionMatchesSubject`, ...), 10 candidates are left, out of 35 without the helpers:
  - the golf wish (docs/923 §6, fixed);
  - seven meal-quality wishes: built as docs/923 §8 `wishmealsubject` (PR #1013);
  - "Learn a recipe using fish" (a judgment call, docs/923 "Not built here");
  - "Buy a new recipe": left out. Its name has no `$meal`; the check function only uses the random meal subject to
    filter (snacks, vegetarians), and the completion accepts any recipe the Sim does not know [verified].
- **C3, a mood trap: 1** ("Have a Bad Dream about $DreamTheme", DreamPod). Left out as a judgment call. The node lists
  only negative mood flavors with `MinMood` = `MaxMood` = 0 and the zero-mood exclusion on. `DreamNodeInstance.MoodScore`
  with min = max returns 1 only when the mood value is at least the bound [verified], so the wish is offered only to a
  Sim whose dominant moodlet is negative while its overall mood is 0 or above. EA may have meant "any Sim in a negative
  mood"; the data alone does not say.
- **C1, two weight scales [verified in code, intent inferred].** `ActiveDreamNode.CalculateWeight` returns 1 when a
  node's six weights are all 0 and it has no zero-check flag and no required or excluded trait. When the weights are 0
  but a gate is set, the same 1 goes on through the gates and is divided by 100 at the end: 0.01. Every other path
  divides by 100 too (a node with `TraitsWeight` 100 and a full trait match gets 1). So a gate, which should only
  exclude Sims, also makes the wish 100 times less likely than a plain sibling. EA's data: of 8,386 visible wishes,
  3,062 take the plain path (1), 3,319 the gated path (0.01: required or excluded traits 955, age gate 556, trait gate +
  trait 404, skill gate 377, career gate 366, ...), 2,005 depend on the Sim. In 340 of the 1,352 parents with two or
  more visible children, gated and plain siblings are rolled together: 575 gated wishes are drawn about 100 times less
  often than their plain siblings (C1 lists 270 of them after their `MaxAdvertisement` is counted). Where all siblings
  are gated (412 parents), the odds between them are unchanged.
  The fix, `wishweightscalehh` (`WishEngine.cs`, rule `WishEngineCore.Weight`, counters 5541-5543, default off): a node
  whose weights are all 0 and that passes its gates gets 1, as the plain path. Exclusions (-1) and nodes with any
  weight keep EA's answer. It changes the mix of wishes offered for every household Sim, so it is the owner's call after
  an in-load A/B on offered wishes. `CalculateWeight` can yield (through `RelationshipScore`), so its hook has a stub
  (swap-stack audit). Offline self-check `tools/selftest/wishengine` 10/10; repro `wishweight-check` (live path and
  counters, queue `wish-census-1207` job `bp-wishweight-1`): NOT RUN.
  What it does for traits [modelled, `tools/wish-pick-model.ts`]: little. Of the 1,823 wishes gated by a required or
  excluded trait, 815 only exclude one (generic wishes that some traits are kept from), so lifting the gated path to 1
  helps generic wishes as much as trait wishes; the share of trait wishes at the large hubs goes from 12.5% to 11.3%.
  It is a parity fix, not a trait fix. Live, 30 gated nodes with no weights were scored in ten minutes of play with the
  switch off (counter 5542, `wish-engine-1207e`).
- **`MinTraitsMatch` above the traits listed: left out.** 336 visible wishes (182 lifetime, 154 regular, most of them
  10) ask for more trait matches than they list, so `TraitsScore` (matches / minimum, capped at 1) can never reach 1.
  It is a linear factor and the same inside each tree (Opening_Book 50 of 50 nodes, the careers trees 22 of 22, EP2 12
  of 12, Traits 11 of 11), so the draws between siblings do not change, and CAS lifetime wishes do not use it
  (`GetTopMajorDreamMatches` counts matches). Not a bug with an effect.
- **C8, a trait root whose primitive has no trigger: 4.** "Have Daredevil Trait" and World Adventures' Adventurous,
  Disciplined and Photographer's Eye: a Sim who gains the trait after its wish setup never gets the tree. Built as
  docs/923 §9 `wishtraitroothh`.
- **C9, a visible wish under a trait root that excludes that trait or requires another: 19, in 6 groups.** The Nurturing
  tree's 3 wishes all require Perceptive: built as docs/923 §10 `wishnurturinghh`. Left out (docs/923 "Checked and left
  out"): 8 Diva purchases that also require Snob, 4 Aggressive-horse wishes that require MeanPet and 1 Hates the
  Outdoors + Workaholic wish (two-trait wishes EA writes on purpose), 3 dead copies in pet trees (never shown).
  Trait names in the trees and in the root names differ in spelling (`ComputerWhiz` / "Computer Wiz", `MeanSpirited` /
  "Mean", the "Cluless" typo), so the tool matches them loosely (`sameTrait`).

### 5.2 Trait reactivity: where it is decided

`tools/wish-pick-model.ts` replays EA's pick offline from the trees: `CalculateWeight`, `TraitsScore`,
`CalculateAdvertisement` and the weighted draw among a completed node's children, for a Sim with given traits. Other
scores are set to 0.5 and the zero checks pass, so its numbers are shares, not rates [modelled].

- Where a wish for trait T can be offered (a parent with a T-wish among its children), it wins the draw 69-88% of the
  time (mean 79%). The formula already favours trait wishes where they compete.
- At the 80 hubs with 8 or more visible children, trait wishes get about 12% of the draws, and of all draws a given trait
  gets 1-3%. Occult hidden traits do better (88-97% where offered), since their trees hold few generic wishes.
- Trait wishes sit mostly under the trait trees' roots, behind hubs that roll rarely [verified, `ScoreChildren`]: a
  completed node rolls its own `NextDreamSelectionProbability` once; only on success do its visible children get a
  weight (and only when it completed by its event, not by a debug completion: a start node completed at the Sim's wish
  setup (`kStartNode`, set in `DreamTree.StartupTree.RunTest`), an offered or promised wish found already true when
  re-tested, or a lifetime wish already done), while hidden children with
  children are made either way. "Wakeup after at least 5 hours" holds 42 trait wishes and rolls 5%; the Traits.xml hubs
  roll 15-25%. Under the 99 trait roots there are 498 hubs (nodes with visible children): completed by waking up 65
  (165 wishes), by the manager's sync event 86 (111), by timers 76 (86), by coming home from work 17 (63), then a long
  tail of events. A Daredevil Sim's daily wake-up offers its 7-wish hub on 15% of mornings.
- Reactions repeat: of the 498 hubs, 169 (188 wishes) neither repeat nor sit under a repeating node, and they are
  milestones (money and skill levels, relationship steps, books read, timers, leaving a job). Neat's "See trash pile"
  and the like are re-made each time their repeating parent completes ("Start having dirtiness score", every 3 h).
- Trait exclusions are consistent across copies [measured, offline]: of 1,428 wishes that appear in two or more places
  (same primitive and subject, root listeners and the lifetime-wish feeders left out), 27 (wish, trait) pairs have
  three or more copies, at least 75% of them, that exclude a trait while one open copy lets it in. Most open copies
  sit where the context explains them: the daycare job (DislikesChildren), the midlife crisis (Frugal), the magic
  8-ball (the player asked), tomb exploration, a newborn pet, teen mood swings. The few that read as omissions are
  taste for a wish mod: Meet the Social Groups (Loner), Career and Skill Opener's "Join Professional Sports"
  (CouchPotato), Academics' "Enroll in University" (CouchPotato, Coward, Loser), "Hire a babysitter" (Frugal). So
  missing exclusions do not explain the weird offers; tree reach and hub chances do.
- A third of the traits have no tree [measured, offline]: 36 of the 102 adult CAS personality traits have no "Have <X>
  Trait" root (among them Ambitious, Flirty, Family-Oriented, Hot-Headed, Dramatic, Childish, Night Owl, Brooding). They
  reach wishes only through trait lists on wishes in other trees: a required or excluded trait (a gate), or a plain
  entry that counts toward the wish's `TraitsScore` [verified, decompiled: matches / `MinTraitsMatch`, capped at 1; a
  `MinTraitsMatch` of 0 scores 1 for everyone] times its `TraitsWeight`. Most have dozens of such entries (Ambitious
  162, Childish 72, Flirty 65). Six touch two wishes or fewer outside the lifetime-wish feeders, so for their Sims the
  trait changes almost nothing that is offered: Light Sleeper and Loves the Heat (none), Night Owl (two), Unlucky (two
  exclusions), No Sense of Humor (one), Heavy Sleeper (two). Never Nude has eight exclusions and nothing else.
  (The trees spell three of them with a suffix: `NightOwlTrait`, `BroodingTrait`, `SupernaturalFanTrait`.) Filling
  these is new content (a tree per trait), a wish mod's job, not an EA fix.
- 58 visible wishes list plain trait entries but have `TraitsWeight` 0, so the entries do nothing; 16 are Get Rich's
  "Be worth more than $n" (Ambitious, Mooch, Snob), and in 15 a sibling under the same parent does carry a trait
  weight (Revenge's "Win a fight" for Childish, Hot-Headed, Mean). Possibly a missed weight; small, and taste to change.
- Following affinity (wishes of one primitive across trees, 773 linked) and weighting them 4x moves a trait's share of
  the hub draws from 10.9% to 11.5%.

So the trees decide how often a Sim's traits show, through which nodes a Sim reaches and how often their hubs roll; the
weight formula does not. The EA bugs that cut trait trees off are fixed as switches (docs/923 §9, §10). Raising the
rate beyond EA's (a trait rule in M3's slate pick, other hub odds) is taste: it belongs to wish mods, through M3's rule
seam (§3).

### 5.3 Where offers come from, and what else can go wrong (2026-12-08)

- **Every new offer has a hidden parent** [measured, `wish-engine-1208f`, counter in `WishEngineCounters`]: each new offer
  of a human Sim, by the node that completed and made it. Off phase: hidden node 27, none in that Update 4; on phase
  (`wishretirehh`): hidden node 18, none 5. A visible wish (offered, promised or an unseen leftover) parented 0. So the
  unseen completions of M2 (5552: 34 and 8 in the phases) make no offers directly; the plain-wish flood is the hidden
  hubs. Nothing was promised in these runs, so follow-ups of promised wishes are not measured.
- **One wish per completion event** [verified, `PartialUpdate`, `SelectDreamsToDisplay`]: every node completed by one
  event (a wake-up, the manager's sync) adds its weighted children to one list, and one wish is drawn from it. A
  Sim's trait hubs that fire on waking compete with every generic wake-up hub for that one offer. EA's design, not a bug;
  how often a trait wish loses this way is read from EA's own draw history (`sSaveHistory`, drained by the
  `WishTraitShare` tally from `wish-engine-1208i`). Giving trait-tied children their own draw is taste (M3 rule seam).
- **A live copy blocks a wish** [verified, `IsNodeAlreadyActive`]: a child with the node and subject of any active node is
  thrown away, so a wish that left the panel unseen and stays active (M2) cannot be offered again until it completes or
  is retired. 1208i counts thrown-away children by the copy they hit (offered, promised, unseen leftover, hidden, none).
- **Other household Sims** [verified]: only the active Sim's manager has a panel, so the other Sims' offers all leave
  their lists unseen; a switch to that Sim shows the three oldest. Covered by M2's retire rule.
- Checked and not a fault: trigger events no code sends (C5: three, fixed or listed, docs/923), completion functions
  that ignore the subject (C6, docs/923). Debug completion at setup is set (`kStartNode`, `StartupTree.RunTest`): a start
  node's visible children are not offered at the wish setup and a repeatable start node is not reset; EA's way to set
  up a Sim without a flood of offers, left as it is (an earlier note here said it was never set: wrong, it is set
  outside `DreamsAndPromisesManager`).

### 5.4 Wishes gated only by traits score 0 (`wishtraitgatehh`)

`DreamNodeInstance.TraitsScore` returns -1 when a required trait is missing or an excluded one is present, and otherwise
counts matches of the **plain** entries only (`!Required && HasTrait`); the score is matches / `MinTraitsMatch`, capped at
1, and 1 for everyone when `MinTraitsMatch` is 0 [verified, decompiled]. So a wish whose list holds only required or
excluded traits and whose `MinTraitsMatch` is above 0 scores 0 for every Sim who passes its gates. `CalculateWeight`
then returns -1 when `TraitsZeroCheck` is set (never offered), and when `TraitsWeight` is its only weight the
advertisement is 0 plus `MinAdvertisement` [verified]. In the installed trees [measured, offline, 8,375 visible wishes]:

- 58 visible wishes are never offered: the whole Rebellious tree (Skip school, Skip work, Pull a Prank, Sneak out after
  curfew, Stay out after curfew, Get a Tattoo), Athletic's "Swim in the Ocean", every skinny-dip wish (they exclude Shy,
  Never Nude, Hydrophobic), the werewolf curse wishes, "Eat Blood Fruit", EP11's Family-Oriented "Create a Baby", Bot
  Fan's "Meet a ServoBot", the ServoBot Capacity-to-Love chip tree (17), four lifetime feeders.
- 19 more never earn their `TraitsWeight` and are offered at their `MinAdvertisement` only ("Write a romance novel" for
  Hopeless Romantics, "Clean entire house" for Neat Sims, Friendly pets' "Be best friends", "Go out").

The data says "for Sims with X" or "for everyone but Y", and EA's own lifetime-wish matcher counts a required trait as
a match (twice: `GetNumTraitMatchesForMajorDream`), so this reads as a scoring bug, not a design. Fix, `wishtraitgatehh`
(`WishEngine.cs`, rule `WishEngineCore.TraitScore`, default off, household): a node with no plain entries, at least one
gate and `MinTraitsMatch` above 0 scores 1 for a Sim who passes the gates; -1 and every node with a plain entry stay
EA's. Counter 5559 (the case, either mode), errors in 5543. Live check: repro `wishtraitgate-check` (every gate-only node
scored for the selected Sim, off then on), queue `wish-traitgate-1208`.

Checked and clean [measured, offline]: every trait, skill and career name in the trees parses (EA's `TryParseEnum` is
case-sensitive and turns an unknown name into `Unknown`/`None`): 0 unknown in 8,510 trait entries, 687 skill lists and
528 career lists; no trait listed twice or with two kinds on one node; no wish with plain entries and `MinTraitsMatch` 0.

### 5.5 The panel (`wishpanelfillhh`)

`RefreshDisplayedDreams` sorts the offered list oldest first (`SortDisplayedDreams`) and shows the first three. The full
`Update` removes offered wishes whose `TimeActive` passed their `DisplayTime` (6 sim-hours on 7,703 of 7,708 visible
wishes), shown ones included, but calls `RefreshDisplayedDreams` only when a timeout or a new pick changed something in
that Update [verified, decompiled]. So a slot freed by the purge can stay empty while offered wishes wait, until the next
pick. `wishpanelfillhh` (default off, household) refills the active Sim's panel after such an Update; the census counts
the manager Updates (full or partial: the hook wraps EA's `Update`, which runs either) that end with a free slot and
waiting wishes, the refills (after EA's own `DreamsAndPromisesModel.Singleton` guard), and shown pairs EA counts as equivalent
(`IsNodeEquivalent`: a new pick replaces a waiting exact match, but equivalent wishes of other primitives can wait and
then be shown together). Repro `wishpanelfill-check`. The order itself: in tonight's runs the active Sim waited 16-25
sim-minutes on average before a wish was first shown (5556 / 5557) and 0-1 wishes per 5 sim-days left unseen (5554),
so oldest first costs little; showing the newest first would be taste (a wish mod), not an EA fix.

### 5.6 Unseen copies block their own offer (`wishunseencopyhh`)

`ScoreChildren` throws a child away when `IsNodeAlreadyActive` finds an active copy of it (same node and subject)
[verified, decompiled]. Copies stay active unseen in three ways: a visible child the roll did not show is activated
anyway when it has children (`kBecomeActive` with weight 0, so its chain can go on); `SelectDreamsToDisplay` keeps a
draw's losers that have children; and a wish that left the panel keeps listening (chain or repeat). Such a copy is never shown, but it blocks the same wish from being offered later. In
`wish-rewind-1208c` 116-143 children per arm were thrown away for such a copy, against 25-40 offers [measured]; the
draw history counts those that would have entered a draw. `wishunseencopyhh` (default off, household) removes the
unseen copy and lets EA test and score the child; the copy's progress (`InternalCount`, time active) is lost, and the
child carries the same children. Repro `wishunseencopy-check`.

### 5.7 Trait exclusions EA left out (`wishtraitexcludehh`)

The same wish (primitive and input subject) sits in many tree nodes, each with its own trait list. Offline, over the
installed trees [measured, 12-08]: 1,454 wishes are used by 2+ visible nodes; for 206 of them a trait is excluded in at
least half of the nodes, required in none, and left open in 399 others. Examples: Get Married excluded for Commitment
Issues in 13 of 18 nodes; Swim in the Ocean for Hydrophobic in 4 of 8 (open in the summer holiday tree); Paint something
for Can't Stand Art in 5 of 8 (open in the child and career openers); Baby/Toddler Snuggle for Dislikes Children in 7 of
8 (open in the daycare career). Many open nodes sit in trees gated by a conflicting trait (Clean for Slob in the Neat
tree), where the rule changes nothing. Exclusions that differ by context (a trait required in one node and excluded in
another, or a minority exclusion) are left alone, and so are the Magic Fate Ball trees. `wishtraitexcludehh` (default
off, household) builds the table from the loaded trees and makes `CalculateWeight` score -1 for a Sim with such a trait;
5582 counts the cases with the switch off too, and `WishTraitExcludeTable` reads the table.

### 5.8 Season branches never close (`wishseasonhh`)

In spring (`Baseline-BP-Spring`) tonight's runs offered Apply Holiday House Lights in every arm, and Build a Snowman,
Make a SnowAngel, Build An Igloo and Go Skating on a Pond [measured, 12-08]. The trees [verified, offline]: Winter Fun
is Is Born -> Winter Begins (hidden, `kSeasonStarted`, `IsWinterCheckFunction`) -> Wakeup after at least 5 hours
(hidden, repeating) -> the snow wishes; Holiday - Winter hangs off Winter Holiday Announced the same way, and Winter
Fun also off First Snow Day. Nothing removes the branch when the season ends, so after the first winter every
wake-up can offer winter wishes. `wishseasonhh` (default off, household) gives a visible wish the season of its
nearest season-start ancestor (the four `<Season> Begins`, `<Season> Holiday Announced`, First Snow Day, the festival
starts and visits, by primitive id) and makes `CalculateWeight` score -1 outside that season; 5583 counts the cases
with the switch off too. Repro `wishseason-check` (removed with the merge; queue `wish-season-trait-1208` is the record,
pinned to build `wish-engine-1208q`). Merged into `wishstalebranchhh` (§5.9) on 12-08: the four season
starts and the four holiday checks are state checks there, and the festival and First Snow Day nodes, which have none,
keep this id table as season gates.

### 5.9 Branch gates never close (`wishstalebranchhh`)

The season case (§5.8) is one of a class. Trees start branches on a state: a hidden node auto-satisfies once and its
children, often a repeating hidden hub, stay active for good. Offline [measured, 12-08]: 712 visible wishes sit under
a "Have X Trait" node (560 through a repeating hidden hub), 199 under a life stage (165), and more under relationship,
occult and job states. EA closes none of them when the state ends. Its only cleanups (`CancelWinterHolidayDreams` and
the other holidays, midlife crisis, teen mood swings) remove offered, shown and promised wishes of one tree but leave
the hidden hub listening [verified, decompiled]. EA does gate whole trees in one place: `ActiveDreamNode.RunCheckFunction`
makes every node of the midlife crisis, teen mood swing and four holiday trees `kBecomeActiveButNonVisible` while the
Sim lacks the tree's buff [verified, decompiled].

`wishstalebranchhh` (default off, household) applies that idea per branch. A gate is an ancestor whose state must
still hold for a wish below it to be offered:

- A hidden node whose EA check returns `kAutoSatisfy` exactly while a state holds (`WishEngineCore.StateGate`),
  re-tested on a throwaway node as EA's tree setup tests start nodes. The census
  (`docs/data/wish-gate-census.csv`) lists all 408 check functions on a hidden ancestor or root of a visible wish in
  the installed data, read in EA's code with helpers followed [verified, decompiled 12-08]. 112 never return
  `kAutoSatisfy`, so they record an event, not a state. Every one with a repeating hub below (the case that keeps
  offering) has a decision. Owner gates: the 89 trait checks (every check whose returns are all
  `HaveTraitHelperFunction`, listed by name because four have no trigger event in the data), the seasons and holidays,
  the owner's life stage, no job, boss, midlife crisis, enrolment, the university world, a horse, mummy, imaginary doll,
  n friends, a band, a party. Subject gates: the other Sim's age, friends, best friends, enemy, negative
  relationship, married, lives in my household, an occult type, having or lacking an object category. A subject gate
  is used only when every node from it down to the wish passes the subject on (`SubjectType` None or
  `InheritSubject`, as EA's `ActiveDreamNode` constructor does), so the wish's own subject is the gate's; otherwise the
  branch is left as EA leaves it. Left out on purpose: checks that hold at one moment (celebrity level n exactly, a
  first kiss, a flirty conversation), partner (EA counts an engaged or married Sim as not a partner) and states that
  never end (Is Born, skill levels, visits). A check not in the list, from EA or another mod, is never a gate:
  missing one keeps EA's behaviour. `kNotSupported` counts as open.
- A festival or First Snow Day node with no state check: held in its season (§5.8's id table).

Only ancestors up to the wish's first visible ancestor or start node count (that node itself still can be a gate: a
visible festival or First Snow Day node holds its branch in its season; state checks count on hidden nodes only). A
follow-up of a wish the Sim did is not gated by what held before: doing it can end the state (Join a career ends Have
no job, Buy a TV ends Have no TV). Offline [measured, 12-08]: of the visible wishes under a gate, 2,111 have only hidden
nodes between, 993 sit in such a follow-up chain, and 81 hang off a repeating hub below a visible wish (left ungated).
EA's `StartupTree` starts a start node on its own, whatever its ancestors (34 wishes below one). The same holds for a
one-time hidden event between the gate and the wish (not repeatable, waits for a trigger other than the next-heartbeat
glue) that can end the gate's state (`WishEngineCore.EventEndsGate`): it completed once, while the gate held, and the
wish reacts to that end, so the gate is skipped. Lost Friendship hangs Receive mean social, Lose a fight, Stop being
friends and their wishes (Be friends with $sim again, Win a fight) under "Be friends with $sim"; Parties EP3 hangs
Invite a Celebrity under Party I am at ends below "I am at a party"; Fired hangs its wish under Get fired below "have a
boss"; I'm a Teen hangs Have a great birthday party under Throw a birthday party below "becoming a teen". The table:
relationship gates end by a social, a mean social or a relationship change; party gates by the party's end or the
arrival; "have a boss" by leaving the job; "becoming a child / teen / elder" by the birthday party or the age change.
No event in the trees ends a season, a holiday, a trait or a life stage, so those gates stay above any event.
A repeating node above the event (a hub) re-creates it, so that cycle stays gated. Offline [measured, 12-08, `tn27`]: of
2,084 gated wish paths, 18 are left to EA this way and 2,066 stay gated. The first cut (`tn25`, builds 1208v-1208w)
skipped a gate above any one-time event: 232 paths, mostly wrong (a wake-up below Winter Begins, a purchase below a
trait); in `wish-rewind-1208i` its 5585 kept 4-17 new nodes per arm, all past "Wakeup after at least 5 hours" below
Winter Begins or Spring Holiday Announced [measured]. Social primitives without a `TriggerEvent` listen for
`kSocialInteraction` in game and count as events there; the offline count reads the data field only. A subject gate is left
open when the wish's subject is gone (none, dead, not contactable: EA's own subject checks decide) or of the other kind
(EA's constructor turns a Sim subject into an OutOfWorldSim one, or back, down a chain; a friendship check given the
other kind fails while the friendship holds) [verified, decompiled 12-08].

While a gate is closed, `ScoreChildren` throws a new node away (the `IsNodeAlreadyActive` hook, called only there and
before `Test`), wish or hidden node; a -1 from `CalculateWeight` would still activate a wish that has children, unseen
[verified, decompiled; review 12-08]. The hub stays, so the branch returns with the state (a trait regained, the next
winter). One cached ancestor walk per node; 5584 (state gates) and 5583 (season gates) count the
cases with the switch off too; `WishStaleBranchCheck` lists the selected Sim's active nodes under a closed gate.
Replaces `wishseasonhh` (12-08). Repro `wishstale-check`.

### 5.10 A follow-up's chance read off the wrong clock (`wishlifetimehh`)

`ActiveDreamNode.CalculateAdvertisement` scales a child's chance by how much of its parent's time is left. It picks the
timer by the child's `IsRepeatable` but reads the parent's `RepeatTime` and `mRepeatTimer`, or `SatisfyTime` and
`mTimeActive` [verified, decompiled], so a child whose repeat flag differs from its parent's is scaled by the wrong
clock, and the factor ((total - elapsed) / total) falls below 0 once the parent is past its time. `wishlifetimehh`
(default off, household) uses the parent's own repeat flag and keeps the factor in 0..1
(`WishEngineCore.FixedLifeFactor`); 5580 counts the scorings that differ, with the switch off too. Repro
`wishlifetime-check`.

### 5.11 A repeatable node keeps its count (`wishrepeatcounthh`)

A counting node adds to `ActiveDreamNode.InternalCount` in its feedback function and completes at `$n`
(`CountFeedbackFunction`, `CollectNGemsFeedbackFunction`, the tips and money functions: 89 of EA's feedback functions
write the count). When a repeatable node completes, `DreamsAndPromisesManager`'s update calls its `Reset` (at once, or
when it wakes from sleep), and `Reset` clears the promise, the debug flags, the repeat timer and the subject but not
`InternalCount` [verified, decompiled; simler90's core has the same code]. So once such a node has counted to `$n`, every
later event completes it again. In EA's data six repeatable counting nodes exist, all hidden hubs [measured, offline]:
"Collect $n Gems" (Gatherer, $n 15, no wait between repeats; Alchemy and the gem machine, $n 1), "Collect $n Dew" ($n 3),
"Earn $n in tips with your Laser Harp" ($n 5000), "Earn $n simoleons" (ServoBot trait chips, $n 100) and the dive well.
After the first round each fires its child wish on every gem, tip or payment instead of every `$n`. EA's own "in a row"
and "in a day" functions zero the count themselves when their streak breaks; nothing does after a repeat.
`wishrepeatcounthh` (default off, household) sets the count to 0 after EA's `Reset`; every `Reset` call follows a
completion, so no progress toward an unfinished `$n` is lost. EA's two money wishes (2004388412, 3609988628) keep their
count: it is a target set when the node is made. 5586 counts the counts zeroed, 5587 the counts kept with the switch off.
Repro `wishrepeatcount-check` (EA's generic counting wish, made with `DebugCreateOneOffDream`, run through
`RunFeedbackFunction`: three events, EA's `Reset`, one event).

### 5.12 A backwards skill range never scores its top (`wishskillfloorhh`)

`DreamNodeInstance.SkillScore` takes the best `SkillScoreHelper` result over the listed (or inherited) skills.
`SkillScoreHelper` scores a skill only when `SkillManager.GetSkillLevel` is above 0 (it is -1 for a skill not learned),
as `Interpolate(level, MaxSkills, MinSkills)` = (level - Min) / (Max - Min), clamped to 0..1 [verified, decompiled]. A
range with `MinSkills` above `MaxSkills` therefore scores lower levels higher, and EA's data uses that on purpose. 440
visible wishes have one [measured, offline]:
- 401 skill ladders with the zero check ("Improve at $skill" 2..1, 3..2 and so on: "at most level N");
- 20 weighted wishes ("Order pizza" 5..3 Cooking at a party, "Buy first $category" 10..1 Riding for horse objects);
- 19 that name level 0 as the best ("Train For Jumps" 3..0 Jumping, "Practice Hunting On Catnip Toy" 2..0, Charisma's
  "Practice speech" and "Meet $sim" 2..0 on waking up).

A skill at level 0 or not learned is never scored, so the top of each such range is out of reach. A horse that never
jumped gets no "Train For Jumps" from its skill weight (its advertisement stays at the minimum, 0), and a Sim who never
cooked does not prefer pizza. With the zero check, "2..0" admits only level 1, since level 2 scores 0. EA's own
`SkillManager.IsPlayerVisible` treats level 0 as not learned (it needs level 1), so the two are one case.

`wishskillfloorhh` (default off, household) scores a level of 0 or below as level 0, for a backwards range that is weight
only (the 20 weighted wishes) or whose best end is level 0 (the 19 "N..0" wishes): 39 visible wishes. A forward range
(where level 0 scores 0 anyway) and 0..0 stay EA's: 0..0 is EA's "has the skill at level 1 or more", as in "Write a novel"
for Book Worms or "Take a photo" in Egypt. The 401 zero-check ladders whose best end is level 1 or more ("Improve at
$skill 2..1": at most level 1) stay EA's too: their zero check gates on having the skill in the same way, and the first
build (12-09, `wish-engine-1209a`) that scored them opened "Improve at X" for every skill the Sim never learned (229 nodes
for the test Sim in `wishskillfloor-1209`); narrowed 2026-12-11. Counter 5609 (the case, either mode), errors in 5543. Repro
`wishskillfloor-check` (every backwards-range node scored for the selected Sim, off then on), queue `wishskillfloor-1209`.

Checked and clean in the same offline scan [measured]:
- no weight or chance changes in a byte cast (EA stores the six weights as `byte` and `NextDreamSelectionProbability` as a
  checked `byte`);
- the weights of every weighted visible wish add up to 100;
- no `MinAdvertisement` above `MaxAdvertisement`;
- every age, mood and relationship name parses;
- no visible "$n" wish has `InputNumber` 0;
- all 687 skill lists hold a skill.

Two content bugs found in the same scan belong to docs/923: eight wishes score a skill or career with no list and no
inherit, and the trait "Learn $skill" wishes have a zero check that contradicts their own check function.

### 5.13 M1 shadow (`wishdispatchshadow`)

Step 2 of §4, built 2026-12-11 in `WishDispatch.cs` (rules in `WishDispatchCore.cs`). Default off, counts and logs only:
nothing changes for any Sim, so the switch has no `hh`. Nothing is saved; the state is dropped at a world load and when the
switch goes off.

What it compares, per event that `EventTracker.ProcessEvent` dispatches:
- **EA side:** every call of `ActiveDreamNode.RunFeedbackFunction`, the callback of the node's own listener [verified,
  `ResetListener`: `EventTracker.AddListener(TriggerEvent, RunFeedbackFunction, owner or null)`].
- **Index side:** the active nodes (`mActiveNodes`) of the event actor's manager whose trigger is the event id, in add
  order, plus the third-party nodes (`IsSatisfiableByThirdParty`, EA's key 0) of every manager it knows. The index is
  taken when the event starts.

Hooks: one new swap, `DreamsAndPromisesManager.AddActiveNode(ActiveNodeBase)` (marks that manager's index for a lazy
rebuild; a removal is seen as a changed `mActiveNodes.Count` at the next use). The other two are shared, one patch per
method: EventCost's `EventTracker.ProcessEvent` hook opens and closes a frame per event, and Wishes86's
`RunFeedbackFunction` hook reports each EA call. A call finds its frame by the `Event` object, not by a stack, because
`ProcessEvent` can yield in the manager update it ends with. Cost with the switch off: one switch read per event and per
feedback call. The game's simler90 core differs from EA 1.67 in `ProcessEvent` only by two profile-hook calls around the
listener call; the three methods read here are otherwise the same.

Classes (counters 9208-9227):

| Slot | Class | Read as |
|---|---|---|
| 9208 | events compared | events with an index entry or an EA call |
| 9209, 9210, 9211 | EA calls, index calls, matches | the totals; M1 parity is 9209 = 9210 = 9211 |
| 9212 | duplicate call | one node called twice for one event (two listeners) |
| 9213 | late add | called, active in its manager, and the manager's nodes changed after the event started |
| 9214, 9215, 9216 | orphan: twin held, no twin, no manager | called, but not in its manager's active nodes (§4 step 0's split) |
| 9217 | **unexplained**: not in index | called, active, manager unchanged, and still not in the event's index |
| 9218 | index-only, not listening | not called, and M1 would not call it either: no listener, completed, left the manager during the event, or another target |
| 9219 | index-only, lost listener | active node whose listener `EventTracker` no longer holds (dropped after a throw) |
| 9220 | index-only, other actor key | its listener is filed under another actor than the event's |
| 9221 | **unexplained**: uncalled | registered for this event and actor, and not called |
| 9222 | order, repeatable re-armed | EA's order differs from add order, and is the same without the repeatable nodes (`Reset` re-adds their listener at the end) |
| 9223 | **unexplained**: order | any other order difference (own nodes only; third-party order is not compared) |
| 9224 | errors | exceptions in the shadow |
| 9225, 9226, 9227 | calls outside a dispatch, index rebuilds, frames dropped | bookkeeping |

`Ts3Fixes.Fixes.WishDispatchShadowCheck` (reflect_call) answers one line: the switch, the listener totals now (all
`EventTracker` listeners, wish-node listeners, those whose node is not in its manager's index) against the index now
(managers, active wish nodes, those with a listener, and the listeners M1 would need: one per manager and event id plus one
per third-party event id), every counter, up to five examples per class (primitive / event / cause), and the verdict:
`MATCH` = events compared and 0 in 9217, 9221, 9223 and 9224; `DIFF` = any of those above 0; `NO CASE` = 9208 is 0. The
check also makes every manager that has a listener known to the shared third-party index, so the repro reads it once before
the run. Repro `wishdispatchshadow-check` (Baseline-BP-Spring, 10 min ultra). Self-check: `node
tools/selftest/wishengine/run.ts`.

Limits: the index-only classes are judged when `ProcessEvent` returns, after the manager updates EA drains there, so a node
the update removed reads as "not listening"; a listener waiting in `EventTracker.mAddList` reads as "lost listener".

### 5.16 M1 live (`wishdispatchhh`)

Step 3 of §4, built 2026-12-12 in `WishDispatchLive.cs` (list rules in `WishDispatchCore.cs`). Default off. Nothing is
saved that EA does not save; the state is dropped when the world changes and rebuilt or handed back when the switch
changes.

**What EA does** [verified, decompiled core of the test game]:
- `ActiveDreamNode.ResetListener` is the only place a wish node gets its listener: it calls `RemoveListenerFromTracker`,
  then `EventTracker.AddListener(trigger, RunFeedbackFunction, owner)`, with no owner for a third-party primitive. Its
  callers are `ActivateListener`, `Reset(true)` (the constructor, a repeatable node that returns, a sleeping node that
  wakes) and `OnLoadFixup`. `ActiveTimerNode` has no listener (an alarm; its two listener methods are empty).
- The node reads its own state through the listener object: `IsComplete` is the listener's `IsCompleted`,
  `CompletionEvent` is the listener's, `RunFeedbackFunction` sets it on success. The object is saved with the node. After
  a load, a manager's `OnLoadFixup` walks `mActiveNodes` in order, and each node re-arms when it has a listener object
  and that object has an owner or the primitive is third-party. The tracker itself is new in every world.
- `EventTracker` files a listener by event id and by key (the owner's object id, 0 without an owner).
  `ProcessEvent` runs the list of the event's actor first and the key-0 list second. For each list it takes the count
  once and calls the listeners up to that count: `DoesEventApply` (event id and target), then `ProcessEvent`. A `Remove`
  answer sets the listener's `CompletionEvent` and removes it. Any exception removes it.
- While a list is being dispatched (also by an outer event), every add to it and every remove from it waits, and is
  applied right after the loop of the dispatch that leaves the list idle: adds first, then removes. So a listener
  removed during the loop is still called later in that loop, and a listener added during it is not called for that
  event.
- `EventTracker.RemoveSimReferences` (at `Sim.Dispose`) drops every list filed under that Sim.

**What the switch does:**
- Two new swaps, `ResetListener` and `RemoveListenerFromTracker` of `ActiveDreamNode` (neither has an inlined shape,
  docs/293 [inferred from their bodies; the layout guard decides at install]). Both swap or neither.
- `ResetListener`, switch on: the node gets the same object EA would make (a `DelegateListener` on its
  `RunFeedbackFunction`, same event, same owner rule), but the object goes into an index, not into the tracker: one list
  per (event id, key), key 0 shared by all third-party nodes. So `mEventListener` is set exactly when EA sets it, and
  every reader of the node's state, a save and a load without the mod see what EA would leave.
- The tracker holds one listener per list, keyed like the nodes of that list. It is added with the first node and
  removed when the list is empty. On an event it runs EA's loop over its list (`WishDispatchCore.Dispatch`): count taken
  once, `DoesEventApply`, the listener's `ProcessEvent` (the node's `RunFeedbackFunction`, so `sFeedbackWrapper` and the
  `wishfeedbackkeep` hook run as before), `Remove` sets `CompletionEvent` and takes the listener out, any exception takes
  it out. `wishfeedbackkeep` (docs/623 §2) answers Keep inside `RunFeedbackFunction`, before the exception reaches the
  loop, so its rule holds unchanged [verified in code].
- Edits wait as EA's do. A list is busy while the tracker dispatches the tracker list that holds its one listener (read
  from `EventTracker.mActiveList`), and while its own loop runs. Waiting edits are applied, adds first, at the next edit
  of that list and at both ends of every `ProcessEvent` (through EventCost's hook) once the list is idle. The end hook is
  needed: a nested event that ends must leave its lists settled before the outer event reaches them (found by the
  parity test).
- `RemoveListenerFromTracker`, node in the index: taken out (waiting if busy) and the field cleared, as EA.
- **Orphans are not called.** A listening node that its owner's manager does not hold in `mActiveNodes` (judged
  every 4096 events in one pass over the index; until then it is called, as EA calls it) is skipped and stays in the
  index. Not judged: a listener its node released during this same dispatch
  (EA still calls it in that loop), and a node whose owner has no manager (EA's `RunFeedbackFunction` answers `Remove`
  for it, which stays EA's cleanup).
- Switch on at run time: every tracker listener that is its node's current listener, filed under its current key, moves
  to the index in the tracker's order. Switch off: every indexed listener goes back with `EventTracker.AddListener`, the
  same object, list by list in index order. A new `EventTracker` (another world) drops the index.
- A list whose tracker listener is gone (`RemoveSimReferences`) is dropped, checked every 4,096 events and at the next
  add: its nodes keep their listener object and are not listening, as under EA.

**Parity rules, and where it is not exact:**
- Same nodes, same order inside one list, same answers, same edit timing [verified offline: the parity test drives a
  model of the tracker with one listener per node and the same model with one listener per list through 40 scripted runs
  with removes, throws, re-arms, edits inside a dispatch and nested events; the call logs are equal].
- Not the same [verified in code]: listeners that are not wish nodes are no longer interleaved with wish nodes on one
  (event, key) list. All wish nodes of a list fire at the place of its one tracker listener, which is the place of the
  first node added since the list was last empty (the end of the list after a switch change).
- Not the same: orphans (above). First shadow run: 88 of 457,581 calls [measured, §Status 12-12].
- Not the same: a listener that is already completed is taken out uncalled. EA would call it again only in a nested
  dispatch of its own list. This also covers `EventListener.ForceComplete`, which removes from the tracker only.
- Not the same: a node that leaves `mActiveNodes` during a dispatch without `RemoveListenerFromTracker` is an orphan at
  once; EA calls it for that event [inferred: no such path seen in `DreamsAndPromisesManager`; `RemoveActiveNode` removes
  the listener].
- The simler90 core's two profile-hook calls around each listener call are made once per list, around the tracker
  listener, not per node.
- A listener waiting in `EventTracker.mAddList` when the switch goes on stays EA's until its node re-arms.

**Why `hh`:** an orphan no longer completes unseen, so the children it would roll, for a household Sim too, are not
rolled. Everything else is meant to be the same wishes.

**What changes in cost:** one `EventListener` per (manager, event) and per third-party event in the tracker, not one per
node (first shadow run: 502 against 2,772 [measured]); the tracker's lists are no longer edited on every arm and release.
Per call there is one orphan test more (two dictionary reads and a scan of the manager's nodes for that event).

**Readers of `mEventListener`.** The field is non-null exactly when EA's is, so `wishfeedbackkeep` (Wishes86.cs),
`dreamrootorphan` / `blogorphan` (WishListenerFixes.cs, which also call `RemoveListenerFromTracker`: through the new
hook) and the census' `no_listener` need no change. Code that asks whether the listener is in the tracker does:
`Fixes.WvListening` (tracker or index) for the shadow's "lost listener" class; `dreamnodedeadsim` (DeadSimHolders.cs) and
the leak census `events.dream_listeners` (ts3agent, new field `m1_indexed`) also walk the indexed listeners
(`Fixes.WishDispatchLiveListeners`). The shadow does not compare while live is on (9257 counts the events). DreamCleanup,
`timeralarmleak` and AutShadowChaLists do not read the field or the tracker's wish listeners [verified, grep].

Counters 9240-9259:

| Slot | Counts |
|---|---|
| 9240, 9241 | nodes indexed; nodes taken out by `RemoveListenerFromTracker` |
| 9242, 9243 | manager (tracker) listeners added, removed |
| 9244, 9245, 9246 | list dispatches; node calls; `Remove` results |
| 9247 | exceptions that reached the loop: listener dropped (EA's rule). Kept ones are `wishfeedbackkeep`'s 3525 |
| 9248 | orphan calls avoided |
| 9249 | listener skipped: the event is for another target |
| 9250, 9251 | switch-on migrations; listeners moved to the index |
| 9252, 9253 | switch-off migrations; listeners moved back to EA |
| 9254 | listeners left with EA at a switch-on (stale second listener, owner without an id, completed) |
| 9255 | lists that had to wait with an edit |
| 9256 | lists dropped because the tracker dropped their listener |
| 9257 | shadow events skipped while live |
| 9258 | errors |
| 9259 | state drops (new `EventTracker` with a non-empty index) |

`Ts3Fixes.Fixes.WishDispatchLiveCheck` (reflect_call): `state` prints the switch, the tracker's listeners, the wish-node
listeners still in the tracker, the indexed nodes, their sum (the listening nodes), the manager listeners and the
counters. `probe` sends one real event, the trigger of a listening wish of the selected Sim that only wish nodes listen
to, with the feedback wrapper swapped for one that notes the node and answers "not yet" (nothing completes), and prints
`verdict: EA` (switch off: EA's listeners called the node, none through the index), `verdict: INDEX` (switch on: every
call through the index, the same nodes in the same order as the off run without its orphans), `verdict: DIFF` or
`verdict: NO CASE`. Repro `wishdispatchlive-check`. Self-check: `node tools/selftest/wishengine/run.ts`.

Limits: the probe event also reaches `LifeEventManager` and the dynamic-challenge test hook, as any event; the orphan
test trusts the shadow's index, which follows `AddActiveNode` and the count of `mActiveNodes`.

### 5.17 M5 (`wishupdatetaskhh`)

Step 8 of §4, built 2026-12-12 in `WishUpdateTask.cs` (rules in `WishUpdateTaskCore.cs`), ahead of steps 4-7: it needs
nothing from them. Default off. Nothing is saved. No new swap: the seam rides on EventCost's `EventTracker.ProcessEvent`
hook, the one M1 uses.

**What EA does** [verified, decompiled core of the test game, with a field and call cross-reference of its three
script DLLs]:
- `ProcessEvent` runs the listeners of the event's actor, then the key-0 list. Then, in every call, when the static
  `EventTracker.sCurrentlyUpdatingDreamsAndPromisesManagers` is false: flag on, and while
  `DreamsAndPromisesManager.sNeedToUpdateList` is not empty, `[0].Update()` then `Remove([0])`; flag off in a `finally`.
  Then `LifeEventManager.SendLifeEvent` and the dynamic-challenge hook. So `Update` (`ScoreChildren`,
  `SelectDreamsToDisplay`, `OnCompletion`) runs on the task that sent the event, and it can yield there
  (`OnCompletion` reaches `Simulator.Sleep`, docs/data/swap-stack-audit.csv).
- The flag has one reader and one writer: `ProcessEvent`. Nothing else in the core or in simler90Extras reads it, so
  setting it during the listeners changes no other code path.
- `Update` has one caller: that drain. Nothing else drains the list.
- The list has four users: its static initializer, the drain, `SetToUpdate` (sets `mFullUpdate` /
  `mShouldRefreshOnUpdate`, adds the manager unless it is listed) and `NeedsUpdate`: true 30 sim-minutes after the last
  full update, or when the manager is listed. `Autonomy.Update` reads it after its `kSimHeartbeat` and
  `kDnPSynchronizeEvent` and then calls `SetToUpdate(fullUpdate: true)`. Under EA the manager is not listed at that
  point (both events have drained), except inside a drain. So a seam that leaves managers in EA's list after an event
  would turn partial updates into full ones (timers, time-outs, the 30-minute cadence).
- Neither the flag nor the list is saved, and no world start or shutdown code touches them. `mCompletedNodes` (the
  nodes a partial update will process) is saved with the manager.
- `LifeEventManager` and the dynamic-challenge hook do not read a wish manager [verified by the call cross-reference:
  they use `NodeSubject` helpers only], so they do not depend on running after the update.

**What the switch does:**
- An event that starts while no drain runs sets the flag itself (a mask) and clears it when it ends, so EA's tail
  skips its drain. Events can overlap (a listener that yields): masks are counted, and the flag stays up until the last
  one ends.
- When the event ends, the managers in EA's list move to a waiting list, oldest request first, one entry per manager.
  EA's list is empty between events, as after EA's own drain, so `NeedsUpdate` answers as under EA.
- The first event that leaves a manager waiting starts one `LoopTask`. On the next simulator tick it puts the waiting
  managers back at the front of EA's list and runs EA's loop over it with the flag on: `[0].Update()`,
  `Remove([0])`. `Update` is called through its hook, and `wishupdatelost` now asks this file whether a drain (EA's
  or the task's, not a mask) is running, so a request made inside `Update` is kept or lost exactly as in EA's drain;
  `dnpupdateguard` swallows a throwing `Update` as before. Without the guard the exception ends the task's drain, the
  flag is restored and the manager stays first in EA's list, as under EA; the next event hands it to a new task.
- Inside a drain (EA's or the task's) no event takes a mask or drains: the running drain serves the list, as EA.
- Switch off: the next event voids every mask, gives the waiting managers back to the front of EA's list, and its own
  tail drains them. A task still on its way finds nothing.
- A new `EventTracker` (another world) drops the waiting list and clears the flag if a mask or the task's drain held
  it. A task destroyed before it ran is started again by the next event; a task destroyed inside a yielding `Update`
  is noticed by the next event (its drain is declared over).

**What changes for the game, and what is not checked yet:**
- The same managers get the same updates in the same order; several events of one tick that ask for the same manager
  get one update, not one each [verified offline: 40 scripted runs against a model of EA's drain, with nested events,
  requests and events inside `Update`, `wishupdatelost` on and off].
- Wish state lags the event by one tick: a completed wish is scored, rewarded and taken off the panel on the next
  tick. Readers in that tick see the old state (`MidlifeCrisisManager.UpdateCrisisType`, `IdleManager.ChooseBalloon`,
  `Career.GetDreamsAndPromisesJobWithLocation`, the panel). A player can promise a wish in the tick in which it
  completed [inferred: `PromiseDream` does not test `IsComplete`].
- `OnSelectedSimChanged` asks for a full update with a refresh: the panel of a newly selected Sim is refreshed one
  tick later. If tasks do not run while the game is paused, it waits for the clock [inferred that they run].
- A save between the event and the task holds the completed nodes (`mCompletedNodes`), not the request; the next
  update of that manager processes them [inferred: at the latest `NeedsUpdate`'s 30 minutes].
- A save made while the task is inside a yielding `Update` does not hold that stack; EA's drain is part of the
  sender's saved stack [inferred, not tested].
- A Sim destroyed in the tick between the event and the task is updated after its dispose. EA has the same window for
  a `SetToUpdate` made outside an event. `dnpupdateguard` (default on) covers a throw.
- Third-party code that reads the flag would see it set during listeners [not checked: no mod DLL was read].
- `WishUpdateLostCheck` needs this switch off (it expects the update inside its own event).

Counters 9260-9281:

| Slot | Counts |
|---|---|
| 9260, 9261, 9262 | events that left managers for the task; managers moved to the waiting list; requests merged (already waiting) |
| 9263, 9264, 9265 | tasks started; tasks run; managers updated by the task |
| 9266 | re-requests kept inside a task drain (`wishupdatelost`'s 3534 while the task drains) |
| 9267 | longest list at the start of a task drain |
| 9268 | `Update` exceptions that ended a task drain (with `dnpupdateguard` on they stay in 2266) |
| 9269 | waiting managers handed to a drain that was already running |
| 9270, 9271 | waiting managers given back to EA at a switch off; masks voided there |
| 9272 | flag restores at a new world |
| 9273 | events passed through because a drain was running |
| 9274 | longest waiting list |
| 9275 | probes |
| 9276, 9277 | tasks destroyed before they ran, started again; task drains lost (task destroyed inside `Update`) |
| 9278 | errors |
| 9279 | state drops (new `EventTracker` with something held) |
| 9280 | log only: listener calls a waiting re-arm missed, an upper bound (events in the gap whose id and key match a completed repeatable wish with no repeat wait; EA's `Update` re-arms it inside the event's tail; `DoesEventApply` and `IsNotSpecialCaseNode` not asked) |
| 9281 | log only: re-arming wishes waiting at task drains (sum) |

`Ts3Fixes.Fixes.WishUpdateTaskCheck` (reflect_call): `state` prints the switch, masks, waiting managers, the task, EA's
flag and list length, and the counters. `probe` lets a test manager of its own (no listeners, no nodes) ask for an
update and sends one `kEventNone`: `verdict: EA` (switch off: updated inside the event), `verdict: PENDING` (switch on:
not updated inside the event, waiting), and on the next call, which sends nothing, `verdict: TASK` (updated once by
the task, with the simulator ticks in between); `verdict: DIFF` or `verdict: NO CASE` otherwise. Repro
`wishupdatetask-check`. Self-check: `node tools/selftest/wishengine/run.ts`.

## 6. Measure first

- **Q1:** what the 654 orphans are (step 0, queued).
- **Q2:** purged wishes per Sim per day, and how many later complete unseen and roll children. Counters 5548-5550 (left
  the offered list unpromised: retire-eligible, kept for children, kept as repeatable) and 5552-5553 (unseen completions
  of a wish past its `DisplayTime`, and those that roll children) count with `wishretirehh` off (built, queued with the
  `wishweight-check` job).
- **Q3:** the slate window: one Sim tick, one event burst, or one game hour. Decide from Q2 and the census. With it, how
  much the oldest-first panel costs: counters 5554-5557 (built, log only, the active Sim) count offered wishes that leave
  without ever being shown against those shown first, and the sim-minutes a shown wish waited before its first showing.
- **Q4:** per household Sim, active nodes made by potential start functions, by function. Needed before §5 item 4.
  Census keys `start <function>` (queued with step 0).
- **Q5:** per Sim, active nodes per (event, check) group, to size §5 item 2. Census keys `evcheck groups`,
  `evcheck nodes in groups of 2+` and `evcheck largest <event>|<check>` (queued with step 0).
- **Q6:** how many offered wishes tie to the Sim's traits, live: `Fixes.WishTraitShare` (tree / gate / plain), read at
  each census. The baseline any trait rule (§5.2) is measured against.

## Status

- 2026-12-07: plan written; §5 counted offline; M6 (`tools/wish-tree-audit.ts`, self-check) built and run once (§5.1).
- 2026-12-07: `wishweightscalehh` built, default off, NOT RUN (§5.1).
- 2026-12-07: M2 built as `wishretirehh` (counters 5547-5553), default off, NOT RUN. It shares WishListenerFixes' `WlMgr`
  Update hook: before EA's Update it copies the offered list (`mDreamNodes`) and counts unseen completions; after it, each
  wish that left the list is sorted by `WishEngineCore.LeftPanel`. Still offered, promised, completed, inactive or hidden:
  untouched. Non-promise-link children: kept (a chain). Repeatable: kept (EA's sleep and return). Otherwise, with the
  switch on, EA's `RemoveActiveNode` (the same path EA uses for completed and timed-out nodes). Only removals inside
  Update are seen; the purge and the exact-match swap both run there. Offline self-check 18/18.
  Dropped picks (M2's third case): a hook on `SelectDreamsToDisplay` (EA's `Update`, `PartialUpdate` and `PromiseDream`
  call it) copies the scored lists before EA picks; after, a scored wish that is not selected, has left its list (only the
  drop removes) and has no children is a dropped pick (`WishEngineCore.DroppedPick`): 5558 removed with the switch on,
  5559 counted with it off. Self-check 23/23. Built after the `wish-census-1207` package, so that run does not count it.
- 2026-12-07: `wish-census-1207` ran, nothing learned. The census job was killed at 45.9 min, in its last wait, by an
  unrequested mode exit (household Angelista to none, after an acting-career dialog). Its three censuses that ran are
  lost: the step log keeps 160 chars of each answer. `bp-wishweight-1` (both switches off 10 min, on 10 min, off) PASS
  with 0 script errors, but its counters were cut the same way. Fixed for the rerun (`wish-engine-1207c`): each census
  prints its whole `events` section, the last wait is 5 min, and `Fixes.WishEngineCounters` (reflect_call) prints
  5541-5559 after each census and each A/B phase. Step 0 built in ts3agent (`LcOrphanKey`, log only), repro `wish-census`, queue
  `wish-census-1207`: NOT RUN.
- 2026-12-07: `wish-engine-1207c` measured nothing: our own dropped-pick hook stopped the wish engine. Live reads in
  `bp-wishcensus-2`: the 3 managers sat in `sNeedToUpdateList`, EA's `Update` never started (`mFullUpdate` stayed true,
  `mLastUpdateTime` frozen), `EventTracker.mActiveList` held 19817 copies of the `kMadeMoneyBartending` list (+55/s),
  and `switch_household` threw TargetInvocationException. A probe on `ProcessEvent` (queue `eventstack-1207`) showed the
  cause: MissingMethodException "Method not found: DreamsAndPromisesManager.SelectDreamsToDisplay". The hook took an
  `object` where EA's method takes `Dictionary<Event, List<ScoredNode>>`, and once swapped EA's callers could no longer
  call it [verified: only that hook touches the method; the wishcontent build without it updates normally, W86 drain
  check 2 updates, the active manager's time advancing]. The exception got past every catch, the check's own too, so
  `ProcessEvent` never reached its `Pop` [inferred]. Removed the hook (5558-5559 unused); the probe and its pop switch
  are reverted (no trigger without that hook). Rule: never patch a method whose parameter is a generic of an EA private
  type with an `object` stand-in. The t0 censuses (taken at load) stand; every later count and the wish A/Bs of
  `wish-census-1207` and `wish-engine-1207c` are void and rerun on build `wish-engine-1207e`. M6 has a new pattern, C7:
  a liking weight or zero check with no relationship types (docs/923 §1), counted as `liking_no_types`: NOT RUN.
- 2026-12-08 (night): M6 has two trait patterns, C8 (trait root without a trigger) and C9 (a wish that contradicts its
  trait root), and `Node` keeps each node's traits; self-check ok. Run on EA's trees offline: C8 4, C9 19 (§5.1).
  `tools/wish-pick-model.ts` added (self-check ok) and §5.2 written: trait reactivity is decided by the trees, not by
  the weight formula. `wish-engine-1207e` (both A/Bs and the census) is running.
- 2026-12-08 (night): `wish-engine-1207e`'s A/B (`bp-wishpick-3`) was killed in its on phase by household Angelista ->
  none at sim day 21, the end of the save's household after five ultra-speed days; `wish-census-1207` ended the same way
  [inferred: an old-age death; the census job of 1207e passed day 22 with the household alive, so it is not a fixed
  date]. `wishweight-check` and `wish-census` now turn aging off first. Trait reactivity live (Q6):
  `Fixes.WishTraitShare` sorts each Sim's offered wishes into "tree" (under a trait root), "gate" (requires a trait
  the Sim has) and "plain"; both repros read it after each counters step. Rerun as queue `wish-engine-1208a` (build
  `wish-engine-1208a`, the 1207e switches plus that read): NOT RUN.
- 2026-12-08 03:00: `wish-engine-1208b` (`bp-wishpick-5`, aging off) lost the household again in its on phase (household
  Angelista -> none at +876 s), so the old-age reading above is wrong for these runs. A death census (every urnstone's
  death type, read in a later run on the same save) shows Tiara Angelista dead of `Starve`, at about 8 game
  days of ultra speed; the save already holds Tatiana Angelista's `Starve` urnstone [measured]. Why the Sims do not eat
  is not traced. Repros on this save that run more than about 5 game days now top up Hunger in every phase. Tally of
  `bp-wishpick-5` (alarm, 10 sim-minutes): off phase tree 2, gate 0, plain 69 (tied 2%); on phase (`wishweightscalehh`,
  `wishretirehh`) tree 0, gate 0, plain 14, cut short by the deaths [measured, 2 Sims]. Rerun: NOT RUN.
- 2026-12-08 04:58: `wish-engine-1208c` (`bp-wishpick-6`, Baseline-BP-Spring, aging off, Hunger topped up, 10 min of
  ultra speed per phase) PASS, household alive, 0 script errors [measured]. Off phase (both switches off): 50 new offers,
  tree 0, gate 0; 24 gated nodes with no weights scored (5542), 36 wishes left the offered list unpromised and would
  have been retired (5548), 18 unseen completions (5552, 11 rolling children). On phase (`wishweightscalehh`,
  `wishretirehh`): 29 new offers, tree 3 (10%); 23 nodes given weight 1 (5541), 21 wishes retired (5547), errors 0
  (5543, 5551). Panel (active Sim): 26 wishes shown for the first time, 1 left the list unseen (5554). Both switches'
  live paths work. The on phase made fewer new offers (29 against 50); another run on this save showed the same drop in
  their second phase, so it is not yet read as an effect of the switches [inferred: needs the reverse order].
- 2026-12-08 06:06: `wish-engine-1208d` (`bp-wishpick-7`, the same A/B with the switches on first) PASS, household alive
  [measured]. On phase: 68 new offers, 29 distinct, tree 0; 5541 38, 5547 57 retired, errors 0. Off phase: 37 offers,
  31 distinct, tree 2; 5542 33, 5548 29. With 1208c: the first phase makes more offers in either order (50 and 68
  against 29 and 37), so the count drop is the phase order, not the switches. But the switches' first phase repeats
  far more: one custom-content wish ("Do Some Spring Cleaning", from a CC tree) was offered 11 times and "Get first
  $category" 7 times, where every other phase has at most 4 of one wish (distinct per offer 0.43 against 0.64-0.84).
  Likely `wishretirehh` [inferred]: a retired wish leaves the active list, so a parent that repeats makes it again as
  a new offer, where EA keeps the old node active and `IsNodeAlreadyActive` throws the new one away. If it holds, M2
  needs a rule against re-offering a just-retired wish (by primitive and subject, for some sim-hours) before it can
  be a default. Not built.
- 2026-12-08 07:08: `wish-engine-1208e` (`bp-wishpick-8`, off first, counter 5558: a wish offered again within a sim-day
  of leaving the list as a retire case) PASS [measured]. Off: 54 new offers, 43 retire cases kept (5548), 1 offered
  again (5558). On: 29 offers, 23 retired (5547), 0 offered again; errors 0; no wish more than 3 times in either phase.
  So the repeats of 06:06 are not reproduced: one custom-content wish in one phase, not a retire effect shown. The
  re-offer rule stays unbuilt unless 5558 rises with the switch on in a longer run.
- 2026-12-08 08:35: `wish-rewind-1208` (BP, rewind arms: every arm 10 min of ultra speed from one snapshot taken after
  the load, so both arms start from the same Sim state; off, on, on, off). off-1 PASS: 28 new offers, 22 distinct,
  5558 0. on-1 (`wishretirehh`, rewound in 4.4 s) PASS: 34 new offers, 38 retired (5547), 5558 14: a retired wish
  offered again within a sim-day, the custom-content "Do Some Spring Cleaning" 9 times [measured]. So the 06:06 reading
  holds once the start state is the same: removing the node lets a repeating parent make the same wish again at once,
  where EA's kept copy makes `IsNodeAlreadyActive` throw the new one away. Fix (`wish-engine-1208j`): a retire case
  loses only its listener. The node stays active until EA's full Update times it out (`SatisfyTime`, the retest alarm),
  so it still blocks its own re-offer and can no longer complete unseen. No new timer. Test: `wish-rewind-1208b`, the
  same ABBA with 1208j.
  The other two arms (08:55) agree: on-2 41 offers, 5558 7 ("Spring Cleaning" 8 times); off-2 44 offers, 5558 1. Three
  rewinds of 4.2 s, 0 refused. Arms from one snapshot still differ a lot (off 28 and 44 offers), so offer counts need
  more arms than this. Unseen completions (5552) do not drop in 10-minute arms (on 16 and 18, off 18 and 19): most
  likely they come from leftovers already in the snapshot, which a retire never touches [inferred].
- 2026-12-08 09:38: `wish-rewind-1208b` (the same ABBA with `wish-engine-1208j`: a retire case loses only its listener)
  PASS, 4 of 4, three rewinds of about 4.1 s, 0 refused [measured, 2 Sims, 10 min an arm]:

  | arm | new offers | re-offered within a sim-day (5558) | unseen completions (5552) | retired (5547) |
  |---|---|---|---|---|
  | off-1 | 37 | 1 | 25 | 0 |
  | on-1 | 33 | 1 | 8 | 40 |
  | on-2 | 30 | 3 | 19 | 33 |
  | off-2 | 39 | 2 | 23 | 0 |

  The re-offer loop is gone: on 4 against off 3, where the old retire had 21 against 1; no wish more than 3 times in
  an arm. Unseen completions fall with the switch on (27 against 48), errors 0 (5543, 5551). Two arms each, so the
  offer counts (63 against 76) are read as noise for now.
  EA's draw history in the same arms (from `WishTraitShare`): 239 draws, 119 with two or more wishes (largest 12);
  10 draws held a trait-tied wish (10 wishes) and it won 7, close to the 79% of §5.2's model. So one draw per event
  is not what keeps traits out: trait wishes reach about 4% of draws. 42-44% of completed parents roll "no children
  shown". Of 7,625 thrown-away children, 713 hit an unseen leftover copy (EA's duplicate block, kept by the new
  retire), 297 a hidden copy, 8 an offered copy, and 6,607 had no copy (their own test failed). Busiest hidden parents
  of new offers: coming home from work, waking after 5 hours, seeing a Sim or pet, heartbeat checks (temperature, fun),
  meeting up, going to work.
- 2026-12-08 10:40: §5.4 found offline (58 visible wishes never offered: gate-only trait lists score 0). Built
  `wishtraitgatehh` (`wish-engine-1208k`), selftest 28/28, swap audit and fix-repro check ok; queue `wish-traitgate-1208`.
  The switches `wishweightscalehh`, `wishretirehh` and `wishtraitgatehh` are now in the agent's names list.
- 2026-12-08 10:09: `wish-traitgate-1208` (`bp-traitgate-1`, fresh load, no play) PASS [measured]: 119 gate-only trait
  nodes loaded, the selected Sim (Tiara Angelista) fails a gate on 80; the 39 she passes score 0 with `wishtraitgatehh`
  off (skinny dip, the werewolf curse, "Become a $OccultType", ...) and 1 with it on; errors 0 (5543).
- 2026-12-08 10:30: `wishretirehh` again. 7,643 of 7,708 visible wishes have `SatisfactionTime` 0, and EA times out only
  a node with a `SatisfactionTime` [verified, `ActiveDreamNode.Update`], so a muted wish would stay forever and block its
  own re-offer for the session (likely why the on arms of 1208b made fewer offers, 63 against 76 [inferred]). Now a
  muted wish is removed after 24 sim-hours (`kWeMutedHours`; `WishEngineCounters` reads the removals). Build
  `wish-engine-1208l`.
- 2026-12-08 10:30: `CalculateAdvertisement` checked offline [measured]: it picks the lifetime branch by the child's
  `Repeatable` but reads the parent's timers. For 6,721 visible children both give factor 1 and 759 decay by the
  parent's active time either way; 228 differ: 188 decay where the parent's own flag gives 1, 40 the other way.
  The draw history now reads the factor live (computed, below 1, 0.5 or less, 0 or less, and the mixed cases).
- 2026-12-08 17:25: `wish-rewind-1208f` (build `wish-engine-1208s`, the gate model with seasons merged, rewind ABBA, 4 arms
  of 10-12 min ultra in spring) PASS [measured]: off arms offered winter wishes (Apply Holiday House Lights x2; x2 plus
  Make a SnowAngel and Build An Igloo), on arms none; 12-15 closed-gate scorings per arm (5564, all Winter Begins), 5563
  0, errors 0 (5543, 5551). 29-37 of 1,268-1,360 active nodes sat under a closed gate.
- 2026-12-08 17:40: review of the wish switches (an independent reviewer, each finding checked in EA's code), build
  `wish-engine-1208u`:
  - `wishretirehh` muted a wish by removing its listener and kept the node a sim-day in a static list. EA saves the node
    without its listener and restores one on load only when `mEventListener` was set (`ActiveDreamNode.OnLoadFixup`), and
    the static list is gone after a reload, so a muted wish stayed active for good and blocked its own re-offer. Now the
    wish is removed with `RemoveActiveNode` and the `IsNodeAlreadyActive` hook throws away a new copy (same node and
    subject, EA's own match) for a sim-day; the cooldown is not saved.
  - `wishstalebranchhh` scored -1 in `CalculateWeight`, but `ScoreChildren` still activates a visible child with weight
    0 or less that has children, unseen. The gate moved to the `IsNodeAlreadyActive` hook (§5.9): wishes and hidden nodes
    under a closed gate are thrown away, as for an active copy. The walk stops at the first visible ancestor and at a start
    node; a subject gate is left open for a gone subject or one EA turned into the other Sim kind (§5.9).
  - An exception in `wishtraitexcludehh`'s count no longer skips `wishweightscalehh` in the same hook.
  - `wishpanelfillhh` refills after EA's own `DreamsAndPromisesModel.Singleton` check; it runs after partial Updates too.
  - Docs: §5.10 for `wishlifetimehh` (was cited as §5.4), the holiday checks are state gates (§5.8-5.9).
- 2026-12-08 18:25: `wish-rewind-1208g` (build `wish-engine-1208u`) PASS [measured]: on arms offered no winter wishes,
  off arms 3 and 2; errors 0. New nodes thrown away under a closed gate per arm (5564): off 85 and 66, on 49 and 51,
  mostly "Be friends with $sim" (34-54) and Winter Begins (11-24). Reading the trees under the friendship gate found
  Lost Friendship (§5.9): its wishes react to a friend's mean social, which can end the friendship the gate checks. Fixed
  in the next build: a one-time hidden event between gate and wish ends the gate's reach (232 of 2,084 paths offline).
- 2026-12-08 19:10: `wish-rewind-1208h` (build `wish-engine-1208v`, with that event rule) PASS 4/4 [measured]: errors
  0 (5543, 5551, 5563); winter wishes offered only in the off arms (Have a Snowball Fight x2; Apply Holiday House Lights
  x2 and Build An Igloo x2), none in the on arms. 5564 per arm: off 61 and 63, on 64 and 57; the top gates in all arms
  are the hidden "Be friends with $sim" (52-54) and Winter Begins (5-11). The logs name gates, not the wishes kept by the
  event rule, so its effect in game is not measured; the offline count (§5.9) stands [modelled].
- 2026-12-08 19:40: counters 5560-5564 renumbered to 5580-5584 (PR #1013 holds 5560-5566; the entries above use the old
  numbers). New 5585: new nodes no gate closed that lie past a one-time event below a gate that is closed now, the nodes
  the event rule keeps; `WishStaleBranchCheck` names them (closed gate < event).
- 2026-12-08 19:55: simler90's Gameplay Core Mod UPDATE242 (the core the harness and most players run) leaves the wish
  engine as EA wrote it [verified]: DreamsAndPromisesManager, ActiveDreamNode (with EA's check functions),
  ActiveNodeBase, DreamNodeInstance, DreamNodeInstanceBase, DreamTree and DreamsAndPromisesModel decompile the same as
  EA's (ilspycmd with the same reference path; the only differences are the order of nested types and attributes).
- 2026-12-08 20:30: `wish-rewind-1208i` (build `wish-engine-1208w`) PASS 4/4 [measured]: errors 0 (5543, 5551, 5583);
  winter wishes offered only in the off arms (Apply Holiday House Lights x2, Build a Snowman x1, Make a SnowAngel x1);
  5584 per arm off 61 and 65, on 63 and 50. The new 5585 (off 16 and 17, on 13 and 4) shows the event rule was too
  broad: every node it kept sat past "Wakeup after at least 5 hours" below Winter Begins or Spring Holiday Announced, and
  a wake-up ends neither. Fixed in the next build: an event skips a gate only when it can end the gate's state
  (`WishEngineCore.EventEndsGate`, §5.9; offline 18 paths instead of 232).
- 2026-12-08 21:05: `wish-rewind-1208j` (build `wish-engine-1208x`, the event table) PASS 4/4 [measured]: errors 0
  (5543, 5551, 5583); 5585 0 in every arm (the wake-up keeps are gone); winter wishes only in the off arms (Apply Holiday
  House Lights x2 and Build a Snowman x1 in each); 5584 off 82 and 50, on 54 and 53, top gates "Be friends with $sim"
  (27-53) and Winter Begins (13-23). None of the 18 event paths fired in these 10-minute arms (not measured in game).
- 2026-12-08 21:10: `wish-lostfriend-1208` (build `wish-engine-1208z`, repro `wishlostfriend-check`) PASS in 5.2 min
  [measured]: one of the 18 event paths forced in game. A household Sim's active hidden "Stop being friends with $sim"
  node (below the completed "Be friends with $sim" gate) had a Best Friend; EA's `Relationship.ForceChangeState` to
  Acquaintance sent `kRelationshipLTRChanged`; 90 s later the Sim's new nodes about that friend were kept and 5585 rose
  0 -> 3 ("Be friends with $sim < Stop being friends with $sim" x3); errors 0. (The first try, 1208y, looked for a
  waiting "Be friends with $sim" gate: wrong node, no candidate.)
- 2026-12-08 21:43: `wish-allon-1208` (build `wish-engine-1208z`, repro `wishall-soak`) PASS in 32 min [measured]: every
  switch of this file on together (`wishweightscalehh`, `wishretirehh`, `wishtraitgatehh`, `wishstalebranchhh`,
  `wishlifetimehh`, `wishunseencopyhh`, `wishtraitexcludehh`, `wishpanelfillhh`) for 30 min of ultra speed on
  Baseline-BP-Spring: errors 0 (5543, 5551), script errors within the limit.
- 2026-12-08 22:06: §5.11 `wishrepeatcounthh` built (default off; build checks, swap-stack row, self-check 78/78).
  `wish-repeatcount-1208` (build `wish-engine-1208r2`, repro `wishrepeatcount-check`) PASS in 1.7 min [measured]: EA's
  counting wish made for 3 completes on events 1-3 (False, False, True) both ways; after EA's `Reset` the count is 3 off
  and one event completes it again (count 4, BROKEN), 0 on and one event does not (count 1, FIXED); off again BROKEN.
- 2026-12-08 22:39: `wish-allon2-1208` (build `wish-engine-1208r2`, repro `wishall-soak2`) PASS in 31.9 min [measured]:
  every switch of this file on, `wishrepeatcounthh` included, 30 min of ultra speed on Baseline-BP-Spring: errors 0
  (5543, 5551, 5588); 5586 = 8, so in normal play EA's repeat kept a count 8 times in 30 minutes (the bug is live, not
  only in the data); 5584 141, 5581 373, 5580 19.
- 2026-12-08 23:46: `wish-allon3-1208` (same build and switches, repro `wishall-soak3` on Baseline-IP) PASS in 31.7 min
  [measured]: errors 0 (5543, 5551, 5588); 5586 = 7, the repeat bug again on a second save; 5585 3, 5584 305, 5581 261.
- 2026-12-09 03:09: the switches of this file and of docs/923 (PR #1013, 2370a853) together, never run before: a local
  build of this branch (35b9e858) with PR #1013's diff applied (no shared method, swap-stack audit clean), repro
  `wishboth-soak` (every engine and content switch on, 30 min of ultra on Baseline-BP-Spring) PASS in 31.9 min
  [measured]: engine errors 0 (5543, 5551, 5588), `wishcontent live: ok` at start and end, the content error counters 0;
  5586 = 10.
- 2026-12-09 11:50: §5.12 `wishskillfloorhh` built (build `wish-engine-1209a`, package sha 6abcfbebeb52; self-check
  86/86, build checks ok).
- 2026-12-11: `wishskillfloor-1209` PASS in 2 min on Baseline-BP-Spring (verdict tested): off 229 of 268 backwards nodes
  score 0 for Tiara Angelista (BROKEN), on all 229 score above 0 (FIXED). The on answer showed the scope bug: 401
  zero-check ladders ("Improve at $skill 7..6" = 1) opened for skills she never learned. Narrowed the same day to
  weight-only ranges and ranges whose best end is level 0 (self-check 89/89); the check now counts the ladders as a
  control that must stay 0 both ways. The narrowed build runs in the combined wish queue.
- 2026-12-11: M1 shadow built (§5.13, `wishdispatchshadow`, counters 9208-9227, build `wish-m1-shadow-1211a`, sha fc6115787b50), NOT RUN.
- 2026-12-12 00:00: first game run of the M1 shadow, `wish-m14-1211` (local combo build `wish-all-1211d`, every wish
  fix off), repro `wishdispatchshadow-check`, 10 min of ultra on Baseline-BP-Spring after 47 min of checks in the same
  load: MATCH at every minute [measured]. 33,409 events compared; EA called 457,581 nodes and the index 457,493, all
  matched. The 88 EA-only calls are orphans with no twin (See a Vampire on `kSawSim` among them), which M1 drops by
  construction. Order differences 166, all a repeatable wish re-armed; index-only 12, all "not listening"; unexplained
  0; errors 0; frames dropped 0. Listeners at the end: 2,772 wish-node listeners in EA's tracker against 502 M1
  listeners (manager x event, plus third-party events) for the 3 managers indexed. The gate for step 3 is met. For M1
  live: an active node whose EA listener is gone must stay uncalled, so the index has to follow EA's listening state,
  not only `mActiveNodes`.
- 2026-12-12: M1 live built (§5.16, `wishdispatchhh`, default off, counters 9240-9259, build `wish-m1-live-1212a`,
  package sha e8e813f4066e), NOT RUN. Two new swaps (`ActiveDreamNode.ResetListener`, `RemoveListenerFromTracker`).
  Offline: self-check 129/129 with the parity test (40 scripted runs against a model of `EventTracker`). Repro
  `wishdispatchlive-check` (needs the agent build of this branch for the switch name and the census field). Gate for
  step 4: in-load A/B on/off with the same wishes offered and completed, and the listener count down.
- 2026-12-12 01:39-02:46: first game run of M1 live, `wish-m1live-1212b` (build `wish-m1-live-1212a`, every other
  wish switch off) on Baseline-BP-Spring [measured]. The first try (`wish-m1live-1212`) stopped after the check: the
  check left the clock paused and the next profile window's stuck-clock guard failed; the check now ends at ultra.
  Check, fresh load: switch off, 3,891 tracker listeners, 2,460 of them wish nodes, probe verdict EA; on, 1,915 tracker
  listeners, 0 wish nodes, 2,460 indexed (none lost), probe verdict INDEX (Meet $sim: the same nodes in the same
  order); after 60 s of ultra 2,419 indexed, errors 0; off again, 2,419 back in the tracker, verdict EA. Then four ABBA
  arms of 10 min of ultra from one rewind snapshot (taken in 13.3 s, restored in 3.8 s; a rewound arm took 10.3 min
  against 16.5 for the fresh-load arm). Offers in the tally: off 51 and 30, on 31 and 37; draws off 64 and 56, on 55
  and 67; parents completed off 3,140 and 2,603, on 2,211 and 3,290; unseen completions off 21 and 21, on 24 and 20.
  Both modes fall inside the spread between arms of one mode. Tracker listeners at the end: off 3,941 and 3,935
  (2,555 wish nodes in the first), on 1,928 and 1,932 (0 wish nodes; 2,497 and 2,471 indexed behind 501 and 495
  manager listeners). On arms: 38,597 and 40,890 events dispatched, 491,409 and 484,242 node calls, 2,157 and 3,238
  Remove results, 103 and 3,947 orphan calls not made, exceptions 0, errors 0 (9258 and 5543), state drops 0.
  Script exceptions in the native log 20 and 19 off, 21 and 20 on. The gate for step 4 is met. Not yet shown: a save
  made with the switch on (queue `wish-m1live-1212c`: reload on and off), and the time per event (same queue, with
  `event_cost`).
- 2026-12-12 02:50-03:52: `wish-m1live-1212c` (build `wish-m1-live-1212a`) [measured]. Save and reload: with the switch
  on, Save As a scratch save, then two loads of that one file. Switch on: OnLoadFixup re-armed 2,432 nodes into the index,
  0 wish-node listeners in the tracker; switch off: 2,432 wish-node listeners in the tracker, 0 indexed, probe verdict
  EA. The on-load probe answered DIFF only because the repro had no off-mode probe before it to compare with (nodes
  called 46, all by the index, orphans 0). Errors 0. Timing, four ABBA rewind arms with `event_cost` (10 min of ultra
  each): ProcessEvent time per event, off 14.9 and 16.7 us, on 19.3 and 20.0 us (+25%); `kSimHeartbeat` off 37.6 and
  33.4 us per call, on 63.9 and 72.5; `kSawSim` off 31.6 and 31.3, on 54.9 and 64.2. Cause [inferred from the code]:
  the per-call orphan test asked the shadow's manager index, which is rebuilt after every `AddActiveNode` and every
  change of the active-node count, so most node calls paid a rebuild of their manager's index. Build
  `wish-m1-live-1212b` (sha 59fdb6e06f18) judges orphans once every 4096 events (one set of `mActiveNodes` per manager)
  and looks each call up in that set: a new orphan is called until the next pass, as EA calls it. Rerun:
  `wish-m1live-1212d`, NOT RUN.
- 2026-12-12 05:23-06:21: `wish-m1live-1212d`, the timing rerun of M1 live with orphans judged at the sweep (build
  `wish-m1-live-1212b`, sha 59fdb6e06f18) [measured]. Check: off EA (3858 tracker listeners, 2411 wish nodes in them), on
  INDEX (1931 tracker listeners, 0 wish nodes, 2411 indexed), off again EA; errors 0. Time per event: off 15.4 and
  14.8 us, on 18.5 and 16.2 us. Most of that difference is one event type, `kSawEmptyOrDirtyDishes`: about 400 to 560 us
  per call in both modes, and its count is game play (2364 and 1339 sightings off, 6059 and 2726 on). Without it: off
  13.8 and 13.5 us, on 14.3 and 13.9 us, +3% (1212c with the old orphan test: off 13.6 and 13.6, on 17.7 and 18.9, +35%).
  `kSimHeartbeat` per call: off 32.5 and 31.7 us, on 35.0 and 36.1 us (1212c on: 63.9 and 72.5). Orphans at the last
  sweep 0 in every arm, orphan calls avoided 0. Offers off 40 and 45, on 42 and 37; parents completed off 2506 and 2199,
  on 4491 and 2723 (they follow the dishes sightings). M1 live now costs about what EA's dispatch costs; the step-3 gate
  stays met.
- 2026-12-12: M5 built (§5.17, `wishupdatetaskhh`, default off, counters 9260-9279, build `wish-m5-offstack-1212a`,
  package sha fd48b4b2f2b0), NOT RUN. No new swap (EventCost's `ProcessEvent` hook). Offline: self-check 162/162 with a
  model of EA's drain (40 scripted parity runs, nested events, a throwing `Update`, switch off while pending). Repro
  `wishupdatetask-check`. Gate for §4 step 8: A/B on timing and errors.
- 2026-12-12 03:53-05:23: first game run of M5, `wish-m5-1212` (build `wish-m5-offstack-1212a`, every other wish switch
  off, rewind arms of 10 min at ultra from one load) [measured]. Check: off EA; on PENDING, then TASK (one update by the
  task, none inside the event); off again EA. Save and reload with the switch on: nothing was waiting at the save, so the
  case of a save inside the tick gap was not reached; after the reload PENDING, then TASK; errors 0, state drops 0.
  Arms off-1, on-2 and off-4 (on-3 was stopped at 16 min by a career-event dialog that the autopilot has no safe button
  for, so it has no end counters): time per event off 16.5 and 14.4 us, on 12.6 us. Longest single event, off / on:
  `kSimHeartbeat` 4184 and 7968 / 224 us; `kUsedObect` 5696 and 2784 / 238 us; `kSawSim` 2688 and 3168 / 192 us.
  `kSawEmptyOrDirtyDishes` per call: 398.6 and 293.1 / 20.9 us. In the on arm: 1841 events left 1964 managers for 1688
  tasks, 1974 updates by the task, longest list 3, 29 requests merged, tasks lost 0, errors 0. The `Update` work moved
  to the task, which `event_cost` does not time: this shows smaller events, not less total work.
  Wish parity is open: offers off 38 and 33, on 34; draws 58 and 57, on 52; parents completed 3305 and 2240, on 1660.
  [inferred] cause: EA's `Update` resets a completed repeatable wish that has no repeat wait (`TimeBetweenRepeats <= 0`)
  with a new listener inside the event's own tail, so the next event can complete it again. With M5 the reset waits for
  the task, and the events in between are not heard. The offline parity model runs a tick after every event, so it
  could not show this. Build `wish-m5-offstack-1212b` (sha 62c8fe6a9366, selftest 163/163) adds log-only counters
  9280-9281 for it; queue `wish-m5-1212b` (3 arms on, 3 off) measures it.
- 2026-12-12 06:22-07:37: `wish-m5-1212b` (build `wish-m5-offstack-1212b`, sha 62c8fe6a9366), six rewind arms of 10
  min at ultra, 3 off and 3 on, all PASS [measured]. Timing: time per event off 15.1, 16.2 and 17.9 us, on 12.4, 11.4
  and 11.4 us. Longest single event, off / on: `kSimHeartbeat` 6912, 6048 and 4480 / 256 us in each on arm;
  `kUsedObect` 7680, 9984 and 5248 / 256, 384 and 256 us. `kSawEmptyOrDirtyDishes` per call: off 314, 690 and 582 us,
  on 10, 16 and 17 us: that event's cost is the wish `Update` of the hidden node "Enter room with dirty or empty
  dishes" (Neat, Neurotic, Witch, Genie and ServoBots trees). Errors 0, tasks lost 0, task drains lost 0. Step 8's gate
  (timing and errors) is met.
  Parity: parents completed off 3021, 2865 and 2540, on 2056, 1943 and 1710 (-32%; every on arm is below every off
  arm). The re-arm gap counters fit the cause [inferred]: 1503, 1402 and 1125 re-arming wishes waited for a task (9281), and
  3682, 967 and 576 listener calls reached none of them (9280, an upper bound). Of the 906 fewer completions per arm,
  845 only made children that EA throws away (thrown away off 2716, 2257 and 2169, on 1683, 1596 and 1330; "no copy
  now", the child's test fails, 823 of them). Draws shown off 51, 77 and 59, on 60, 56 and 53; offers off 35, 49 and
  43, on 40, 33 and 39: both inside the range of the off arms. So with M5 on, a repeatable wish with no repeat wait
  completes at most once per task, not once per event. That is a change of EA's behavior, mostly of completions
  whose children EA throws away. Keep it (documented), or re-arm such wishes inside the event, which puts about 60% of
  the task's updates (9281 / 9265) back on the event stack: the owner's call.
  Decided 2026-12-12 (the owner left it to us): keep it. With `wishupdatetaskhh` on, a repeatable wish with no repeat
  wait completes at most once per task, a documented change from EA. Re-arming inside the event would put about 60% of
  the task's updates back on the event stack and undo most of M5's spike cut, to restore completions that mostly make
  children EA throws away; offers and draws already stay inside the off arms' range. The switch stays default off and
  `hh`, so EA's behavior is one switch away.
- 2026-12-12 07:40-08:37: `wish-m15-1212` (build `wish-m15-1212a`, sha a30ea733a498: M1 live with the orphan fix
  merged into M5 with the re-arm gap counters), four rewind arms of 10 min at ultra, both switches off / both on, all
  PASS [measured]. Time per event off 16.1 and 15.2 us, on 12.5 and 12.7 us (M5 alone: 12.4, 11.4 and 11.4 us; M1's
  cost does not show on top). Longest single event off / on: `kSimHeartbeat` 6592 and 4096 / 256 and 384 us;
  `kUsedObect` 5088 and 4352 / 128 and 1024 us; `kSawEmptyOrDirtyDishes` per call off 456 and 557 us, on 15 and 16 us.
  Errors 9258 and 9278 0, task drains lost 0, orphans at the last sweep 0. Parents completed off 3328 and 2766, on 1920
  and 2302 (-31%, the M5 re-arm gap above); offers off 43 and 32, on 44 and 37; draws shown off 72 and 46, on 70 and 59.
  The check arm (save, reload on, reload off) stopped on the harness's paused-clock guard during the second reload: the
  repro pauses on purpose before the save and the clock stays paused through both reloads, and the M5 state calls made
  that longer than 60 s (`wishm1live-saveload` passed at about 63 s, on the edge). Both repros now mark the pause with
  `pausesClock` (commit 949f64fb3); `wish-m15-1212b` reruns the check.
- 2026-12-12 08:40-08:56: `wish-m15-1212b` (same build), the check rerun with the pause marked: PASS [measured]. Both
  switches on through a save and a reload: the index re-armed every listening node (2426, wish-node listeners in the
  tracker 0, probe Meet $sim called 46 nodes, all by the index, verdict INDEX); nothing waited for the task at the save.
  Reloaded with both off: EA's listeners again (2426 wish-node listeners in the tracker, verdict EA). Both on again
  after the off-load, one minute of play: orphans at the last sweep 0, errors 9258 and 9278 0, task drains lost 0,
  state drops 0 (515 events left managers for the task, 488 tasks). M1 live and M5 together hold across save and load.
  Every arm, with the wish switches on or off, also shows `kHadADrink` at 4 to 15 ms a call (35 calls per arm, single
  calls of 23 to 70 ms) and `kSimInstantiated` at about 1.9 ms a call (about 590 calls, 1.1 s per arm) [measured]. The
  wish feedback on `kHadADrink` only adds a lot id to a list [verified, decompiled], so that time is another listener's:
  `EventListenersOf` (read only) lists them in `wish-m7c-1212`.
- 2026-12-12 08:56-10:20: M7 measured before any item is built. `WishM7Census` (log only) reads every wish manager's
  active and sleeping nodes; `wish-m7c-1212` (EA, 2 rewind arms), `wish-m7c-1212on` (M1 live + M5 on, 2 arms) and
  `wish-m7f-1212` (EA, 2 arms, with the twin split and `WishFeedbackCost`), all PASS [measured], census at the start and
  after 3, 6, 9 and 10 min of ultra play:
  - Managers 3 (the household). Nodes 2,460 to 2,710 (visible 200 to 250, hidden 2,250 to 2,470, sleeping 49 to 101),
    the same range with M1 live and M5 on. Listening nodes 2,400 to 2,650 in 490 to 510 (Sim, event) pairs: one
    subscription per pair would be about a fifth of the listeners (M1's index already keys on (event, key)).
  - M7.3 glue: 0 live at every read (a "Satisfy on Next Heart Beat" node completes on the Sim's next autonomy update).
    M7.5 timers: 0 counted; 7 to 21 nodes per read are not read, most likely the timer nodes [inferred].
  - M7.4: 419 to 491 nodes made from a potential start node (17 to 19%).
  - M7.1: about 63 extra copies of a visible wish already active for the same Sim, subject and number (27 from another
    tree): "Learn $skill" 39 nodes in such groups, "Buy first $category" 20.
  - M7.2: 750 to 880 hidden listening nodes repeat another node's (trigger, wish, subject, number) for the same Sim
    ("Be in very alluring context" 100 to 134, "Be friends with $sim" 92 to 119, "Buy a $category" 78). Twins, the same
    tree node active twice for one Sim and subject, are 1 ("Cook $meal"): the repeats are different tree nodes, so EA's
    `IsNodeAlreadyActive` holds. An earlier guess here that they were twins was wrong; the census settled it.
  - Wish feedback time (`WishFeedbackCost`, EA): 1.35 and 1.22 s per 10 min over 492,326 and 347,880 calls, about 3 us a
    call, 15% of all `ProcessEvent` time (8.8 and 7.8 s). No single check is slow; the cost is volume: "Have fun below
    $n value" 122,200 and 81,741 calls, "Was flirty with $sim in last $n days" 4-5 us, "Use $category" 6-8 us, "Be worth
    more than $n simoleons" 7-10 us. "Visit a pyramid" costs 150 to 205 us a call but runs about 50-100 times.
  - Every `kSimHeartbeat` listener (54) is a wish node; `kHadADrink` has 2 wish nodes and 2 mod listeners;
    `kSimInstantiated` has 32 listeners, all from mods (`EventListenersOf`).
  So M7 is about structure, not smoothness: M5 already removed the spikes, and sharing the repeated checks (M7.2) could
  save at most part of 1.3 s of feedback per 10 min of ultra play. The items with the largest measured size are M7.2
  (about a third of the hidden listening nodes) and M7.1 (about a quarter of the visible nodes are copies, a player-
  visible repeat). Glue and timers are not worth building on these numbers.
  EA's wake path (`Update` puts a sleeping repeatable node back with `mActiveNodes.Add` + `AddToReferenceList`, without
  `IsNodeAlreadyActive`) [verified, decompiled] can still leave a twin; counter 9282 (`DreamCleanup.cs`, log only)
  counts it in `wish-m7t-1212`.
- 2026-12-12 10:21-10:56: `wish-m7t-1212` (EA, 2 fresh arms, package `wish-m7t-1212a`), both PASS [measured]. Counter
  9282 read 0, 0, 0, 2, 4 in arm 1 and 0 at every read in arm 2; the census twins were 1 to 3, all "Cook $meal". So EA's
  wake path does make the twins, but about 4 in 10 min of ultra play for a household of 3, out of 2,460 nodes. A fix
  (skip the wake when `IsNodeAlreadyActive` holds) would be a household change (`...hh`); it waits behind M7.1 and M7.2,
  which are about 63 and 750 nodes at each read.
- 2026-12-12 14:26-15:00: M7.2 shadow `wish-m72s-1212` (build `wish-m72s-1212a`; `WishSharedShadow.cs`, log only: per
  event, a feedback call whose (Sim, primitive, subject, number) key was already checked is a repeat; a primitive whose
  call changed the node's `InternalCount`, data list or `MiscData` is stateful). Two rewind arms of 10 min at ultra, EA
  and M1 live + M5 on, both PASS [measured]:
  - EA: 476,559 feedback calls in 37,877 events, 1,562 ms; repeats 98,930 (21%), all of shareable primitives, answers
    disagree 0; the repeats' time 168 ms. M1 live + M5: 421,524 calls, 1,518 ms; repeats 76,752, shareable 76,697 (137
    ms), disagree 0.
  - Top repeats: "Have fun below $n value" (46k of 130k calls, 81 ms), "See a ServoBot $sim", "Be in very alluring
    context", the three "Go to a ..." venue checks. Stateful: "Earn $n simoleons", "Spend $n simoleons", "Learn $n
    traits from other sims" and the visible "Learn $skill" (55 repeats), so M7.2 would have to leave those out.
  Decision: M7.2 is not built. Sharing is safe on these numbers (0 disagreements in about 175,000 repeats), but it
  saves at most 137 to 168 ms per 10 min of ultra play, before the cost of the lookup itself (a key per call costs about
  as much as the 1 to 3 us check it replaces). The wish feedback as a whole is 1.5 s per 10 min, about 0.25% of the
  time, spread thin. The shadow stays as a diagnostic.
  M7.1 is smaller than the census line above suggests: EA already keeps the copies off the wish panel [verified,
  decompiled `DreamsAndPromisesManager.NodeIsAlreadyDisplayed`]. A wish equivalent (`IsNodeEquivalent`) to a promised or
  displayed one is not displayed, and an exact copy waiting in `mDreamNodes` is dropped when a new one is shown. So the
  about 63 visible copies cost listeners and memory, not a repeated wish on screen; "a player-visible repeat" above was
  wrong. What a copy can still do is complete beside the shown wish and start its own children (the M7.2 shadow saw 55
  repeated "Learn $skill" checks in 10 min, all stateful). M7.1 waits until a census shows such double completions.
- 2026-12-12 16:29-17:51: `wepr-1212`, this stack merged onto main (branch `post/wish-engine-1212`, build `wepr-1212a`,
  sha f9487861129b), the `wish-m15-1212` queue again, all 5 arms PASS [measured]. Check arm (save, reload on, reload
  off): on before the save 2,416 indexed, 0 wish nodes in the tracker; after the reload 2,414 re-armed, verdict INDEX;
  reloaded off 2,414 back in the tracker, verdict EA; errors 0. Rewind arms, 10 min of ultra each, off / on: time per
  event 22.0 and 21.9 / 15.7 and 14.2 us (-32%; all four are higher than in `wish-m15-1212`, the off/on ratio is the
  same); longest `kSimHeartbeat` 5,280 and 10,560 / 552 and 554 us; longest `kUsedObect` 11,584 and 10,160 / 448 and
  128 us; `kSawEmptyOrDirtyDishes` per call 614 and 602 / 27 and 13 us. Errors 9258, 9278 and 5543 0; tasks lost 0, task
  drains lost 0; tracker lists dropped 0. Exceptions in the native log off 20 and 19, on 21 and 26, no dumps; 5 of on-3's are one
  native read at 0x00656277 on the simulator thread, which the off-4 arm (switches off) also hit once.
- 2026-12-12 17:56-18:59: `wepr-1212b` (same build), every wish switch of this file on together (`wishweightscalehh`,
  `wishtraitgatehh`, `wishdispatchhh`, `wishupdatetaskhh`, `wishskillfloorhh`, `wishrepeatcounthh`, `wishlifetimehh`,
  `wishunseencopyhh`, `wishtraitexcludehh`, `wishstalebranchhh`, `wishpanelfillhh`, `wishretirehh`), 30 min of ultra from a
  fresh load, repros `wishpr-allon` and `wishpr-allon-ip` [measured]:
  - Baseline-IP PASS in 36.7 min: errors 5543, 5551, 5583, 5609, 9258 and 9278 0 at each 10-min read, tasks lost 0, task
    drains lost 0; indexed nodes 2,498, 2,487, 2,497 and 2,499; time per event 35.6 us over 694,611 events (a different
    save, not comparable with the BP numbers); longest `kSimHeartbeat` 901 us; exceptions in the native log 8.
  - Baseline-BP-Spring stopped at 26.4 min: the game crashed at `TS3W.exe+0x711a9c` (read of 0x8). The same signature
    ended 5 earlier runs with no wish switch on (2026-11-29 to 2026-12-07), so it is not this stack. Errors 0 at the
    reads before it. The household's indexed nodes rose 2,408 to 3,290 in the first 10 min.
- 2026-12-12 19:02-20:09: `wepr-1212c` (build `wepr-1212c`, sha ad66c00eea0c: the census now lists every node by name and
  by tree), why the BP nodes rose: four ABBA rewind arms of 10 min, EA (`wishm7-census`, all 12 switches set off) and all
  on (`wishpr-allon-census`), all PASS [measured]. Household nodes from the snapshot's 2,461-2,463: EA 2,594 and 2,522,
  all on 2,501 and 2,798. In every arm, EA too, the nodes that grow are the same hidden relationship nodes made one per
  met Sim: "Be in very alluring context" (EA +34 and +12, on +20 and +92), "Be friends with $sim" (+30, +11 / +18, +87),
  "Begin socializing with $sim", "Get caught cheating on". How many depends on how many Sims the household meets in the
  arm, not on a switch [inferred: each carries a $sim subject; Sims met were not counted]; the all-on arms are both the lowest and the highest. Visible nodes end lower with the switches on
  (183-196 against 233-239; most likely `wishretirehh` and `wishstalebranchhh` removing wishes EA keeps [inferred]). No switch adds a node class.
- 2026-12-12 20:10-20:47: `wepr-1212d` (package `wepr-1212c`), the Baseline-BP-Spring arm of `wepr-1212b` again: PASS in
  36.8 min [measured]. Every wish switch on, 30 min of ultra from a fresh load: errors 5543, 5551, 5583, 5609, 9258 and
  9278 0 at each 10-min read, tasks lost 0, task drains lost 0; the household's indexed nodes 2,409, 2,538, 2,652 and
  2,685; time per event 16.7 us; longest `kSimHeartbeat` 1,024 us, longest `kUsedObect` 1,376 us; exceptions in the
  native log 23, no dumps.
