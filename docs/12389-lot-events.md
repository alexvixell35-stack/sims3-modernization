# 12389. Situations EA starts on lots: street performers, townie protests, the ice cream truck (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LotEvents.cs`. The swaps always go in; the switches are read at each call.
No tuning value changes. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `tipsperformer` | on | 119251 / 119252 / 119253, 119254 trip failed | the townie sent out to perform for tips performs once he has arrived |
| `tipslot` | on | 119255 / 119256 / 119257, 119258 no lot fits | he goes where visitors are |
| `protestnews` | on | 119259 / 119260 / 119261 | a townie's protest is announced |
| `protestwork` | on | 119262 / 119263 / 119264, 119265 helpers left at work, 119266 nobody free | townie protests take nobody from work |
| `icecreamlot` | on | 119267 / 119268 / 119269 | children who are at the park count for the ice cream truck |

119270-119290 are spare.

## tipsperformer (Showtime)

- Cause: `NPCShowManager.CreateNPCTipsPerformer` adds "perform" and "go to lot" at the same moment. The queue tests an order when it is added, and "perform" asks whether the Sim is outside or on a community lot. Indoors at home it is refused; he travels and does nothing.
- How often: EA rolls 75% a day (shipped `kChanceOfPerformForTips`). How many of the chosen Sims are indoors at that moment is not measured.
- Fix: during EA's daily start the place question is answered at the start of the order, not when it is added. The queue tests again before it starts the order, and then he has arrived. EA's other reasons to refuse (tired, already in a show, level) stay. Both orders are EA's own, so a save on the way holds nothing of ours.
- Broken-off trip: the order is dropped when he isn't on a community lot. Without this he would perform in front of his house.
- Afterwards nothing is added: he goes home by EA's own rules. `tipsnpcend` (docs/613) still ends an unseen performance.

## tipslot (Showtime)

- Cause: EA draws from all community lots, with tombs, base camps, dive sites and closed bars.
- Fix: open community lots with a visitor (a human Sim who isn't staff, at work, on duty or inside a building without rooms); else EA's list for park gigs (big park, small park, festival), if open; else any open lot. If EA's draw already fits it stays. If no lot fits, there is no trip that day.
- Never: tombs, base camps, dive sites, ports, "no visitors" lots, closed lots. The lot's real kind is asked as well as the one EA shows outwards.

## protestnews (University Life)

- Cause: `ProtestTNSCallback` shows its reminder only when the organiser is a Sim of the player.
- Fix: at the same moment (one hour before, shipped) a townie's protest gets EA's message `ScheduledAnImprovedProtest`: who, where, when. EA shows it when a protest is planned at the podium. Read in all 20 languages of the installed game: it names no player and gives no advice, so it fits a stranger. The reminder itself does not fit; it tells the player to hand out flyers.
- One message per protest, because EA's alarm runs once. The player's own protests stay as they are.

## protestwork (University Life)

- Cause: EA asks an organiser only for age and service, not whether he is human, and cancels all his orders. Helpers are called without a question about work.
- Organiser: a human, free from half an hour before the start until the end, no role. If nobody is: an adult who isn't at work when it starts. If every adult works at that hour, no protest is planned that day.
- Helpers (townie protests only): nobody at work or school, no service Sim, nobody on duty in a role. Everybody else stays under EA's rule. A Sim we leave out goes on EA's own list of Sims who can't come, so EA looks further.
- (1 Jan 2027, proven in game, run multi-02a) When EA's draw falls on a neighbour's dog, cat or horse, a human takes its place. Until now only the replacements had to be human; a pet that was drawn has no work and passed as free.
- The organiser is chosen at 4:00. A new job or shift between then and the start is not noticed.

## icecreamlot

- Cause: `IceCreamTruckManager.PopulateLotList` counts the children who live on a lot, wherever they are. EA's comment says "for every kid on this lot". A community lot has none.
- Fix: children present on a community lot count with EA's shipped number (250). Not those inside a school. Homes count as before.
- Not built: the dead school bonus in the same method (`icecreamschool`, a lead). It is in no branch or PR.

## With the simler90 core

It replaces `CreateNPCTipsPerformer`, the performance's `Test`, `ScheduleTodaysprotest` and `CanProtest` (read in the UPDATE242 version). It mends the performer's lost order itself: it adds the trip first, and its `Test` accepts a waiting trip. There `tipsperformer` finds nothing to answer and only drops the order after a failed trip, and `tipsperformer-force` says NOBUG in both arms. It leaves out dive sites, ports and "no visitors" lots; `tipslot` leaves these out, too. Its protest organiser may not be in another situation; ours neither. It keeps police out of protests; its test still runs. None of the five switches stands down.

## Repros

`tipsperformer-force`, `tipslot-force`, `protestnews-force`, `protestwork-force`, `icecreamlot-force`, queue `lotevents-1223`. Off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `tipsperformer-force` gives three residents indoors at home a stage job, runs EA's daily start until it takes one of them, and waits until he performs on a community lot. Residents without a job are taken first; one who had a job loses it and does not get it back. The way home afterwards is not checked. Control: outside EA's start the same order is refused indoors.
- `tipslot-force` runs EA's start 20 times and takes the orders back. It can say NOBUG when all of EA's draws happen to fit.
- `protestnews-force` plans a protest and runs its alarm. The text on the screen is not read. Control: the player's own protest shows only EA's reminder.
- `protestwork-force` runs EA's choice 20 times for 10:00 on a workday (EA's hours are 14:00 to 16:00) and calls one Sim on duty and one free Sim, who is the control. No protest is held. Op `pet` (1 Jan 2027, proven in game, run multi-02a): a neighbour's pet, or a made one, is given to EA's `Create` as the daily choice would.
- `icecreamlot-force` puts a child in a park and reads the truck's list. The truck does not drive. The child is put back afterwards. Control: homes count as before.
