# Test kits and fix notices in the Apex Launcher

Status: design, 2026-12-02. Nothing built yet.

## Goal

A player who sent a report through the launcher's "Send logs" button gets the test kit for that report inside the launcher, not through Discord. When a fix exists but is not in their installed release yet, the launcher tells them. A kit can change Apex, our mods (ts3fixes / ts3native), or both.

No new servers: kits are built by GitHub Actions and published as public GitHub prereleases. The existing send-logs relay only tells the launcher which reports belong to the logged-in player.

## Who builds what

| Part | Owner |
|---|---|
| Launcher: kit panel, download, signature check, install with backup and rollback, version check, holding Apex auto-update, notices | Apex (launcher code) |
| `kit-build.yml`, manifest and signing tool, issue labels, kit branches | sims3-modernization |
| Relay endpoint "report issues of the logged-in player" | send-logs-relay |

This file is the contract between the two sides. Change it by PR so both sides agree.

## Flow

1. A player sends a report. The relay creates GitHub issue `#N` (as today).
2. A maintainer pushes branch `kit/<N>-<slug>` in the public sims3-modernization repo.
3. `kit-build.yml` builds the kit and publishes a public prerelease tagged `kit-<N>-<rev>` (rev = 1, 2, ... per new kit for the same report).
4. Launcher, player logged in, on start and at most once an hour:
   - asks the relay for the player's report issue numbers;
   - lists releases of the sims3-modernization repo with the GitHub API, keeps tags `kit-<N>-*` for those numbers, highest rev wins;
   - reads labels of those issues for notices.
5. The player installs the kit, plays, and the launcher offers "Send logs for report #N" with the kit id attached.
6. The kit is removed when it expires, when the player removes it, or when the installed releases already contain every fix in it.

## Release assets

Each `kit-<N>-<rev>` prerelease has:

- `kit.zip`: the files, laid out relative to the game's `Game\Bin` folder and the Mods folder (see `target` below).
- `manifest.json`
- `manifest.json.sig`: ed25519 signature over the exact bytes of `manifest.json`, base64.

## manifest.json

```json
{
  "schema": 1,
  "kitId": "kit-812-2",
  "report": 812,
  "title": "Speed keys ignored after a direct start",
  "created": "2026-12-03T06:00:00Z",
  "expires": "2026-12-31T00:00:00Z",
  "game": { "editions": ["steam-1.67", "ea-1.69"] },
  "apex": {
    "baseRelease": "4.2.3",
    "repo": "rodneypantonial/Sims3-ApexRadiance",
    "sha": "d149ac66b9c38a42ef994914c26a3d9c2d03980e",
    "pr": "loinyx/Sims3-ApexRadiance#183"
  },
  "ours": {
    "repo": "rodneypantonial/sims3-modernization",
    "sha": "<commit>",
    "switchesOn": ["editmodeclear", "unpausewatch"]
  },
  "files": [
    { "path": "ApexRadiance.asi", "target": "bin", "sha256": "<hex>", "size": 15398912 },
    { "path": "ts3fixes.package", "target": "mods", "sha256": "<hex>", "size": 123456 }
  ],
  "containsFixes": [
    { "repo": "loinyx/Sims3-ApexRadiance", "pr": 183, "sha": "d149ac66b9c38a42ef994914c26a3d9c2d03980e" },
    { "repo": "rodneypantonial/sims3-modernization", "sha": "<commit>" }
  ]
}
```

- `apex` or `ours` may be absent: a kit can be Apex only, ours only, or both.
- `target`: `bin` = `Game\Bin`, `mods` = `Mods\Packages` (or the folder the installed release uses).
- `containsFixes` is what "already in your release" is checked against.

## Launcher rules

