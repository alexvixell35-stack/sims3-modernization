# 11902: hooks on a method that a gameplay core mod replaces (`tools/static/coremod-check.ts`)

2026-12-22. A check of texts and tables. It runs without game files and changes nothing in the mods.

A widely used gameplay core mod (simler90's Gameplay Core Mod) replaces 468 methods of the game's scripts (docs/218). An audit on this day found hooks of ours that undid its corrections, did them twice or lost what its body does more. Each came from a branch whose document did not name the overlap, or said that there was none. This check asks for that line.

## Use

```
node tools/static/coremod-check.ts                      the working tree against upstream/main
node tools/static/coremod-check.ts origin/fix/a ...     branches
node tools/static/coremod-check.ts --list               every hook on such a method, no gate
node tools/static/coremod-check.ts --self-check
```

- Hooks come from `docs/data/swap-stack-audit.csv`, which its own gate keeps complete. The mod's methods come from `docs/data/mod-method-diff.csv` (names and hashes, no code).
- A hook that the base does not have, on a changed method, needs a section in a numbered document the branch changes, with the method's name and the core mod in it.
- FAIL: no such section, or a sentence in it that says the mod does not change the method. A sentence that only says that no code was used does not count.
- Limits: matched by type and method name, not by overload. A target computed at run time is listed as "look by hand". Hooks one call away from a changed method are not found.

## What to write

One or two sentences: what the mod's body does there, and what the hook does then. The choices, best first:

1. The hook calls the installed body and only changes what goes in or comes out: it stacks.
2. The hook asks whose body is installed (docs/11900, `BodyOwner`) and leaves to the mod what the mod does.
3. The hook stands down on a body that is not EA's.

Say also whether the proof run had the mod installed. Beside the mod an off arm runs the mod's body, so "no bug seen" there says nothing about EA's.

## First run

On released code and the open pull requests of 2026-12-22: 57 hooks in the released code sit on such a method; 115 more in the pull requests, 51 of them without a line. Those are older than the check and are not changed by it.
