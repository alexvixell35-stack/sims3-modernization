using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay.UI;

namespace Ts3Fixes
{
    // docs/370 §63 kCloudedWeatherStone (default off, needs cloudedborn): EA's WeatherStone.TrySpawnWeatherStone draws a random
    // community lot (not a port) and places the stone near it with FindGoodLocation. A born lot answers with terrain only, so the
    // spot would differ and the stone would sit by a lot that never pages in. When a candidate lot is out, this runs EA's loop
    // with one change: each drawn lot pages in (only that lot) before its spot is searched. EA's draws, EA's placement call, EA's
    // retry count; random-equal (Rodney 2026-12-05). No candidate out: EA's body unchanged. Community lots only (no household).
    public static partial class Fixes
    {
        static int sCbStonePaged, sCbStonePlaced;
        // docs/370 §202 (quit-cancel-1210): objects the vacation pre-spawn made (CbVacationPreSpawn), made id -> spawner id; the
        // re-cloud census pairs them only while their spawner is live (RecloudCore.SpawnerMade). Cleared at each re-cloud world reset.
        internal static readonly Dictionary<ulong, ulong> sSpMadeBy = new Dictionary<ulong, ulong>();
        internal static void WsMade(ObjectGuid g)
        {
            if (g == ObjectGuid.InvalidObjectGuid) return;
            if (sFpPole != 0 && sFpKids.Count < 512) sFpKids[g.Value] = sFpPole;   // §198; shortcut: 512 per session, a miss only keeps the FAIL
            if (sMtScope > 0 && sMtTags.Count < 64) sMtTags[g.Value] = true;   // shortcut: 64 ids per world session (a meteor makes ~10); a miss only keeps the FAIL
        }
        // docs/370 §196: same mechanism for Meteor.MeteorCollisionCallback (rocks, fires made at the impact, up to 15 m away, maybe on a re-clouding lot)
        internal static int sMtScope;
        internal static readonly Dictionary<ulong, bool> sMtTags = new Dictionary<ulong, bool>();
        public class CbMeteorHook
        {
            public static void CollisionHook()
            {
                bool tag = sRcLots.Count > 0; if (tag) sMtScope++;
                try { CollisionOrig(); } finally { if (tag) sMtScope--; }
            }
            public static void CollisionOrig() { } // receives Meteor.MeteorCollisionCallback's original body
        }

        static bool CbStoneOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedWeatherStone && CbCount() > 0; }

        static void ApplyCloudedWeatherStone()
        {
            Patch(typeof(WeatherStone), "TrySpawnWeatherStone", Type.EmptyTypes, typeof(CbStoneHook), "SpawnHook", "SpawnOrig");
            Patch(typeof(Sims3.Gameplay.Objects.Miscellaneous.Meteor), "MeteorCollisionCallback", Type.EmptyTypes, typeof(CbMeteorHook), "CollisionHook", "CollisionOrig");   // §196 (tag only)
        }

