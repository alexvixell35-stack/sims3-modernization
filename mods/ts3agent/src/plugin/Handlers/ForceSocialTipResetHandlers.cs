using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // socialtipreset_force (repro socialtipreset-force, docs/4400): EA's SocialComponent.AddSocials shares one greyed-out
    // tooltip callback across its candidates, so a social that fails with no tooltip after one that greyed out is listed.
    //   {op: "setup"}   actor = the active Sim; searches NPC targets in the world (up to 40) and EA's social list
    //                   (ActionData.AllActions) for one social whose SocialInteractionA.Definition Test fails WITH a tooltip
    //                   (greyed out) and one that fails with none (hidden), both on the same target, each tested alone
    //                   with a fresh callback. Remembers the counters.
    //   {op: "trigger"} EA's own AddSocials(actor, target, [greyed, hidden], user-directed, cap 24, ...), the call the
    //                   pie menu's GetUnfilteredSocials makes. Counters taken right around this synchronous call.
    //   {op: "read"}    line "socialtipreset force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's deltas.
    //                   BROKEN = the hidden social was listed (counted against the cap) and the would counter rose;
    //                   FIXED = it was not listed and the fixed counter rose.
    //   {op: "undo"}    nothing to undo (read-only setup); clears the remembered state.
    public static partial class Handlers
    {
        static void RegisterForceSocialTipReset() { Dispatcher.Register("socialtipreset_force", ForceSocialTipReset); }

        static Sim sStfActor, sStfTarget;
        static string sStfGrey, sStfHidden;
        static int[] sStfBase, sStfAfter;
        static int sStfListed = -1, sStfHiddenListed = -1;
        const int kStfFixed = 40000, kStfHh = 40001, kStfErr = 40002, kStfWould = 40003;

        static readonly GreyedOutTooltipCallback StfDummy = delegate { return "socialtipreset probe"; };

        static int[] StfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kStfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // One social tested alone, the way AddSocials builds it (top level, no topic), with a fresh callback.
        static int StfProbe(Sim actor, Sim target, string key)
        {
            try
            {
                InteractionObjectPair p = new InteractionObjectPair(new SocialInteractionA.Definition(key, new string[0], null, false, TraitNames.Unknown), target);
                InteractionInstanceParameters ip = new InteractionInstanceParameters(p, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                GreyedOutTooltipCallback cb = null;
                InteractionTestResult r = p.InteractionDefinition.Test(ref ip, ref cb);
                if (IUtil.IsPass(r)) return 0;
                if (cb != null) return 1;  // greyed out
                // hidden; does a tooltip carried in survive its Test (EA clears it itself on some CanSocializeWith fails)?
                GreyedOutTooltipCallback carried = StfDummy;
                ip = new InteractionInstanceParameters(p, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                r = p.InteractionDefinition.Test(ref ip, ref carried);
                return !IUtil.IsPass(r) && (object)carried == (object)StfDummy ? 2 : 3;
            }
            catch (Exception) { return -1; }
        }

        static object ForceSocialTipReset(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sStfActor = Sim.ActiveActor; sStfTarget = null; sStfGrey = sStfHidden = null; sStfAfter = null; sStfListed = sStfHiddenListed = -1;
                if (sStfActor == null) throw new McpException("socialtipreset_force: no active Sim");
                List<string> keys = new List<string>(ActionData.AllActions);
                int tried = 0;
                foreach (Sim t in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (t == null || t == sStfActor || t.HasBeenDestroyed || !t.InWorld || t.SimDescription == null || t.SocialComponent == null) continue;
                    if (++tried > 40) break;
                    string grey = null, hidden = null;
                    foreach (string k in keys)
                    {
                        if (grey != null && hidden != null) break;
                        ActionData ad = ActionData.Get(k);
                        if (ad == null || ad.AppearsOnTopLevel) continue;  // a top-level social does not count against the cap
                        int v = StfProbe(sStfActor, t, k);
                        if (v == 1 && grey == null) grey = k;
                        else if (v == 2 && hidden == null) hidden = k;
                    }
                    if (grey != null && hidden != null) { sStfTarget = t; sStfGrey = grey; sStfHidden = hidden; break; }
                }
                if (sStfTarget == null) throw new McpException("socialtipreset_force: no target with both a greyed-out and a hidden social (" + tried + " Sims tried)");
                sStfBase = (int[])StfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sStfActor.FullName; r["target"] = sStfTarget.FullName; r["greyed"] = sStfGrey; r["hidden"] = sStfHidden;
                return r;
            }
            if (op == "undo") { sStfActor = sStfTarget = null; sStfAfter = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sStfTarget == null || sStfBase == null) throw new McpException("socialtipreset_force: run op setup first");
            if (op == "trigger")
            {
                List<SocialInteractionCandidate> socials = new List<SocialInteractionCandidate>();
                socials.Add(new SocialInteractionCandidate(sStfGrey, new string[0], null));
                socials.Add(new SocialInteractionCandidate(sStfHidden, new string[0], null));
                List<InteractionObjectPair> results = new List<InteractionObjectPair>();
                sStfBase = (int[])StfCounters().Clone();
                sStfTarget.SocialComponent.AddSocials(sStfActor, sStfTarget, socials, false, 24, results, new string[0], TraitNames.Unknown);
                sStfAfter = (int[])StfCounters().Clone();
                sStfListed = results.Count; sStfHiddenListed = 0;
                foreach (InteractionObjectPair p in results)
                {
                    SocialInteractionA.Definition d = p.InteractionDefinition as SocialInteractionA.Definition;
                    if (d != null && d.ActionKey == sStfHidden) sStfHiddenListed++;
                }
                Dictionary<string, object> t = Util.Obj();
                t["listed"] = sStfListed; t["hidden_listed"] = sStfHiddenListed;
                return t;
            }
            if (op != "read") throw new McpException("socialtipreset_force: op setup|trigger|read|undo");
            if (sStfAfter == null) throw new McpException("socialtipreset_force: run op trigger before read");
            int[] c = sStfAfter;
            int would = c[kStfWould] - sStfBase[kStfWould], fx = c[kStfFixed] - sStfBase[kStfFixed] + c[kStfHh] - sStfBase[kStfHh], err = c[kStfErr] - sStfBase[kStfErr];
            bool? on = ModOn("socialtipreset");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fx == 0 && sStfHiddenListed > 0 ? "BROKEN" : fx > 0 && would == 0 && sStfHiddenListed == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "socialtipreset force (switch " + (on == true ? "on" : "off") + "): " + sStfActor.FullName + " -> " + sStfTarget.FullName
                + ", greyed " + sStfGrey + " then hidden " + sStfHidden + ": listed " + sStfListed + ", hidden listed " + sStfHiddenListed
                + "; stale tooltip kept " + would + ", dropped " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40003"] = would; res["fixed_40000_40001"] = fx; res["errors_40002"] = err;
            return res;
        }
    }
}
