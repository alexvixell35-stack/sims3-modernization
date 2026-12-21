using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // boobytrapsnitch_force (repro boobytrapsnitch-force, docs/2149): Punishment.OnEnterSetBoobyTrapBroadcaster applies the
    // deviant behaviour and then tests mUsingBannedObjectBroadcaster instead of mSetBoobyTrapBroadcaster, so with no banned
    // object in use the set-trap broadcaster stays live and every further Sim that walks in punishes the same trap again.
    //   {op: "setup"}   a Punishment of its own (EA's internal ctor, not the Sim's) for an NPC child or teen standing on a lot
    //                   with no selectable adult (so EA's TryToScold finds no punisher and pushes no household scold), then
    //                   EA's OnStartSetBoobyTrap (the set-trap broadcaster with EA's own callback). The active Sim (selectable,
    //                   young adult or older, awake) is the Sim walking in: EA's IsSimValidPunisher, no Snitch, no relationship change.
    //   {op: "trigger"} takes the counters, calls EA's own enter callback (the broadcaster's OnEnterCallback delegate) twice for
    //                   the active Sim, as two walk-ins during one animation, takes them again; counts EA's unpunished queue.
    //   {op: "read"}    line "boobytrapsnitch force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the broadcaster stayed live after the catch (would up, fixed 0: two punishments queued);
    //                   FIXED = ended after the first catch and the second callback skipped (fixed up, would 0: one queued).
    //   {op: "undo"}    EA's Punishment.Cleanup on that instance (broadcaster, alarm, listener) and the owner's exit reason cleared.
    public static partial class Handlers
    {
        const int kBtsWould = 10852, kBtsFixed = 10850, kBtsSkip = 10851, kBtsErr = 10853;
        const BindingFlags kBtsInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static Punishment sBtsP;
        static Sim sBtsOwnerSim, sBtsWalker;
        static string sBtsFacts;
        static int[] sBtsBase, sBtsAfter;

        static void RegisterForceBoobyTrapSnitch() { Dispatcher.Register("boobytrapsnitch_force", ForceBoobyTrapSnitch); }

        static int[] BtsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBtsErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without BoobyTrapSnitch.cs)");
            return c;
        }

        static int BtsQueued(Punishment p)
        {
            FieldInfo f = typeof(Punishment).GetField("mUnpunishedDeviantBehaviors", kBtsInst);
            ICollection q = f == null ? null : f.GetValue(p) as ICollection;
            return q == null ? 0 : q.Count;
        }

        static bool BtsAdultHere(Sims3.Gameplay.Core.Lot lot)
        {
            if (lot == null || lot.IsWorldLot) return false;
            foreach (Sim s in lot.GetSims()) if (s != null && Punishment.IsSimValidPunisher(s)) return true;
            return false;
        }

        static void BtsUndo()
        {
            if (sBtsP != null) { try { sBtsP.Cleanup(); } catch (Exception) { } sBtsP = null; }
            if (sBtsOwnerSim != null && !sBtsOwnerSim.HasBeenDestroyed) { try { sBtsOwnerSim.RemoveExitReason(ExitReason.CanceledByScript); } catch (Exception) { } }
        }

        static object ForceBoobyTrapSnitch(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sBtsP != null; BtsUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                BtsUndo();
                sBtsWalker = Sim.ActiveActor;
                if (sBtsWalker == null || sBtsWalker.HasBeenDestroyed || !Punishment.IsSimValidPunisher(sBtsWalker))
                    throw new McpException("boobytrapsnitch_force: the active Sim is not a valid punisher (selectable, young adult or older, awake)");
                sBtsOwnerSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && (s.SimDescription.Child || s.SimDescription.Teen)
                        && (s.Household == null || s.Household != Household.ActiveHousehold) && !BtsAdultHere(s.LotCurrent)) { sBtsOwnerSim = s; break; }
                if (sBtsOwnerSim == null) throw new McpException("boobytrapsnitch_force: no NPC child or teen on a lot without a selectable adult");
                ConstructorInfo ctor = typeof(Punishment).GetConstructor(kBtsInst, null, new Type[] { typeof(Sim) }, null);
                if (ctor == null) throw new McpException("boobytrapsnitch_force: Punishment(Sim) not found");
                sBtsP = (Punishment)ctor.Invoke(new object[] { sBtsOwnerSim });
                sBtsP.OnStartSetBoobyTrap();  // EA: mSetBoobyTrapBroadcaster = new ReactionBroadcaster(mOwner, ..., OnEnterSetBoobyTrapBroadcaster)
                sBtsBase = null; sBtsAfter = null; sBtsFacts = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["prankster"] = sBtsOwnerSim.FullName; r0["walker"] = sBtsWalker.FullName;
                return r0;
            }
            if (sBtsP == null || sBtsOwnerSim == null || sBtsOwnerSim.HasBeenDestroyed) throw new McpException("boobytrapsnitch_force: run op setup first");
            if (op == "trigger")
            {
                FieldInfo castF = typeof(Punishment).GetField("mSetBoobyTrapBroadcaster", kBtsInst);
                ReactionBroadcaster bc = castF == null ? null : castF.GetValue(sBtsP) as ReactionBroadcaster;
                if (bc == null || bc.OnEnterCallback == null) throw new McpException("boobytrapsnitch_force: no set-trap broadcaster after setup");
                ReactionBroadcaster.BroadcastCallback cb = bc.OnEnterCallback;  // bind-ok: EA's own delegate to Punishment.OnEnterSetBoobyTrapBroadcaster
                int q0 = BtsQueued(sBtsP);
                sBtsBase = (int[])BtsCounters().Clone();
                cb(sBtsWalker, bc);
                bool liveAfter1 = object.ReferenceEquals(castF.GetValue(sBtsP), bc);
                cb(sBtsWalker, bc);
                sBtsAfter = (int[])BtsCounters().Clone();
                sBtsFacts = sBtsOwnerSim.FullName + " sets a trap, " + sBtsWalker.FullName + " walks in twice; broadcaster after the first catch " + (liveAfter1 ? "live" : "ended")
                    + ", punishments queued " + (BtsQueued(sBtsP) - q0);
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sBtsFacts;
                return t;
            }
            if (op != "read") throw new McpException("boobytrapsnitch_force: op setup|trigger|read|undo");
            if (sBtsAfter == null) throw new McpException("boobytrapsnitch_force: run op trigger before read");
            int would = sBtsAfter[kBtsWould] - sBtsBase[kBtsWould], fixd = sBtsAfter[kBtsFixed] - sBtsBase[kBtsFixed] + sBtsAfter[kBtsSkip] - sBtsBase[kBtsSkip], err = sBtsAfter[kBtsErr] - sBtsBase[kBtsErr];
            bool? on = ModOn("boobytrapsnitch");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "boobytrapsnitch force (switch " + (on == true ? "on" : "off") + "): " + sBtsFacts
                + "; case seen and EA's code ran " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kBtsWould] = would; res["fixed_" + kBtsFixed] = fixd; res["errors_" + kBtsErr] = err;
            return res;
        }
    }
}
