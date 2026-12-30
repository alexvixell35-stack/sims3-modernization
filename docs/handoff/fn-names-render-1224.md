# Function names, lane D (renderer): handoff after leg 3 (2026-12-24)

Branch `feature/fn-names-render-1224`. No game run. Existing symbol files untouched.

## Output
- `tools/ghidra/symbols/ts3w-1.67.render.csv`: 363 names, 226 verified, 137 inferred. Leg 1 gave 154 of them. No address or name is used in the two existing symbol files (machine placeholders `__hN` do not count).
- The tag `[inferred]` on most leg 2 names means: chosen from the EA allocation tag or parameter strings in the body plus the named callees. The body itself was not read. Use these as a pointer, not as a fact.
- `tools/ghidra/names-to-csv.ts`: makes the CSV from the work list, lists conflicts, never overwrites (`--selftest`).
- `tools/ghidra/FnDump.java`: writes every instruction with its references (45 s, 38,952 functions). `tools/ghidra/fndump.ts`: offline queries on that dump (`com`, `show <address>`, `--selftest`).
- Local only, `game-copy/ghidra-names-d/work` (Ghidra is not needed again, `dump.tsv` has it all): `names.txt` is the source list, `csv.sh` rebuilds the CSV, `push.sh` pushes. `n.mjs <file>` adds inferred rows from `address name` lines, `up.mjs <file>` raises, replaces or drops rows. `k.mjs <address[:chars]>` prints a skeleton (calls, constants, fields), `s.mjs <address:count>` a body, `t.mjs` / `t2.mjs <lo> <hi>` unnamed functions with strings, `g.mjs` users of a global, `fnv.mjs` hash lookup.

## Coverage
Raw device calls: the tracker finds 75 call sites through `IDirect3DDevice9` in 45 functions. Every function has a name now except `0x6945C0`. 75 is not the total: calls where the device pointer goes through the stack or a register argument are missed (`Shader_Bind`, `Shader_SetFloatConstants`, `Shader_SetBoolConstants`, `Device_SetTexture_B/C`, `Device_ReadBackStateCache` and others). Those functions already had names from docs/37.

Read by one-line summary: `0x60E000-0x612000`, `0x614000-0x61B400`, and `0x6E0000-0x6F0000` for functions of 10 or more instructions. The share of named functions per range was not counted.

## Frame call tree
Older names come from docs/41, docs/538 and the symbol files; new names are marked *. This is the static call graph, not a runtime trace.

| Depth | Address | Name |
|---|---|---|
| 0 | `0xECA960` | MainLoop |
| 1 | `0x6EBB70` | Renderer_BeginFrame |
| 2 | `0x6B0500` | LightManager_FrameUpdate |
| 2 | `0x6E33F0` | RenderingJobs_Pop |
| 2 | `0x6E4130` | Renderer_RunDeferredCallbacks |
| 2 | `0x6E01B0` / `0x6DFEC0` | RenderPickManager_ResolvePickReadback / RenderPickManager_RenderPickFrame |
| 2 | `0x6EBA90` | Renderer_ChooseFrameJobs |
| 1 | `0xEC9F00` | Frame_RenderAndPresent |
| 2 | `0x611620` | Device_BeginScene |
| 2 | `0x7EB6D0` | SceneWindow_Draw (through the UI tree, docs/41) |
| 3 | `0x6F3F90` | Renderer_DrawScene |
| 4 | `0x6EBE30` | Renderer_CullShadowView, with `0x6EBD70` Renderer_SetupShadowCull*, `0x6E9F00` Renderer_SetupShadowCamera*, `0x6E6530` Scene_CullIntoRenderSet |
| 4 | `0x6F1B00` | Renderer_CullMainView, with `0x6E6570` Scene_CullAndSort, `0x6F16B0` RenderSet_Sort |
| 4 | `0x6EA260` / `0x6EBF50` | Renderer_CullReflectionView / Renderer_CullShadow2View |
| 4 | `0x6F1D10` | Renderer_SortMainRenderSets |
| 4 | `0x6E4720` | LightRig_FlushDirtyEntries |
| 4 | `0x6EC0C0` / `0x6EC840` | Renderer_DrawShadowMap* / Renderer_DrawShadow2Map* |
| 4 | `0x6F1390` | Renderer_DrawReflectionPass, with `0x6E9390` Renderer_ClearPassTargets*, `0x6F0DB0` Renderer_DrawMainRenderSets |
| 4 | `0x6ED0A0` | Renderer_DrawPassAfterMainCull |
| 3 | `0x6F1D90` | Renderer_DrawMainPass, with `0x6EE970` Renderer_DrawDebugOverlays* |
| 2 | `0x611760` | Device_EndSceneAndPresent |
| 1 | `0x6E8810` | Renderer_EndFrame: job wait, `0x6E2120` RenderingJobs_Advance |

