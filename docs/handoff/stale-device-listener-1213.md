# Stale D3D device listener: owner of the FrameDb_DrainEvents wild call (2026-12-13)

Static task, no build, no game run. Binary: `game-copy/bin/TS3W.exe` (1.67). Dump: the Apex minidump of `sv-healthy-saveload`, queue `save-empty-lot-1212`, build 0.36.350-savepaged1212. EA 1.69 was not checked.

## Conclusion

- **EA bug: the device-listener list has no lock and two threads change it.** The script side adds SimBuilders on the sim thread; the main thread adds and removes listeners (SimBuilder destructor, lot lights, renderer). [verified static; that Create runs on the sim thread follows from it being a script internal call, not measured]
- **No destructor skips the unlink. The unlink itself silently does nothing** for a node the race has dropped from the forward chain. The node is then freed while `head.prev` still points at it, and the next add writes 4 bytes into the freed block. [verified static + interleaving model]
- **That this race caused this crash is inferred, strong:** the dump shows exactly that end state, but not which object was freed or when the two threads met.
- **Not our code and not Apex** [verified by search, limits in section 4].

## 1. What the dump shows [verified]

Node layout: `+0` vtable, `+4` next, `+8` prev; links point at the neighbour's `+4`. List head = device wrapper `+0xE4` (next) / `+0xE8` (prev).

| Address | What | Values |
|---|---|---|
| `0x18043284` | list head (device wrapper `0x180431A0`; the list-name pointer of the ctor `0x610E20` sits at `0x1804326C`) | next `0x18046D94`, prev `0x71B85554` |
| `0x18046D90` | first listener, renderer class, vtable `0xFF7D7C` | prev = head |
| `0x71B85550` | SimBuilder, vtable `0xFE46A0` | next = **head**, prev = `0x318E8D64` |
| `0x318E8D60` | live transform message, start of a fresh 4-message block | `+4` = `0x71B85554` |

- The SimBuilder is the list **tail**. Its prev is the old tail, whose memory is now the message block. So the old tail was freed while `head.prev` still named it.
- The message's other fields are intact, so the write came after the block was reused and the message was filled.
- Two writes give this picture: the SimBuilder's own add (old tail's next = new node), or the later unlink of a node between the two. The dump does not separate them.
- The call chain explains the fault address: manager = SimBuilder node, its "vtable" = list head, slot 0 = first listener node `0x18046D94`, which is data.
- **2026-11-02 crash (docs/144 section 3.5.1): same pattern.** Manager `0x35B1FAE4`, "vtable" `0x13312F44`, eip `0x133169C4`: node, head, first listener. Head to first listener is `0x3A80` there and `0x3B10` here. [inferred, strong; that dump was not reopened]
- **docs/259 section 9 (Apex 3.1.1 crash 2) is probably the same bug.** Two live SimBuilders sat in a route destination list, linked at `+4` / `+8`. Destination nodes use the same offsets, so a destination that reuses the freed tail gets the SimBuilder chain written into its next field. That section already left "two threads changing the same list at once" open. [inferred]

## 2. The race [verified static]

- Add `0x610500` and remove `0x610550` (unlink `0x6104B0`, its only caller) take no lock and do not test the owner thread.
- Both first search **forward** from the head (`0x619B60`). Add skips a node already found. **Remove skips a node not found, and reports nothing.**
- Sim thread: `IC_CASUtils_SimBuilderCreateImpl 0x5A52D0` -> ctor `0x5E4150` -> add (`0x5E44A9`). `SimBuilderCachePartImpl 0x5A5690` -> `0x5E3CF0` can add too.
- Main thread: `SimBuilderFreeImpl 0x5A91B0` only posts message `0x1FC9AD87`; handler `0x5AD500` runs dtor `0x5E44C0` -> remove (`0x5E44DC`). It uses the same post slot as BuildModel, whose handler is measured on main (I-42-1).
- So "free builder A, create builder B" in one script makes main remove A while the sim adds B.

Interleaving model (each load and store one step, scratch script, not committed):

| Two operations at once | Interleavings | New node lost from the forward chain | Its later free + next add writes into the freed node |
|---|---|---|---|
| remove tail X, add Y | 792 | 750 | 120 |
| add A, add B | 3,432 | 3,080 | 1,090 |
| remove a middle node, add Y | 792 | 0 | 0 |

Counts are interleavings, not probabilities. The real window is a few instructions.

**The damage stays.** Once the forward chain has lost the tail, later adds link behind the lost node and cannot be found either. Every later remove of such a node is skipped, so one race can cause several writes into freed memory, minutes later and in unrelated objects.

## 3. Who registers

19 add calls, 17 remove calls [verified: scan for direct calls]. The first four rows were read further; for the others only the add and remove sites were read, not every path to the free.

