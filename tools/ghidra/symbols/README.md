# Function names for TS3W.exe (Steam 1.67)

Names for functions, a few labels and data addresses in the Steam 1.67 `TS3W.exe` (SHA-256 `10b2423e2368e161774462b0ef1960231ad0af298d564a7bb6a6e78c5e880609`, image base 0x400000). Addresses do not fit other builds, such as the retail or EA app versions.

The names are ours: given by us, read from identifiers in the exe, or matched to public library source. They are not EA's symbol file. **Many are inferred and some will be wrong.** Check a function before you rely on its name. There is no game code here.

## Files

Every file has the columns `address,name,type,comment`, except `conflicts`. This is the order to load them; a later file wins:

| File `ts3w-1.67.*.csv` | Rows | What it holds |
|---|---|---|
| `auto-names` | 16,705 | made by script from vtables, allocation tags and tables; many only describe a structure (`vt_...`, `ret_0_...`) |
| `mainthread` | 9,820 | call tree of the main thread; `Parent__h12` is a placeholder, not a name |
| `lots`, `resource`, `routing`, `render` | 110, 159, 586, 363 | one subsystem each |
| `mono-names`, `mono-read` | 622, 105 | Mono runtime and garbage collector |
| `symbols` | 3,842 | the main hand-kept list, with the script binding table |
| `read-names` | 15,844 | newest list: functions read one by one, library matches, vtable slots and script bindings; many notes give the inputs and the return |
| `conflicts` | 3,144 | addresses where the lists give different names, often only another spelling. All are open: treat each as uncertain |

The comment starts with how sure we are: `[verified: ...]`, `[registered: ...]` (from a binding table, body not read), `[inferred: ...]` or `[unverified: ...]`. "Verified" says what was checked, which can be the function's behaviour and not the exact name. `basis` in `read-names` says what the name rests on; `behaviour` means the name is our own wording. `[cut]` marks a shortened note.

## Load into Ghidra

Run `tools/ghidra/ImportSymbols.java` once per file, in the order above (not `conflicts`). It checks the SHA-256 of the program first. In the Script Manager it asks for the CSV; its header shows the command line form. Work on a copy of your project, since it renames functions.

## Credits

Some TS3W.exe function names were identified by comparison with Mono 1.2.3 (runtime LGPL v2, © Ximian/Novell; eglib MIT, © Novell) and its Boehm GC (© Boehm, Demers, Xerox, SGI, HP). No Mono source is included.

Other names come from the public names of these libraries. No source of them is included either. Licences as their projects publish them today:

- Lua 5.1.1: MIT, © Lua.org, PUC-Rio. LuaSocket 2.0.2: MIT, © Diego Nehab.
- zlib 1.1.3: zlib License, © Jean-loup Gailly and Mark Adler.
- libpng 1.0.5: PNG Reference Library License, © The PNG Reference Library Authors.
- libjpeg 6a: Independent JPEG Group's licence, © Thomas G. Lane. This work is based in part on the work of the Independent JPEG Group.
- EASTL: BSD 3-Clause, © Electronic Arts.
- Expat: MIT, © Thai Open Source Software Center Ltd, Clark Cooper and the Expat maintainers. Listed for completeness: no name here is marked as matched to its source.
