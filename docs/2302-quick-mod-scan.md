# 2302. The mod scan at the first world load reads only what can matter

Status: part of `deadrefdescrev` (`DescWriterScan.cs`), no switch of its own. Tested in game (section 3).

## 1. What is slow

At the first world load of a session `deadrefdescrev` (docs/336 §11) reads the IL of every method of every mod, to learn which mods write
one of seven fields (`Coworkers`, `FormerBoss`, `mChessRankingNextChallenger`, `Pregnancy`, `mDad`, `mJob`, `mSchool`). With 138 mod assemblies
that is 60,731 methods and 3.98 s of the load screen. [measured] Nearly all of it is decoding bodies that name none of these fields.

## 2. The change

A body can write such a field only through a token: a MemberRef of the field, or of a member that reaches fields by name (`FieldInfo.SetValue`,
`Type.GetField`, `Type.InvokeMember`, anything in `System.Reflection.Emit`). The fields are EA's and reflection is in mscorlib, so in a mod
these are always rows of its own MemberRef table.

- `Touching` walks that table once per assembly and keeps the tokens that matter. No such token: the assembly is left out.
- Else a body is decoded only when it holds one of those tokens (`Names`, a look for four bytes). A false match only costs a full read.
- A row that cannot be resolved for an unknown reason counts as a token that matters. A missing member (`Missing`) cannot run, as before.

The full read stays for an assembly that defines one of the target types itself, for one with several modules, and for the scan of
`simdescindex`, which looks for calls as well.

The counters for methods, unreadable bodies and missing tokens now count only the assemblies that are read.

## 3. Test

`node tools/selftest/deadrefs/run.ts`: over all methods of the test program, none that the full read calls a writer is skipped.

In game (Steam 1.67, Bridgeport, 138 assemblies), one start each:

| | Before | After |
|---|---|---|
| Scan | 3,977 ms | 1,226 ms |
| Methods read | 60,731 | 48,175, most of them only looked through |
| Writers found | 17 | the same 17, same offsets |
| Pins | 8 hooked, 2 without hook, 4 mismatches | the same |
| Kinds not trusted | all four | the same |

## 4. Not covered

- EA 1.69 and the disc version: same code, not run there.
