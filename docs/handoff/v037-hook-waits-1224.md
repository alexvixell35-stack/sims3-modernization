# v0.3.7 hook waits (2026-12-24)

Branch `bugfix/v037-hook-waits-1224`, from merge/v037-final-1224 @ cf59dbab18.

- Done: FfrStartHook's after-work moved to `FfrStartLoss` / `FfrStartTell`; its stale allow line removed. Behaviour unchanged [inferred from the code, no game run].
- Done: TwmHook checked, safe [verified, decompiled + callgraph]; evidence is a comment in `tools/selftest/waitinglocals/waiting-hooks.txt` (an allow line that matches nothing fails the test).
- Open, not changed (same as v0.3.6): `SocialReceiveFail.cs` lines 68 and 82 keep the `PpwCallback` closure (PetPutDownWait.cs:39) in a `SyncWaitHook` frame as a custom delegate type, which the tool does not flag. It crosses a wait [inferred, not traced]. Needs a fix or a proof.
- Tool blind spot: `DELEGATE_RE` in `tools/waiting-hook-locals.ts` misses named delegate types such as `SyncLoopCallbackFunction` [inferred from the regex].
- Not run: full selftest, gate-check, any game test. Registered sets not rebuilt.
