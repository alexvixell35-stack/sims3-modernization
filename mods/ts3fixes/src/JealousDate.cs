using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // Date calls, jealousy and a break-up by text (docs/12475). Each has its own switch, all ON. No tuning changed.
    //
    //   datecallatwork    [120191-120193] An admirer does not phone for a date while at work, on service duty or in a role, as with every other neighbour's call.
    //   accusetraitswap   [120194-120196] The accusation when a couple meets: No Jealousy is asked of the cheater and Stone Hearted of the partner, not the other way round.
    //   pdaaccuse         [120197-120199] The second look at a kiss spares a Sim with No Jealousy and one who refused, as the first look does.
    //   textbreakforeign  [120200-120202] Breaking up by text with a partner in another world: both stop being listed as each other's partner.
    // Counters each: found while off / done / errors.
    // The last three stand down when the method is not EA's own (docs/11900): the gameplay core mod brings its own versions.
    public static partial class Fixes
    {
        const int kJldCall = 120191, kJldSwap = 120194, kJldPda = 120197, kJldText = 120200;
        // Hashes of EA's bodies: node tools/autshadow-il-hashes.ts --names (docs/11900).
        const ulong kJldEaRegister = 0x67616eaaadf50006UL, kJldEaChance = 0x0f87e159e30da74eUL, kJldEaPda = 0xfdd8c3e0ac4482b4UL, kJldEaAccuse = 0xd5bc1f238fb8159aUL, kJldEaText = 0x38633dc035524c46UL;

        static readonly FieldInfo sJldRel = typeof(AttractionNPCBehaviorController).GetField("mParentRelationship", kInstAll);
        static readonly FieldInfo sJldChance = typeof(AttractionNPCBehaviorController).GetField("kAttractionPhoneCallChance", kStaticAll);
        static readonly MethodInfo sJldCareer = typeof(Phone.Call).GetMethod("CheckCareer", kStaticAll);
        static readonly FieldInfo sJldAtoB = typeof(RomanceVisibilityState).GetField("mSimAToSimB", kInstAll);
        static readonly FieldInfo sJldBtoA = typeof(RomanceVisibilityState).GetField("mSimBToSimA", kInstAll);
        static readonly FieldInfo sJldParent = typeof(RomanceVisibilityState).GetField("mParent", kInstAll);

        delegate Phone.Call.SimAvailability JldCareerFn(Sim sim, Occupation career, out int hoursTilFree);

        // Its hook on the date call goes around attractioncallgate's (DatingFix.cs): either can say no, neither undoes the other.
        static void ApplyJealousDate()
        {
            if (sJldRel == null || sJldChance == null || sJldCareer == null) AppliedLog().Add("datecallatwork: a member was not found, not patched");
            else Patch(typeof(AttractionNPCBehaviorController), "AttractionDateAlarm", Type.EmptyTypes, typeof(JldCallHook), "AlarmHook", "AlarmOrig");

            Type[] two = { typeof(SimDescription), typeof(SimDescription) };
            if (sJldAtoB == null || sJldBtoA == null || sJldParent == null) AppliedLog().Add("accusetraitswap: a member was not found, not patched");
            else if (JldIsEa("accusetraitswap", typeof(RomanceVisibilityState), "RegisterToAccuseCheatingSim", Type.EmptyTypes, kJldEaRegister)
                && JldIsEa("accusetraitswap", typeof(RomanceVisibilityState), "GetChanceOfAccusing", two, kJldEaChance))
            {
                Patch(typeof(RomanceVisibilityState), "RegisterToAccuseCheatingSim", Type.EmptyTypes, typeof(JldRegisterHook), "RegisterHook", "RegisterOrig");
                Patch(typeof(RomanceVisibilityState), "GetChanceOfAccusing", two, typeof(JldChanceHook), "ChanceHook", "ChanceOrig");
            }

            Type[] pda = { typeof(Sim), typeof(SimDescription), typeof(bool), typeof(SimDescription), typeof(bool) };
            if (JldIsEa("pdaaccuse", typeof(Relationship), "UpdateRomanceVisibilityForPdaIfNecessary", new Type[] { typeof(Sim), typeof(Sim), typeof(JealousyLevel) }, kJldEaPda)
                && JldIsEa("pdaaccuse", typeof(RomanceVisibilityState), "AccuseSimForPda", pda, kJldEaAccuse))
                Patch(typeof(RomanceVisibilityState), "AccuseSimForPda", pda, typeof(JldPdaHook), "AccuseHook", "AccuseOrig");

            if (JldIsEa("textbreakforeign", typeof(Phone.SendBreakUpText), "OnCallFinished", Type.EmptyTypes, kJldEaText))
                Patch(typeof(Phone.SendBreakUpText), "OnCallFinished", Type.EmptyTypes, typeof(JldTextHook), "FinishedHook", "FinishedOrig");
        }

        static bool JldIsEa(string name, Type t, string method, Type[] args, ulong ea)
        {
            string why = "not found";
            try
            {
                MethodInfo m = t.GetMethod(method, kInstAll | kStaticAll, null, args, null);
                if (m != null)
                {
                    ulong h = BodyHash(m);
                    if (h == ea) return true;
                    why = "not EA's own body (hash " + h.ToString("x16") + ")";
                }
            }
            catch (Exception e) { why = "not read: " + e.GetType().Name; }
            AppliedLog().Add(name + ": " + method + " " + why + ", stands down");
            return false;
        }

        static void JldError(int slot, string name, Exception e) { if (PatchCounters()[slot + 2]++ < 3) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message); }

        static bool JldHas(SimDescription d, TraitNames t) { return d != null && d.TraitManager != null && d.TraitManager.HasElement(t); }

        // ---- datecallatwork ------------------------------------------------------------------------------------------
        // The admirer is at work or about to go, at school, on service duty or in a role: EA's own question for every other call. EA (and
        // datecallhours) chose the hour of this one, so "too early" and "too late" do not count; EA asks nothing more after those two.
        static bool JldBusy(AttractionNPCBehaviorController c)
        {
            Relationship r = sJldRel.GetValue(c) as Relationship;
            Sim played = r == null ? null : r.GetASelectableSimIfAny();
            SimDescription caller = played == null ? null : r.GetOtherSimDescription(played.SimDescription);
            if (caller == null) return false;  // EA's own validity check ends the controller
            Sim s = caller.CreatedSim;
            if (s != null && s.LotCurrent == played.LotCurrent) return false;  // EA does not call then
            int hours; float hit;
            Phone.Call.SimAvailability a = Phone.Call.IsSimAvailableForCall(caller, out hours, out hit);
            if (a == Phone.Call.SimAvailability.Available) return false;
            if (a != Phone.Call.SimAvailability.TooEarly && a != Phone.Call.SimAvailability.TooLate) return true;
            if (caller.HasActiveRole && caller.AssignedRole.RoleGivingObject != null) return true;
            if (s == null) return false;
            if (caller.Service != null) return true;
            if (s.CareerManager == null) return false;
            JldCareerFn career = (JldCareerFn)Bind(typeof(JldCareerFn), null, sJldCareer);
            return career(s, s.CareerManager.Occupation, out hours) != Phone.Call.SimAvailability.Available
                || career(s, s.CareerManager.School, out hours) != Phone.Call.SimAvailability.Available;
        }

        public class JldCallHook
        {
            public void AlarmHook()
            {
                bool busy = false;
                try
                {
                    busy = JldBusy((AttractionNPCBehaviorController)(object)this);
                    if (busy && !ShortcutOn("datecallatwork")) { PatchCounters()[kJldCall]++; busy = false; }
                }
                catch (Exception e) { busy = false; JldError(kJldCall, "datecallatwork", e); }
                if (!busy) { AlarmOrig(); return; }
                // EA's way without a call (validity check, tomorrow's alarm): a chance of 0 for this one alarm, as attractioncallgate does it.
                object chance = sJldChance.GetValue(null);
                sJldChance.SetValue(null, 0f);
                try { AlarmOrig(); }
                finally { sJldChance.SetValue(null, chance); }
                PatchCounters()[kJldCall + 1]++;
            }
            public void AlarmOrig() { }
        }

        // ---- accusetraitswap -----------------------------------------------------------------------------------------
        static bool JldSpared(SimDescription cheater, SimDescription partner) { return JldHas(cheater, TraitNames.NoJealousy) || JldHas(partner, TraitNames.StoneHearted); }

        // One of the two cheats and EA's answer for the pair is wrong: EA asks as if the other one had cheated.
        static bool JldSwapped(object state)
        {
            bool a = (RomanceVisibilityStateType)sJldAtoB.GetValue(state) == RomanceVisibilityStateType.Cheating, b = (RomanceVisibilityStateType)sJldBtoA.GetValue(state) == RomanceVisibilityStateType.Cheating;
            if (a == b) return false;  // both cheat: EA's test is the same either way round
            Relationship r = sJldParent.GetValue(state) as Relationship;
            return r != null && JldSpared(r.SimDescriptionA, r.SimDescriptionB) != JldSpared(r.SimDescriptionB, r.SimDescriptionA);
        }

        public class JldRegisterHook
        {
            public void RegisterHook()
            {
                bool swap = false;
                try
                {
                    swap = JldSwapped(this);
                    if (swap && !ShortcutOn("accusetraitswap")) { PatchCounters()[kJldSwap]++; swap = false; }
                }
                catch (Exception e) { swap = false; JldError(kJldSwap, "accusetraitswap", e); }
                if (!swap) { RegisterOrig(); return; }
                // EA reads the two only to pick the traits it asks for. Exchanged for this call, it asks the right one of the couple.
                object ab = sJldAtoB.GetValue(this), ba = sJldBtoA.GetValue(this);
                sJldAtoB.SetValue(this, ba); sJldBtoA.SetValue(this, ab);
                try { RegisterOrig(); }
                finally { sJldAtoB.SetValue(this, ab); sJldBtoA.SetValue(this, ba); }
                PatchCounters()[kJldSwap + 1]++;
            }
            public void RegisterOrig() { }
        }

        // Asked only when the couple meets: covers a trait that came after the listener, and a couple where both cheat and one is spared.
        public class JldChanceHook
        {
            public static float ChanceHook(SimDescription cheater, SimDescription partner)
            {
                try
                {
                    if (JldSpared(cheater, partner))
                    {
                        if (ShortcutOn("accusetraitswap")) { PatchCounters()[kJldSwap + 1]++; return 0f; }
                        PatchCounters()[kJldSwap]++;
                    }
                }
                catch (Exception e) { JldError(kJldSwap, "accusetraitswap", e); }
                return ChanceOrig(cheater, partner);
            }
            public static float ChanceOrig(SimDescription cheater, SimDescription partner) { return 0f; }
        }

        // ---- pdaaccuse -----------------------------------------------------------------------------------------------
        // The kiss is still the other one's running social here. EA's first look (SocialInteractionA.ReactToSocialCallback) asks the same.
        static bool JldRefused(SimDescription one, SimDescription other)
        {
            Sim who = one.CreatedSim, by = other.CreatedSim;
            SocialInteractionA social = by == null ? null : by.CurrentInteraction as SocialInteractionA;
            return social != null && who != null && social.Target == who && social.TargetEffect != null && social.TargetEffect.LHS != null && !social.TargetEffect.LHS.IsSocialAccepted();
        }

        static bool JldInnocent(SimDescription one, SimDescription other) { return JldHas(one, TraitNames.NoJealousy) || JldRefused(one, other); }

        public class JldPdaHook
        {
            public void AccuseHook(Sim audience, SimDescription a, bool withA, SimDescription b, bool withB)
            {
                try
                {
                    bool freeA = withA && JldInnocent(a, b), freeB = withB && JldInnocent(b, a);
                    if (freeA || freeB)
                    {
                        bool on = ShortcutOn("pdaaccuse");
                        PatchCounters()[on ? kJldPda + 1 : kJldPda]++;
                        if (on) { withA &= !freeA; withB &= !freeB; }
                    }
                }
                catch (Exception e) { JldError(kJldPda, "pdaaccuse", e); }
                AccuseOrig(audience, a, withA, b, withB);
            }
            public void AccuseOrig(Sim audience, SimDescription a, bool withA, SimDescription b, bool withB) { }
        }

        // ---- textbreakforeign ----------------------------------------------------------------------------------------
        // The two lines EA's break-up on a request has after the same two calls (SocialCallback.BreakUpRequestSucceded).
        static void JldPart(Phone.SendBreakUpText text)
        {
            MiniSimDescription other = text.IsForeignText ? text.mOtherSimDesc as MiniSimDescription : null;
            MiniSimDescription own = other == null || text.Actor == null ? null : MiniSimDescription.Find(text.Actor.SimDescription.SimDescriptionId);
            if (own == null) return;
            bool a = own.PartnerSimDescriptionId == other.SimDescriptionId, b = other.PartnerSimDescriptionId == own.SimDescriptionId;
            if (!a && !b) return;
            if (!ShortcutOn("textbreakforeign")) { PatchCounters()[kJldText]++; return; }
            if (a) own.PartnerSimDescriptionId = 0;
            if (b) other.PartnerSimDescriptionId = 0;
            PatchCounters()[kJldText + 1]++;
        }

        public class JldTextHook
        {
            public void FinishedHook()
            {
                FinishedOrig();
                try { JldPart((Phone.SendBreakUpText)(object)this); } catch (Exception e) { JldError(kJldText, "textbreakforeign", e); }
            }
            public void FinishedOrig() { }
        }
    }
}
