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
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7201 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   ensorcelhomekeep_force: a Sim who lives alone in an empty house, made for the test, is ensorcelled and released. BROKEN = home or household lost.
    //   geniepanel_force:       a genie without a lamp who is not in the world and knows the selected Sim; reads EA's relationship list. BROKEN = missing.
    //   geniecureskin_force:    a genie added without an outfit, as a born one, is cured. BROKEN = her skin shade is EA's 0.
    //   genierunclamp_force:    a running genie on a route of 0.1 m; EA's PostProcessWalkStyle. BROKEN = GenieRun.
    // undo destroys everybody who was made.
    public static partial class Handlers
    {
        static void RegisterForceGenies()
        {
            Dispatcher.Register("ensorcelhomekeep_force", delegate (Args a) { return GefRun(a, 0); });
            Dispatcher.Register("geniepanel_force", delegate (Args a) { return GefRun(a, 1); });
            Dispatcher.Register("geniecureskin_force", delegate (Args a) { return GefRun(a, 2); });
            Dispatcher.Register("genierunclamp_force", delegate (Args a) { return GefRun(a, 3); });
        }

        static readonly string[] kGefSwitch = { "ensorcelhomekeep", "geniepanel", "geniecureskin", "genierunclamp" };
        static readonly int[] kGefWould = { 61030, 61033, 61036, 61039 };
        const BindingFlags kGefAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sGefBase;
        static bool sGefSet;

        delegate Sim.WalkStyle GefStyle(Sim.WalkStyle style, float fDistance);
        static SimDescription sGefDesc;
        static Household sGefHome;
        static Lot sGefLot;
        static bool sGefBug;
        static string sGefWhat;

        static object GefRun(Args a, int part)
        {
            RequireLive();
            string sw = kGefSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { GefUndo(); sGefSet = true; GefSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sGefSet; GefUndo(); return r; }
            if (!sGefSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 61041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sGefBase = (int[])c.Clone(); GefTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sGefBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kGefWould[part];
            int would = c[ws] - sGefBase[ws], fixd = c[ws + 1] - sGefBase[ws + 1], err = c[ws + 2] - sGefBase[ws + 2];
            bool bug;
            string detail = GefRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void GefSetup(int part, Dictionary<string, object> r)
        {
            if (Sim.ActiveActor == null) throw new McpException("no active Sim");
            if (part == 3)
            {
                sGefDesc = OccultGenie.CreateGenie(Sim.ActiveActor, null);
                if (sGefDesc == null || !sGefDesc.IsGenie) throw new McpException("no genie (Showtime is not installed)");
            }
            else
            {
                sGefHome = Household.Create();
                sGefDesc = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult);
                sGefHome.Add(sGefDesc);
                sGefHome.Name = sGefDesc.LastName;
            }
            if (part == 0)
            {
                foreach (Lot l in LotManager.AllLots) if (l != null && l.IsResidentialLot && !l.IsWorldLot && l.Household == null && !l.IsApartmentLot) { sGefLot = l; break; }
                if (sGefLot == null) throw new McpException("ensorcelhomekeep_force: no empty residential lot");
                sGefLot.MoveIn(sGefHome);
                Vector3 pos = Sim.ActiveActor.Position, fwd = Sim.ActiveActor.ForwardVector;
                Sim s = sGefDesc.Instantiate(Vector3.OutOfWorld);
                if (GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
                s.AddToWorld();
            }
            if (part == 1 || part == 2)
            {
                sGefDesc.OccultManager.AddOccultType(OccultTypes.Genie, false, false, false);
                if (!sGefDesc.IsGenie) throw new McpException("no genie (Showtime is not installed)");
            }
            if (part == 1) Relationship.Get(Sim.ActiveActor.SimDescription, sGefDesc, true).LTR.SetLiking(40f);
            if (part == 2) sGefDesc.SkinToneIndex = 0.31f;
            r["sim"] = sGefDesc.FullName;
        }

        static void GefTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                BuffManager bm = sGefDesc.CreatedSim.BuffManager;
                bm.AddElement(BuffNames.Ensorcelled, Origin.None);
                if (!bm.HasElement(BuffNames.Ensorcelled)) throw new McpException("ensorcelhomekeep_force: the moodlet was refused");
                bm.RemoveElement(BuffNames.Ensorcelled);
                Household h = sGefDesc.Household;
                sGefBug = h == null || !Household.sHouseholdList.Contains(h) || h.LotHome != sGefLot;
                sGefWhat = "home or household lost after the spell " + sGefBug;
            }
            else if (part == 1)
            {
                sGefBug = !((Sims3.Gameplay.UI.HudModel)Sims3.Gameplay.UI.Responder.Instance.HudModel).CurrentRelationships.ContainsKey(sGefDesc);
                sGefWhat = "genie friend missing from the panel " + sGefBug;
            }
            else if (part == 2)
            {
                sGefDesc.OccultManager.RemoveOccultType(OccultTypes.Genie);
                float now = sGefDesc.GetOutfit(Sims3.SimIFace.CAS.OutfitCategories.Everyday, 0).SkinToneIndex;  // the cure paints the outfits; the description keeps its old number
                sGefBug = Math.Abs(now - 0.31f) > 0.005f;
                sGefWhat = "skin shade after the cure " + now.ToString("0.00");
            }
            else
            {
                SimWalkStyleRules rules = new SimWalkStyleRules(sGefDesc.CreatedSim);
                Sim.WalkStyle style = ((GefStyle)Delegate.CreateDelegate(typeof(GefStyle), rules, typeof(SimWalkStyleRules).GetMethod("PostProcessWalkStyle", kGefAll)))(Sim.WalkStyle.Run, 0.1f);  // bind-ok: EA's concrete private method
                sGefBug = style == Sim.WalkStyle.GenieRun;
                sGefWhat = "walk style on a 0.1 m route " + style;
            }
        }

        static string GefRead(int part, out bool bug)
        {
            bug = sGefBug;
            return sGefWhat;
        }

        static void GefUndo()
        {
            if (sGefDesc != null)
            {
                Household h = sGefDesc.Household;
                if (sGefDesc.CreatedSim != null) sGefDesc.CreatedSim.Destroy();
                if (sGefLot != null && sGefLot.Household != null && (sGefLot.Household == sGefHome || sGefLot.Household == h)) sGefLot.MoveOut(sGefLot.Household);
                if (h != null)
                {
                    h.RemoveSimKeepHousehold(sGefDesc);
                    if (h != sGefHome && !h.IsSpecialHousehold && !h.IsActive && h.AllSimDescriptions.Count == 0) h.Destroy();
                }
                sGefDesc.Dispose();
            }
            if (sGefHome != null && Household.sHouseholdList.Contains(sGefHome)) sGefHome.Destroy();
            sGefDesc = null; sGefHome = null; sGefLot = null; sGefBug = false; sGefWhat = null;
            sGefSet = false; sGefBase = null;
        }
    }
}
