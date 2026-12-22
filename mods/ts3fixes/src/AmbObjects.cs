using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Objects and skills around the Ambitions careers (docs/8802). Seven switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   junkempty         [75060-75062] a junk pile two Sims dig in runs empty
    //   junkmessage       [75063-75065] the message after digging counts all the scrap, also with the challenge done
    //   clotheshome       [75066-75068] laundry from a clothesline on a community lot freshens the home of the Sim who hung it up
    //   tattoopay         [75069-75071] a tattoo that cannot be chosen costs nothing
    //   housecallload     [75072-75074] the follow-up exam of a house call is there again after a load
    //   consignlist       [75075-75077] consignment shops forget items that count as fresh again
    //   stylistweights    [75078-75080] makeovers no longer change EA's tuned odds of the reactions for everybody after them
    public static partial class Fixes
    {
        const int kAobEmpty = 75060, kAobText = 75063, kAobHome = 75066, kAobTattoo = 75069, kAobCall = 75072, kAobConsign = 75075, kAobStyle = 75078;
        const BindingFlags kAobAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). AobDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool AobTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void AobDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool AobHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sAobDig = typeof(JunkPile).GetNestedType("DigThrough", BindingFlags.Public | BindingFlags.NonPublic), sAobTake = typeof(Clothesline).GetNestedType("GetCleanLaundry", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sAobScrap = typeof(JunkPile).GetField("mScrapAmount", kAobAll), sAobDug = sAobDig == null ? null : sAobDig.GetField("mScrapCollected", kAobAll);
        static readonly FieldInfo sAobFresh = typeof(Clothesline).GetField("kFreshClothingBuffTimeInHrs", kAobAll);
        static readonly FieldInfo sAobPatient = typeof(MedicalJob).GetField("mHouseCallSim", kAobAll);
        static readonly FieldInfo sAobTries = typeof(ConsignmentRegister).GetField("sConsignAttempts", kAobAll), sAobPotionTries = typeof(PotionShopConsignmentRegister).GetField("sConsignAttempts", kAobAll), sAobBotTries = typeof(BotShopRegister).GetField("sConsignAttempts", kAobAll);
        static readonly string[] kAobWeights = { "kCustomerReactionWeightsGoodMakeover", "kCustomerReactionWeightsNormalFailureMakeover", "kCustomerReactionWeightsEpicFailureMakeover",
            "kCustomerReactionWeightsGoodMakeoverNPC", "kCustomerReactionWeightsNormalFailureMakeoverNPC", "kCustomerReactionWeightsEpicFailureMakeoverNPC" };

        static void ApplyAmbObjects()
        {
            // one method for two switches; each reads its own switch
            if ((ShortcutOn("junkempty") || ShortcutOn("junkmessage")) && AobHave("junkempty", sAobDig, "JunkPile+DigThrough") && AobHave("junkempty", sAobScrap, "JunkPile.mScrapAmount") && AobHave("junkempty", sAobDug, "DigThrough.mScrapCollected"))
                Patch(typeof(JunkPile).GetNestedType("DigThrough", kAobAll), "DigThroughLoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(AobDigHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("clotheshome") && AobHave("clotheshome", sAobTake, "Clothesline+GetCleanLaundry") && AobHave("clotheshome", sAobFresh, "Clothesline.kFreshClothingBuffTimeInHrs"))
            {
                Patch(typeof(Clothesline.DryClothing), "OnAnimationEvent", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(AobHangHook), "HangHook", "HangOrig");
                Patch(typeof(Clothesline).GetNestedType("GetCleanLaundry", kAobAll), "OnAnimationEvent", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(AobTakeHook), "TakeHook", "TakeOrig");
                Patch(typeof(Clothesline), "ClothesTaken", Type.EmptyTypes, typeof(AobLineHook), "TakenHook", "TakenOrig");
                World.OnWorldQuitEventHandler += delegate { sAobHung.Clear(); };
            }
            if (ShortcutOn("tattoopay"))
            {
                Patch(typeof(TattooChair), "TryDeductFunds", new Type[] { typeof(Sim), typeof(Sim) }, typeof(AobPayHook), "PayHook", "PayOrig");
                Patch(typeof(TattooChair), "DisplayCAS", new Type[] { typeof(Sim), typeof(bool).MakeByRefType() }, typeof(AobScreenHook), "ScreenHook", "ScreenOrig");
            }
            if (ShortcutOn("consignlist") && AobHave("consignlist", sAobTries, "ConsignmentRegister.sConsignAttempts") && AobHave("consignlist", sAobPotionTries, "PotionShopConsignmentRegister.sConsignAttempts") && AobHave("consignlist", sAobBotTries, "BotShopRegister.sConsignAttempts"))
            {
                Patch(typeof(ConsignmentRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(AobShopHook), "DayHook", "DayOrig");
                Patch(typeof(PotionShopConsignmentRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(AobPotionHook), "DayHook", "DayOrig");
                Patch(typeof(BotShopRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(AobBotHook), "DayHook", "DayOrig");
            }
            if (ShortcutOn("stylistweights"))
                Patch(typeof(Styling), "GetCustomerReactionType", new Type[] { typeof(Sim), typeof(Sim), typeof(Styling.MakeoverOutcome), typeof(bool), typeof(float[]) }, typeof(AobStyleHook), "ReactHook", "ReactOrig");
            if (ShortcutOn("junkempty") && sAobScrap != null || ShortcutOn("housecallload") && AobHave("housecallload", sAobPatient, "MedicalJob.mHouseCallSim"))
                World.OnWorldLoadFinishedEventHandler += delegate
                {
                    try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, AobLoadPass, "Ts3Fixes.ambobjects", AlarmType.NeverPersisted, null); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kAobEmpty + 2]++; }
                };
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The scrap of one dig: one piece, more once the challenge is done (EA's formula).
        internal static int AobDigScrap(bool challenge, float more) { return challenge ? 1 + (int)Math.Ceiling(more) : 1; }

        // Entries that count the same as no entry.
        internal static bool AobForget(float tries) { return tries <= 0f; }

        public static void AobLoadPass()
        {
            try
            {
                foreach (JunkPile p in Sims3.Gameplay.Queries.GetObjects<JunkPile>())
                    if ((int)sAobScrap.GetValue(p) < 0 && AobTry("junkempty", kAobEmpty)) { AobEmpty(p); AobDone(p.IsEmpty, kAobEmpty); }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAobEmpty + 2]++; }
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    Medical m = s.Occupation as Medical;
                    if (m == null || m.Jobs == null) continue;
                    foreach (Job j in m.Jobs)
                    {
                        MedicalJob job = j as MedicalJob;
                        if (job == null || !job.HasBeenSetup || job.PendingTasks == null || !job.PendingTasks.Contains(TaskId.HouseCall)) continue;
                        Sim patient = (Sim)sAobPatient.GetValue(job);
                        if (patient == null || patient.HasBeenDestroyed || AobHasExam(patient) && AobHasExam(s) || !AobTry("housecallload", kAobCall)) continue;
                        // as EA's SetupTask
                        if (!AobHasExam(patient)) patient.AddInteraction(Medical.GiveFollowUpExamInteraction.Singleton);
                        if (!AobHasExam(s)) s.AddInteraction(Medical.GiveFollowUpExamInteraction.Singleton);
                        AobDone(AobHasExam(patient), kAobCall);
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAobCall + 2]++; }
        }

        static bool AobHasExam(Sim s)
        {
            foreach (Sims3.Gameplay.Autonomy.InteractionObjectPair p in s.Interactions) if (p.InteractionDefinition is Medical.GiveFollowUpExamInteraction.Definition) return true;
            return false;
        }

        // ---- junkempty, junkmessage ------------------------------------------------------------------------------------------

        static void AobEmpty(JunkPile p) { sAobScrap.SetValue(p, 0); p.UpdateVisualState(); }

        public class AobDigHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                int dug = 0;
                try
                {
                    JunkPile p = i.Target as JunkPile;
                    if (p != null && (int)sAobScrap.GetValue(p) <= 0 && AobTry("junkempty", kAobEmpty))
                    {
                        // somebody else took the last piece: this Sim is done, too
                        AobEmpty(p);
                        i.InstanceActor.AddExitReason(ExitReason.Finished);
                        AobDone(p.IsEmpty, kAobEmpty);
                        return;
                    }
                    dug = (int)sAobDug.GetValue(this);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAobEmpty + 2]++; }
                LoopOrig(smc, ld);
                try
                {
                    if ((int)sAobDug.GetValue(this) != dug + 1) return;
                    InventingSkill k = i.InstanceActor.SkillManager.GetSkill<InventingSkill>(SkillNames.Inventing);
                    int n = AobDigScrap(k != null && k.OppTheScrapperCompleted, InventingSkill.kTheScraperScrapMultiplier);
                    if (n == 1 || !AobTry("junkmessage", kAobText)) return;
                    sAobDug.SetValue(this, dug + n);
                    AobDone((int)sAobDug.GetValue(this) == dug + n, kAobText);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAobText + 2]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // ---- clotheshome ---------------------------------------------------------------------------------------------------

        static readonly Dictionary<Clothesline, ulong> sAobHung = new Dictionary<Clothesline, ulong>();  // who hung the laundry up; for this session only
        static Sim sAobTaker;

        public class AobHangHook
        {
            public void HangHook(StateMachineClient smc, IEvent evt)
            {
                HangOrig(smc, evt);
                try { InteractionInstance i = (InteractionInstance)(object)this; if (evt.EventId == 102u) sAobHung[(Clothesline)i.Target] = i.InstanceActor.SimDescription.SimDescriptionId; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAobHome + 2]++; }
            }
            public void HangOrig(StateMachineClient smc, IEvent evt) { }
        }

        public class AobTakeHook
        {
            public void TakeHook(StateMachineClient smc, IEvent evt)
            {
                sAobTaker = ((InteractionInstance)(object)this).InstanceActor;
                try { TakeOrig(smc, evt); }
                finally { sAobTaker = null; }
            }
            public void TakeOrig(StateMachineClient smc, IEvent evt) { }
        }

        public class AobLineHook
        {
            public void TakenHook()
            {
                Clothesline c = (Clothesline)(object)this;
                TakenOrig();
                try
                {
                    ulong id;
                    SimDescription who = sAobHung.TryGetValue(c, out id) ? SimDescription.Find(id) : null;
                    sAobHung.Remove(c);
                    if (!c.LotCurrent.IsCommunityLot) return;
                    if (who == null && sAobTaker != null) who = sAobTaker.SimDescription;  // after a load: the Sim who takes it
                    Lot home = who == null ? null : who.LotHome;
                    if (home == null || home.LaundryManager == null || !AobTry("clotheshome", kAobHome)) return;
                    home.LaundryManager.AddCleanSheetsBuff(Clothesline.kCleanSheetsBuffTimeInHrs);
                    home.LaundryManager.OnDryerCycleFinished((int)sAobFresh.GetValue(null), false);
                    AobDone(true, kAobHome);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAobHome + 2]++; }
            }
            public void TakenOrig() { }
        }

        // ---- tattoopay -----------------------------------------------------------------------------------------------------

        static readonly Dictionary<Sim, int> sAobPaid = new Dictionary<Sim, int>();

        public class AobPayHook
        {
            public bool PayHook(Sim giver, Sim receiver)
            {
                int had = receiver == null ? 0 : receiver.FamilyFunds;
                bool r = PayOrig(giver, receiver);
                try { if (r && receiver != null && had > receiver.FamilyFunds) sAobPaid[receiver] = had - receiver.FamilyFunds; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAobTattoo + 2]++; }
                return r;
            }
            public bool PayOrig(Sim giver, Sim receiver) { return false; }
        }

        public class AobScreenHook
        {
            public static void ScreenHook(Sim simInCAS, ref bool tookSemaphore)
            {
                int paid = 0;
                if (simInCAS != null && sAobPaid.TryGetValue(simInCAS, out paid)) sAobPaid.Remove(simInCAS);
                ScreenOrig(simInCAS, ref tookSemaphore);
                try
                {
                    // the game is being saved, or another Sim holds the screen: EA leaves without a word
                    if (tookSemaphore || paid <= 0 || !AobTry("tattoopay", kAobTattoo)) return;
                    int had = simInCAS.FamilyFunds;
                    simInCAS.ModifyFunds(paid);
                    AobDone(simInCAS.FamilyFunds == had + paid, kAobTattoo);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAobTattoo + 2]++; }
            }
            public static void ScreenOrig(Sim simInCAS, ref bool tookSemaphore) { }
        }

        // ---- consignlist ---------------------------------------------------------------------------------------------------

        static void AobPrune(FieldInfo f)
        {
            try
            {
                Dictionary<ObjectGuid, float> d = (Dictionary<ObjectGuid, float>)f.GetValue(null);
                if (d == null) return;
                List<ObjectGuid> old = new List<ObjectGuid>();
                foreach (KeyValuePair<ObjectGuid, float> k in d) if (AobForget(k.Value)) old.Add(k.Key);
                if (old.Count == 0 || !AobTry("consignlist", kAobConsign)) return;
                foreach (ObjectGuid g in old) d.Remove(g);
                AobDone(!d.ContainsKey(old[0]), kAobConsign);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAobConsign + 2]++; }
        }

        public class AobShopHook
        {
            public static void DayHook() { DayOrig(); AobPrune(sAobTries); }
            public static void DayOrig() { }
        }

        public class AobPotionHook
        {
            public static void DayHook() { DayOrig(); AobPrune(sAobPotionTries); }
            public static void DayOrig() { }
        }

        public class AobBotHook
        {
            public static void DayHook() { DayOrig(); AobPrune(sAobBotTries); }
            public static void DayOrig() { }
        }

        // ---- stylistweights ------------------------------------------------------------------------------------------------

        public class AobStyleHook
        {
            public static Sims3.SimIFace.Enums.SkillLevel ReactHook(Sim stylee, Sim styler, Styling.MakeoverOutcome makeoverOutcome, bool forceNonNegativeReaction, float[] reactionWeightsBonus)
            {
                float[][] live = new float[kAobWeights.Length][], kept = new float[kAobWeights.Length][];
                try
                {
                    for (int n = 0; n < live.Length; n++)
                    {
                        FieldInfo f = typeof(Styling).GetField(kAobWeights[n], kAobAll);
                        live[n] = f == null ? null : (float[])f.GetValue(null);
                        kept[n] = live[n] == null ? null : (float[])live[n].Clone();
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAobStyle + 2]++; }
                // EA adds the traits of this customer to the tuned odds themselves
                try { return ReactOrig(stylee, styler, makeoverOutcome, forceNonNegativeReaction, reactionWeightsBonus); }
                finally
                {
                    for (int n = 0; n < live.Length; n++)
                    {
                        if (live[n] == null || kept[n] == null) continue;
                        bool same = true;
                        for (int k = 0; k < live[n].Length; k++) same &= live[n][k] == kept[n][k];
                        if (same || !AobTry("stylistweights", kAobStyle)) continue;
                        Array.Copy(kept[n], live[n], kept[n].Length);
                        AobDone(live[n][0] == kept[n][0], kAobStyle);
                    }
                }
            }
            public static Sims3.SimIFace.Enums.SkillLevel ReactOrig(Sim stylee, Sim styler, Styling.MakeoverOutcome makeoverOutcome, bool forceNonNegativeReaction, float[] reactionWeightsBonus) { return Sims3.SimIFace.Enums.SkillLevel.poor; }
        }
    }
}
