# `NOBJ`: the trailing section of a lot record (2026-12-26)

Question from docs/1060 11.10. Offline work on 4964 page copies and the two executables. Addresses are Steam 1.67; EA 1.69 where named.

**Result: do not cut a non-empty section. Keep refusing the 1685 pages.** Object data refers to its entries by index.

## 1. Layout
Header of 28 bytes, u32 each: `NOBJ`, 0x101, object count N, object table offset (28), key count K, key table offset (28 + 8N), data offset (+ 16K).
Then N x (type, offset in the data), K x 16-byte resource keys, then the data. [verified in the writer]

- 1685 of 1685 non-empty sections: header fields agree, K = 0, offsets start at 0 and ascend. 6183 objects, all of type `0x2860B6D5`, and every body starts
  with a key of resource type `0x02D5DF13`. [verified, counted]
- **The bodies are not parsed.** "Consumed exactly to the end" is not proven: the section has no size per object, so the last body was taken to run to the end.

## 2. Writer, reader, condition
| What | Steam 1.67 | EA 1.69 |
|---|---|---|
| Section writer | `0x007D44E0` | `0x007D43F0` (same prologue and fourcc site) |
| Section reader | `0x007D47B0` | `0x007D46C0` (same prologue and fourcc site) |
| Lot save, vtable +0x28 | `0x00C6F520`, calls the writer at `0x00C6FAEE` | `0x00C6E890` (docs/data map) |
| Lot load, vtable +0x24 | `0x00C70320`, calls the reader at `0x00C70B3B` | `0x00C6F690` (docs/data map) |

- `0x00C6FACC` tests byte +0x19 of the save context (third argument). Zero: write this lot's section and its offset and length. Not zero: write 0, 0. [verified]
- The same writer is also called at `0x00C62A46` (function `0x00C62860`), and the same reader at `0x00C67B7F` in `WorldManager_LoadLots 0x00C678D0`. [verified]
- So a normal save shares one table between the lots and writes it once at world level, and a page carries its own. [verified, see 5.1 and 5.2]

## 3. Contents and what needs relocation
- Type `0x2860B6D5` is registered at `0x007FD27B` by the module with the global `0x011D8D40`. The bodies look like Jazz state machines: a state machine
  resource key, then hashes and actor ids. [inferred from the bytes, the class was not read]
- **References are u32 indexes into the object table**, written by `0x007D4160` and read by `0x007D3990`. -1 gives null and success; an index not below the
  count returns failure. [verified]
- `0x007691C0` writes two u32 and then calls writer slot +0x0C, not the index slot +0x08, so it is not proven to write an index (5.3). Whether each position is in an object record or in another `NOBJ` body
  was not established, so the positions are not known.
- 64-bit object ids: the id at section offset 0x48 also occurs in the same lot record in 164 of 164 pages checked (lengths 192 and 232) [verified for that
  field]. These look like the persistent object ids, so no relocation as long as the merge keeps ids [inferred].
- A small u32 at 0x80 and 0xA0 (length 232, 10 pages): inside the script stream's range in 6, beyond it in 4. So not a script object index in general.
  Meaning unknown, may be a counter. [inferred]
- K is 0 in every page, so the key table needs nothing here.

## 4. In a save
- **Cut it: no.** With 0, 0 the lot load skips the section (`0x00C70B09`) [verified]. The indexes would then resolve in whatever table the context holds, or
  fail [inferred].
- **Keep it as it is: not shown safe.** The lot load tests only the offset at that point: any value other than 0 is read [verified]. But it first empties
  the context's table (`0x007D3950`, called at `0x00C70B31`) [verified]. If that is the table shared by the world's lots, later lots lose theirs [inferred].
- **Convert: the likely right way.** Append the entries to the world-level section and add the old count to every index [inferred].
- Setting every index to -1 is readable (see 3), but the effect on the objects is unknown.

## 5. Follow-up (2026-12-26)
### 5.1 One shared table at world load: "keep it as it is" is out
- `WorldManager_LoadLots 0x00C678D0` builds one reader table on its stack and puts it in the I/O set at +0x10 (`0x00C67951` to `0x00C6DF00` to
  `0x009375A0`). It fills that table at `0x00C67B7F`, before the lot loop (call at `0x00C67D0F`), which gives every lot the same set. [verified]
- Lot load takes its table from set +0x10 (`0x00C70ABF`), empties it, then reads the lot's section. [verified] So a lot with its own section removes
  the world entries for all later lots. The base class path to the lot load passes the set on (`0x00AA90A6`) [verified]; the in-game class goes
  through `Lot_Load_Thunk 0x00ACF9D0`, whose body was not read [inferred to be the same].
- The single-lot load `0x00C6E060` makes its own table and set, so there a lot section is harmless. [verified]

### 5.2 Byte +0x19
- Only setter found: `0x00936DB0`. Its only direct caller in the exe is `0x00C628F1`, which passes world manager byte +0x45. [verified]
- `Save_Native 0x00AB1030` sets +0x45 to 1 at `0x00AB12AB`, calls `Save_WritePackage`, and sets it back to 0 at `0x00AB12B4`. [verified]
  The world-level section is written only when +0x45 is not 0 (`0x00C62946`). [verified] The world-file save `0x00C6CC40` leaves it 0 [inferred].
- **The pages are written by our own code:** `native/ts3native/clouded.cpp:2398` calls `0x00936DB0` with 0. [verified in the source]
- 5 of 5 local saves: one `NOBJ`, in the resource of type `0xCF84EC98` (N = 242 to 616), and none in a lot record. [verified, counted]

### 5.3 Writers of an index: not listed
- `0x007D4160` is slot +0x08 of the writer vtable `0x0101A218` and has no direct caller, so every use is a virtual call. [verified]
- The virtual call sites were not searched. Whether the positions can be found without parsing every native type is UNKNOWN.

### 5.4 Body of type 0x2860B6D5: not parsed (0 of 6183)
- Not needed to copy the bodies: the lot record stores the section's offset and total length (`0x00C6FB05`) [verified], and the object offsets are
  relative to the data, so the data can move as one block. Whether a body holds indexes itself is unknown.

### 5.5 Decision: offline relocation of existing pages is UNKNOWN. Refuse them for now.
| Alternative | Needs | Limit |
|---|---|---|
| Refuse (today) | nothing | 1685 of 4964 pages stay out |
| **Record the positions when our code writes the page (cheapest real fix)** | a private vtable copy on our own writer object (`g_clOut.wr`), whose slot +0x08 notes the stream position; the list stored with the page; no hook in EA code | only pages written after it; needs a build and a game test; not designed further [inferred] |
| Write the page with byte +0x19 = 1 | our own call of the section writer, else the entries are lost | the indexes still need relocation, so no gain alone |

## Next
1. Read writer slots +0x0C (`0x007D37C0`) and +0x04 (`0x007D4030`): do they write an index too? The recorder must cover every slot that does.
2. Search the virtual calls of slot +0x08, starting from the type objects made in `0x009375A0`. This settles 5.3.
3. Check that a position in the writer's stream maps to a position in the page's lot record.
4. Read `0x00ACF9D0` to close 5.1 for the in-game lot class.
