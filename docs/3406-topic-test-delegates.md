# 3406. Topic tests run through MethodInfo.Invoke (topicbind)

2026-12-22. Built from the decompiled code, not run in game yet. Switch `topicbind` (tuning `kTopicBind`), default ON. Counters 34060-34062 (block 34060-34069). Code: `mods/ts3fixes/src/TopicBind.cs`. Lead: perf, "MethodInfo.Invoke per call".

## 1. Cause [verified, decompiled]

`ActiveTopic.PassesTestFunction` ends in `data.TestFunction.Invoke(null, new object[] { mParameter, mActive })`. Each call pays for reflection argument checks, an array allocation and a boxed bool.

It is called from `Conversation` (topic lists), `SocialComponent`, `SimActiveTopics` and `ActiveTopic`'s own list walk. Every social pick checks the topics of both Sims.

## 2. Fix

A swap of `PassesTestFunction`, installed only when the switch is on at load. The hook is EA's body, except that the test runs through a typed delegate, `static bool (SimDescription parameter, SimDescription active)`, made once per `MethodInfo` and cached.

- The cache key is the `MethodInfo` the topic holds at the call. So `topictestnull`'s wrappers, which re-point `TestFunction` at world load (Batch582hLogic.cs), are used as they are.
- A method whose signature does not fit keeps EA's `Invoke`.
- An exception from the test is rethrown wrapped in a `TargetInvocationException`, as `Invoke` does. A `ResetException` passes unwrapped.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34060 | would: tests through Invoke, runtime switch off |
| 34061 | tests through a delegate |
| 34062 | methods left on Invoke |

## 4. Repro

`topicbind-force` (queue `force-topicbind-1222`), agent step `topicbind_force`. For every topic type with a test, the step makes an `ActiveTopic` with the active Sim as both Sims and runs the test 20 times. No topic is added to a Sim. The answers hash must match between the arms; the line also gives the time taken.

- Off arm: all tests through `Invoke`, `verdict: BROKEN`.
- On arm: all tests through delegates, `verdict: FIXED`.

## 5. Other sites of the lead, not changed

| Site | Why not changed |
|---|---|
| `Conversation.cs:810` | It is inside the large `IsSuitable`, whose rule pick `SocialRules` hooks (`FindMostSuitableRule`). |
| `IdleManager.cs:1368` | Already IL-patched by `idleparams-lazy-array`. |
| `ActionData.cs:438/511` (GetParentMenu, GetJazzGraph), `ThoughtBalloonManager.cs:522` (GetBalloonData) | Cold: once per pie menu, social start or balloon. |

## 6. Overlap

`topictestnull` (Batch582hLogic.cs) re-points the topic tests; this fix calls whatever the topic holds. NRaas and simler90 were not checked.

Save safety: the delegate is used only inside `TbRun`, which has returned before EA's body runs, so the hook's frame holds no delegate across it (`waitinglocals`). The test itself runs under `TbRun` as it ran under EA's `MethodInfo.Invoke`.
