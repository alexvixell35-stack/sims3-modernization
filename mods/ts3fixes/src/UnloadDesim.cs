using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §42 Sim-blocked unload (all paths). Switch kCloudedDesimStub (shortcut "unloaddesim"), default off. One module
    // for every unload path: born clouding and re-cloud call it now; street cloud and Atlas tile page-out / paging later.
    // Swappable: far-Sims replace ClearArea / BeforeEnter with a far-state hand-off (same two calls).
    //   ClearArea(area): non-household Sims on the area (or heading to it before it unloads) are de-instantiated with EA's own
    //     fade-out-and-destroy (GameObject.FadeOut destroyObject -> Sim.Destroy -> Dispose clears SimDescription.CreatedSim; the
    //     SimDescription and household stay). Unseen: queue cancelled, then destroyed. Seen: queue cancelled, EA Go Here to a
    //     point off the area, destroyed once unseen; the 2 s seen-NPC ceiling falls back to the same EA fade (never a pop).
    //     The area unloads at once (walks in flight do not hold it). A household, selected or unknown-scope Sim refuses.
    //   BeforeEnter(lot): an instantiation for a lot (SimDescription.Instantiate / InstantiateOffScreen) or a go-home pages the
    //     lot in first, synchronously, before EA's body.
    // Counters: none (log lines "clouded-desim: ..." through DiagLine, capped).
    public static partial class Fixes
    {
        static bool UdOn() { return ShortcutOn("unloaddesim") && ShortcutOn("cloudedborn"); }

        sealed class UdWalk { public Sim S; public long T0; public string Area; public Lot Lot; public bool Failed, Fade; }
        static readonly List<UdWalk> sUdWalks = new List<UdWalk>();
        static int sUdLines;

        static void UdLog(string s) { if (sUdLines++ < 200) { ShortcutLog(s); CbDiag(s); } }

        static bool UdPlayer(Sim s) { try { return s == null || s.SimDescription == null || IsPlayerSim(s); } catch (Exception) { return true; } }

        // D7 (docs/370 §42.1): Sims the stub never touches and that keep the area loaded: carried or in a vehicle / on a horse
        // (Parent set), carrying or riding another Sim (carriers), role Sims, sculpture / statue Sims, genies, imaginary friends
        static bool UdOdd(Sim s, Dictionary<Sim, bool> carriers)
        {
            try
            {
                SimDescription d = s.SimDescription;
                return s.Parent != null || carriers.ContainsKey(s) || d.AssignedRole != null || d.IsGenie || d.IsImaginaryFriend
                    || Sim.SculptingTemporarySimDescriptionIDs.Contains(d.SimDescriptionId);
            }
            catch (Exception) { return true; }
        }

        // a queued interaction of s targets the lot or an object on it
        static bool UdHeading(Sim s, Lot lot)
        {
            try
            {
                if (s.InteractionQueue == null) return false;
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                {
                    GameObject t = ii == null ? null : ii.Target as GameObject;
                    if (t != null && (t == lot || t.LotCurrent == lot) && s.LotCurrent != lot) return true;   // a visit-lot interaction targets the Lot
                }
            }
            catch (Exception) { return true; }   // unreadable queue: treat as heading (pages in, the safe side)
            return false;
        }

        // Clear one lot's Sims for an unload. clouded = the lot is already out (born, re-clouded): a Sim heading to it then
        // needs a page-in. Returns true = the lot may stay / go out now; false = keep it loaded (refs says why).
        static bool ClearArea(Lot lot, string reason, bool clouded, out string refs)
        {
            refs = "";
            if (lot == null) { refs = "no lot"; return false; }
            List<int> acts = new List<int>();
            List<Sim> touch = new List<Sim>();
            int keep = 0, pin = 0;
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
            Dictionary<Sim, bool> carriers = new Dictionary<Sim, bool>();
            foreach (Sim s in all) { try { Sim p = s == null ? null : s.Parent as Sim; if (p != null) carriers[p] = true; } catch (Exception) { } }
            foreach (Sim s in all)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                bool onLot, resident, heading, player;
                try { onLot = s.LotCurrent == lot; resident = s.LotHome == lot; heading = !onLot && UdHeading(s, lot); player = UdPlayer(s) || ((onLot || heading) && UdOdd(s, carriers)); }
                catch (Exception) { onLot = true; resident = heading = false; player = true; }
                bool seen = onLot || heading ? !TownieUnseen(s, null) : false;
                int a = UnloadDesimCore.Classify(player, true, onLot, resident, heading, seen, clouded);
                if (a == UnloadDesimCore.kIgnore) continue;
                acts.Add(a);
                if (a == UnloadDesimCore.kKeep) { keep++; if (keep <= 3) refs += "keep " + s.FullName + "; "; }
                else if (a == UnloadDesimCore.kPageIn) { pin++; UdLog("clouded-desim: pagein-for sim=" + s.FullName + " lot=0x" + lot.LotId.ToString("X16") + " why=heading (" + reason + ")"); }
                else touch.Add(s);
            }
            if (!UnloadDesimCore.LotClear(acts)) { if (pin > 0) refs += "heading " + pin; return false; }
            int walk = 0;
            foreach (Sim s in touch)
            {
                if (UdStart(s, lot)) walk++;
            }
            if (touch.Count > 0)
                UdLog("clouded-desim: lot=0x" + lot.LotId.ToString("X16") + " sims=" + touch.Count + " walkoff=" + walk + " refs=" + reason);
            // the area is clear only once no Sim we touched is still on it: EA's fade destroys one sim-minute later (alarm),
            // a walker holds until it has left the lot
            int held = 0;
            foreach (UdWalk w in sUdWalks) { try { if (w.Lot == lot && w.S != null && !w.S.HasBeenDestroyed && w.S.LotCurrent == lot) held++; } catch (Exception) { held++; } }
            foreach (CiGhostWait w in sCiGhosts) { try { if (w.G != null && !w.G.HasBeenDestroyed && w.G.LotCurrent == lot) held++; } catch (Exception) { held++; } }   // §65.11 urn ghosts
            if (held > 0) { refs += "desim in flight " + held; return false; }
            return true;
        }

        // cancel (EA's own CancelAllInteractions), then unseen: EA fade-and-destroy; seen: EA Go Here off the lot, polled by UdTick
        static bool UdStart(Sim s, Lot lot)
        {
            foreach (UdWalk x in sUdWalks) if (x.S == s) return true;   // already walking off (the scan repeats each second)
            if (CiGhostTake(s)) return true;   // docs/370 §65.11: an urn ghost waits until off screen, then EA cancel + fade (no walk-off)
            try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            UdWalk w = new UdWalk(); w.S = s; w.T0 = CbNowUs(); w.Area = "0x" + lot.LotId.ToString("X16"); w.Lot = lot;
            bool small; try { small = s.SimDescription.ToddlerOrBelow; } catch (Exception) { small = true; }
            // unseen, or a baby / toddler (cannot take Go Here off a lot; EA's SendSimHome fades them too): EA fade now, held until destroyed
            if (small || TownieUnseen(s, null)) { w.Fade = true; UdFade(s); sUdWalks.Add(w); return false; }
            try
            {
                // [verified, decompiled Service.GetPositionInRandomLot] EA: a footpath or sidewalk off screen near the lot entry (30 m, then 200 m)
                Vector3 p = Service.GetPositionInRandomLot(lot);
                Terrain.GoHere go = Terrain.GoHere.GetSingleton(s, p).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.High), false, true) as Terrain.GoHere;
                if (go == null) w.Failed = true;
                else { go.SetDestination(p, Terrain.GoHere.DestinationType.OnTerrain); w.Failed = !s.InteractionQueue.Add(go); }
            }
            catch (Exception) { w.Failed = true; }
            sUdWalks.Add(w);
            return true;
        }

        static readonly List<SimDescription> sUdGone = new List<SimDescription>();   // de-instantiated this world (harness check only)
        static void UdFade(Sim s)
        {
            if (UdPlayer(s)) { CbDiag("clouded-desim: household-touched sim=" + (s == null ? "?" : s.FullName) + " (refused)"); return; }   // never: queue logForbid
            try
            {
                if (s.HasBeenDestroyed) return;
                SimDescription d = s.SimDescription;
                int st = UdKeepState(s);
                sUdFades++; string kind = d == null ? "?" : d.Species + "/" + d.Age; int kn; sUdKinds.TryGetValue(kind, out kn); sUdKinds[kind] = kn + 1;
                UdLog("clouded-desim: fade sim=" + s.FullName + " kind=" + kind + " stash=" + st);
                s.SetObjectToReset();   // EA DaycareSituation.ForceRemovePerson: reset, then fade-and-destroy
                s.FadeOut(false, true);
                if (d != null && sUdGone.Count < 64) sUdGone.Add(d);
            }
            catch (Exception) { }
        }

        // D2 / D13 (docs/370 §42.1): what Sim.Destroy would lose that a resident needs back. Inventory: EA's Inventory.Dispose destroys
        // the items and re-instantiation only re-grants starter objects, so the items go to the household's family inventory (EA's
        // MoveObjectsTo precedent) and come back on the next instantiation (UdRestore), one-for-one replacing a fresh EA grant of the
        // same type. Beds: BedData.Owner holds the Sim instance and nothing clears it on destroy, so EA's RelinquishOwnership runs
        // (the page-out drops the dangling owner anyway). Stash lost at world quit: the items then stay in the family inventory.
        static readonly Dictionary<ulong, List<IGameObject>> sUdStash = new Dictionary<ulong, List<IGameObject>>();
        static int sUdFades, sUdStashed, sUdRestored, sUdBeds;
        static readonly Dictionary<string, int> sUdKinds = new Dictionary<string, int>();   // species/age of each fade (D7 coverage)

        // harness "cloudedborn desimstate": what the stub did this world (D2 / D7 / D13 coverage)
        static string UdState()
        {
            string k = "";
            foreach (KeyValuePair<string, int> e in sUdKinds) k += (k.Length > 0 ? "," : "") + e.Key + ":" + e.Value;
            string r = "clouded-desim: state fades=" + sUdFades + " stashed=" + sUdStashed + " restored=" + sUdRestored + " beds=" + sUdBeds + " walks=" + sUdWalks.Count + " kinds=" + (k.Length > 0 ? k : "-");
            CbDiag(r);
            return r;
        }
        static int UdKeepState(Sim s)
        {
            int n = 0;
            // an urn ghost (docs/370 §65.11): EA's ReturnToGraveCleanup keeps no inventory for it either (vanilla return path)
            try { if (s.SimDescription.IsGhost && !s.SimDescription.IsPlayableGhost) return 0; } catch (Exception) { }
            try
            {
                Inventory fam = s.Household == null || s.Household.SharedFamilyInventory == null ? null : s.Household.SharedFamilyInventory.Inventory;
                Inventory inv = s.Inventory;
                if (fam != null && inv != null && sUdStash.Count < 512)
                {
                    List<IGameObject> moved = new List<IGameObject>();
                    foreach (IGameObject o in inv.FindAll<IGameObject>(false))
                    {
                        if (!inv.TryToRemove(o)) continue;
                        if (fam.TryToAdd(o)) moved.Add(o); else inv.TryToAddTemporary(o);  // TryToAdd would destroy it: he is not played
                    }
                    if (moved.Count > 0) sUdStash[s.SimDescription.SimDescriptionId] = moved;
                    n = moved.Count; sUdStashed += n;
                }
            }
            catch (Exception) { }
            try { if (s.LotHome != null) foreach (Bed b in s.LotHome.GetObjects<Bed>()) { if (s.Bed == b) sUdBeds++; b.RelinquishOwnership(s, s.Household); } } catch (Exception) { }
            return n;
        }

        static void UdRestore(Sim s)
        {
            List<IGameObject> items;
            try
            {
                if (s == null || s.SimDescription == null || !sUdStash.TryGetValue(s.SimDescription.SimDescriptionId, out items)) return;
                sUdStash.Remove(s.SimDescription.SimDescriptionId);
                Inventory fam = s.Household == null || s.Household.SharedFamilyInventory == null ? null : s.Household.SharedFamilyInventory.Inventory;
                if (fam == null || s.Inventory == null) return;
                foreach (IGameObject o in items)
                {
                    GameObject g = o as GameObject;
                    if (g == null || g.HasBeenDestroyed || !fam.Contains(o)) continue;   // the household used or sold it meanwhile
                    foreach (IGameObject x in s.Inventory.FindAllOfType(o.GetType()))
                        if (!items.Contains(x)) { s.Inventory.TryToRemove(x); x.Destroy(); break; }   // EA's fresh grant of the same item
                    if (fam.TryToRemove(o)) { if (s.Inventory.TryToAddTemporary(o)) sUdRestored++; else fam.TryToAdd(o); }  // the plain TryToAdd destroys it for a Sim who is not played, and says true
                }
            }
            catch (Exception) { }
        }

        // harness "cloudedborn desimhome": a de-instantiated NPC whose home is still out is made for its home lot through EA's
        // SimDescription.Instantiate(Lot) (the destination hook pages the lot in first), then sent home with EA's MakeSimGoHome
        // pos = place it by position at the home's entry point (EA SendSimHome), D4: the base Instantiate hook pages the home in
        static string UdHomeCheck(bool pos)
        {
            foreach (SimDescription d in sUdGone)
            {
                Lot home = d == null ? null : d.LotHome;
                if (home == null || d.CreatedSim != null || CbIndex(home.LotId) < 0) continue;
                Sim s = pos ? d.Instantiate(home.EntryPoint()) : d.Instantiate(home);
                bool paged = CbIndex(home.LotId) < 0;
                bool sent = s != null && Sim.MakeSimGoHome(s, false);
                string r = "clouded-desim: gohome-check sim=" + d.FullName + " lot=0x" + home.LotId.ToString("X16") + " paged=" + paged + " instantiated=" + (s != null) + " gohome=" + sent + " via=" + (pos ? "pos" : "lot");
                CbDiag(r);
                return r;
            }
            string n = "clouded-desim: gohome-check none (gone " + sUdGone.Count + ")";
            CbDiag(n);
            return n;
        }

        // once a frame (CbStep): walks that turned unseen are destroyed; the ceiling or a failed walk fades (EA's path)
        static void UdTick()
        {
            if (sUdWalks.Count == 0) return;
            long now = CbNowUs();
            for (int i = sUdWalks.Count - 1; i >= 0; i--)
            {
                UdWalk w = sUdWalks[i];
                bool alive = w.S != null && !w.S.HasBeenDestroyed;
                bool player = alive && UdPlayer(w.S);
                if (w.Fade) { if (alive) continue; sUdWalks.RemoveAt(i); continue; }   // EA's fade alarm destroys it (one sim-minute)
                int r = UnloadDesimCore.WalkStep((now - w.T0) / 1000.0, alive, player, alive && !player && TownieUnseen(w.S, null), w.Failed);
                if (r == UnloadDesimCore.kWait) continue;
                if (r == UnloadDesimCore.kDoneDestroy || r == UnloadDesimCore.kDoneFade) UdFade(w.S);
                UdLog("clouded-desim: walkoff sim=" + (alive ? w.S.FullName : "?") + " lot=" + w.Area + " ms=" + (now - w.T0) / 1000 + " result=" + UnloadDesimCore.StepName(r));
                sUdWalks.RemoveAt(i);
            }
        }

        // live scan of a born lot whose first refusal is an NPC-home rule: lift them when every Sim behind them clears
        static int UdLive(Lot lot, CloudedCore.LotFacts f, bool vacant, int r)
        {
            f.DesimClear = CloudedCore.kYes;
            int r2 = CloudedCore.Decide(f, vacant, VnOn());
            if (r2 != CloudedCore.kCloudable) return r2;
            string refs;
            return ClearArea(lot, "born", true, out refs) ? CloudedCore.kCloudable : r;
        }

        static void UdReset() { sCiGhosts.Clear(); sUdWalks.Clear(); sUdGone.Clear(); sUdStash.Clear(); sUdKinds.Clear(); sUdFades = sUdStashed = sUdRestored = sUdBeds = 0; sUdLines = 0; }

        // destination rule: a lot that is out pages in before a Sim is made for it or sent home to it
        static void BeforeEnter(Lot lot, string why, string who)
        {
            if (lot == null || !UdOn() || CbCount() <= 0 || CbIndex(lot.LotId) < 0) return;
            UdLog("clouded-desim: pagein-for sim=" + who + " lot=0x" + lot.LotId.ToString("X16") + " why=" + why);
            CbFirst(lot, "desim " + why);
        }

        static void ApplyUnloadDesim()
        {
            Patch(typeof(SimDescription), "Instantiate", new Type[] { typeof(Lot), typeof(ResourceKey) }, typeof(UdDescHook), "InstHook", "InstOrig");
            Patch(typeof(SimDescription), "InstantiateOffScreen", new Type[] { typeof(Lot), typeof(ResourceKey) }, typeof(UdDescHook), "OffHook", "OffOrig");
            Patch(typeof(SimDescription), "Instantiate", new Type[] { typeof(Vector3), typeof(ResourceKey), typeof(bool), typeof(bool) }, typeof(UdDescHook), "PosHook", "PosOrig");   // D4: every overload ends here
            Patch(typeof(Sim), "MakeSimGoHome", new Type[] { typeof(Sim), typeof(bool), typeof(InteractionPriority), typeof(Sim.WalkStyle), typeof(Sims3.Gameplay.Autonomy.Callback), typeof(Sims3.Gameplay.Autonomy.Callback), typeof(Sims3.Gameplay.Autonomy.Callback) }, typeof(UdHooks), "GoHomeHook", "GoHomeOrig");   // the overload the shorter two call
        }

        public class UdDescHook
        {
            public Sim InstHook(Lot lot, ResourceKey outfitKey)
            {
                try { CbProxyHome((SimDescription)(object)this); BeforeEnter(lot, "instantiate", ((SimDescription)(object)this).FullName); } catch (Exception) { }
                return InstOrig(lot, outfitKey);
            }
            public Sim InstOrig(Lot lot, ResourceKey outfitKey) { return null; } // receives SimDescription.Instantiate(Lot,ResourceKey)
            public Sim OffHook(Lot lot, ResourceKey outfitKey)
            {
                try { CbProxyHome((SimDescription)(object)this); BeforeEnter(lot, "instantiate offscreen", ((SimDescription)(object)this).FullName); } catch (Exception) { }
                return OffOrig(lot, outfitKey);
            }
            public Sim OffOrig(Lot lot, ResourceKey outfitKey) { return null; } // receives SimDescription.InstantiateOffScreen(Lot,ResourceKey)
            // D4: a Sim placed by position on a lot that is out (EA SendSimHome puts it at lotHome.EntryPoint()) pages the lot in
            // first; after EA's body the resident gets its stashed inventory back (UdRestore)
            public Sim PosHook(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate)
            {
                try { CbProxyHome((SimDescription)(object)this); if (UdOn()) BeforeEnter(LotManager.GetLotAtPoint(position), "instantiate at", ((SimDescription)(object)this).FullName); } catch (Exception) { }
                Sim s = PosOrig(position, outfitKey, addInitialObjects, forceAlwaysAnimate);
                if (s != null && sUdStash.Count > 0) UdRestore(s);
                return s;
            }
            public Sim PosOrig(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate) { return null; } // receives SimDescription.Instantiate(Vector3,ResourceKey,bool,bool)
        }

        public class UdHooks
        {
            public static bool GoHomeHook(Sim sim, bool driven, InteractionPriority pri, Sim.WalkStyle ws, Sims3.Gameplay.Autonomy.Callback a, Sims3.Gameplay.Autonomy.Callback b, Sims3.Gameplay.Autonomy.Callback c)
            {
                try { if (sim != null) BeforeEnter(sim.LotHome, "go home", sim.FullName); } catch (Exception) { }
                return GoHomeOrig(sim, driven, pri, ws, a, b, c);
            }
            public static bool GoHomeOrig(Sim sim, bool driven, InteractionPriority pri, Sim.WalkStyle ws, Sims3.Gameplay.Autonomy.Callback a, Sims3.Gameplay.Autonomy.Callback b, Sims3.Gameplay.Autonomy.Callback c) { return false; } // receives Sim.MakeSimGoHome (7 args)
        }
    }
}
