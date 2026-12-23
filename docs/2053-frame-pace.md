# 2053. Frames shown at even times: the limiter waits before Present, not after it

Status: `[FramePace] Enabled=1`, default on. Works only while Sims3SettingsSetter's (S3SS) frame limiter is on.

## 1. What is wrong

- The game has no frame cap of its own (docs/41). Most installs use the one of S3SS, "Smooth Patch Precise", `frameRateLimit`.
- S3SS puts its wait over the compare at `0xEC9FBA`, right after `Device_EndSceneAndPresent 0x611760` in `Frame_RenderAndPresent 0xEC9F00`
  [verified, `patches/smooth_patch_precise.cpp` and the bytes in game]. The wait ends on a fixed grid, `floor(now / period) * period`.
- So the work of a frame starts on the grid, and Present comes when the work is done. The time between two pictures is
  `period + (work of this frame - work of the last one)`. At 60 fps a 6 ms frame followed by a 16 ms one is shown 26.7 ms later, although
  both were fast enough.
- The time the game gives its animations is taken at the start of the loop, so it is even. Only the pictures are shown unevenly: that is
  seen as judder while Sims walk or the camera moves.

## 2. Fix (`framepace.cpp`)

- The call of `0x611760` at `0xEC9FB5` goes to `FpPresentHook`: end the scene, run S3SS's own wait, then Present.
- S3SS's call at `0xEC9FBC` is pointed at `FpAfter`, which does nothing when the wait already ran. Rate, inactive window and on/off stay
  S3SS's: the bytes are looked at every frame, so switching the patch in its window works both ways.
- `EndScene` comes before the wait, as `0x611680` does it (device `+0x8C`, vtable `+0xA8`), so the driver works on the frame meanwhile. It
  is left to the game when somebody set the end-of-scene callback (`+0xEC`), or when the bytes of `0x611680` differ.
- Nothing changes with the device lost (`+0x8D`), without S3SS, or with its limit at 0.
- Cost: a picture is shown up to one wait later than before, at most one period.

## 3. Measured

Icopolis, about 119 active Sims, 60 fps limit, DXVK behind the RTX Remix bridge, `--ab framepace` in slices of 2 and 3 minutes. Times are
Present to Present, from the log lines "frame pace: with mode N".

| | Ultra speed, off | on | Normal speed, moving camera, off | on |
|---|---|---|---|---|
| Frames (seconds) | 49,603 (839) | 64,070 (1,079) | 54,078 (913) | 59,852 (1,006) |
| Mean change from one frame to the next | 3.27 ms | 1.25 ms | 2.46 ms | 0.88 ms |
| Changes over 8 ms | 6.8 % | 1.9 % | 1.8 % | 0.65 % |
| Frames of 20 ms and more | 10.8 % | 3.5 % | 5.1 % | 1.7 % |
| Frames of 25 ms and more | 1.9 % | 0.83 % | 0.84 % | 0.41 % |
| Frames of 33 ms and more | 0.27 % | 0.16 % | 0.21 % | 0.14 % |

The harness's `frameMs` starts at `0xEC9F00`, before the draw, so it does not show this change. Its `presentMs` stays 0 while the hook is
on: `frame-times.js` counts Present only from the game's own call.

## 4. Not covered

- Players without S3SS's limiter: vsync paces them, or DXVK's `d3d9.maxFrameRate`, which waits inside Present.
- Frames whose work is longer than the period are still late.