State caching under the passes: Device_QueueRenderState* `0x60E860` and Device_QueueSamplerState* `0x60E900` write a cache and dirty bits, `0x60EAD0` Device_ApplySamplerAndRenderStates sends them to the device.

There is no render thread (docs/41). The hand-off is the frame ring and the message list of the sim thread, plus the render jobs.

## Error rate
- Leg 1: 20 random names (12 verified, 8 inferred) read in the disassembly before leg 1's evidence: 0 wrong, 8 raised to verified. The names themselves were known to the reader, so this is not fully blind.
- Outside that sample, 2 leg 1 names were too vague and are replaced: `0x6EC0C0` and `0x6EC840` are the two shadow map passes, not scene passes.
- Leg 2 names made from tags: 16 random ones checked by skeleton, 2 wrong (`0x5EC100` is a shutdown, `0x603590` a writer), both fixed. Expect about 1 in 8 of the unchecked ones to have a wrong verb (create, read, write, register); the class part held in all 16.
- Not settled: `0x60EE30` (vertex or index buffer) and `0x6177D0` (which formats the table marks), both inferred.

## Proposed corrections to the existing lists (not edited)
| Address | Name now | Proposed | Evidence |
|---|---|---|---|
| `0x617440` | RenderSystem_EraseTextureEntry | RenderTargetMap_EraseSurface | [verified] erases from the map at +0x00, which `0x617580` fills with objects made by Surface_ctor `0x618060` |
| `0x6174A0` | RenderSystem_EraseRTTEntry | RenderTargetMap_EraseTexture | [verified] erases from the map at +0x20, which `0x617650` fills with objects made by Texture_ctor. "RTT" is not wrong (render to texture), so the two are not a clean swap: only the first name misleads |
| `0x799C70` | Profiler_RecordEvent | ShaderParamTable_SetMatrix | [verified] writes entry `index*16` of the global shader parameter table `[0x11D7530]` (docs/53): change counter, frame stamp, 4 registers, data pointer. Callers pass world, view and projection matrices. It is not profiling |
| `0x694240` / `0x6942C0` | Profiler_RecordMarker_UnitX / _UnitY | Gamma_SetShaderEnable (two values) | [verified] point parameter `[0x115894C]` at a constant vector. [inferred] that parameter is GammaEnable, registered in `0x6940A0` |
| `0x694140` / `0x694150` | LoadState_SetFlag1158988 / LoadState_ClearFlag1158988 | Gamma_EnableBlit / Gamma_DisableBlit family | [verified] the flag gates `0x6945C0` |
| `0x60F6A0` | LoadState_GetFlag27 | Device_HasGammaRamp | [inferred] device byte +0x27, tested with the windowed flag in `0x6945C0` |

`Device_SetState_0x07_Bool`, `_0x0E`, `_0x16_Table`, `_0x17_Table` and `_0xA8` belong to the same family as the new `Device_SetRS_*` names.

OpenBarrio's name list was not used.

## For draw cost
- `0x6945C0` Gamma_PrePresentBlit draws one extra full-screen pass before Present when the gamma blit is on and the device is windowed or byte +0x27 is 0 [verified in the body; how often it runs is not measured].
- The scene is drawn again for two shadow maps (`0x6EC0C0`, `0x6EC840`), each with its own culled set, clear and state block save and restore [verified].
- `Renderer_DrawMirrorAwareSets` `0x6EE5E0` can copy the render target to the scene grab texture `0x75BD7813` in the middle of a pass [verified in the body, condition not read].