- Never install a kit whose `manifest.json.sig` fails against the public key built into the launcher, whose file hashes differ from the manifest, whose `expires` has passed, or whose `game.editions` / `apex.baseRelease` do not match what is installed. Say why in one line.
- Install: back up every file the kit replaces, write a rollback record, then copy. Remove: restore the backup exactly. Both survive a launcher restart.
- While a kit with an `apex` part is installed, hold Apex auto-update and show "Test Apex build for report #N". When the installed Apex release contains every Apex entry in `containsFixes` (PR merged and released, or the commit is an ancestor of the release tag), remove the kit and resume updates.
- Same for `ours`: when the installed modernization release contains the commit, remove the kit.
- One active kit at a time. A newer rev for the same report replaces the old one.
- Kits change nothing unless the player presses Install.

## Confirming the fix

A kit is confirmed by either of two things, whichever comes first:

- **Counters:** the kit's log checks reach their counts (the fix ran where the problem used to happen).
- **Player:** the player presses **Works now** in the kit panel. It is there from the moment the kit is installed; no waiting time.

1. Manifest gets a `confirm` block:

```json
"confirm": {
  "logChecks": [
    { "file": "ApexRadiance_LOG.txt", "pattern": "The scripts asked for editInGameMode", "min": 1, "meaning": "Apex guard ran" },
    { "file": "ts3fixes.log", "pattern": "\[UnpauseWatch\] bypass", "min": 1, "meaning": "blocked unpause was fixed" }
  ]
}
```

   All checks reaching `min` = confirmed by counters.

2. After each session with the kit, the launcher counts the matches in that session's logs (running total per kit). No log content leaves the PC at this step.
3. The kit panel has two buttons the whole time: **Works now** and **Still broken** (optional short note). **Still broken** offers "Send logs for report #N" right away, tagged with the kit id.
4. The launcher sends `POST /me/reports/<N>/feedback` to the relay when the counters are reached or a button is pressed: `{ kitId, source: "counters"|"player", answer: "works"|"broken", note, logChecks: [{ pattern, count }], gameEdition, apexVersion }`. Counter-only confirmations are sent once per kit.
5. The relay comments on issue `#N` and sets one label: `kit-works` (player pressed Works now, or counters reached and the player did not press Still broken), `kit-fails` (Still broken).
6. `kit-works` lets the fix move on (public PR, release).

Rules: a later button press replaces the earlier one; nothing names a cause; the buttons are the only thing the player has to do.

## Notices

Read from the report's GitHub issue, public API, cached:

| Label / state | Launcher text |
|---|---|
| `fix-in-kit` | Test fix ready for report #N |
| `fix-in-experimental` | Report #N: fixed in the experimental build |
| milestone `vX` | Report #N: fix will ship in vX |
| `fixed` + installed release has it | Report #N: fixed in your installed version (shown once) |

Unauthenticated GitHub API calls are limited to 60 per hour per IP; one check at start plus a one-hour cache stays well under it.

## Relay endpoint

- `GET /me/reports` (logged-in session, as for uploads) -> `[{ "report": 812, "issue": "rodneypantonial/sims3-modernization#812" }]`. No other data.
- `POST /me/reports/<N>/feedback` (logged-in, only for the player's own reports, rate-limited like uploads) -> comment + label on the issue, see "Confirming the fix".

## Signing

- ed25519 key pair. Private key only as a GitHub Actions secret in an environment that needs a maintainer's approval to run.
- The public key is built into the launcher. Key rotation: the launcher accepts a list of public keys; a new key ships in a launcher release before the old one is dropped.

## Build notes (our side)

- Apex part: built from the fork commit in `apex.sha` on a GitHub-hosted Windows runner with Apex's own build script.
- Our mods: the managed build needs the game's assemblies, which are never in git or on hosted runners. It runs on our own self-hosted runner, only for kit branches we push, never for pull requests from forks.
- Kits carry real fixes only, ON every session, with light logging. No check-only or OFF variants.

## Open points

- OK from Apex for kits to ship Apex binaries built from our fork.
- Where the launcher shows the kit panel and notices.
- Check that relay-created issues hold no private player data, since the launcher shows their labels and titles.
