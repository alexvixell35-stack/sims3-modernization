# 12584. The type table groups classes by name, and 4,500 are called "Definition" (2026-12-28)

Status: proven in game 2026-12-28 (runs typehash-1off, typehash-1on). Source `native/ts3native/typehash.cpp`, selftest `typehash-test.h`, measurement `mods/ts3fixes/src/TypeHashChecks.cs`.
`[TypeHash] Enabled=1` in ts3native.ini. Steam 1.67 only. Nothing in a save, no tuning file. Code claims are [verified, disassembly] unless marked. Mutation run: skipped.

## Cause

`Object.GetType` and `typeof` go through `mono_type_get_object` `0xEA8A00`. It finds the `System.Type` of a class in a hash table per domain (`domain+0x40`), made on the first call with the hash `0xEA8880` and the compare `0xEA8720`. For a class the hash is the type byte and the class name, without the namespace or the outer class.

In the decompiled game code 4,543 of 18,688 class declarations are called `Definition` (the interaction definitions; the next most common name has 42). Every one of them that was asked for sits in one bucket, and a lookup walks through it.

Measured [run typehash-0, Bridgeport, S3PP's Mono Type EHash Probe on], middle of 15 turns, two readings:

| `GetType` of | classes | time |
|---|---|---|
| interaction definitions called `Definition` | 1,090 | 9.2 and 9.5 us |
| the objects in town | 813 | 1.8 and 2.1 us |

In four natural runs (gcwho-4, 5, 6, 8) 45 freeze samples outside the collector had `InteractionObjectPair` on the stack; 29 of them were in `Object.GetType`. Bridgeport had 86,860 interactions on its objects, and each one asks for types when it is made.

## Fix

The compare takes two classes (`0x12`), value types (`0x11`) or vectors (`0x1D`) for equal only when their data pointer is the same (jump table `0xEA8860`, case 2). So the hash of that pointer gives the same answers. Our hash uses the pointer for these three kinds and calls the game's own hash for all others.

Only the operand at `0xEA8A2C` changes, the one place that names the hash. A table keeps the hash it was made with, so the change is refused once the collector is up; a table is never changed half way.

S3PP's probe stands in front of the lookup and recognises the table by its compare function, which stays.

## Test

- selftest `TestTypeHash`: 4,543 classes spread over the buckets, same class same number, all other kinds go to the game's hash.
- `Fixes.TypehashCheck time` in game, `Enabled=0` against `Enabled=1`: the same type object for every class, and the time.

One CI build, only `[TypeHash] Enabled` differs, Bridgeport, S3PP's probe on in both:

| `GetType`, middle of 15 turns, three readings | off | on |
|---|---|---|
| interaction definitions called `Definition` (about 1,095 classes) | 8.66, 8.55, 8.51 us | 1.12, 0.21, 0.19 us |
| the objects in town (about 810 classes) | 1.96, 1.44, 1.70 us | 0.97, 0.19, 0.22 us |
| wrong type objects | 0 | 0 |

Both runs loaded the town normally (83 lots, 139 Sims), no script engine error. Short runs: no freeze count yet, and no save and load (nothing of this is in a save).
