# stereo-keep rerun2 triage (2026-12-30, stopped at context limit; no code or queue change)

Queue `stereo-keep-rerun2-1229-ea` (chain134), build 90ce382b75.

## Known
- stereo-due, stereo-takeout-capped-ringoff: `cloudedborn: ensure-held lot=0x08F3005501B73BF0 at=check state=unbound noscript=27 base=-1 via=none`, then `recloud refused ... objects not started (ensure held)`. The holder is our ensure gate (`CloudedBorn.cs` `CbEnsure`, docs/370 sec. 233), refusal at `CloudedRecloud.cs:1700`. By design: the lot stays loaded.
- rerun1 smoke, kept-off and due logs have no `ensure-held`/`ensure-late` line. In rerun1 the due lot went out (objects=304).
- The page-in check ran to its ceiling (`judge-late ... passes=541`). Lot activation took 27-164 s in rerun2 due, 1-6 s in rerun1 due.
- The ring-off job (`DestroyRecord=0`) held too, so the destroy ring is not the cause.
- stereo-kept-off: `CloudedBornLeft` counts native lots left plus pending checks (`CloudedBorn.cs:3078`). Last native line `left=4`, answer 15, so about 11 checks were pending (inferred). Only lot 0x08F30052956C2AB0 was judged, also held (noscript=46). The job never reached the stereo step.

## Not known
- Why the scripts stay unbound. Rerun1 due used `ts3native.asi.clouding-final-1229-ea169`; rerun2 used `ts3native.asi.stereo-keep-1229c-ea169` (and newer fixes). Machine load was not compared (rerun2 due: other CPU 17.3%, clock min 97%).
- Whether a player sees anything beyond the lot staying loaded.
- Whether the fix-off control can still log refs-lost (take-out changes not checked against it).

## Next step
1. Diagnostic queue: `stereo-due` twice on the 1229c packages, once with each asi above, quiet machine. It separates native build from machine noise.
2. Then fix at the cause. Do not loosen the recloud accept regex or the `left == 0` wait.
