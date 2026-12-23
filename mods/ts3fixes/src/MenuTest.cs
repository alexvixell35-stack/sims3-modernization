using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Menu tests that change what they test, or ask about the wrong Sim (docs/12225). Two switches, both ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   menutestends    [114250-114252] the menu of the store's grill, oven, lemonade stand, produce stand and register no longer ends what
    //                   a tired or full-bladder Sim is doing, and the grey reason names the need, not a bad mood
    //   holodiscuser    [114253-114255] a Holo Disc that lies in the world asks the Sim who uses it for the unlocked forms, not the last user
    public static partial class Fixes
    {
        const int kMnuEnds = 114250, kMnuDisc = 114253;
        const BindingFlags kMnuAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). MnuDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool MnuTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void MnuDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool MnuHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static bool sMnuTest;            // one of the hooked tests is running (a test never waits, so no other task sees this)
        static readonly FieldInfo sMnuLast = typeof(HoloDisc).GetField("mLastUsed", kMnuAll);
        static BuffInstance sMnuCause;   // the moodlet for which the motive check of that test said no

        static void ApplyMenuTest()
        {
            if (ShortcutOn("menutestends"))
            {
                Type[] one = { typeof(Sim) };
                Type grill = B13StoreType("Sims3.Store.Objects.TeppanyakiGrill");
                if (grill != null) Patch(grill, "CheckForMotiveFailure", one, typeof(MnuGrillCheckHook), "CheckHook", "CheckOrig");
                Type oven = B13StoreType("Sims3.Store.Objects.WoodFireOven");
                if (oven != null) Patch(oven, "CheckForMotiveFailure", one, typeof(MnuOvenCheckHook), "CheckHook", "CheckOrig");
                Type lemon = B13StoreType("Sims3.Store.Objects.LemonadeStand");
                if (lemon != null) Patch(lemon, "CheckForMotiveFailure", one, typeof(MnuLemonCheckHook), "CheckHook", "CheckOrig");
                Type reg = B13StoreType("Sims3.Store.Objects.FVShoppingRegister");
                if (reg != null) Patch(reg, "CheckForMotiveFailure", one, typeof(MnuRegCheckHook), "CheckHook", "CheckOrig");
                Type grillCook = MnuDef("TeppanyakiGrill", "TGCook");
                if (grillCook != null) Patch(grillCook, "SpecificTest", MnuArgs("TeppanyakiGrill"), typeof(MnuGrillCookHook), "TestHook", "TestOrig");
                Type grillEgg = MnuDef("TeppanyakiGrill", "JuggleEggTrick");
                if (grillEgg != null) Patch(grillEgg, "Test", MnuArgs("TeppanyakiGrill"), typeof(MnuGrillEggHook), "TestHook", "TestOrig");
                Type grillOnion = MnuDef("TeppanyakiGrill", "OnionVolcano");
                if (grillOnion != null) Patch(grillOnion, "Test", MnuArgs("TeppanyakiGrill"), typeof(MnuGrillOnionHook), "TestHook", "TestOrig");
                Type ovenBake = MnuDef("WoodFireOven", "WOBake");
                if (ovenBake != null) Patch(ovenBake, "SpecificTest", MnuArgs("WoodFireOven"), typeof(MnuOvenBakeHook), "TestHook", "TestOrig");
                Type lemonAdvice = MnuDef("LemonadeStand", "GetPsychiatricHelp");
                if (lemonAdvice != null) Patch(lemonAdvice, "Test", MnuArgs("LemonadeStand"), typeof(MnuLemonAdviceHook), "TestHook", "TestOrig");
                Type lemonBuy = MnuDef("LemonadeStand", "Purchase");
                if (lemonBuy != null) Patch(lemonBuy, "Test", MnuArgs("LemonadeStand"), typeof(MnuLemonBuyHook), "TestHook", "TestOrig");
                Type regBrowse = MnuDef("FVShoppingRegister", "Browse");
                if (regBrowse != null) Patch(regBrowse, "Test", MnuArgs("FVShoppingRegister"), typeof(MnuRegBrowseHook), "TestHook", "TestOrig");
                Type regBuy = MnuDef("FVShoppingRegister", "Buy");
                if (regBuy != null) Patch(regBuy, "Test", MnuArgs("FVShoppingRegister"), typeof(MnuRegBuyHook), "TestHook", "TestOrig");
                Type regTend = MnuDef("FVShoppingRegister", "TendRegister");
                if (regTend != null) Patch(regTend, "Test", MnuArgs("FVShoppingRegister"), typeof(MnuRegTendHook), "TestHook", "TestOrig");
                Type regShoo = MnuDef("FVShoppingRegister", "ShooTender");
                if (regShoo != null) Patch(regShoo, "Test", MnuArgs("FVShoppingRegister"), typeof(MnuRegShooHook), "TestHook", "TestOrig");
                Type standCancel = MnuDef("FruitVeggieStand", "Cancel");
                if (standCancel != null) Patch(standCancel, "Test", MnuArgs("FruitVeggieStand"), typeof(MnuStandCancelHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("holodiscuser") && MnuHave("holodiscuser", sMnuLast, "HoloDisc.mLastUsed"))
            {
                Patch(typeof(HoloDisc.ChangeForm.Definition), "Test", new Type[] { typeof(Sim), typeof(HoloDisc), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(MnuFormHook), "FormHook", "FormOrig");
                Patch(typeof(HoloDisc), "InitializeWithSim", new Type[] { typeof(Sim) }, typeof(MnuInitHook), "InitHook", "InitOrig");
            }
        }

        // Store classes by name: an install without them has nothing to patch.
        static Type MnuDef(string owner, string interaction)
        {
            Type o = B13StoreType("Sims3.Store.Objects." + owner);
            if (o == null) return null;
            Type i = o.GetNestedType(interaction, kMnuAll), d = i == null ? null : i.GetNestedType("Definition", kMnuAll);
            return MnuHave("menutestends", d, owner + "." + interaction + ".Definition") ? d : null;
        }

        static Type[] MnuArgs(string target) { return new Type[] { typeof(Sim), B13StoreType("Sims3.Store.Objects." + target), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }; }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's text for a need; null: the need has no such text, its moodlet's name is shown.
        internal static string MnuText(CommodityKind need, bool cold)
        {
            switch (need)
            {
                case CommodityKind.Bladder: return "BladderFailureTooltip";
                case CommodityKind.Energy: return "EnergyFailureTooltip";
                case CommodityKind.Hunger: return "HungerFailureTooltip";
                case CommodityKind.Fun: return "FunFailureTooltip";
                case CommodityKind.Social: return "SocialFailureTooltip";
                case CommodityKind.HorseThirst: return "HorseThirstFailureTooltip";
                case CommodityKind.AlienBrainPower: return "AlienBrainPowerFailureTooltip";
                case CommodityKind.Temperature: return cold ? "SimTooColdFailureTooltip" : "SimTooHotFailureTooltip";
            }
            return null;
        }

        // Does this moodlet of distress stop the interaction? EA lets a lonely, stressed or starving Sim go on.
        internal static bool MnuStops(BuffNames distress) { return distress != BuffNames.Desolate && distress != BuffNames.Stressed && distress != BuffNames.Starving; }

        // ---- menutestends ------------------------------------------------------------------------------------------------

        // EA's motive check without the exit reason: the moodlet that says no, or null. The oven (distressOnly) looks at the bladder and
        // tiredness moodlets only for a Sim without any moodlet of distress.
        static BuffInstance MnuCause(Sim s, bool distressOnly)
        {
            BuffInstance b = s.Motives.MotiveInDistress;
            if (b != null && MnuStops(b.Guid)) return b;
            if (b != null && distressOnly) return null;
            foreach (BuffInstance i in s.BuffManager.Buffs)
                if (i.mBuff.PermaMoodlet && (i.mBuff is BuffHasToPee || i.mBuff is BuffSleepy || i.mBuff is BuffTired)) return i;
            return null;
        }

        // From the hooked motive check: true = answered here, the answer is in "stops". Outside a test EA's own check runs.
        static bool MnuAnswer(Sim s, bool distressOnly, out bool stops)
        {
            stops = false;
            if (!sMnuTest) return false;
            try
            {
                BuffInstance b = MnuCause(s, distressOnly);
                if (b != null)
                {
                    if (!MnuTry("menutestends", kMnuEnds)) return false;
                    sMnuCause = b;
                    stops = true;
                    MnuDone(true, kMnuEnds);
                }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMnuEnds + 2]++; }
            return false;
        }

        static bool MnuBegin()
        {
            bool was = sMnuTest;
            sMnuTest = true;
            sMnuCause = null;
            return was;
        }

        // After the test: when the motive check said no, the grey text names the need.
        static void MnuEnd(Sim s, bool passed, ref GreyedOutTooltipCallback cb)
        {
            BuffInstance b = sMnuCause;
            sMnuCause = null;
            if (b == null || passed) return;
            try
            {
                string key = MnuText(b.mBuff.SolveCommodity, s.Motives.GetValue(CommodityKind.Temperature) < 0f), text = key == null
                    ? Sims3.Gameplay.Utilities.Localization.LocalizeString(b.BuffName) : Sims3.Gameplay.Utilities.Localization.LocalizeString(s.IsFemale, "Gameplay/Actors/Sim:" + key);
                cb = InteractionInstance.CreateTooltipCallback(text);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMnuEnds + 2]++; }
        }

        public class MnuGrillCheckHook
        {
            public bool CheckHook(Sim actor)
            {
                bool stops;
                return MnuAnswer(actor, false, out stops) ? stops : CheckOrig(actor);
            }
            public bool CheckOrig(Sim actor) { return false; }
        }

        public class MnuOvenCheckHook
        {
            public bool CheckHook(Sim actor)
            {
                bool stops;
                return MnuAnswer(actor, true, out stops) ? stops : CheckOrig(actor);
            }
            public bool CheckOrig(Sim actor) { return false; }
        }

        public class MnuLemonCheckHook
        {
            public bool CheckHook(Sim actor)
            {
                bool stops;
                return MnuAnswer(actor, false, out stops) ? stops : CheckOrig(actor);
            }
            public bool CheckOrig(Sim actor) { return false; }
        }

        public class MnuRegCheckHook
        {
            public bool CheckHook(Sim actor)
            {
                bool stops;
                return MnuAnswer(actor, false, out stops) ? stops : CheckOrig(actor);
            }
            public bool CheckOrig(Sim actor) { return false; }
        }

        public class MnuGrillCookHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuGrillEggHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuGrillOnionHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuOvenBakeHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.WoodFireOven target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.WoodFireOven target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuLemonAdviceHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.LemonadeStand target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.LemonadeStand target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuLemonBuyHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.LemonadeStand target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.LemonadeStand target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuRegBrowseHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.FVShoppingRegister target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.FVShoppingRegister target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuRegBuyHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.FVShoppingRegister target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.FVShoppingRegister target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuRegTendHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.FVShoppingRegister target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.FVShoppingRegister target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuRegShooHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.FVShoppingRegister target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.FVShoppingRegister target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MnuStandCancelHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.FruitVeggieStand target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                bool was = MnuBegin(), ok = false;
                try { ok = TestOrig(a, target, isAutonomous, ref cb); }
                finally { sMnuTest = was; }
                MnuEnd(a, ok, ref cb);
                return ok;
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.FruitVeggieStand target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        // ---- holodiscuser ------------------------------------------------------------------------------------------------

        // A disc in a pocket asks its owner. One that lies in the world asks its last user: for the time of the call that is the Sim who
        // is meant. A Sim without the skill has unlocked nothing; EA would add the skill to him to find that out, so "nobody" is asked.
        static bool MnuAsk(HoloDisc d, Sim s, bool addSkill, out ObjectGuid was)
        {
            was = (ObjectGuid)sMnuLast.GetValue(d);
            if (s == null || was == s.ObjectId || d.ItemComp != null && d.ItemComp.InventoryParent != null) return false;
            if (!MnuTry("holodiscuser", kMnuDisc)) return false;
            sMnuLast.SetValue(d, addSkill || s.SkillManager.GetElement(SkillNames.Future) != null ? s.ObjectId : ObjectGuid.InvalidObjectGuid);
            return true;
        }

        public class MnuFormHook
        {
            public bool FormHook(Sim actor, HoloDisc disc, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                ObjectGuid was = ObjectGuid.InvalidObjectGuid;
                bool ours = false;
                try { ours = MnuAsk(disc, actor, false, out was); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMnuDisc + 2]++; }
                if (!ours) return FormOrig(actor, disc, isAutonomous, ref cb);
                try { return FormOrig(actor, disc, isAutonomous, ref cb); }
                finally { sMnuLast.SetValue(disc, was); MnuDone(true, kMnuDisc); }
            }
            public bool FormOrig(Sim actor, HoloDisc disc, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        // Turning the disc on: a form this Sim has not unlocked goes back to the disc's own form.
        public class MnuInitHook
        {
            public void InitHook(Sim sim)
            {
                HoloDisc disc = (HoloDisc)(object)this;
                ObjectGuid was = ObjectGuid.InvalidObjectGuid;
                bool ours = false;
                try { ours = MnuAsk(disc, sim, true, out was); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMnuDisc + 2]++; }
                if (!ours) { InitOrig(sim); return; }
                try { InitOrig(sim); }
                finally { sMnuLast.SetValue(disc, was); MnuDone(true, kMnuDisc); }
            }
            public void InitOrig(Sim sim) { }
        }
    }
}
