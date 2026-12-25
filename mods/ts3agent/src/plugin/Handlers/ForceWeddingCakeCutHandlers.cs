using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // The watched cut for docs/12400 (repro weddingcakecut-force): the active family is four test Sims (make_household), the first two married.
    // A real wedding cake on a dining table in the open, EA's own order, real walks. Phases, each its own command:
    //   setup  table, cake, places, moodlets        order  EA's cut on the cutter
    //   state  what happened; "done" once both orders are over, or after the time below
    //   clear  orders off, cake, slices and table away        remove  the test family away (another family has to be active)
    public static partial class Handlers
    {
        // [verified on disk 2026-12-25] the only wedding cake outside the Store: Generations (EP4 FullBuild_p08) foodServeCakeWeddingTraditional, script class CookingObjects.WeddingCake
        static readonly ResourceKey kWccCake = new ResourceKey(0x98A496uL, 0x319E4F1Du, 0x38000000u);
        // base game TableDiningOutdoorWood1x1: one centre slot, the couple's ring of 0.8-1 m around the cake is all free floor
        static readonly ResourceKey kWccTable = new ResourceKey(0x67EuL, 0x319E4F1Du, 0u);
        const float kWccNear = 1.6f, kWccFar = 6f, kWccGuest = 3f;  // our numbers, metres from the cake: partner, cutter, guests
        const float kWccWalk = 60f;                                 // our number, Sim minutes for the walks on top of EA's waits
        static readonly string[] kWccSwitches = { "cakecutterfirst", "cakepartnerstays", "cakeslicesafter", "cakelookats" };

        sealed class WccRun
        {
            public Sim[] S; public TableDining Table; public WeddingCake Cake; public EventListener Heard;
            public InteractionInstance Order; public DateAndTime From; public int[] Was; public int Slices;
            public bool Cut, PartnerAtCut, Joined; public int SlicesAtCut; public string Line;
        }
        static WccRun sWcc;

        static void RegisterForceWeddingCakeCut() { Dispatcher.Register("weddingcakecut_force", WccPhase); }

        static object WccPhase(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string phase = a.Str("phase");
            if (phase == "remove") { r["line"] = WccRemove(a.Str("household")); return r; }
            if (phase == "setup") { WccClear(); r["line"] = WccSetup(a.Str("household")); return r; }
            if (phase == "clear") { WccClear(); r["line"] = "cleared"; return r; }
            if (sWcc == null) throw new McpException("setup: no wedding cake stage (phase setup first)");
            if (phase == "order") { r["line"] = WccOrder(sWcc); return r; }
            if (phase != "state") throw new McpException("phase: setup|order|state|clear|remove");
            r["done"] = WccState(sWcc);
            r["line"] = sWcc.Line;
            return r;
        }

        static string WccSetup(string family)
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.Name != family || h.LotHome == null) throw new McpException("setup: the test family is not the active one");
            WccRun w = new WccRun();
            w.S = new Sim[4];
            int n = 0;
            foreach (SimDescription d in h.SimDescriptions) if (n < 4 && d.CreatedSim != null) w.S[n++] = d.CreatedSim;
            if (n < 4 || w.S[0].Partner != w.S[1].SimDescription) throw new McpException("setup: four test Sims are needed, the first two married");
            sWcc = w;  // from here on "clear" takes everything away
            Lot lot = h.LotHome;
            foreach (Sim s in w.S) TstgHold(s, true);
            w.Table = GlobalFunctions.CreateObjectOutOfWorld(kWccTable) as TableDining;
            w.Cake = GlobalFunctions.CreateObjectOutOfWorld(kWccCake) as WeddingCake;
            if (w.Table == null || w.Cake == null) throw new McpException("setup: no " + (w.Table == null ? "dining table" : "wedding cake (is Generations installed?)"));
            w.Table.AddToWorld();
            bool placed = false;
            for (int i = 0; i < kTstgTries && !placed; i++)
                placed = TstgTry(w.Table, lot.GetRandomPosition(false, true), lot, float.MaxValue) && WccPlaces(w, lot);
            if (!placed) throw new McpException("setup: no place on the test lot with free floor around the table (" + kTstgTries + " tried)");
            if (!w.Cake.ParentToSlot(w.Table, w.Table.CenterContainmentSlots[0])) throw new McpException("setup: the table does not take the cake");
            w.Cake.AddToWorld();
            w.Cake.OnHandToolPlacementInSlot(w.Table, w.Table.CenterContainmentSlots[0]);
            for (int i = 0; i < 2; i++) w.S[i].BuffManager.AddElement(BuffNames.JustMarried, Origin.FromWedding);
            w.S[1].LookAtManager.EnableLookAts();  // EA's code left them off in the arm before
            return "cake on the table, partner " + WccDist(w, 1) + " m from it, cutter " + WccDist(w, 0) + " m, guests " + WccDist(w, 2) + " and " + WccDist(w, 3) + " m";
        }

        // Partner and cutter on one side of the table, the partner nearer; a guest on each of the sides next to it.
        static bool WccPlaces(WccRun w, Lot lot)
        {
            Vector3 at = w.Table.Position, f = w.Table.ForwardVector, side = new Vector3(f.z, 0f, -f.x);
            Vector3[] dirs = { f, side, -f, -side };
            for (int k = 0; k < 4; k++)
                if (TstgTry(w.S[1], at + dirs[k] * kWccNear, lot, 0.5f) && TstgTry(w.S[0], at + dirs[k] * kWccFar, lot, 1f)
                    && TstgTry(w.S[2], at + dirs[(k + 1) % 4] * kWccGuest, lot, 1f) && TstgTry(w.S[3], at + dirs[(k + 3) % 4] * kWccGuest, lot, 1f)) return true;
            return false;
        }

        static string WccDist(WccRun w, int i)
        {
            Vector3 d = w.S[i].Position - w.Table.Position;
            d.y = 0f;
            return d.Length().ToString("F1");
        }

        static string WccOrder(WccRun w)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119620) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            foreach (string sw in kWccSwitches) if (ModOn(sw) != ModOn(kWccSwitches[0])) throw new McpException("setup: the switches of this arm differ (" + sw + ")");
            if (w.Order != null) throw new McpException("setup: the cut was ordered already");
            if (w.Cake.Parent != w.Table) throw new McpException("setup: the cake is not on the table");
            InteractionInstance order = FwckOrder("CutWeddingCake", w.Cake, w.S[0]);
            if (!order.Test()) throw new McpException("setup: EA's own test refuses the cut (moodlet, partner or lot)");
            w.Was = (int[])c.Clone();
            w.Slices = w.Cake.NumServingsLeft;
            w.From = SimClock.CurrentTime();
            w.Heard = EventTracker.AddListener(EventTypeId.kCutWeddingCake, WccHeard, w.S[0]);
            if (!w.S[0].InteractionQueue.Add(order)) throw new McpException("setup: the cutter's queue did not take the order");
            w.Order = order;
            return "cut ordered, " + w.Slices + " slices";
        }

        // EA sends this right after the cut, before the partner's order is told that it is over.
        static ListenerAction WccHeard(Event e)
        {
            WccRun w = sWcc;
            if (w == null || w.Cut || e.TargetObject != w.Cake) return ListenerAction.Keep;
            w.Cut = true;
            w.PartnerAtCut = WccJoining(w);
            w.SlicesAtCut = w.Cake.NumServingsLeft;
            return ListenerAction.Keep;
        }

        static bool WccJoining(WccRun w)
        {
            InteractionInstance i = w.S[1].CurrentInteraction;
            return i != null && i.GetType().Name == "PartnerJoinInCake" && i.StandardEntryCalled;
        }

        static bool WccState(WccRun w)
        {
            if (w.Order == null) throw new McpException("setup: no cut ordered (phase order first)");
            if (w.Line != null && w.Line.IndexOf("verdict: ") >= 0) return true;  // read once, when both orders ended
            float min = SimClock.ElapsedTime(TimeUnit.Minutes, w.From);
            float wait = (float)FwckField(typeof(WeddingCake), "kTimeToWaitForOthers").GetValue(null);
            if (WccJoining(w)) w.Joined = true;
            bool cutting = FwckCount(w.S[0], "CutWeddingCake") > 0, joining = FwckCount(w.S[1], "PartnerJoinInCake") > 0;
            bool late = min > kWccWalk + 4f * wait;  // twice EA's wait for each of the two
            if ((cutting || joining) && !late)
            {
                w.Line = "after " + min.ToString("F0") + " min: cutter " + WccDist(w, 0) + " m from the cake, partner " + WccDist(w, 1) + " m, his order running " + w.Joined + ", cut " + w.Cut;
                return false;
            }
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int errors = 0;
            for (int i = 119593; i <= 119608; i += 3) errors += c[i] - w.Was[i];
            bool on = ModOn(kWccSwitches[0]) == true, looks = w.S[1].LookAtManager.IsEnabled;
            int early = c[119591] - w.Was[119591], taken = w.Cut ? w.Slices - w.SlicesAtCut : w.Slices - w.Cake.NumServingsLeft;
            bool good = w.Cut && w.PartnerAtCut && taken == 0 && looks && early == 0;
            string verdict = late ? "UNFINISHED" : errors > 0 ? "ERRORS" : good ? (on ? "FIXED" : "NOBUG") : "BROKEN";
            w.Line = "weddingcakecut force (switches " + (on ? "on" : "off") + "), real walks: partner called before the cutter had a place " + (early > 0) + ", cake cut " + w.Cut
                + ", partner at the cake at the cut " + w.PartnerAtCut + ", slices taken before the cut " + taken + ", partner's look-ats on afterwards " + looks
                + "; the orders ended after " + min.ToString("F0") + " min, cutter " + WccDist(w, 0) + " m and partner " + WccDist(w, 1) + " m from the cake"
                + "; partner kept waiting " + (c[119598] - w.Was[119598]) + ", slices refused " + (c[119601] - w.Was[119601]) + ", look-ats repaired " + (c[119604] - w.Was[119604]) + ", errors " + errors + "; verdict: " + verdict;
            return true;
        }

        static void WccClear()
        {
            WccRun w = sWcc;
            sWcc = null;
            if (w == null) return;
            if (w.Heard != null) EventTracker.RemoveListener(w.Heard);
            foreach (Sim s in w.S)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.BuffManager.RemoveElement(BuffNames.JustMarried);
                s.InteractionQueue.CancelAllInteractions();
                if (s.CurrentInteraction != null) s.SetObjectToReset();
            }
            TstgBack();
            // the lot was empty: every plate and slice on it comes from this cake
            if (w.S[0] != null && w.S[0].LotHome != null)
                foreach (ServingContainer p in new List<ServingContainer>(w.S[0].LotHome.GetObjects<ServingContainer>())) if (p != w.Cake && !p.HasBeenDestroyed) p.Destroy();
            if (w.Cake != null && !w.Cake.HasBeenDestroyed) w.Cake.Destroy();
            if (w.Table != null && !w.Table.HasBeenDestroyed) w.Table.Destroy();
        }

        static string WccRemove(string family)
        {
            WccClear();
            Household h = Household.sHouseholdList.Find(delegate (Household x) { return x != null && x.Name == family; });
            if (h == null) return "removed 0";
            if (h.IsActive) throw new McpException("the test family is still the active one (switch_household first)");
            List<SimDescription> all = new List<SimDescription>(h.AllSimDescriptions);
            foreach (SimDescription d in all) { h.Remove(d); d.Dispose(true, false, true); }
            return "removed " + all.Count;
        }
    }
}
