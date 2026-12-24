# 12326: paid for nothing: the waiter's meal that is put elsewhere, the tattoo without money

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/PaidNothing.cs`, checks `PaidNothingChecks.cs`
(`PaidNothingCheck run`, `PaidNothingCheck result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForcePaidNothingHandlers.cs`. No tuning value changes.
All hooks are always installed (`Fixes.Apply`) and read the switch per call. "would" counts only with the switch off, "fixed" only with it on.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `synthwaiter` | on | 117056 would / 117057 fixed / 117058 errors / 117059 paid but not served (off) / 117060 not served, not paid there (on) / 117061 old plates cleared / 117062 chair with a free place chosen / 117068 meal fetched and paid / 117069 wait ended, nobody brings the meal | a guest of a food synthesizer's waiter gets the meal he pays for |
| `tattoofunds` | on | 117063 would / 117064 fixed (menu row) / 117065 errors / 117066 would / 117067 fixed (session) | "Get Tattoo from..." needs the money it costs |

Slots 117056-117085 are reserved for this doc (`kCounterSlots` 117086). 117070-117085 are spare.

## synthwaiter (Into the Future, community lots)

- Cause: the guest who waits takes any prepared food at his place for the meal, an old used plate too, and stops waiting. The waiter takes the money first and looks at the place afterwards. When the place is taken he puts the meal down elsewhere. Used plates stay until somebody cleans them, so this happens at a table that was used before.
- What the player sees: the Sim orders, gets up or just sits there, the money is gone and the meal stands on some other table, counter or the floor.
- Fix:
  - A guest who still has to sit down gets a chair with a free place when there is one: at the table he was sent to, or, for orders without a table, on the lot.
  - What stood at the place when the wait began is not taken for the meal.
  - The waiter clears an old plate without food that nobody uses, with EA's own way to throw it away, before he walks.
  - The meal is paid when it stands at the place, under EA's own conditions (guest on this lot, no snack).
  - Place still taken, by food that is left, a plate in use or another thing, or the waiter's walk failed: the meal goes elsewhere as in EA's game. The guest then gets up at once, takes that meal with EA's own order to eat, and pays the same price.
  - Nobody on the lot has the order for this place any more (the synthesizer is broken, sold or blocked, the waiter was reset or his shift ended) or that meal cannot be taken: the wait ends at once and costs nothing. EA lets the guest sit up to 60 minutes.
- Review 2026-12-23: the first version left the guest waiting up to EA's 60 minutes in the last two cases, longer than without the fix. Both now end at once.
- Downsides:
  - The old plate vanishes when the waiter starts to walk; nobody carries it away.
  - With the place taken the guest leaves his chair for the meal. The price is taken when he gets that order. If the player cancels it, or the guest cannot reach the meal, the money is gone and the meal stays where it is, as after a served meal that nobody eats.
  - A guest who stopped waiting before the waiter failed pays nothing, and that meal stands there for free. EA takes the money.
  - A save while the waiter walks: after loading that meal may be free.
  - The waiter's own household is still charged at the synthesizer (EA's code, not touched).
- Not touched: which synthesizer or waiter takes the order, EA's limit of the wait, meals people order at the machine themselves.

## tattoofunds (Ambitions)

- Cause: the row "Get Tattoo from..." shows the price but has no test for the money. EA's rows for the tattoo artist and for tattooing oneself have it. In the session the payment fails silently, nothing is drawn, and the session still counts as a success.
- What the player sees: the Sims go through the whole session, no tattoo screen opens, and the Sim thanks for a tattoo that is not there.
- Fix: the row is greyed out with EA's own text for too little money. If the money goes later, the session ends as no success: no thanks, no reaction, no "Got a Tattoo" topic (one from an earlier tattoo stays), and EA's text is shown.
- EA takes money for a tattoo only from the played family, so only their Sims are tested.
- Downsides: the full price is tested, as in EA's two other rows, so a celebrity who might get a discount or the tattoo for free is refused below it. "Give tattoo to..." a Sim of the played family without the money still runs in full and only then ends as no success.
- Neighbours: open PR #1757 (`tattoopay`, refund when the screen does not open) hooks the same payment, #1720 the opening of the screen. Each hook calls the body that is installed. Read in the code, not built or run together.

## Numbers of our own

- The list of unpaid tattoo sessions is cleared above 16 entries (sessions broken off before their end).
- Only in the tests: 5000 as the guest's money, the waiter starts 8 m from the table (4 m in a small room), the wait without a waiter must end within 20 Sim minutes, no botched tattoos, chair well inside the home lot.

## Tests

| Repro | Queue | Off | On | Controls |
|---|---|---|---|---|
| `synthwaiter-force` | `force-synthwaiter-1223` | old plate taken for the meal, the wait ends: BROKEN | the wait goes on and ends at the meal: FIXED; without a waiter it ends without a meal | a free place: the wait goes on, the meal ends it, no counter moves |
| `tattoofunds-force` | `force-tattoofunds-1223` | one less than the price: row offered, session counts as a tattoo: BROKEN | row refused with EA's text, session is none: FIXED | exactly the price: row offered; a session of two residents counts as a tattoo |

`synthwaiter-force` is SIMULATED: EA's look of the waiting guest at his place (`WaitForFoodLoopCallback`) is called directly with an order made by the test; nobody walks, sits, eats or pays. It needs a community lot with a dining table and chair in the world. Not shown by it any more: the waiter's part (clearing the old plate, paying only a served meal, telling the guest where the meal is).
Not covered: choosing the chair, a broken or sold synthesizer in play, several guests at one table, a save in the middle.

Load r37-big01 (2026-12-24): synthwaiter off arm BROKEN. With the switch on the game did what it should (the guest waited, was served at his place and paid once), but the test said NOBUG because
117057 stayed 0. Probable reason (from the code, the counter 117061 was not read there): the waiter cleared the old plate before the guest's wait looked at the place for the first time. The test now
counts a cleared plate (117061) as the fix at work too.

Load r38-big01 (2026-12-24): the played test stopped before its first case, because its two Sims were not idle within 60 Sim minutes (which order held them was not read). It is replaced by the
direct one above. The played run of r37-big01 stays the evidence for the whole way: switch off, old plate: not waited, not served, paid 10; switch on: waited, served, paid 10 once; beside a plate
with food the guest took his meal elsewhere and paid 10; without a waiter the wait ended unpaid. Its verdict with the switch on was NOBUG for the counter alone.

Load r37 (2026-12-24): `tattoofunds-force` failed in its set-up (it waited for three idle Sims). The test now calls EA's test of the row, EA's method of the session that pays and counts, and the method
before the thanks directly in one command (SIMULATED). Not shown by it: the pie menu, the walk to the chair, the session itself. Not yet run in game.