## Leg 3 (2026-12-24)
Bodies were read as decompiler output, long ones only in part. Yes/no returns were checked in the disassembly for `0x72DBD0` and `0x70BE00` only. "[verified]" in rows raised by this leg means that reading, not an instruction by instruction check.

- **Our code at the wrongly named addresses: none.** native/, mods/, tools/ and queues/ have no hook, counter or patch at the nine addresses of the corrections table, nor at the addresses corrected in this leg. Searched as absolute address; the nine also as address minus the image base.
- Inferred names in `0x68D000-0x71C000`: 138 bodies looked at. 29 names replaced and 1 dropped (`0x699EF0`, not a describe function), so about 1 in 5 was wrong or misleading, worse than the 1 in 8 expected. Most were a constructor, destructor or resize called create, register or init. The rest was raised, except the list below.
- Still inferred there, because the part read does not settle the name: `0x709570`, `0x6C5C20`, `0x6F7430`, `0x706F80`, `0x707680`, `0x709330`, `0x70A890`, `0x70AE30`, `0x70B2F0`, `0x70BBF0`, `0x70DB70`, `0x715140`, `0x7154E0`, `0x71A160`. Doubtful verbs: `0x70AE30` (seems to return a texture key), `0x70BBF0` (seems to look up a shader variant by key list).
- Hot functions of docs/71: `0x7347C0` Resource_UnpinAndStampTime (owner class inferred), `0x72DBD0` ResourceDbIndex_ContainsKey, `0x72FFF0` ResourceKeyDeque_PushBackNewBlock, `0x7D80E0` ResourceKey_ResolveExisting. `0x5DA0C0`, `0x5EC6D0`, `0x91BAB0` and `0x4AC9C0` already have names in the existing lists and `0x6191D0` in ours; those five bodies were not read again.
- Idea, not measured: `0x7D80E0` asks the resource manager once per call and twice when the key is missing. A small per-key cache, dropped when a package is mounted or removed, could save the repeated lookups.

Not done: the new names (only 4 were added, target 200) and the blind check of 20 random new names. The context ran out after the reading.

## Leg 4 plan
1. New names from the dump: `game-copy/ghidra-names-d/work/c` (local) holds the decompiled bodies of 8,836 functions: `0x5A0000-0x735000`, `0x790000-0x7A0000`, `0xC00000-0xC90000` and the hot ones. Ghidra is not needed. `node c.mjs -m <chars> <address...>` prints them compactly with our names, about 20 per call at 350 characters. `up.mjs` takes `address|name|v or i|evidence` rows, then `csv.sh`.
2. Start with the helpers seen in this leg: `0x79B840`, `0x79A130`, `0x79B190`, `0x79FB20`, `0x799D10`, `0x799D60`, `0x799CB0` (shader set), `0x6CEF60`, `0x6C9620`, `0x6C9840`, `0x6C9B60` (material parameters), `0x9D87B0` (material substitution map), `0x6F4860`, `0x6DC110`, `0x6D0230`, `0x6D78F0`, `0x6D7C00`, `0x69E5E0`, `0x69E600`, `0x69E860`, `0x696CF0`, `0x697100`.
3. Draw path neighbours: `0x6EA490`, `0x6EA950`, `0x6EDC70`, `0x6EA060`, `0x6E9E30`, `0x6EB040`, `0x6FABB0`, `0x6FAC20`, `0x6FB0E0`, `0x6FB1B0`.
4. Shadows and lights `0x692000-0x6C8000`, terrain `0xC19000-0xC32000` and `0xC7D000-0xC82000`: most have no strings.
5. The inferred leg 2 names in `0x5E0000-0x608000`: same reading, expect about 1 in 5 wrong.
6. Check 20 random new names in the disassembly and give the rate.
7. Decide on the corrections table above, best in one change with the `ts3w-1.67.mainthread.csv` owner.