        // true = handled here; false = EA's body runs (guards fail, no candidate out, or a reflection miss)
        static bool CbStoneSpawn()
        {
            WeatherStone live = WeatherStone.Instance;
            if (!WeatherStone.ShouldSpawn || GameUtils.IsAnyTravelBasedWorld() || Responder.Instance.TutorialModel.IsTutorialRunning() || (live != null && !live.HasBeenDestroyed)) return false;
            FieldInfo inst = typeof(WeatherStone).GetField("sInstance", BindingFlags.NonPublic | BindingFlags.Static);
            if (inst == null) return false;
            List<Lot> list = new List<Lot>();
            bool anyOut = false;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                if (l.IsCommunityLot && l.CommercialLotSubType != CommercialLotSubType.kEP10_Port) { list.Add(l); anyOut |= CbIndex(l.LotId) >= 0; }
            if (!anyOut) return false;
            WeatherStone s = GlobalFunctions.CreateObjectOutOfWorld("WeatherStone", ProductVersion.EP8) as WeatherStone;
            inst.SetValue(null, s);
            bool placed = false;
            for (int tries = 10; !placed && list.Count > 0 && tries > 0; tries--)
            {
                Lot lot = RandomUtil.GetRandomObjectFromList(list);
                // a drawn lot whose page-in failed is still terrain only: its spot would differ and the stone would sit by a lot that is out
                bool born = CbIndex(lot.LotId) >= 0, inNow = born && CbPageIn(lot.LotId, "weather stone");
                if (inNow) sCbStonePaged++;
                if (!CloudedCore.StoneSpawnLotOk(born, inNow))
                {
                    DiagLine("cloudedborn: weather stone lot=0x" + lot.LotId.ToString("X16") + " skipped (page-in failed, lot still out)");
                    list.Remove(lot);
                    continue;
                }
                Vector3 pos = lot.Position, fwd = lot.ForwardVector;
                FindGoodLocationBooleans c = FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.LocatorMustBeOnGrassDirtOrSand | FindGoodLocationBooleans.AllowOnSlopes;
                if (s != null && GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(pos, c), out pos, out fwd))
                {
                    Vector3 dir = (pos - lot.Position).Normalize();
                    if (dir == Vector3.Zero) dir = fwd;
                    s.SetPosition(pos);
                    s.SetForward(dir);
                    s.AddToWorld();
                    sStoneMade.Add(s.ObjectId.Value);
                    placed = true;
                    sCbStonePlaced++;
                    DiagLine("cloudedborn: weather stone lot=0x" + lot.LotId.ToString("X16") + " paged " + sCbStonePaged + " placed " + sCbStonePlaced);
                    break;
                }
                list.Remove(lot);
            }
            if (!placed)
            {
                if (s != null) s.Destroy();
                inst.SetValue(null, null);
            }
            return true;
        }

        public class CbStoneHook
        {
            // docs/924 §4: settle (pin source, page the pin lot in, bind, cleanup) before EA decides to spawn; the §63 spawn
            // stays for the first stone; the drawn lot is pinned after it (live stone -> StoneLot fact, sidecar at save)
            public static void SpawnHook()
            {
                bool done = false;
                if (StonePinOn()) { try { StoneSettle(); } catch (Exception x) { DiagLine("stonepin: settle threw " + x.GetType().Name + ": " + x.Message); } }
                // the pinned lot holds the saved stone and its page-in failed: a spawn now would be a second stone once that lot returns
                bool bound = false; try { WeatherStone b = WeatherStone.Instance; bound = b != null && !b.HasBeenDestroyed; } catch (Exception) { }
                if (StonePinOn() && CloudedCore.StoneSpawnHold(sStonePin, bound, sStonePin != 0 && CbCount() > 0 && CbIndex(sStonePin) >= 0))
                {
                    DiagLine("stonepin: spawn held, pin lot=0x" + sStonePin.ToString("X16") + " is still out (its stone comes back with it)");
                    return;
                }
                try { done = CbStoneOn() && CbStoneSpawn(); }
                catch (Exception x) { DiagLine("cloudedborn: weather stone threw " + x.GetType().Name + ": " + x.Message); done = WeatherStone.Instance != null; }
                if (!done)
                {
                    // EA's body only creates (no page-in), so a new bound stone after it is one the game made
                    List<ulong> before = new List<ulong>();
                    bool seen = !bound;   // a snapshot that throws: nothing counts as spawned by the game, EA's spawn still runs
                    if (seen) try { foreach (WeatherStone w in Sims3.Gameplay.Queries.GetObjects<WeatherStone>()) if (w != null) before.Add(w.ObjectId.Value); }
                        catch (Exception x) { seen = false; DiagLine("stonecleanup: snapshot threw " + x.GetType().Name); }
                    SpawnOrig();
                    WeatherStone m = WeatherStone.Instance;
                    if (seen && m != null && !before.Contains(m.ObjectId.Value)) sStoneMade.Add(m.ObjectId.Value);
                }
                // 1208z fix: c4de5b063 retired this with the stone patch stack, but a stone EA spawns on a lot whose born check is
                // still pending is then counted as an extra object; the pin below stays (both intents: pin the lot, keep the spawn)
                try { CbKeepLate(WeatherStone.Instance); } catch (Exception) { }
                if (StonePinOn()) { try { StonePinLive("spawn"); } catch (Exception) { } }
            }
            public static void SpawnOrig() { } // receives WeatherStone.TrySpawnWeatherStone's original body
        }

        // ---- docs/924 §4 stone lot, reworked by docs/414 / docs/370 §215 (Rodney 2026-12-11): the lot holding the world's WeatherStone
        // is born as a keep row with the stone kept live in place (CbKeepKind "weather stone", kCloudedKeepWeatherStone); the StoneLot
        // fact (CldFacts / RcFacts -> kWeatherStoneLot) keeps it whole when the stone is not kept (switch off, busy, exempt) and refuses
        // its re-cloud (gap K3). The "stonepin:" log prefix and the lot source (sidecar, mark) stay.
        // Household: a kept stone is never changed (vanilla); the cleanup (kCloudedStoneCleanup) destroys only an extra stone the game's spawn
        // made this session, and only with the kept stone proven the saved one (docs/370 §215.10). It never touches a stone in
        // use, on a household lot, the active lot, a lot with a household / selected Sim on it, or a lot of unknown scope.
        // Counters [6167] stones bound or pin lots paged at live-mode entry, [6168] extra stones destroyed.
        static ulong sStonePin, sStoneSide;
        static bool sStoneSideAsked;
        // ids the game's own spawn made this session (not saved: after a reload they are unknown again, so kept)
        static readonly List<ulong> sStoneMade = new List<ulong>(), sStoneKeptLogged = new List<ulong>();
        static readonly FieldInfo sStoneInst = typeof(WeatherStone).GetField("sInstance", BindingFlags.NonPublic | BindingFlags.Static);

        static bool StonePinOn() { return ShortcutOn("cloudedborn"); }
        static void StoneReset() { sStoneMade.Clear(); sStoneKeptLogged.Clear(); sStonePin = 0; sStoneSide = 0; sStoneSideAsked = false; sStRcLot = 0; }   // sStRcLot: an op the world change cut off is not answered in the next world

        // the StoneLot fact for CldFacts / RcFacts; a lot walk that throws refuses (kYes), as unknown scope does elsewhere
        static int CbStoneLotFact(Lot lot)
        {
            if (lot == null || !StonePinOn()) return CloudedCore.kNo;
            bool live = false;
            try { foreach (WeatherStone w in lot.GetObjects<WeatherStone>()) if (w != null && !w.HasBeenDestroyed) { live = true; break; } }
            catch (Exception) { return CloudedCore.kYes; }
            return CloudedCore.StoneLotFact(live, lot.LotId, sStonePin);
        }

        // sidecar (ts3native played store, "# stone <lot>" line of this save's file): asked once per world, community lots only
        static ulong StoneSidecarLot()
        {
            if (!sPlayedStoreReady) return 0;
            foreach (Lot l in LotManager.AllLots)
                if (l != null && l.IsCommunityLot && DiagLine("played: stoneis " + l.LotId) && DiagSend(6, 0)) return l.LotId;
            return 0;
        }
        // first-visit mark: the lot whose marked classes hold a WeatherStone (lost at a reload: the sidecar answers then)
        static ulong StoneMarkLot()
        {
            foreach (KeyValuePair<ulong, List<string>> kv in sCbMarkClasses)
                if (kv.Value != null) foreach (string c in kv.Value) if (c != null && c.EndsWith(".WeatherStone")) return kv.Key;
            return 0;
        }

        // at save (DisposeSpread, after EA wrote): the bound stone's lot goes to the sidecar, never into the .sims3
        static void StoneSidecarSave()
        {
            if (!StonePinOn() || !sPlayedStoreReady) return;
            WeatherStone w = WeatherStone.Instance;
            if (w != null && !w.HasBeenDestroyed && w.LotCurrent != null) DiagLine("played: stone " + w.LotCurrent.LotId);
        }

        static void StonePinLive(string why)
        {
            WeatherStone w = WeatherStone.Instance;
            if (w == null || w.HasBeenDestroyed || w.LotCurrent == null || w.LotCurrent.LotId == sStonePin) return;
            sStonePin = w.LotCurrent.LotId;
            DiagLine("stonepin: lot=0x" + sStonePin.ToString("X16") + " src=live(" + why + ") stone=0x" + w.ObjectId.Value.ToString("X16"));
        }

        // docs/414 §3.1 busy refusal: Ready / Resting and no fog emitters; an unread field counts as busy
        static readonly FieldInfo sStoneFog = typeof(WeatherStone).GetField("mFogEmitters", BindingFlags.NonPublic | BindingFlags.Instance);
        static bool StoneCalmNow(WeatherStone w)
        {
            try
            {
                WeatherStone.WeatherStoneState s = w.CurrentWeatherStoneState;
                System.Collections.ICollection fog = sStoneFog == null ? null : sStoneFog.GetValue(w) as System.Collections.ICollection;
                int n = sStoneFog == null ? -1 : fog == null ? 0 : fog.Count;
                return CloudedCore.StoneCalm(s == WeatherStone.WeatherStoneState.ReadyForSummoning || s == WeatherStone.WeatherStoneState.Resting, n);
            }
            catch (Exception) { return false; }
        }

        static bool StoneIdle(WeatherStone w)
        {
            if (w.IsSummoning || w.InUse) return false;
            if (w.ActorsUsingMe != null) foreach (Sim s in w.ActorsUsingMe) if (s != null) return false;
            return true;
        }
        // kNo only for a known lot with no household claim; household, owned property, active lot, a household / selected Sim
        // on it, world lot, unreadable: not kNo
        static int StoneLotScope(Lot lot)
        {
            try
            {
                Household a = Household.ActiveHousehold;
                if (a == null || lot == null || lot.IsWorldLot) return CloudedCore.kUnknown;
                bool home = lot.Household != null || a.LotHome == lot || lot == LotManager.ActiveLot;
                bool owned = HhDeedHolds(a, lot.LotId), player = false;
                foreach (Sim s in lot.GetObjects<Sim>()) if (s != null && (HouseholdExempt(s) || IsPlayerSim(s))) player = true;
                return CloudedCore.StoneScope(true, false, home, owned, player);
            }
            catch (Exception) { return CloudedCore.kUnknown; }
        }

        // docs/370 §215.8: the lot's live stones (at least one) are calm and idle, and the lot has no household, selected or
        // unknown-scope claim; a claim read that fails is not kNo, any other throw reaches CbScan's catch (both: the lot pages in)
        static bool StoneRowCalm(Lot lot)
        {
            if (!CbKeepStoneOn() || StoneLotScope(lot) != CloudedCore.kNo) return false;
            bool any = false;
            foreach (WeatherStone w in lot.GetObjects<WeatherStone>())
            {
                if (w == null || w.HasBeenDestroyed) continue;
                if (!StoneCalmNow(w) || !StoneIdle(w)) return false;
                any = true;
            }
            return any;
        }

        static void StoneSettle()
        {
            int[] c = PatchCounters();
            if (!sStoneSideAsked) { sStoneSideAsked = true; sStoneSide = StoneSidecarLot(); }
            int src;
            ulong pin = CloudedCore.StonePinLot(sStoneSide, StoneMarkLot(), out src);
            if (pin != 0 && pin != sStonePin)
            {
                sStonePin = pin;
                DiagLine("stonepin: lot=0x" + pin.ToString("X16") + " src=" + (src == CloudedCore.kStoneSrcSidecar ? "sidecar" : "mark"));
            }
            WeatherStone bnd = WeatherStone.Instance;   // §215: a kept stone is live on its born lot: no page-in needed
            bool boundAtStart = bnd != null && !bnd.HasBeenDestroyed;
            if (pin != 0 && (bnd == null || bnd.HasBeenDestroyed) && CbIndex(pin) >= 0 && CbPageIn(pin, "weather stone pin")) { c[6167]++; DiagLine("stonepin: paged lot=0x" + pin.ToString("X16") + " n=" + c[6167]); }
            List<WeatherStone> all = new List<WeatherStone>();
            foreach (WeatherStone w in Sims3.Gameplay.Queries.GetObjects<WeatherStone>()) if (w != null && !w.HasBeenDestroyed) all.Add(w);
            if (all.Count == 0 || sStoneInst == null) return;
            WeatherStone inst = WeatherStone.Instance;
            int bound = -1; bool[] idle = new bool[all.Count]; int[] scope = new int[all.Count];
            for (int i = 0; i < all.Count; i++)
            {
                if (bound < 0 && ReferenceEquals(all[i], inst)) bound = i;
                idle[i] = StoneIdle(all[i]);
                scope[i] = StoneLotScope(all[i].LotCurrent);
            }
            int keep = CloudedCore.StoneKeep(bound, idle);
            if (keep < 0) return;
            if (bound < 0 && (inst == null || inst.HasBeenDestroyed))   // a live sInstance GetObjects does not list (inventory) stays bound
            {
                sStoneInst.SetValue(null, all[keep]); c[6167]++;
                DiagLine("stonepin: bound stone=0x" + all[keep].ObjectId.Value.ToString("X16") + " of " + all.Count + " n=" + c[6167]);
            }
            StonePinLive("settle");
            if (!Instantiator.kCloudedStoneCleanup) return;
            bool proven = CloudedCore.StoneKeptProven(boundAtStart, bound >= 0, all[keep].LotCurrent != null ? all[keep].LotCurrent.LotId : 0, pin);
            bool[] made = new bool[all.Count];
            for (int i = 0; i < all.Count; i++) made[i] = sStoneMade.Contains(all[i].ObjectId.Value);
            List<int> drops = CloudedCore.StoneDrops(keep, proven, idle, scope, made);
            for (int i = 0; i < all.Count; i++)
            {
                if (i == keep || drops.Contains(i) || sStoneKeptLogged.Contains(all[i].ObjectId.Value)) continue;
                sStoneKeptLogged.Add(all[i].ObjectId.Value);
                DiagLine("stonecleanup: kept stone=0x" + all[i].ObjectId.Value.ToString("X16") + " lot=0x" + (all[i].LotCurrent != null ? all[i].LotCurrent.LotId : 0).ToString("X16") + " reason=" + (!made[i] ? "unknown-origin" : scope[i] == CloudedCore.kYes && idle[i] && proven ? "household-lot" : "claim-busy-or-unproven") + " proven=" + proven);
            }
            foreach (int i in drops)
            {
                ulong lot = all[i].LotCurrent != null ? all[i].LotCurrent.LotId : 0;
                ulong id = all[i].ObjectId.Value;
                all[i].Destroy(); c[6168]++;
                DiagLine("stonecleanup: destroyed stone=0x" + id.ToString("X16") + " lot=0x" + lot.ToString("X16") + " kept=0x" + all[keep].ObjectId.Value.ToString("X16") + " n=" + c[6168]);
            }
        }
    }
}
