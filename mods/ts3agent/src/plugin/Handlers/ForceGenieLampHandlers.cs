using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.UI.Hud;
using System.IO;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/7200 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   lampkeep_force:       a lamp with one wish left and a genie goes through EA's export and import; then, one step later, EA's Rub test runs. BROKEN = fresh lamp.
    //   itemstatekeep_force:  a spoiled mermadic kelp does the same. BROKEN = it is good again.
    //   showlampgift_force:   the step after EA's CompletedShowCallback runs for a legendary show. BROKEN = no lamp in the inventory.
    //   lampquestagain_force: a summoned genie, no wish left and no freeing quest; EA's Make a Wish test. BROKEN = refused.
    //   raisedeadlist_force:  EA's enabled "raise the dead" while its window would be empty. BROKEN = still enabled.
    //   ltrorder_force:       the genie is an enemy; EA's BuildListOfWishes. BROKEN = freeing her is enabled.
    //   geniefreehome_force:  EA's OnFreedFromLamp with a freer whose household has eight Sims. BROKEN = the genie stays in the service household.
    // undo destroys everything that was made. A test step cannot travel or play a show; those hooks have the live check only.
    public static partial class Handlers
    {
        static void RegisterForceGenieLamp()
        {
            Dispatcher.Register("lampkeep_force", delegate (Args a) { return GlfRun(a, 0); });
            Dispatcher.Register("itemstatekeep_force", delegate (Args a) { return GlfRun(a, 1); });
            Dispatcher.Register("showlampgift_force", delegate (Args a) { return GlfRun(a, 2); });
            Dispatcher.Register("lampquestagain_force", delegate (Args a) { return GlfRun(a, 3); });
            Dispatcher.Register("raisedeadlist_force", delegate (Args a) { return GlfRun(a, 4); });
            Dispatcher.Register("ltrorder_force", delegate (Args a) { return GlfRun(a, 5); });
            Dispatcher.Register("geniefreehome_force", delegate (Args a) { return GlfRun(a, 6); });
        }

        static readonly string[] kGlfSwitch = { "lampkeep", "itemstatekeep", "showlampgift", "lampquestagain", "raisedeadlist", "ltrorder", "geniefreehome" };
        static readonly int[] kGlfWould = { 61000, 61003, 61006, 61009, 61012, 61015, 61018 };
        const BindingFlags kGlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sGlfBase;
        static bool sGlfSet;

        delegate bool GlfRubTest(Sim a, GenieLamp target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate bool GlfWishTest(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate List<IGenieWish> GlfBuild(Sim a, Sim t);
        static Sim sGlfSim, sGlfGenie;
        static SimDescription sGlfDesc;
        static GameObject sGlfOld, sGlfNew;
        static ShowStage sGlfStage;
        static readonly List<GameObject> sGlfMade = new List<GameObject>();
        static Household sGlfHome;
        static bool sGlfBug;
        static string sGlfWhat;

        static MethodInfo GlfFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t != null ? t.GetMethod(name, kGlfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static GenieLamp GlfLamp(Sim owner)
        {
            GenieLamp l = GlobalFunctions.CreateObjectOutOfWorld("GenieLamp", ProductVersion.EP6) as GenieLamp;
            if (l == null) throw new McpException("no genie lamp (Showtime is not installed)");
            if (owner != null && !owner.Inventory.TryToAdd(l)) { l.Destroy(); throw new McpException("the lamp did not fit into the inventory"); }
            return l;
        }

        // SIMULATED: a new genie, tied to this lamp and this summoner, as EA's first rub makes her (OccultGenie.CreateGenie), but she becomes a
        // genie before her body is made and without the genie's clothes. EA's order waits for those clothes on a Sim out of the world;
        // in r36-big01 she was gone before they were ready and the wait ended with a ResetException.
        static void GlfGenie(Sim summoner)
        {
            GenieLamp l = GlfLamp(summoner);
            sGlfOld = l;
            sGlfDesc = l.mGenieDescription = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult);
            sGlfDesc.FirstName = sGlfDesc.LastName = "ts3fixes";
            Household.NpcHousehold.Add(sGlfDesc);
            sGlfDesc.OccultManager.AddOccultType(OccultTypes.Genie, false, false, false);
            OccultGenie g = sGlfDesc.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
            if (g == null) throw new McpException("the test Sim did not become a genie");
            sGlfGenie = sGlfDesc.Instantiate(Vector3.OutOfWorld);
            if (sGlfGenie == null) throw new McpException("the genie has no body");
            g.SetGenieLampRelations(summoner, sGlfGenie, l);
        }

        // What a trip does to one carried thing: written to a stream, destroyed, made again from the stream (Bin.ImportInventoryInternal).
        static void GlfTrip(GameObject from, GameObject to)
        {
            MemoryStream m = new MemoryStream();
            PropertyStreamWriter pw = new PropertyStreamWriter();
            pw.Open(new BinaryWriter(m));
            try { from.ExportContent(new ResKeyTable(), new ObjectIdTable(), pw); }
            finally { pw.Close(); }
            from.Destroy();
            PropertyStreamReader pr = new PropertyStreamReader();
            pr.Open(new BinaryReader(new MemoryStream(m.ToArray())));
            try { to.ImportContent(new ResKeyTable(), new ObjectIdTable(), pr); }
            finally { pr.Close(); }
        }

        static bool GlfOff(List<IGenieWish> list, string wish)
        {
            FieldInfo f = typeof(OccultGenie.GenieWishInstance).GetField("mName", kGlfAll);
            foreach (IGenieWish w in list) if (((string)f.GetValue(w)).EndsWith(":" + wish)) return w.IsDisabled();
            throw new McpException("wish " + wish + " is not in the list");
        }

        static object GlfRun(Args a, int part)
        {
            RequireLive();
            string sw = kGlfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { GlfUndo(); sGlfSet = true; GlfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sGlfSet; GlfUndo(); return r; }
            if (!sGlfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 61020) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sGlfBase = (int[])c.Clone(); GlfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sGlfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kGlfWould[part];
            int would = c[ws] - sGlfBase[ws], fixd = c[ws + 1] - sGlfBase[ws + 1], err = c[ws + 2] - sGlfBase[ws + 2];
            bool bug;
            string detail = GlfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void GlfSetup(int part, Dictionary<string, object> r)
        {
            sGlfSim = PlumbBob.SelectedActor;
            if (sGlfSim == null || !sGlfSim.IsHuman || !sGlfSim.SimDescription.TeenOrAbove || sGlfSim.Inventory == null) { sGlfSim = null; throw new McpException("the selected Sim must be a human teen or older"); }
            if (part == 0 || part == 3 || part == 5)
            {
                GlfGenie(sGlfSim);
                GenieLamp l = (GenieLamp)sGlfOld;
                if (part == 0) { l.mRemainingWishes = 1; sGlfGenie.Destroy(); sGlfNew = GlfLamp(null); }
                if (part == 3) l.mRemainingWishes = 0;
                if (part == 5)
                {
                    Relationship rel = Relationship.Get(sGlfSim, sGlfGenie, true);
                    rel.LTR.ForceChangeState(LongTermRelationshipTypes.Enemy);
                    if (rel.CurrentLTR != LongTermRelationshipTypes.Enemy) throw new McpException("ltrorder_force: the genie did not become an enemy but " + rel.CurrentLTR);
                }
            }
            if (part == 1)
            {
                sGlfOld = MermadicKelp.MakeMermadicKelp(true) as GameObject;
                sGlfNew = MermadicKelp.MakeMermadicKelp(false) as GameObject;
                if (!(sGlfOld is MermadicKelp) || !(sGlfNew is MermadicKelp)) throw new McpException("no mermadic kelp (Island Paradise is not installed)");
                if (!sGlfSim.Inventory.TryToAdd(sGlfOld)) throw new McpException("the kelp did not fit into the inventory");
            }
            if (part == 2)
            {
                foreach (ShowStage s in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (s != null && !s.HasBeenDestroyed && s.InWorld) { sGlfStage = s; break; }
                if (sGlfStage == null) sGlfStage = ForceShowStageMake(sGlfMade, false, r);
                if (sGlfSim.Inventory.ContainsType(typeof(GenieLamp), 1) || sGlfStage.PerforingSimCanGetGenieLampAsGift != AlarmHandle.kInvalidHandle) throw new McpException("showlampgift_force: the Sim or the stage had a lamp already");
            }
            if (part == 6)
            {
                sGlfHome = Household.Create();
                for (int i = 0; i < 8; i++) sGlfHome.Add(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult));
                sGlfSim = sGlfHome.AllSimDescriptions[0].Instantiate(Vector3.OutOfWorld);
                GlfGenie(sGlfSim);
            }
            r["ready"] = true;
        }

        static void GlfTrigger(int part, Dictionary<string, object> r)
        {
            GreyedOutTooltipCallback cb = null;
            if (part == 0)
            {
                GlfTrip(sGlfOld, sGlfNew);  // EA's Rub test follows in op read: the old lamp is gone only after this step, as after a real trip
            }
            else if (part == 1)
            {
                GlfTrip(sGlfOld, sGlfNew);
                sGlfBug = !(bool)typeof(MermadicKelp).GetField("mIsBadKelp", kGlfAll).GetValue(sGlfNew);
                sGlfWhat = "spoiled kelp good again after a trip " + sGlfBug;
            }
            else if (part == 2)
            {
                GlfFix("GlGift").Invoke(null, new object[] { sGlfSim, sGlfStage, PerformanceMeter.PerformanceResult.Legendary });
                sGlfNew = sGlfSim.Inventory.Find<GenieLamp>();
                sGlfBug = sGlfNew == null;
                sGlfWhat = "no lamp after a legendary show " + sGlfBug;
            }
            else if (part == 3)
            {
                Type def = typeof(OccultGenie.MakeWish).GetNestedType("Definition", kGlfAll);
                bool ok = ((GlfWishTest)Delegate.CreateDelegate(typeof(GlfWishTest), Activator.CreateInstance(def, true), def.GetMethod("Test", kGlfAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null)))(sGlfSim, sGlfGenie, false, ref cb);  // bind-ok: EA's concrete method
                sGlfBug = !ok;
                sGlfWhat = "empty lamp without the quest: Make a Wish refused " + sGlfBug;
            }
            else if (part == 4)
            {
                List<IGenieWish> list = new List<IGenieWish>();
                list.Add(new OccultGenie.GenieWishInstance("RaiseDeadName", "RaiseDeadDescription", null, false, false));
                GlfFix("GlList").Invoke(null, new object[] { list, sGlfSim, sGlfSim });
                sGlfBug = !GlfOff(list, "RaiseDeadName");
                sGlfWhat = "raise the dead offered with an empty list " + sGlfBug;
            }
            else if (part == 5)
            {
                InteractionInstance w = OccultGenie.MakeWish.Singleton.CreateInstance(sGlfGenie, sGlfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                List<IGenieWish> list = ((GlfBuild)Delegate.CreateDelegate(typeof(GlfBuild), w, typeof(OccultGenie.MakeWish).GetMethod("BuildListOfWishes", kGlfAll)))(sGlfSim, sGlfGenie);  // bind-ok: EA's concrete private method
                sGlfBug = !GlfOff(list, "FreeGenieName");
                sGlfWhat = "an enemy genie can be freed " + sGlfBug;
            }
            else
            {
                if (sGlfHome.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("geniefreehome_force: the household is not full");
                ((OccultGenie)sGlfGenie.OccultManager.GetOccultType(OccultTypes.Genie)).OnFreedFromLamp(sGlfSim, sGlfGenie, true);
                sGlfBug = sGlfDesc.Household == Household.NpcHousehold;
                sGlfWhat = "freed genie still in the service household " + sGlfBug;
            }
        }

        static string GlfRead(int part, out bool bug)
        {
            if (part == 0)
            {
                if (!sGlfOld.HasBeenDestroyed) throw new McpException("lampkeep_force: the old lamp is still there, no verdict");
                GreyedOutTooltipCallback cb = null;
                GenieLamp l = (GenieLamp)sGlfNew;
                Type def = typeof(GenieLamp).GetNestedType("RubLamp", kGlfAll).GetNestedType("Definition", kGlfAll);
                ((GlfRubTest)Delegate.CreateDelegate(typeof(GlfRubTest), Activator.CreateInstance(def, true), def.GetMethod("Test", kGlfAll, null, new Type[] { typeof(Sim), typeof(GenieLamp), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null)))(sGlfSim, l, false, ref cb);  // bind-ok: EA's concrete method
                sGlfBug = l.mRemainingWishes != 1 || l.mGenieDescription != sGlfDesc;
                sGlfWhat = "lamp after a trip: wishes " + l.mRemainingWishes + ", same genie " + (l.mGenieDescription == sGlfDesc);
            }
            bug = sGlfBug;
            return sGlfWhat;
        }

        static void GlfUndo()
        {
            if (sGlfStage != null && sGlfNew != null) { sGlfStage.RemoveAlarm(sGlfStage.PerforingSimCanGetGenieLampAsGift); sGlfStage.PerforingSimCanGetGenieLampAsGift = AlarmHandle.kInvalidHandle; }
            foreach (GameObject o in new GameObject[] { sGlfOld, sGlfNew }) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            foreach (GameObject o in sGlfMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sGlfMade.Clear();
            if (sGlfDesc != null)
            {
                Household h = sGlfDesc.Household;
                if (sGlfDesc.CreatedSim != null) sGlfDesc.CreatedSim.Destroy();
                if (h != null) { if (h == Household.NpcHousehold) h.RemoveSimKeepHousehold(sGlfDesc); else h.Remove(sGlfDesc); }
                sGlfDesc.Dispose();
            }
            if (sGlfHome != null)
            {
                if (sGlfSim != null && !sGlfSim.HasBeenDestroyed) sGlfSim.Destroy();
                foreach (SimDescription d in new List<SimDescription>(sGlfHome.AllSimDescriptions)) { sGlfHome.RemoveSimKeepHousehold(d); d.Dispose(); }
                sGlfHome.Destroy();
            }
            sGlfSim = sGlfGenie = null; sGlfDesc = null; sGlfOld = sGlfNew = null; sGlfStage = null; sGlfHome = null; sGlfBug = false; sGlfWhat = null;
            sGlfSet = false; sGlfBase = null;
        }
    }
}
