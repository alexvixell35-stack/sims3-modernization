# Moodlets that stay too long: chats that end with a rude goodbye, the hover bed (2026-12-23, built, NOT RUN)

`MoodClocks.cs`, slots 117891-117896 (would / fixed / errors), both ON, read per call. No number of ours.

## `chatmoodstay`

- **Player sees:** after a rude goodbye, a rude dismissal or a scolding, "Upset" (-15, meant for 3 hours) stands still on both Sims. It starts to run only when the Sim leaves his next chat. A Sim who talks to nobody keeps it.
- **Cause:** `SocialInteractionA.Cleanup` gives Upset, Bored, Creeped Out and Hilarious Conversation with a stopped clock. The only place that starts these clocks is `Conversation.RemoveSim`, when a Sim leaves the chat. A social that ends the chat (`IsTerminating`) makes them leave in `UpdateConversationAfterSocialAnimationFinished`, before the clean-up. (A social with a pet parts them early too, but `UpdateSimAfterInteraction` changes the mood only between two humans.)
- **When it happens (read in code and shipped data):** after the Sims have parted, `Conversation.UpdateSimAfterInteraction` adds the social's own effect, and `ShortTermContext.OnUpdate` sets every other mood between the two to 0. So one insulting or steamed social that ends the chat is enough, whatever the mood was before: Goodbye Rude (80), Dismiss Rudely and Punishment Scold (40, the default). The menu offers Goodbye Rude only while the mood is already insulting or steamed (`SocialComponent.GetGoodbyeSocial`), so in play at least one insult comes first, on a visit; a scolding needs none. Some rare ones of the packs carry the same flag (Mind Control, a refused toast, a werewolf's bite); they were not followed. Both must be human, and their relationship must be of the class "High": good, best and old friends, best friends forever, fiancés and spouses. A Sim with the Evil trait never gets Upset.
- **After a plain Dismiss or Ask to Leave**, or Leave Me Alone to an imaginary friend (it adds 0), it happens only at the end of a real quarrel: leaving multiplies the mood by 0.6 and drops it below 100, so it has to be at about 167 or more, which is five insults of 40 in a row (or fewer stronger ones).
- **Fix:** at the end of the clean-up, for each of the two who is in no chat and has one of the four with a stopped clock: EA's own `UnpauseSocialContextBuffs`. In a chat nothing is done. In EA's code nothing else keeps these four stopped (`EatHeldFood` and `SocialCallback` start Creeped Out again in the same call), and no other moodlet is touched.
- **Old saves:** once after a load the same for every Sim without any order and in no chat, each for himself, so an error with one does not stop the rest. Busy Sims are left alone; their next chat heals them.

## `hoverbedreset`

- **Player sees:** a Sim reset while asleep on the hover bed (Into the Future) keeps "Gently Floating" (+10, no time limit) until he gets out of a hover bed again.
- **Cause:** `RelaxingPosture.OnReset` calls `bed.RemoveBuffs`, `SleepingPosture.OnReset` does not.
- **Fix:** after EA's reset of a sleeper the same call, only for the hover bed, and only when he is no longer in it. As for one lying awake, "Comfy" goes too.
- **Not changed:** other beds lose Comfy after a reset only when the Sim was awake. Not repaired here. A hover bed sold with the sleeper in it was not followed. Old leftovers in a save stay.

## Tests

Queue `moodclocks-1223`: `chatmoodstay-force`, `hoverbedreset-force`, then `moodclocks-saveload` (a real save and load, `verdict: HEALED`; "UNCLEAR" is no verdict). Off = BROKEN, on = FIXED. Controls: an insult inside a chat (EA starts the clock when they part), a stopped clock of another moodlet, EA's reset of the posture awake in the hover bed. `hoverbedreset-force` is SIMULATED: a Sim gets EA's posture and moodlets of the bed, and EA's `OnReset` of that posture is called directly. Going to bed, falling asleep and the rest of the Sim's reset are not measured. The repro gives Goodbye Rude to two Sims in a friendly mood, which the menu would not. Not covered: scolding, dismissal, a chat that goes on with a third Sim, the other three moodlets.
