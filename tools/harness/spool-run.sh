#!/bin/bash
# Slot spool runner (docs/906): one packed game load for the jobs in $TS3_RUNS/spool (tools/harness/spool.ts packs them).
# Body from the sNNNN-run.sh family (s1381-run.sh: one arm, phasesoakr idle phase, DRIVE, early quit, restore), plus:
# game.lock taken here (the same flock every agent uses), the jobs' own firings inside the load, a verdict and .done per job.
#   tools/harness/spool-run.sh --dry-run     the packing plan, nothing runs
#   SPOOL_RUN=s1440 tools/harness/spool-run.sh   take the lock, run the next load, write every packed job's done marker
# A submitter drops its job file and starts this in the background; if another runner took the job first, this one finds
# the spool empty under the lock and ends at once (exit 0). Plain solo runs (flock game.lock ./sNNNN-run.sh) are unchanged.
# Env: TS3_RUNS (default ~/dev/ts3-runs), SPOOL_RUN (run name, logs $TS3_RUNS/$SPOOL_RUN.log, marker $SPOOL_RUN.done),
#      SPOOL_MAX_MIN (job minutes per load, default 25), SPOOL_NATIVE / SPOOL_FIXES / SPOOL_AGENT (defaults for jobs that name none),
#      SPOOL_PLAYER_FIXES (the player's own ts3fixes package, put back after a run; default: what was in Mods before it).
#      Settings that belong to this machine can stand in $TS3_RUNS/spool.conf (shell assignments).
set -u
SELF=$(readlink -f "$0")   # absolute: we cd to $RUNS before re-running ourselves under flock
WT=$(cd "$(dirname "$0")/../.." && pwd)
RUNS=${TS3_RUNS:-$HOME/dev/ts3-runs}; cd "$RUNS" || exit 2
[ -f spool.conf ] && . ./spool.conf
[ "${1:-}" = --dry-run ] && exec node "$WT/tools/harness/spool.ts" plan --dry-run
[ -z "${SPOOL_LOCKED:-}" ] && export SPOOL_LOCKED=1 && exec flock "$RUNS/game.lock" "$SELF" "$@"
RUN=${SPOOL_RUN:-spool-$(date +%m%d%H%M)}
log() { echo "[$(date +%H:%M:%S)] $*" | tee -a "$RUNS/$RUN.log"; }
OUT=$(node "$WT/tools/harness/spool.ts" take --run "$RUN" 2>&1); rc=$?
echo "$OUT" | grep -v '^#ENV' >> "$RUNS/$RUN.log"
[ $rc = 4 ] && { log "spool empty, nothing to run"; exit 0; }
[ $rc = 0 ] || { log "spool take failed: $OUT"; exit 2; }
eval "$(echo "$OUT" | sed -n 's/^#ENV //p')"
D=$(dirname "$PLAN"); TT=$D/times.txt
finish() { node "$WT/tools/harness/spool.ts" finish "$PLAN" "$@" | tee -a "$RUNS/$RUN.log"; echo done > "$RUNS/$RUN.done"; }
B="$HOME/Documents/The Sims 3 Collection/game/prefix/drive_c/The Sims 3/Game/Bin"
MP="$HOME/Documents/The Sims 3 Collection/game/prefix/drive_c/users/Public/Documents/Electronic Arts/The Sims 3/Mods/Packages"
for f in "$NAT/ts3native.asi" "$NAT/ts3native.ini" "$FIXP" "$AGP"; do [ -s "$f" ] || { log "missing $f"; finish --void "missing $f"; exit 2; }; done
# a native that does not know a question of the package answers it at random (docs/906 2c); SPOOL_NATIVE_OK=1 runs the pair anyway
GAPS=$(node "$WT/tools/harness/spool.ts" check-native "$FIXP" "$NAT/ts3native.asi") || { log "native and package do not match: $GAPS"; [ "${SPOOL_NATIVE_OK:-0}" = 1 ] || { finish --void "native and package do not match: $GAPS"; exit 2; }; }
while pgrep -f '[T]S3W.exe' >/dev/null; do sleep 30; done
sha256sum -c --quiet bak-s612-baseline/pair.sha256 || { log "Bin pair differs from s612 baseline, stop"; finish --void "Bin pair differed from the s612 baseline before the run"; exit 1; }
[ -z "${SPOOL_PLAYER_FIXES:-}" ] || [ -s "$SPOOL_PLAYER_FIXES" ] || { log "missing $SPOOL_PLAYER_FIXES"; finish --void "missing the player's package"; exit 2; }
BK=$RUNS/bak-$RUN; mkdir -p "$BK"
cp "$B/ts3native.asi" "$B/ts3native.ini" "$B/GraphicsRules.sgr" "$BK/"; cp "$MP/ts3fixes.package" "$BK/ts3fixes.package.mods"; [ -f "$MP/ts3agent.package" ] && cp "$MP/ts3agent.package" "$BK/ts3agent.package.mods"
VOID=
restore() {
  cp "$BK/GraphicsRules.sgr" "$B/GraphicsRules.sgr"; cp "$BK/ts3native.asi" "$BK/ts3native.ini" "$B/"
  # SPOOL_PLAYER_FIXES: the player's own ts3fixes package (he has no ts3agent). Without it, what was in Mods before the run goes back,
  # and after a run that was cut off that is a test build.
  local own=${SPOOL_PLAYER_FIXES:-$BK/ts3fixes.package.mods}
  rm -f "$MP/ts3agent.package"
  [ -z "${SPOOL_PLAYER_FIXES:-}" ] && [ -f "$BK/ts3agent.package.mods" ] && cp "$BK/ts3agent.package.mods" "$MP/ts3agent.package"
  cp "$own" "$MP/ts3fixes.package"
  if cmp -s "$own" "$MP/ts3fixes.package"; then log "player package restored"; else log "RESTORE: player package NOT restored"; fi
  ./bu-run.sh restore >/dev/null 2>&1
  if sha256sum -c --quiet bak-s612-baseline/pair.sha256; then log "Bin pair restored = s612 baseline"; else log "RESTORE: Bin pair differs from s612 baseline"; fi
  if [ -n "$VOID" ]; then finish --void "$VOID"; else finish; fi
}
trap restore EXIT
cp "$NAT/ts3native.asi" "$NAT/ts3native.ini" "$B/"
log "spool $RUN: world $WORLD save $SAVE, asi $(sha256sum "$B/ts3native.asi" | cut -c1-12), fixes $FIXP, agent $AGP, earlyfix \"$EF\", $JOBMIN job min"
IDLE=$((JOBMIN * 3 / 2 + 10))
RESTARTS=${SPOOL_RESTARTS:-2}   # game loads added after a hang (spool.ts drive exit 5), per run
kscreen-doctor --dpms on >/dev/null 2>&1
: > "$D/phase-dirs.txt"   # every load of this run; phase-dir.txt names the last one
# one game load: start, wait for the idle phase, drive, keep the log, end the game. Sets VOID and DRC (drive's exit code).
one_load() {
  local n=$1 before S= i c PS
  DRC=0
  before=$(ls -dt phase-* 2>/dev/null | head -1)
  [ "$n" = 0 ] && echo "start $(date +%s)" > "$TT"
  EARLYFIX="$EF" NOSNAP=1 REPO="$WT" WORLD="$WORLD" FIXPKG="$FIXP" AGENTPKG="$AGP" \
    kde-inhibit --power --screenSaver ./phasesoakr.sh "$IDLE" "idle:$IDLE" >> "phasesoak-$RUN.out" 2>&1 < /dev/null & PS=$!
  for i in $(seq 120); do S=$(ls -dt phase-* 2>/dev/null | head -1); [ -n "$S" ] && [ "$S" != "$before" ] && break; S=; sleep 2; done
  [ -n "$S" ] || { log "no phase dir"; VOID="phasesoakr made no phase dir"; kill $PS; wait $PS; return; }
  S=$RUNS/$S; log "phase dir $S"; echo "$S" > "$D/phase-dir.txt"; echo "$S" >> "$D/phase-dirs.txt"
  until grep -qE '\] phase idle' "$S/phase.txt" 2>/dev/null; do kill -0 $PS 2>/dev/null || { VOID="game load failed (phasesoakr ended before idle, $S)"; log "$VOID"; break; }; sleep 5; done
  if [ -z "$VOID" ]; then
    [ "$n" = 0 ] && echo "idle $(date +%s)" >> "$TT"
    ( cd "$WT" && SPOOL_RESTARTS_LEFT=$((RESTARTS - n)) timeout $((IDLE * 60)) node tools/harness/spool.ts drive "$PLAN" ) >> "$RUNS/$RUN.log" 2>&1; DRC=$?; log "drive exit $DRC"
    echo "driveEnd $(date +%s)" >> "$TT"
  fi
  cp "$B/ts3native.log" "$S/ts3native-full.log" 2>/dev/null
  touch "$RUNS/QUIT"
  if [ $DRC != 5 ]; then   # a hung game takes no quit command and no wait
    ( cd "$WT" && timeout 30 node tools/harness/ag.mjs quit_game ) >/dev/null 2>&1
    for i in $(seq 12); do pgrep -f '[T]S3W.exe' >/dev/null || break; sleep 5; done
  fi
  for c in $(pgrep -P $PS); do pkill -P $c 2>/dev/null; kill $c 2>/dev/null; done; kill $PS 2>/dev/null; wait $PS 2>/dev/null
  [ $DRC != 5 ] && for i in $(seq 6); do pgrep -f '[T]S3W.exe' >/dev/null || break; sleep 5; done
  if pgrep -f '[T]S3W.exe' >/dev/null; then
    if [ $DRC = 5 ]; then log "the game hung, wineserver -k"; else log "exit hang (EA/Wine shutdown), wineserver -k"; fi
    WINEPREFIX="$HOME/Documents/The Sims 3 Collection/game/prefix" "$HOME/Documents/The Sims 3 Collection/game/wine/bin/wineserver" -k; sleep 10
  fi
  echo "gone $(date +%s)" >> "$TT"
}
for n in $(seq 0 "$RESTARTS"); do
  one_load "$n"
  [ $DRC = 5 ] && [ "$n" -lt "$RESTARTS" ] || break
  log "restart $((n + 1)) of $RESTARTS: a new load for the repros that are left"
  for i in $(seq 24); do pgrep -f '[T]S3W.exe' >/dev/null || pgrep -f "^/bin/bash $RUNS/autotest.sh" >/dev/null || pgrep -f '[p]hasesoakr.sh' >/dev/null || break; sleep 5; done
  # an old phasesoakr puts the player's package back when it ends: it must be gone before the next one installs ours
  if pgrep -f '[p]hasesoakr.sh' >/dev/null; then log "the last load's phasesoakr is still there, no restart"; VOID="no clean restart after a hang"; break; fi
  sleep "${SPOOL_GAP_S:-60}"   # phase dirs are named by the minute
done
[ $DRC = 5 ] || [ -n "$VOID" ] && [ -s "$D/drive-state.json" ] && SPOOL_RESTARTS_LEFT=0 node "$WT/tools/harness/spool.ts" close "$PLAN" >> "$RUNS/$RUN.log" 2>&1 && VOID=
log "load done"
