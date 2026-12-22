using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // buffloadlisten_force (repro buffloadlisten-force, docs/2171): after a save is loaded the kSocialInteraction listener
    // of an Imminent Romance / Imminent Nemesis moodlet is a saved field that this session's EventTracker does not hold.
    //   {op: "setup"}   an uncontrolled NPC without a transformation moodlet gets both moodlets with EA's
    //                   BuffManager.AddElement (as MagicWand's love charm does); then each instance's listener is taken out
    //                   of the tracker with EA's EventTracker.RemoveListener while the field keeps it: the state a loaded
    //                   save leaves.
    //   {op: "trigger"} EA's own BuffManager.OnLoadFixup for that Sim, the call Sim's load path makes. It adds every
    //                   moodlet's mood effect again (it expects a new MoodManager), so the step takes those back out with
    //                   EA's MoodManager.RemoveEffect. The counters are read right around the call.
    //   {op: "read"}    line "buffloadlisten force (switch off|on): ...; verdict: BROKEN|FIXED|UNEXPECTED" + counter deltas.
    //                   BROKEN = both listeners still dead and the would counter up; FIXED = both registered and fixed up.
    //   {op: "undo"}    removes the two moodlets (EA's Dispose unregisters the listeners).
    public static partial class Handlers
    {
        static void RegisterForceBuffLoadListen() { Dispatcher.Register("buffloadlisten_force", ForceBuffLoadListen); }

        static Sim sBlfSim;
        static int[] sBlfBase, sBlfAfter;
        const int kBlfFixed = 29360, kBlfWould = 29361, kBlfErr = 29362;
        static readonly BuffNames[] kBlfBuffs = { BuffNames.ImminentRomance, BuffNames.ImminentNemesis };

        static int[] BlfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBlfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static EventListener BlfListener(Sim s, BuffNames n)
        {
            BuffInstance bi = s.BuffManager.GetElement(n);
            BuffImminentRomance.BuffInstanceImminentRomance romance = bi as BuffImminentRomance.BuffInstanceImminentRomance;
            if (romance != null) return romance.mListener;
            BuffImminentNemesis.BuffInstanceImminentNemesis nemesis = bi as BuffImminentNemesis.BuffInstanceImminentNemesis;
            return nemesis != null ? nemesis.mListener : null;
        }

        static bool BlfPlain(Sim s)
        {
            if (s.BuffManager == null || s.MoodManager == null) return false;
            foreach (BuffInstance bi in s.BuffManager.List) if (bi is BuffTransformation.BuffTransformationInstance) return false;
            return true;
        }

        static object ForceBuffLoadListen(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo")
            {
                bool had = sBlfSim != null && !sBlfSim.HasBeenDestroyed && sBlfSim.BuffManager != null;
                if (had) foreach (BuffNames n in kBlfBuffs) sBlfSim.BuffManager.RemoveElement(n);
                sBlfSim = null;
                r["undone"] = had;
                return r;
            }
            if (op == "setup")
            {
                if (sBlfSim == null || sBlfSim.HasBeenDestroyed || !BlfPlain(sBlfSim)) sBlfSim = TbNpc(BlfPlain);
                if (sBlfSim == null) throw new McpException("buffloadlisten_force: no uncontrolled NPC without a transformation moodlet in the world");
                foreach (BuffNames n in kBlfBuffs)
                {
                    sBlfSim.BuffManager.RemoveElement(n);
                    if (!sBlfSim.BuffManager.AddElement(n, Origin.FromSpell)) throw new McpException("buffloadlisten_force: could not add " + n + " (Supernatural not installed?)");
                    EventListener l = BlfListener(sBlfSim, n);
                    if (l == null || !EventTracker.ContainsListener(l)) throw new McpException("buffloadlisten_force: " + n + ": EA's OnAddition registered no listener");
                    EventTracker.RemoveListener(l); // the field keeps the object, the tracker does not: as after a load
                }
                sBlfBase = (int[])BlfCounters().Clone();
                sBlfAfter = null;
                r["sim"] = sBlfSim.FullName;
                return r;
            }
            if (sBlfSim == null || sBlfBase == null) throw new McpException("buffloadlisten_force: run op setup first");
            if (op == "trigger")
            {
                sBlfBase = (int[])BlfCounters().Clone();
                sBlfSim.BuffManager.OnLoadFixup();
                sBlfAfter = (int[])BlfCounters().Clone();
                foreach (BuffInstance bi in sBlfSim.BuffManager.List) sBlfSim.MoodManager.RemoveEffect(bi.mAxisEffected, bi.EffectValue);
                r["sim"] = sBlfSim.FullName;
                return r;
            }
            if (op != "read") throw new McpException("buffloadlisten_force: op setup|trigger|read|undo");
            if (sBlfAfter == null) throw new McpException("buffloadlisten_force: run op trigger before read");
            int live = 0;
            foreach (BuffNames n in kBlfBuffs)
            {
                EventListener l = BlfListener(sBlfSim, n);
                if (l != null && EventTracker.ContainsListener(l)) live++;
            }
            int would = sBlfAfter[kBlfWould] - sBlfBase[kBlfWould], fixedN = sBlfAfter[kBlfFixed] - sBlfBase[kBlfFixed], err = sBlfAfter[kBlfErr] - sBlfBase[kBlfErr];
            bool? on = ModOn("buffloadlisten");
            int want = kBlfBuffs.Length;
            string verdict = err > 0 ? "UNEXPECTED" : live == 0 && would >= want && fixedN == 0 ? "BROKEN" : live == want && fixedN >= want && would == 0 ? "FIXED" : "UNEXPECTED";
            r["line"] = "buffloadlisten force (switch " + (on == true ? "on" : "off") + "): " + sBlfSim.FullName + ", Imminent Romance + Imminent Nemesis after EA's BuffManager.OnLoadFixup: "
                + live + "/" + want + " listeners registered; left dead " + would + ", registered again " + fixedN + ", errors " + err + "; verdict: " + verdict;
            r["would_29361"] = would; r["fixed_29360"] = fixedN; r["errors_29362"] = err;
            return r;
        }
    }
}
