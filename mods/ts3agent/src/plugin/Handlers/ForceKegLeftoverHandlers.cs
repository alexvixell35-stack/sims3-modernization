using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for kegleftover (docs/2540, repro kegleftover-force). EA's NpcParty end states AllGuestsHaveLeft and
    // AllHostsHaveLeft call only the private OnStartedPartyFinishes, then Exit: NpcJuiceKeggerParty.OnOver, the only code
    // that removes the keg, never runs. This step builds a juice kegger party object (EA's private constructor, Host set),
    // runs EA's own OnHappening (it places the keg next to the host), then calls OnStartedPartyFinishes the way both end
    // states do. Off: the keg stays in the world (BROKEN). On: the fix runs OnOver once and the keg is gone (FIXED).
    // The party is never registered as the scheduled NPC party (sNpcParty untouched) and is never Exit()ed (NpcParty.CleanUp
    // would clear a real scheduled party); read marks it exited and drops it from Situation.sAllSituations.
    //   kegleftover_force {op: "setup", host?: "<Sim>"} | {op: "trigger"} | {op: "read"}
    public static partial class Handlers
    {
        static void RegisterForceKegLeftover() { Dispatcher.Register("kegleftover_force", ForceKegLeftover); }

        static NpcJuiceKeggerParty sFklParty;
        static IGameObject sFklKeg;
        static int[] sFklBase;
        static bool sFklTriggered;
        static readonly int[] sFklSlots = { 13400, 13401, 13402, 13403, 14150, 14151, 14152 };
        static readonly string[] sFklNames = { "fixed", "props_removed", "repeats_skipped", "errors", "would", "would_prop", "would_repeat" };
        const BindingFlags kFklAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FklCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14152) throw new McpException("kegleftover_force: ts3fixes counters 13400-14152 not found (ts3fixes not loaded or an older build)");
            return c;
        }

        // Host: `host` or the selected Sim (the repro's setup_sims puts it on its home lot, queue empty, autonomy off): the fix's
        // scope is all Sims, and a known Sim on a known lot makes EA's keg placement deterministic.
        static Sim FklPickHost(Args a)
        {
            if (a.Has("host")) return Util.FindSim(a, "host");
            Sim sel = Sim.ActiveActor;
            if (sel == null || sel.LotCurrent == null || sel.LotCurrent.IsWorldLot) throw new McpException("kegleftover_force: no selected Sim on a lot to host the party");
            return sel;
        }

        delegate void FklVoidFn();
        static object ForceKegLeftover(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FklDrop();
                Sim host = FklPickHost(a);
                ConstructorInfo ctor = typeof(NpcJuiceKeggerParty).GetConstructor(kFklAll, null, Type.EmptyTypes, null);
                FieldInfo keg = typeof(NpcJuiceKeggerParty).GetField("mKeg", kFklAll);
                if (ctor == null || keg == null) throw new McpException("kegleftover_force: NpcJuiceKeggerParty() or mKeg not found");
                NpcJuiceKeggerParty p = (NpcJuiceKeggerParty)ctor.Invoke(null);
                p.Host = host;
                p.OnHappening();  // EA: CreateObjectOutOfWorld("juiceKeg", EP9) placed next to the host
                sFklParty = p;
                sFklKeg = keg.GetValue(p) as IGameObject;
                if (sFklKeg == null || sFklKeg.HasBeenDestroyed) { FklDrop(); throw new McpException("kegleftover_force: EA's OnHappening placed no keg next to " + host.FullName + " (EP9 missing or no free spot)"); }
                sFklBase = (int[])FklCounters().Clone();
                sFklTriggered = false;
                r["host"] = host.FullName;
                r["keg"] = sFklKeg.ObjectId.Value;
                r["line"] = "kegleftover force setup: kegger party hosted by " + host.FullName + ", keg placed";
                return r;
            }
            if (sFklParty == null) throw new McpException("kegleftover_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(NpcParty).GetMethod("OnStartedPartyFinishes", kFklAll);
                if (m == null) throw new McpException("kegleftover_force: NpcParty.OnStartedPartyFinishes not found");
                ((FklVoidFn)Delegate.CreateDelegate(typeof(FklVoidFn), sFklParty, m))();  // bind-ok (hooked EA method; MethodInfo.Invoke throws TargetException). What AllGuestsHaveLeft.Init / AllHostsHaveLeft.Init call before Exit
                sFklTriggered = true;
                r["line"] = "kegleftover force trigger: OnStartedPartyFinishes ran (the early end states' call)";
                return r;
            }
            if (op != "read") throw new McpException("kegleftover_force: op must be setup, trigger or read");
            bool? on = ModOn("kegleftover");
            bool kegLeft = sFklKeg != null && !sFklKeg.HasBeenDestroyed;
            int[] c = FklCounters();
            string deltas = "";
            for (int i = 0; i < sFklSlots.Length; i++)
            {
                int d = c[sFklSlots[i]] - sFklBase[sFklSlots[i]];
                r["d_" + sFklNames[i]] = d;
                deltas += (i > 0 ? ", " : "") + sFklNames[i] + " " + sFklSlots[i] + "+" + d;
            }
            string verdict = !sFklTriggered ? "NOBUG" : kegLeft ? "BROKEN" : "FIXED";
            r["keg_left"] = kegLeft;
            r["line"] = "kegleftover force (switch " + (on == true ? "on" : "off") + "): early end ran, keg " + (kegLeft ? "still on the lot" : "removed")
                + "; verdict: " + verdict + "; deltas: " + deltas;
            FklDrop();
            return r;
        }

        // Undo: destroy a keg the off arm left, mark the fake party exited and unlist it (never Exit: NpcParty.CleanUp clears
        // the real scheduled party).
        static void FklDrop()
        {
            try
            {
                if (sFklKeg != null && !sFklKeg.HasBeenDestroyed) { sFklKeg.FadeOut(false); sFklKeg.Destroy(); }
                if (sFklParty != null)
                {
                    FieldInfo ex = typeof(Situation).GetField("mbSituationExited", kFklAll);
                    if (ex != null) ex.SetValue(sFklParty, true);
                    Situation.sAllSituations.Remove(sFklParty);
                    LoadSaveManager.ObjectGroupsPostLoad -= sFklParty.PostLoad;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { }
            sFklParty = null;
            sFklKeg = null;
        }
    }
}
