using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros of docs/2059 (repros fairygiftweights-force, fairypartymood-force).
    // fairygiftweights_force: SocialCallback.OnAskForFairyGiftSuccess writes 0 into the static tunable OccultFairy.kRequestGiftWeights
    //   (not a copy) when the fairy's FairyMagic level is below the gift gates, so one ask zeroes the gifts for every fairy.
    //   {op: "setup"}   picks an NPC asker and a fairy Sim whose FairyMagic level is below kRequiredleLevelForGoldenToad (an NPC
    //                   is made a fairy if there is none; undo cures it); puts the fix's load-time copy back into the static array when an earlier arm zeroed it. Remembers
    //                   the array and the counters.
    //   {op: "trigger"} calls EA's SocialCallback.OnAskForFairyGiftSuccess(asker, fairy, ...), the call the social makes on success.
    //   {op: "read"}    line "fairygiftweights force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the static weights changed (would up); FIXED = unchanged and the callback ran on a clone (fixed up).
    //   {op: "undo"}    puts the weights remembered at the first setup back.
    // fairypartymood_force: FairyHouse.LeaveParty stores the leaving Sim's mood in mSimsMood even when it was no guest.
    //   {op: "setup"}   a FairyHouse in the world, else one made out of the world from the catalogue (destroyed by undo), and an
    //                   NPC Sim that is no guest of its party; drops a mood entry the Sim already has there. Remembers the counters.
    //   {op: "trigger"} calls EA's FairyHouse.LeaveParty(sim), the call FairyHousePosture.OnExitPosture makes for any fairy leaving.
    //   {op: "read"}    line "fairypartymood force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = the non-guest got a
    //                   mood entry (would up); FIXED = no entry (fixed undone up).
    //   {op: "undo"}    removes the test entry and destroys a house made out of the world.
    public static partial class Handlers
    {
        static void RegisterForceFairy()
        {
            Dispatcher.Register("fairygiftweights_force", ForceFairyGift);
            Dispatcher.Register("fairypartymood_force", ForceFairyParty);
        }

        static int[] FyCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23887) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool FyNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null
                && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        static string FyArr(float[] a)
        {
            if (a == null) return "null";
            string[] p = new string[a.Length];
            for (int i = 0; i < a.Length; i++) p[i] = a[i].ToString();
            return string.Join("/", p);
        }

        // ---- fairygiftweights
        static Sim sFyAsker, sFyFairy, sFyMade;
        static float[] sFyFirst, sFyBefore;
        static int[] sFyGBase;

        static object ForceFairyGift(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                bool had = sFyFirst != null && OccultFairy.kRequestGiftWeights != null && OccultFairy.kRequestGiftWeights.Length == sFyFirst.Length;
                if (had) Array.Copy(sFyFirst, OccultFairy.kRequestGiftWeights, sFyFirst.Length);
                sFyFirst = null;
                if (sFyMade != null && !sFyMade.HasBeenDestroyed && sFyMade.OccultManager.HasOccultType(OccultTypes.Fairy)) sFyMade.OccultManager.RemoveOccultType(OccultTypes.Fairy);
                sFyMade = null;
                Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u;
            }
            if (op == "setup")
            {
                float[] w = OccultFairy.kRequestGiftWeights;
                if (w == null || w.Length != 3) throw new McpException("fairygiftweights_force: OccultFairy.kRequestGiftWeights is not 3 long (EA skips the gift)");
                if (sFyFirst == null) sFyFirst = (float[])w.Clone();
                // an earlier arm zeroed the static array: put the fix's load-time copy back (else the off arm's zeros hide the on arm)
                float[] pristine = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type ty = asm.GetType("Ts3Fixes.Fixes", false);
                    if (ty == null) continue;
                    FieldInfo f = ty.GetField("sFy15PristineReq", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    if (f != null) pristine = f.GetValue(null) as float[];
                    break;
                }
                if (pristine == null) pristine = sFyFirst;
                if (pristine.Length == w.Length) Array.Copy(pristine, w, w.Length);
                bool anyPos = false;
                foreach (float x in w) if (x > 0f) anyPos = true;
                if (!anyPos) throw new McpException("fairygiftweights_force: every gift weight is 0 already and no load-time copy to restore");
                sFyAsker = null; sFyFairy = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FyNpc(s) || s.SkillManager == null) continue;
                    if (s.SimDescription.IsFairy)
                    {
                        if (sFyFairy == null && s.SkillManager.GetSkillLevel(SkillNames.FairyMagic) < OccultFairy.FairySocialPlayTrick.kRequiredleLevelForGoldenToad) sFyFairy = s;
                    }
                    else if (sFyAsker == null && s.SimDescription.IsHuman && s.BuffManager != null) sFyAsker = s;
                }
                if (sFyFairy == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())  // no low-level fairy in town: an NPC is made one, until undo
                    {
                        if (!FyNpc(s) || s == sFyAsker || s.SkillManager == null || !s.SimDescription.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsPregnant || s.OccultManager == null
                            || s.OccultManager.HasAnyOccultType() || s.Service != null || s.SimInRabbitHolePosture || s.SkillManager.GetSkillLevel(SkillNames.FairyMagic) >= OccultFairy.FairySocialPlayTrick.kRequiredleLevelForGoldenToad) continue;
                        if (s.OccultManager.AddOccultType(OccultTypes.Fairy, false, false, false)) { sFyFairy = sFyMade = s; break; }
                    }
                if (sFyFairy == null) throw new McpException("fairygiftweights_force: no NPC fairy with FairyMagic below " + OccultFairy.FairySocialPlayTrick.kRequiredleLevelForGoldenToad + " in the world");
                if (sFyAsker == null) throw new McpException("fairygiftweights_force: no human NPC to ask");
                sFyBefore = (float[])w.Clone();
                sFyGBase = (int[])FyCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["asker"] = sFyAsker.FullName; r["fairy"] = sFyFairy.FullName; r["weights"] = FyArr(w);
                return r;
            }
            if (sFyGBase == null || sFyFairy == null) throw new McpException("fairygiftweights_force: run op setup first");
            if (op == "trigger")
            {
                SocialCallback.OnAskForFairyGiftSuccess(sFyAsker, sFyFairy, "Ask For Gift", null, null);
                Dictionary<string, object> t = Util.Obj();
                t["weights"] = FyArr(OccultFairy.kRequestGiftWeights);
                return t;
            }
            if (op != "read") throw new McpException("fairygiftweights_force: op setup|trigger|read|undo");
            int[] c = FyCounters();
            int would = c[23880] - sFyGBase[23880], fixd = c[23881] - sFyGBase[23881], err = c[23883] - sFyGBase[23883];
            float[] now = OccultFairy.kRequestGiftWeights;
            bool changed = false;
            for (int i = 0; i < sFyBefore.Length; i++) if (now == null || now.Length != sFyBefore.Length || now[i] != sFyBefore[i]) changed = true;
            bool? on = ModOn("fairygiftweights");
            string verdict = err > 0 ? "NOBUG" : changed && would > 0 && fixd == 0 ? "BROKEN" : !changed && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "fairygiftweights force (switch " + (on == true ? "on" : "off") + "): " + sFyAsker.FullName + " asked fairy " + sFyFairy.FullName
                + " (FairyMagic " + sFyFairy.SkillManager.GetSkillLevel(SkillNames.FairyMagic) + "); static kRequestGiftWeights " + FyArr(sFyBefore) + " -> " + FyArr(now)
                + "; EA wrote the static " + would + ", ran on a clone " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_23880"] = would; res["fixed_23881"] = fixd; res["errors_23883"] = err;
            return res;
        }

        // ---- fairypartymood
        static FairyHouse sFyHouse;
        static bool sFyHouseMade;
        static Sim sFyGuest;
        static int[] sFyPBase;
        static readonly FieldInfo sFyMoodField = typeof(FairyHouse).GetField("mSimsMood", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static Dictionary<ulong, int> FyMood()
        {
            if (sFyMoodField == null) throw new McpException("fairypartymood_force: FairyHouse.mSimsMood not found");
            Dictionary<ulong, int> m = sFyMoodField.GetValue(sFyHouse) as Dictionary<ulong, int>;
            if (m == null) throw new McpException("fairypartymood_force: the house has no mood table");
            return m;
        }

        static void FyPartyUndo()
        {
            try { if (sFyHouse != null && sFyGuest != null && sFyGuest.SimDescription != null && !sFyHouse.IsFairyAtParty(sFyGuest)) FyMood().Remove(sFyGuest.SimDescription.SimDescriptionId); }
            catch (McpException) { }
            if (sFyHouseMade && sFyHouse != null && !sFyHouse.HasBeenDestroyed) try { sFyHouse.Destroy(); } catch (Exception) { }
            sFyHouse = null; sFyHouseMade = false; sFyGuest = null;
        }

        static object ForceFairyParty(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sFyHouse != null; FyPartyUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                FyPartyUndo();
                foreach (FairyHouse h in Sims3.Gameplay.Queries.GetObjects<FairyHouse>()) if (h != null && !h.HasBeenDestroyed) { sFyHouse = h; break; }
                if (sFyHouse == null)
                    foreach (BuildBuyProduct p in Catalog())
                    {
                        if ((p.CatalogName ?? "").ToLowerInvariant().IndexOf("fairy") < 0) continue;
                        object o = null;
                        try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey); } catch (Exception) { }
                        FairyHouse fh = o as FairyHouse;
                        if (fh != null) { sFyHouse = fh; sFyHouseMade = true; break; }
                        Sims3.Gameplay.Abstracts.GameObject g = o as Sims3.Gameplay.Abstracts.GameObject;
                        if (g != null) try { g.Destroy(); } catch (Exception) { }
                    }
                if (sFyHouse == null) throw new McpException("fairypartymood_force: no FairyHouse in the world or the catalogue (Supernatural not installed?)");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (FyNpc(s) && s.BuffManager != null && s.MoodManager != null && !sFyHouse.IsFairyAtParty(s)) { sFyGuest = s; break; }
                if (sFyGuest == null) { FyPartyUndo(); throw new McpException("fairypartymood_force: no NPC Sim outside the party"); }
                FyMood().Remove(sFyGuest.SimDescription.SimDescriptionId);
                sFyPBase = (int[])FyCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["house"] = sFyHouseMade ? "made out of the world" : "in the world"; r["sim"] = sFyGuest.FullName; r["entries"] = FyMood().Count;
                return r;
            }
            if (sFyPBase == null || sFyHouse == null || sFyGuest == null) throw new McpException("fairypartymood_force: run op setup first");
            if (op == "trigger")
            {
                sFyHouse.LeaveParty(sFyGuest);
                Dictionary<string, object> t = Util.Obj();
                t["entries"] = FyMood().Count;
                return t;
            }
            if (op != "read") throw new McpException("fairypartymood_force: op setup|trigger|read|undo");
            int[] c = FyCounters();
            int would = c[23884] - sFyPBase[23884], undone = c[23886] - sFyPBase[23886], err = c[23887] - sFyPBase[23887];
            bool entry = FyMood().ContainsKey(sFyGuest.SimDescription.SimDescriptionId);
            bool? on = ModOn("fairypartymood");
            string verdict = err > 0 ? "NOBUG" : entry && would > 0 && undone == 0 ? "BROKEN" : !entry && undone > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "fairypartymood force (switch " + (on == true ? "on" : "off") + "): " + sFyGuest.FullName + " (no guest) left the fairy house party ("
                + (sFyHouseMade ? "house made out of the world" : "house in the world") + "); mood entry after " + (entry ? "yes" : "no")
                + "; EA stored a non-guest " + would + ", undone " + undone + ", errors " + err + "; verdict: " + verdict;
            res["would_23884"] = would; res["fixed_undone_23886"] = undone; res["errors_23887"] = err;
            return res;
        }
    }
}
