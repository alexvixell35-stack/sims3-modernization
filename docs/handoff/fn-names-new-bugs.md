# Possible EA bugs seen while naming (lanes 1-4 and 7-10, 2026-12-24)

None is checked in game. "Verified" = read in the disassembly; "inferred" = the effect or a condition nobody showed. Every player effect is inferred. Addresses are Steam. Details and names: `docs/handoff/fn-names-new-lane{1,2,3,4,7,8,9,10}.md` and `docs/data/fn-names-new-lane*.csv`. Fix "open" = no row in `docs/data/fix-ledger.jsonl` and no code in `mods/` or `native/` for it (checked 2026-12-24). Add the bugs of a new lane here when the lane is merged.

## Likely crash, freeze or data loss

| Address or file | Verified (code) | Inferred (effect or condition) | Player effect (inferred) | Lane | Fix |
|---|---|---|---|---|---|
| 0x9A2A50 | a failed load of an existing list is ignored | the save replaces it with only the new entries | downloaded-content list loses its older entries | 1 | open |
| 0x9A1D10 with 0x9A2A50 | returns the result of the last add only | new entries are not saved when the last one is already listed | newly added entries are lost after a restart | 1 | open |
| BoatSteeringAdaptor.cs:91, SimSteeringAdaptor.cs:351 (ForceUpdateWalkStyle, native side 0x753C50) | moving-along objects are packed at index j, not j*4, so with two or more the values overwrite each other and the rest stays 0 (`RouteStart`, SteeringAdaptor.cs:117, is right; compared with 0x753C50, which reads 4 dwords per object) | effect in play | passengers or a led group get a wrong or no walk style (not a crash or data loss; here because the code error is clear and reachable) | 8-3 | open |
| 0x7529B0 (called by 0x753C50) | a new array with 0 entries frees the old arrays and sets them to null but keeps the old count at 0x1E0; the copy loop then reads from null, and the new arrays are not freed | that an empty list follows a list with entries in play | game crashes | 8-3 | open |
| 0xD74100 | a ToString that returns null gives a read at address 8 | crash on a script exception; no crash report searched | game crashes while handling a script error | 4 | open |
| 0x747060 (via 0x745C80, 0x40B700) | 0x745C80 returns null when the registry has no readable default command for htmlfile, and 0x40B700 reads through it without a test | the crash on a PC without that key | game crashes when it opens a web page | 10-3 | open |
| 0xEBA5B0 | waits without limit for the resumed thread; its lock and unlock calls are empty functions (0x5BFB90, 0xC0FD60), so the state bits and the event are not protected | a hang when that thread never answers; two threads that resume the same thread at once can leave one hanging; whether scripts do that is not known | game freezes | 10-3 | open |
| 0x99C410, 0x989CA0 | no test for keys already visited (only the key itself) | two packages that depend on each other recurse until the stack is full; whether real packages do is unknown | game crashes when loading or exporting content that depends on itself in a loop | 1 | open |
| 0x9CB4A0 with 0x9CB600 | a failed open leaves the file object in place; the next call takes it for open | reads and writes then fail | travel data cannot be read or written after one failed open | 1 | open |

## Others

