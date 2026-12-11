# Handoff: gaps D world scan (2026-12-05, second pass)

Branch `gaps/d-worldscan-1205`. Done: calibration (offline verdict vs the game mark: SV 56/58, IP 101/103, BP 80/80), hook grouping
(docs/370 §39, `docs/data/clouded-uncovered-by-hook-1205.csv`), fixture `docs/data/clouded-marks-fixture-1205.csv` checked by
`node tools/clouded-world-scan.ts --self-check`. Rerun: `node tools/clouded-world-scan.ts --decomp <main>/game-copy/decompiled --atlas <boundless-atlas>
--seen docs/data/clouded-seen-classes-1205.txt --out docs/data/clouded-world-scan-1205.csv --hooks-out docs/data/clouded-uncovered-by-hook-1205.csv
--logs <sv,bp,ip ts3native logs, comma separated> [--cal-out disagreements.csv]`.

Open: (1) resolve the 28 `?product` keys (pin until then); (2) read the 4 lots the game marked with a household home (SV 2, IP 2);
(3) confirm `Guitar` / `PostBoxJobBoard` (H3) are in the §27 replay list; (4) scan the ten store worlds once installed; (5) rerun
`--logs` on the final mark build; the Gangway / Houseboat detection is block-union (over-approximate) and the wb-data lift for Sunset Valley
is inferred.