| Class | Add | Remove | Note |
|---|---|---|---|
| SimBuilder (0x280 bytes, node at +0, flag +0x68) | `0x5E44A9`, `0x5E17E6`, `0x5E207D`, `0x5E3D26` | `0x5E44DC`, first step of the dtor | created on sim, freed on main; the frequent one |
| Lot light object (node +8) | `0xADC410` | `0xADB771` | main, room light work (docs/259) |
| Renderer services | `0x6E0E9B`, `0x6E0EB0`, `0x6E0EBE` | `0x6E3882`, `0x6E38F6`, `0x6E3928` | start / stop |
| SimService (node +0x10, flag +0x28) | `0x5ED267` | `0x5EC143` | start / stop |
| Class with vtable `0xFF3BF4` | `0x6B015E` | `0x6B0181` | dtor |
| Node +0x210 objects | `0xA5C82A`, `0xC389DD` | `0xA5C5BB`, `0xC3761D` | |
| Object designer service (node +0x10, flag +0x60) | `0xB3397D` | `0xB34724` | |
| Others | `0x7DD512`, `0x7F202B`, `0x9D8068`, `0xC2FE1C`, `0xC7F522`, `0xD6265D` | `0x7DD405`, `0x7F18F5` / `0x7F1901`, `0x9D90DC`, `0xC2FCA2`, `0xC7F332`, `0xD6234C` | paired |

Which class the freed node had is **not known**. Its node sat at the start of the reused block, which fits a SimBuilder (node at +0) but also other classes.

## 4. Ours or Apex?

- **ts3native:** no source names `0x610500`, `0x610550`, `0x619B60`, `0x6104B0`, the SimBuilder ctor / dtor or the Create / Free calls (only the address tables and the memdiag census, which reads). castrim and thumbstall hook CacheOutfit and BuildModel, not create or free. [verified grep]
- **ts3fixes:** creates no SimBuilder. The test agent does in one command (`ContentHandlers.cs:775`). [verified grep]
- **Apex 4.3.14 (the copy in game-copy):** no code reference to the list functions; it reads the device global once. S3SS and S3PP copies: no literal. A pattern scan at run time would not show in this search. Apex's device-reset behaviour was not traced; no reset is needed for this crash.
- `[UnseenAnim]` is on in both crash runs, but its messages are the victims, not the writers.

## 5. Risk for players

- Vanilla has the race. Each hit is rare, but the symptom is a random crash elsewhere, so it is under-reported.
- More SimBuilder creates on the sim thread, and more light or builder removes on main at the same time, raise the chance. Clouding that rebuilds Sims and lot lights would do that. [inferred, rate not measured]
- Two hits of the drain form in our test runs are known (11-02 and 12-13), plus the probable docs/259 one.

## 6. Fix and detector (proposal)

1. **Lock (the fix).** Detour `0x610500` and `0x610550`, whole functions, with one recursive critical section around EA's code. Entry bytes to move: 6 at `0x610500`, 5 at `0x610550`, no relative operand [verified]. No hook of ours is listed there. All direct callers go through these two functions. Results stay the same, so no household exemption is needed.
2. **Guard in the same remove hook.** If the node is not found forward but `head.prev` or its own prev still names it, unlink by its own links after checking both neighbours, then count and log one line. With the lock this must stay 0.
3. **Detector.** The same hook: count adds and removes per thread, and check `head.prev.next == head` under the lock. Log the first failure with the node vtable, thread and caller. It is cheap; keep it always on.
4. **Not covered by 1:** the lost / reset walkers (`0x610590`, `0x610D69`) also read the list without a lock. They run only on device loss or reset. Leave them until a dump points there: holding the lock during listener callbacks needs a deadlock check.
5. EA 1.69 needs its own addresses first.

Estimate: 30-60 min agent work (hook, self-check, gate) plus one live job of 8-15 min that shows adds from the sim thread and removes from main. That job also settles I-1213-2.

A guard at `0x593869` (check the manager before the call) would only hide this crash form; the same write hits other objects.

## 7. docs/51 entries (to add at merge)

| ID | Source | Claim | Evidence | Check | Expected | Refuted by | Verdict |
|---|---|---|---|---|---|---|---|
| I-1213-1 | this file, section 2 | Add `0x610500` / remove `0x610550` change the listener list without a lock, and remove silently skips a node missing from the forward chain | disassembly of both, `0x619B60`, `0x6104B0` | static only | - | - | verified static |
| I-1213-2 | section 2 | SimBuilders are added on the sim thread and removed on main | Create is a script internal call; Free posts `0x1FC9AD87` to handler `0x5AD500` | thread counters in the add / remove hook | adds: sim; SimBuilder removes: main | all on one thread | inferred |
| I-1213-3 | section 1 | The 12-13 and 11-02 drain crashes come from this race | dump: SimBuilder is the tail, its prev is reused memory; 11-02 has the same node / head / first-node pattern | detector count without the lock, 0 with it | no drain crash with the lock on | a stale tail with the lock on | inferred, strong |
| I-1213-4 | section 1 | docs/259 crash 2 is the same bug (a destination reused the freed tail) | two SimBuilders linked at +4 / +8 in a destination list | none planned | - | a destination freed while linked | inferred |

## Open

- Class of the freed node, and the moment of the race (the dump has no history).
- SimBuilder creates per minute, clouding on against off.
