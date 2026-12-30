# fold-safetycopy-1222: findings S1 and A2 of leg 19

Branch `bugfix/fold-safetycopy-1222` from `merge/clouding-fold-1221` @b66cffb69e.

Done:
- The code of f2a7bd442f + 04ded22e17 (bugfix/recskip-copyfail-refuse-1220) was taken over and widened: the strict arm no longer depends on RecordSkip. When the two branches meet, keep THIS version of `SgKeepWrite`, `KeepRefused`, `KeepWarned` and the tests; `KeepStrict` is gone.
- S1: a failed copy (-1) makes `SaveInfoHook` return 11 before EA's write, the player is told, the next save tries the copy again (counter 9581). Exempt: travel saves, a town move that cannot be stopped, and a copy that could not be armed; those are written with a warning (counter 9582).
- A2: a save written although its copy failed is marked as kept, so the overwritten save is never announced as a full copy. The selftest that pinned the wrong behaviour is corrected.
- What EA does with the error: docs/51 "Safety copy failed = save refused".

Checks: saveguard selftest, native selftest-only, ts3fixes package compile, hook-sites check. No full selftest, no gate, no mutants, no build registered, not run in game.

Pre-mortem:
- A copy that fails every time (a save path that cannot be parsed, a file locked by another program) refuses every save of that name while damaged lots wait for a copy. Way out: Save As with a new name; the notice says so.
- Retry copies: each refused save tries one copy, a half copy is removed.

Left:
- N1 (clouded-offload.inl CoDrain timeout) is NOT started: token limit. The drain has callers with different needs: page-in (`ClPageInPrep`, answer -2 = busy) and page-out can defer; a native save, world open and world quit cannot simply skip. Let CoDrain return whether it drained, and also cover `CoPageReady` and `CoBeforeRewrite`.
- A game run: disk-full or locked-file copy failure, then a second save. The repro draft is on bugfix/recskip-copyfail-refuse-1220 (`save_lock`, 8bf11d437e).
