using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2070: gemcutgatherer (+ gemcutgathererhh), default on (EA bug: household Sims too). Rules in GemFix1215Core.cs.
    //  Gem.CutGem(CutData, Sim) adds TraitTuning.GathererTraitGemCutQualityModifier to the cut's multiplier only when the actor has the
    //  Gatherer trait, but both normal cut paths pass null: CutWithMachine's UpdateGemsGeoState handler (runs inside the machine's
    //  AnimateSim) and GetCut.MailedSuccesfully (the mail cut). The sibling CutGemWithRandomCut passes the actor.
    //  Both callers run CutGem with no yield in between, so a pre-hook on each registers the cutting Sim in one static slot (released
    //  in a finally), and a hook on CutGem(CutData, Sim) with actor == null and a registered Gatherer sets the stored cost as EA's actor
    //  branch would, from the cost read BEFORE the cut (Cost reads the stored cost). The UpdateGemRecords journal value is untouched.
    public static partial class Fixes
    {
        static Sim sGm15Who;
        static MethodInfo sGm15Cut;
        static int sGm15LogFrom = -1, sGm15LogTo = -1;
        static int sGm15Claimed, sGm15Set, sGm15Errors;
        static int sGm15LastBefore = -1, sGm15LastAfter = -1;

        static bool Gm15On(Sim a)
        {
            if (!ShortcutOn("gemcutgatherer")) return false;
            return ShortcutOn("gemcutgathererhh") || a == null || !IsPlayerDesc(a.SimDescription);
        }

        static void ApplyGemFix1215()
        {
            sGm15LogFrom = AppliedLog().Count;
            sGm15Who = null;
            Type machine = typeof(Gem).GetNestedType("CutWithMachine", BindingFlags.NonPublic | BindingFlags.Public);
            Type mail = typeof(Gem).GetNestedType("GetCut", BindingFlags.NonPublic | BindingFlags.Public);
            if (machine == null || mail == null) { AppliedLog().Add("gemcutgatherer: Gem.CutWithMachine / GetCut not found, not patched"); sGm15LogTo = AppliedLog().Count; return; }
            sGm15Cut = typeof(Gem).GetMethod("CutGem", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new Type[] { typeof(RockGemMetalBase.CutData), typeof(Sim) }, null);
            Patch(machine, "UpdateGemsGeoState", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(Gm15MachineHook), "GeoHook", "GeoOrig");
            Patch(mail, "MailedSuccesfully", new Type[] { typeof(Mailbox), typeof(IGameObject) }, typeof(Gm15MailHook), "MailHook", "MailOrig");
            Patch(typeof(Gem), "CutGem", new Type[] { typeof(RockGemMetalBase.CutData), typeof(Sim) }, typeof(Gm15CutHook), "CutHook", "CutOrig");
            sGm15LogTo = AppliedLog().Count;
        }

        // a cut path starts for this Sim: register it (true) when the fix is on for it; Gm15Release ends it
        static bool Gm15Claim(Sim who)
        {
            if (who == null || !Gm15On(who)) return false;
            sGm15Who = who;
            sGm15Claimed++;
            return true;
        }

        static void Gm15Release() { sGm15Who = null; }

        // CutGem(data, actor) pre-step: the cost before the cut when this call needs the correction (else -1)
        static int Gm15Before(Gem gem, Sim actor)
        {
            Sim who = sGm15Who;
            if (who == null || actor != null) return -1;
            try
            {
                if (!who.TraitManager.HasElement(TraitNames.GathererTrait)) return -1;
                return gem.Cost;
            }
            catch (Exception) { sGm15Errors++; return -1; }
        }

        // post-step: EA ran with a null actor; store the cost EA's actor branch would have
        static void Gm15After(Gem gem, RockGemMetalBase.CutData data, int before)
        {
            if (before < 0) return;
            try
            {
                float mod = TraitTuning.GathererTraitGemCutQualityModifier;
                if (!GemFix1215Core.Corrects(false, true, mod)) return;
                gem.StoredCost = GemFix1215Core.CutCost(before, data.Multiplier, mod);
                sGm15LastBefore = before;
                sGm15LastAfter = gem.Cost;
                sGm15Set++;
            }
            catch (Exception) { sGm15Errors++; }
        }

        public class Gm15MachineHook
        {
            public void GeoHook(StateMachineClient smc, IEvent evt)
            {
                bool claimed = false;
                try { claimed = Gm15Claim(((InteractionInstance)(object)this).InstanceActor as Sim); }
                catch (Exception) { sGm15Errors++; }
                try { GeoOrig(smc, evt); }
                finally { if (claimed) Gm15Release(); }
            }
            public void GeoOrig(StateMachineClient smc, IEvent evt) { } // receives Gem.CutWithMachine.UpdateGemsGeoState's original body
        }

        public class Gm15MailHook
        {
            public void MailHook(Mailbox box, IGameObject obj)
            {
                bool claimed = false;
                try { claimed = Gm15Claim(((InteractionInstance)(object)this).InstanceActor as Sim); }
                catch (Exception) { sGm15Errors++; }
                try { MailOrig(box, obj); }
                finally { if (claimed) Gm15Release(); }
            }
            public void MailOrig(Mailbox box, IGameObject obj) { } // receives Gem.GetCut.MailedSuccesfully's original body
        }

        public class Gm15CutHook
        {
            public void CutHook(RockGemMetalBase.CutData data, Sim actor)
            {
                int before = -1;
                if (sGm15Who != null) before = Gm15Before((Gem)(object)this, actor);
                CutOrig(data, actor);
                if (before >= 0) Gm15After((Gem)(object)this, data, before);
            }
            public void CutOrig(RockGemMetalBase.CutData data, Sim actor) { } // receives Gem.CutGem(CutData, Sim)'s original body
        }

        static string Gm15Missed()
        {
            if (sGm15LogFrom < 0 || sGm15LogTo < sGm15LogFrom) return "not-applied";
            System.Collections.Generic.List<object> log = AppliedLog();
            System.Collections.Generic.List<string> m = new System.Collections.Generic.List<string>();
            for (int i = sGm15LogFrom; i < sGm15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (3 on a full install), refused ones, how often the fix changed EA's result this session
        public static string GemFix1215Check(string op)
        {
            if (op != "status") return "gemfix1215 <status>";
            return "gemfix1215: status hooks=" + (EpSwapCount(typeof(Gm15MachineHook)) + EpSwapCount(typeof(Gm15MailHook)) + EpSwapCount(typeof(Gm15CutHook))) + "/3 missed=" + Gm15Missed()
                + " claimed=" + sGm15Claimed + " costset=" + sGm15Set + " last=" + sGm15LastBefore + "->" + sGm15LastAfter + " who-open=" + (sGm15Who != null ? 1 : 0) + " errors=" + sGm15Errors
                + " modifier=" + TraitTuning.GathererTraitGemCutQualityModifier + " switches=" + (ShortcutOn("gemcutgatherer") ? "1" : "0") + (ShortcutOn("gemcutgathererhh") ? "1" : "0");
        }
    }
}
