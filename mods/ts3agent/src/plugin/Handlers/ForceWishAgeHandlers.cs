using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro wishtargetage-force (docs/12410). SIMULATED: "trigger" makes a baby and an adult without a body, takes wishes from
    // EA's own trees, names one of them, asks EA's own test (the one at the offer) and EA's own retest of a shown wish, and removes
    // everything, all in one call. "read" gives the verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceWishAge() { Dispatcher.Register("wishtargetage_force", ForceWishAge); }

        const BindingFlags kWtaAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const uint kWtaKaraoke = 203586761, kWtaDate = 2247907216, kWtaSnuggle = 1050580314;
        static readonly List<SimDescription> sWtaSims = new List<SimDescription>();
        static string sWtaLine;

        static object ForceWishAge(Args a)
        {
            RequireLive();
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sWtaLine ?? "wishtargetage force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (c == null || c.Length <= 119890) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on;
            if (sw == null || !sw.TryGetValue("wishtargetage", out on)) throw new McpException("setup: the switch was not set by the step before");
            int e0 = c[119875];
            string text;
            bool control, good, bad;
            try { text = WtaRun(out control, out good, out bad); }
            finally { WtaUndo(); }
            int errors = c[119875] - e0;
            sWtaLine = "wishtargetage force (switch " + (on ? "on" : "off") + "), simulated: " + text + "; control " + (control ? "ok" : "failed") + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && !good ? "BROKEN" : good && !bad ? "FIXED" : "UNCLEAR");
            res["line"] = sWtaLine;
            return res;
        }

        static void WtaUndo()
        {
            foreach (SimDescription d in sWtaSims)
            {
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sWtaSims.Clear();
        }

        static SimDescription WtaMake(CASAgeGenderFlags age, CASAgeGenderFlags gender)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = gender; s.GivenName = "Made" + sWtaSims.Count; s.FamilyName = "Wta";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sWtaSims.Add(d);
            Household h = Household.Create();
            h.Name = "Wta";
            h.Add(d);
            if (!d.IsContactable) throw new McpException("setup: the test Sim is not contactable");
            return d;
        }

        // A grown-up of the played household with a wish manager: the owner of the wishes.
        static Sim WtaOwner()
        {
            Sim she = PlumbBob.SelectedActor;
            if (she != null && she.Household != null)
                foreach (Sim s in she.Household.Sims)
                    if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.DreamsAndPromisesManager != null && !s.IsEP11Bot) return s;
            throw new McpException("setup: no grown-up with wishes in the played household");
        }

        // The first visible node of this wish in EA's loaded trees.
        static DreamNodeInstance WtaNode(uint id)
        {
            Dictionary<ulong, DreamTree> trees = (Dictionary<ulong, DreamTree>)typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kWtaAny).GetValue(null);
            foreach (DreamTree t in trees.Values)
                foreach (DreamNodeInstanceBase b in t.Nodes)
                {
                    DreamNodeInstance n = b as DreamNodeInstance;
                    if (n != null && n.PrimitiveId == id && n.IsVisible) return n;
                }
            throw new McpException("setup: no visible wish " + id + " in the loaded trees");
        }

        // EA's answer at the offer; 'stays' = a shown (or promised) wish is still there after EA's retest.
        static ActiveNodeBase.CheckResult WtaAsk(Sim owner, uint id, SimDescription named, bool promised, out bool stays)
        {
            ActiveDreamNode n = (ActiveDreamNode)WtaNode(id).CreateNode(owner, null, false);
            DreamsAndPromisesManager m = owner.DreamsAndPromisesManager;
            List<ActiveDreamNode> shown = (List<ActiveDreamNode>)typeof(DreamsAndPromisesManager).GetField("mDreamNodes", kWtaAny).GetValue(m);
            List<ActiveNodeBase> dropped = new List<ActiveNodeBase>(), done = new List<ActiveNodeBase>();
            n.SetSubject(named);
            try
            {
                ActiveNodeBase.CheckResult r = n.Test();
                n.mPromised = promised;
                shown.Add(n);
                typeof(DreamsAndPromisesManager).GetMethod("RetestNode", kWtaAny).Invoke(m, new object[] { n, promised ? 1 : -1, dropped, done });
                // a promised wish leaves its slot only through the list of dropped ones
                stays = !dropped.Contains(n) && (promised || shown.Contains(n));
                return r;
            }
            finally { n.mPromised = false; shown.Remove(n); n.RemoveListenerFromTracker(); }
        }

        static string WtaRun(out bool control, out bool good, out bool bad)
        {
            Sim owner = WtaOwner();
            SimDescription baby = WtaMake(CASAgeGenderFlags.Baby, CASAgeGenderFlags.Female);
            SimDescription adult = WtaMake(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
            bool kb, kp, ka, db, da, sb;
            ActiveNodeBase.CheckResult rkb = WtaAsk(owner, kWtaKaraoke, baby, false, out kb);
            WtaAsk(owner, kWtaKaraoke, baby, true, out kp);
            ActiveNodeBase.CheckResult rka = WtaAsk(owner, kWtaKaraoke, adult, false, out ka);
            ActiveNodeBase.CheckResult rdb = WtaAsk(owner, kWtaDate, baby, false, out db);
            ActiveNodeBase.CheckResult rda = WtaAsk(owner, kWtaDate, adult, false, out da);
            ActiveNodeBase.CheckResult rsb = WtaAsk(owner, kWtaSnuggle, baby, false, out sb);
            ActiveNodeBase.CheckResult yes = ActiveNodeBase.CheckResult.kBecomeActive, hide = ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible;
            control = rka == yes && ka && rda == yes && da && rsb == yes && sb;
            bad = rkb == yes && kb && kp && rdb == yes && db;
            good = rkb == hide && !kb && !kp && rdb == hide && !db;
            return "karaoke with a baby " + rkb + ", after the retest " + WtaSay(kb) + ", promised " + WtaSay(kp) + "; date with a baby " + rdb + ", " + WtaSay(db)
                + "; karaoke with an adult " + rka + ", " + WtaSay(ka) + "; date with an adult " + rda + ", " + WtaSay(da) + "; snuggle a baby " + rsb + ", " + WtaSay(sb);
        }

        static string WtaSay(bool stays) { return stays ? "stays" : "gone"; }
    }
}