| Address or file | Verified (code) | Inferred (effect or condition) | Player effect (inferred) | Lane | Fix |
|---|---|---|---|---|---|
| 0x9CB600 | the pointer at 0x70 is tested before the lock, not again inside | two threads can both create the travel database | travel data trouble if two threads race | 1 | open |
| 0x9CBD80 | copies a fixed 0x410 bytes | the source is the folder argument, so a shorter string is read past its end (second namer, not re-read) | possible crash or junk in a path | 1 | open |
| 0xA6A880, 0xA6B210, 0xBE84F0 | failed node allocation: the next link is written anyway | only when out of memory; allocator 0x4E3F90 returning null not checked | crash when out of memory | 1 | open |
| 0x9D19C0, 0x9D1AA0, 0x5A8CF0, 0xBE8440, 0xA67E70, 0xA67DB0 | new bucket array cleared without a test | only when out of memory | crash when out of memory | 1 | open |
| 0x4A44C0 | entries with two or more open records are not flushed; stream used without a null test | may be intended | some entries not saved, or a crash | 1 | open |
| 0x7356D0 (calls 0x734860) | hashes a wide string by characters, compares keys by pointer | two equal strings give two entries | duplicate entries, a little memory | 2 | open |
| 0x6B1390 | frees nodes without freeing the storage of the vectors at 0x20 and 0x50 | leak only if that storage can lie outside the node | possible memory leak | 2 | open |
| 0xB96C00, 0xB96DB0 | failed allocation used without a check | the allocator can return 0 here | crash when out of memory | 2 | open |
| 0x83FEE0, 0x83F210 | the vector buffer is not freed | inline storage, so no leak | none expected | 3 | no fix needed (if the storage is inline, as inferred) |
| 0x74AE70 | count read from the stream with no limit here (lane 3 marks the bug inferred) | a bad file gives a huge allocation | a damaged file crashes or stalls the game | 3 | open |
| 0x73B7B0 | the result of the calls for child nodes is dropped | a failed read goes unnoticed | damaged data is not reported | 3 | open |
| 0x98C000 | no upper limit of the file number | loops long when the files exist | long load with many numbered files | 3 | open |
| 0xB994E0 | - (lane 3 marks this inferred) | the level is not compared with the number of tables; a high level reads past the tables | possible crash | 3 | open |
| 0x4E86F0 | frees every block when the mark is in none | a wrong mark empties the allocator | possible crash later | 3 | open |
| 0x735B40 | the find call searches for the running position as a character, from index 0x3B | arguments swapped, semicolon list not split; no reader of 0x744 found in 0x730000-0x73C000 | maybe none; a semicolon list is not split | 4 | open |
| 0x4E1160 | with 300 threads in the table the new handle is closed but still stored by 0x4E1200 and 0x4E1270 | the game may never reach 300 | crash or wrong thread handle past 300 threads | 4 | open |
| 0x4E29A0 | thread record appearing during the wait leaves no result word | a caller that uses it (two pass null) | none seen: known callers pass null | 4 | open |
| 0x4DBB20 | opens with GENERIC_READ, calls SetEndOfFile on truncate, ignores the result | the file keeps its old content | a rewritten file keeps old content | 4 | open |
| 0x4DA3C0 | the largest-count exit jumps past FindClose | handle leak, probably never reached | handle leak | 4 | open |
| 0x565C80 | a failed load (ok byte 0) returns null without releasing the object | how often a load fails | memory leak | 7-3 | open |
| 0x9C6630 | the read count is tested only against 0, then the full block is written | that the source stream ever reads short | a written file holds old buffer bytes | 7-3 | open |
| 0x581D80, 0x9CA1E0 | a failed allocation (new handle, memory stream) is used as null | that the allocation fails | crash when out of memory | 7-3 | open |
| 0x62BEB0 | with two or more mailboxes it writes each position, then the first one again; returns false when the first has no position component although the output may be filled | that the false return matters | wasted work, maybe a missed mailbox | 7-3 | open |
| 0xD72E30 | allocation not tested before it is zeroed; a new count of 0 divides by zero | that a caller passes 0 | crash when out of memory or with count 0 | 7-2 | open |
| 0xB99150 (without the neighbour flag), 0xB99330 | level tested only against 0, not against the number of levels | that a caller passes a too high level | possible crash | 7-2 | open |
| 0xB9B8C0 | - (blind reader only, not read again) | the list is not emptied between levels, so lower levels test the higher roofs again | wasted work | 7-2 | open |
| 0xC2A370 | failed open or read returns null without releasing the new height map; failed allocation leads to a reference count write near address 0 | that the read fails in play | memory leak; crash when out of memory | 7-1 | open |
| 0x643210 | loop limit is node count minus 1, unsigned, tested only against 0 | that an empty path gets through 0x642880 | possible crash in routing | 7-1 | open |
| 0xC518D0 | for kind 0 the two numbers are shifted by 4 and 15 with no range check | that the counter passes 0x7FF, giving two walls one key | a wall drawn wrong | 7-1 | open |
| 0x6BC940 | uses the distance to the first plane whenever it is above 0, also when the second is larger | may be intended | small visual difference | 7-1 | open |
| 0xA5D430 | the path with free room copies 3 of 4 bytes | harmless: callers read insert only when the array is full | none expected | 8-1 | no fix needed (if harmless, as inferred) |
| 0x735F40 | first text not checked for null; when the first folder cannot be created, the second text is added to an empty path | that this happens in play | crash, or files in the wrong folder | 8-1 | open |
| 0x7461F0 | loaded flag set before the load, so a failed load is not tried again there | the effect | data stays missing until restart | 8-1 | open |
| 0xD828E0 | an array class writes its namespace, then the element class with its own | that array classes carry a namespace (name reads System.System.Int32[]) | odd name in script text | 8-1 (second reader) | open |
| 0x7425A0 | events-in-use count goes up even when no block could be made | the effect | events run out after low memory | 8-2 | open |
| 0x7422C0 | the loop has no erase; it ends only when window slot 0x10C leads to the erase | that the other case happens | possible freeze | 8-2 | open |
| 0xC39B00 | 16 bit indices of the merged wall range wrap above 65535 vertices, no test here | that no caller limits the size | broken wall graphics on huge lots | 8-2 | open |
| 0xC395D0 | plain memcpy, while 0xC394F0 and 0xC396B0 use the guarded copy 0x6157A0 | a crash there | possible crash | 8-2 | open |
| 0xAA5CB0 | reads start and end of the message array before the calls | that a handler adds to the array | possible crash or missed message | 8-2 | open |
| 0x753C50 (with 0x7529B0) | the number of object ids is not passed on; as many ids are read as there are specs | more specs than ids (not seen in the script code) | wrong walk style or crash | 8-3 | open |
| 0x800100 | a name with 0x plus a hex digit anywhere in it becomes that number, not the hash of the name | that such a name exists | content with such a name is not found | 8-3 | open |
| 0xC16920 | a first sky weight of 0.001 or less ends the sum, later weights are ignored and it returns -1, not a valid index (a first weight of 0 also divides 0 by 0, same result) | that a sky setting has such a first weight | wrong sky value | 8-3 | open |
| 0x9ADDF0 with 0x4DBE60 | the buffer holds 256 characters but 260 is passed, so a temp path of 256 or more characters writes over the return address | that such a temp path occurs (very rare) | crash when exporting downloaded content | 8-3 | open |
| 0xC8BF00 | a set of kind 3 or 4 without child items is marked purchased | that such sets exist | a set shows as owned | 9-1 | open |
| 0x9AFCD0 | file count goes to the vector resize without the stream size check that 0x7D96E0 has | that a damaged world package crashes there | crash loading a damaged world | 9-2 | open |
| 0xAD6860 | results of both copies are dropped | that a copy fails | an imported lot silently misses a resource | 9-2 | open |
| 0x7D8260 | the seek result is not looked at | that a seek fails | damaged data read without an error | 9-2 | open |
| 0x4A3DE0 | copies a name without a size check | that names are too long | possible crash | 9-2 | open |
| 0x4A3FB0 | detach with a null manager and none stored reads through null | that a caller does this | possible crash | 9-2 | open |
| 0x4E77C0 | the damaged-memory failure text is built and never read | that the output call was removed for the release build | none; a diagnosis is lost | 9-3 | open |
| 0xAB8DC0 | the sea check tests only the lot edges | that a lot has sea fully inside | sea inside such a lot is not noticed | 9-3 | open |
| 0xA81430 | floor feature geometry setup: when the allocation of a texture object fails, 0x619C80 is still called on the null pointer and writes to it; its result is dropped too | that memory is full while a lot is drawn | crash when out of memory | 9-3 | open |
| 0xAB0C20 | list of saves for a world: the result of the path builder 0xAAB430 is dropped | no effect known | none known | 9-3 | open |
| 0x747060 | returns true when CreateProcessW fails, does not fill in %1, waits up to 5000 ms on the calling thread; starts the browser with inherit handles set | the player sees it; the browser can keep inheritable game handles open after the game closes (whether the game has such handles is not known) | a link does nothing, or a 5 s freeze | 10-3 | open |
| 0x7E0C20 | the file delete result is dropped; the change flag (byte 0x58) is not set when only the id in the order list existed | that a file is locked; the missing flag is harmless (at most a stale id in the saved order) | a deleted collection comes back after a restart | 10-3 | open |
| 0xC34580 | exact less-than test runs before the test with tolerance | a few wall ends too many updated in cutaway view | none | 10-2 | no fix needed (if harmless, as inferred) |
| 0x79F8C0 | shader slot number not checked against 32 | only a damaged shader file writes past the stack array | crash with a damaged shader file | 10-2 | open |
| 0x72B480 | close frees the records and empties the tree at 0x50 but keeps the hash table at 0x74 | that the object is opened again | old keys show up again | 10-2 | open |
| 0xB97F80 | level tested only for below 0 | that a caller passes a too high level | possible crash | 10-2 | open |
| 0x6FCD80 | radius does not follow a scale in the matrix | that scaled matrices come here | scaled models may be culled wrongly | 10-2 | open |
| 0x98DD00 | the first path is pushed again at 0x98DD75, so the second file is never measured | a cache over the limit still gets content | a cache file grows past its limit | 10-1 | open |
| 0x98DDC0 | with the flag it takes the first list entry with no empty test | that the list can be empty there | possible crash | 10-1 | open |
| 0x4DBC60 | only the low 32 bits of the file size | that such files occur | a file of 4 GB or more looks small | 10-1 | open |
| 0x4DBBF0 | test for an existing target and the move are separate steps; the move always replaces | a target appears in between | that file is overwritten | 10-1 | open |
| 0x6B9FE0 | always clears and uses the built-in bucket array, no check of the new count or of the old array | that a second growth happens | entries lost | 10-1 | open |
| 0x9931F0 | hexadecimal fields are not checked; a damaged field is stored as parsed and the record counts as valid | only with a damaged patch list | a damaged patch list is taken as valid | 10-3 | open |

Ruled out: 0xACB130 (object list between levels) is NOT a bug [verified: disassembly]: 0xAC9460 empties the output vector when its last argument is set, and 0xACB130 passes 1.
