using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12338: moodlets and frozen needs that never end. Read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   hungerstrikeleft [117541-117543] ON: who leaves a hunger strike before its end loses its moodlet; who arrives after its end gets none;
    //                              saved leftovers go once after a load
    //   protestfrozen    [117544-117546] ON: a townie who dropped out of a protest but stayed gets his frozen needs back when it ends
    //   cleansheetsstay  [117547-117549] ON: "Clean Sheets" ends with the sleep outside a normal bed too; saved leftovers go once after a load
    //   doingmoodlets    [117550-117552] ON: a reset in the middle ends the moodlets that only belong to doing the thing
    //   fireenginewish   [117553-117555] ON: a finished fire engine improvement counts for the wish also when the stage clock ended the order
    public static partial class Fixes
    {
        const int kNvreStrike = 117541, kNvreFrozen = 117544, kNvreSheets = 117547, kNvreDoing = 117550, kNvreEngine = 117553;
        const BindingFlags kNvreAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sNvreResetInfo = typeof(GameObject).GetNestedType("ResetInformation", kNvreAll);
        static readonly Type sNvreEngineOrder = typeof(FireEngine).GetNestedType("ImproveHoresPower", kNvreAll);
        static readonly Type sNvrePodNap = typeof(SleepPodFuture).GetNestedType("SuperNapTM", kNvreAll);
        static readonly FieldInfo sNvreActorFun = typeof(SocialInteractionA).GetField("mActorHadFunDecay", kNvreAll);
        static readonly FieldInfo sNvreTargetFun = typeof(SocialInteractionA).GetField("mTargetHadFunDecay", kNvreAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool NvreCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void NvreError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyNeverEnds()
        {
            Type protest = typeof(ImprovedProtestSituation.BaseProtest);
            Patch(protest, "OnSimLotChanged", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot) }, typeof(NvreLeaveHook), "Hook", "Orig");
            Patch(protest, "OnFailedProtestInteraction", new Type[] { typeof(Sim), typeof(float) }, typeof(NvreDropHook), "Hook", "Orig");
            Patch(protest, "CleanUp", Type.EmptyTypes, typeof(NvreEndHook), "Hook", "Orig");
            Patch(typeof(Sim), "SetIsSleeping", new Type[] { typeof(bool), typeof(bool) }, typeof(NvreWakeHook), "Hook", "Orig");
            if (sNvrePodNap == null) AppliedLog().Add("cleansheetsstay: SleepPodFuture.SuperNapTM not found, not patched");
            else Patch(sNvrePodNap, "Cleanup", Type.EmptyTypes, typeof(NvrePodNapHook), "Hook", "Orig");
            if (sNvreResetInfo == null) AppliedLog().Add("doingmoodlets: GameObject.ResetInformation not found, Sim.DoReset not patched");
            else Patch(typeof(Sim), "DoReset", new Type[] { sNvreResetInfo }, typeof(NvreResetHook), "Hook", "Orig");
            if (sNvreEngineOrder == null) AppliedLog().Add("fireenginewish: FireEngine.ImproveHoresPower not found, not patched");
            else Patch(sNvreEngineOrder, "Run", Type.EmptyTypes, typeof(NvreEngineHook), "Hook", "Orig");
            World.OnWorldLoadFinishedEventHandler += delegate
            {
                try { NvreHeal(); }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("hungerstrikeleft", kNvreStrike, e); }
            };
        }

        static bool NvreHas(Sim s, BuffNames b) { return s != null && !s.HasBeenDestroyed && s.BuffManager != null && s.BuffManager.HasElement(b); }

        // ---- hungerstrikeleft

        static void NvreEndStrike(Sim s)
        {
            if (NvreHas(s, BuffNames.HungerStrike) && !NvreStrikes(s) && NvreCase("hungerstrikeleft", kNvreStrike)) s.BuffManager.RemoveElement(BuffNames.HungerStrike);
        }

        // He belongs to another hunger strike: its organiser may walk over this lot and leaves it again.
        static bool NvreStrikes(Sim s)
        {
            foreach (Situation x in Situation.sAllSituations)
            {
                ImprovedProtestSituation p = x as ImprovedProtestSituation;
                if (p != null && !p.SituationExited && p.Child is ImprovedProtestSituation.HungerStrike && NvreListed(p, s)) return true;
            }
            return false;
        }

        // EA's own test for leaving: the organiser stays part of the strike wherever he is.
        public class NvreLeaveHook  // `this` is the protest
        {
            private void Hook(Sim s, Lot oldLot, Lot newLot)
            {
                bool left = false;
                try
                {
                    ImprovedProtestSituation.HungerStrike h = (object)this as ImprovedProtestSituation.HungerStrike;
                    left = h != null && h.Parent != null && s != null && s.SimDescription != null && s.SimDescription.SimDescriptionId != h.Parent.ProtestOrganizer
                        && oldLot == h.Parent.Lot && newLot != h.Parent.Lot;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("hungerstrikeleft", kNvreStrike, e); }
                Orig(s, oldLot, newLot);
                if (!left) return;
                try { NvreEndStrike(s); }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("hungerstrikeleft", kNvreStrike, e); }
            }
            private void Orig(Sim s, Lot oldLot, Lot newLot) { }  // receives BaseProtest.OnSimLotChanged's original body
        }

        // A townie whose picketing is broken off is off the list from here on. If he joins again, EA gives him the moodlet again.
        public class NvreDropHook  // `this` is the protest
        {
            private void Hook(Sim actor, float x)
            {
                Orig(actor, x);
                try
                {
                    ImprovedProtestSituation.HungerStrike h = (object)this as ImprovedProtestSituation.HungerStrike;
                    if (h != null && h.Parent != null && actor != null && !actor.HasBeenDestroyed && !NvreListed(h.Parent, actor)) NvreEndStrike(actor);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("hungerstrikeleft", kNvreStrike, e); }
            }
            private void Orig(Sim actor, float x) { }  // receives BaseProtest.OnFailedProtestInteraction's original body
        }

        static bool NvreListed(ImprovedProtestSituation p, Sim s) { return p.ProtestOrganizer == s.SimDescription.SimDescriptionId || p.IsProtesting(s) || p.IsUserDirectedProtesting(s); }

        static readonly FieldInfo sNvreArrival = typeof(ImprovedProtestSituation).GetField("mChildOnArrivalCallback", kNvreAll);

        // The police break the strike up: the strike is over, but until the officer has shouted EA still runs its "somebody arrived" step, and
        // that Sim keeps the moodlet for good. EA drops the step at once for the other two outcomes. A protest that is ended as a whole is left alone.
        static void NvreCloseStrike(ImprovedProtestSituation.HungerStrike h)
        {
            ImprovedProtestSituation p = h == null ? null : h.Parent;
            if (p == null || p.SituationExited || sNvreArrival == null || sNvreArrival.GetValue(p) == null) return;
            if (NvreCase("hungerstrikeleft", kNvreStrike)) sNvreArrival.SetValue(p, null);
        }

        // ---- protestfrozen

        static readonly CommodityKind[] kNvreNeeds = { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Social };

        static bool NvreStill(Sim s, CommodityKind k)
        {
            Motive m = s.Motives.GetMotive(k);
            return m != null && !m.HasDecay;
        }

        // The protest froze him: it stops every need but its own motive. One basic need that still falls means another cause.
        static bool NvreProtestFroze(Sim s)
        {
            int still = 0;
            foreach (CommodityKind k in kNvreNeeds)
            {
                if (NvreStill(s, k)) still++;
                else if (s.Motives.GetMotive(k) != null) return false;
            }
            return still > 0;
        }

        // Somebody else stops all needs of this Sim: his job, a class, the mascot's costume, a statue moodlet, being caught in a rabbit hole. He is left alone.
        static bool NvreOtherFreeze(Sim s)
        {
            return s.BuffManager.HasAnyElement(BuffNames.HeartOfGold, BuffNames.FrozenSolid) || s.Motives.HasMotive(CommodityKind.BeUniversityMascot)
                || s.CurrentInteraction is RabbitHole.GetCaught || s.GetSituationOfType<ServiceSituation>() != null || s.GetSituationOfType<AcademicSituationBase>() != null;
        }

        // Single needs that something else holds, or may hold (the last two: EA stops them for its own reasons and nothing on the Sim says so).
        static List<CommodityKind> NvreHeld(Sim s)
        {
            BuffManager b = s.BuffManager;
            List<CommodityKind> held = new List<CommodityKind>();
            if (b.HasAnyElement(BuffNames.Stuffed, BuffNames.ShortOut)) held.Add(CommodityKind.Hunger);
            if (b.HasElement(BuffNames.ShortOut)) { held.Add(CommodityKind.Bladder); held.Add(CommodityKind.Energy); held.Add(CommodityKind.Social); held.Add(CommodityKind.Fun); }
            if (b.HasElement(BuffNames.PristineProtection)) held.Add(CommodityKind.Hygiene);
            if (b.HasElement(BuffNames.SanguineSnack)) held.Add(CommodityKind.VampireThirst);
            if (b.HasElement(BuffNames.FairyAuraFailure)) held.Add(CommodityKind.AuraPower);
            if (s.Posture is SwimmingInPool) held.Add(CommodityKind.Hygiene);
            // a role he took after he dropped out
            if (s.SimDescription.HasActiveRole)
            {
                held.AddRange(s.SimDescription.AssignedRole.Data.MotivesToFreeze);
                held.Add(CommodityKind.Social);  // the kissing booth and the pianist stop these two in their own code
                held.Add(CommodityKind.Fun);
            }
            // a place where EA stops needs of every townie until he leaves (Sim.FreezeVenueSpecificMotivesForNpcs)
            MetaAutonomyTuning place = s.LotCurrent == null ? null : MetaAutonomyManager.GetTuning(s.LotCurrent.GetMetaAutonomyVenueType());
            if (place != null && place.HasSpecialMotiveLockForNpcs) held.AddRange(MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives);
            held.Add(CommodityKind.AcademicPerformance);
            held.Add(CommodityKind.MermaidDermalHydration);
            return held;
        }

        // The chat the Sim is in, from either side.
        static SocialInteractionA NvreChat(Sim s)
        {
            InteractionInstance i = s.CurrentInteraction;
            return i as SocialInteractionA ?? (i == null ? null : i.LinkedInteractionInstance as SocialInteractionA);
        }

        static void NvreThaw(Sim s, CommodityKind protest)
        {
            List<CommodityKind> held = NvreHeld(s);
            SocialInteractionA chat = NvreChat(s);
            if (chat != null && sNvreActorFun != null && sNvreTargetFun != null && !held.Contains(CommodityKind.Fun))
            {
                // a chat stops Fun and puts back at its end what it noted at its start: the protest's stop. It gets the right note instead.
                (chat.Actor == s ? sNvreActorFun : sNvreTargetFun).SetValue(chat, true);
                held.Add(CommodityKind.Fun);
            }
            held.RemoveAll(delegate (CommodityKind k) { return !NvreStill(s, k); });
            s.Motives.RemoveMotive(protest);
            s.Motives.RestoreDecays();
            foreach (CommodityKind k in held) s.Motives.SetDecay(k, false);
        }

        // The end of the protest itself; EA looks after everybody on its list. The protest's motive on a Sim who is not on it is EA's own mark
        // of a townie who dropped out: EA takes it off everybody who leaves the lot. It is saved with him, so nothing has to be remembered.
        static void NvreThawDropped(ImprovedProtestSituation p, CommodityKind protest)
        {
            if (p == null || p.Lot == null) return;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try  // an error with one Sim does not end the look at the others
                {
                    if (s == null || s.HasBeenDestroyed || s.LotCurrent != p.Lot || s.Motives == null || s.BuffManager == null || !s.Motives.HasMotive(protest)) continue;
                    if (NvreListed(p, s) || !NvreProtestFroze(s) || NvreOtherFreeze(s)) continue;
                    if (NvreCase("protestfrozen", kNvreFrozen)) NvreThaw(s, protest);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("protestfrozen", kNvreFrozen, e); }
            }
        }

        public class NvreEndHook  // `this` is the protest
        {
            protected void Hook()
            {
                // before EA's body: that one cuts the link to the parent
                try
                {
                    ImprovedProtestSituation.BaseProtest b = (ImprovedProtestSituation.BaseProtest)(object)this;
                    NvreThawDropped(b.Parent, b.ProtestCommodity);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("protestfrozen", kNvreFrozen, e); }
                try { NvreCloseStrike((object)this as ImprovedProtestSituation.HungerStrike); }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("hungerstrikeleft", kNvreStrike, e); }
                Orig();
            }
            protected void Orig() { }  // receives BaseProtest.CleanUp's original body
        }

        // ---- cleansheetsstay

        // These orders take the moodlet off themselves, a moment after the Sim wakes up.
        static bool NvreBedOrder(InteractionInstance i) { return i is BedSleep || i is BedNap || i is BedDreamPod.DreamPodSleep || i is FairyHouse.Nap; }

        public class NvreWakeHook  // `this` is the Sim
        {
            public void Hook(bool value, bool autoGameSpeed)
            {
                bool wakes = false;
                try { wakes = !value && ((Sim)(object)this).IsSleeping; }
                catch (Exception e) { NvreError("cleansheetsstay", kNvreSheets, e); }
                Orig(value, autoGameSpeed);
                if (!wakes) return;
                try
                {
                    Sim s = (Sim)(object)this;
                    if (NvreHas(s, BuffNames.CleanSheets) && !NvreBedOrder(s.CurrentInteraction) && NvreCase("cleansheetsstay", kNvreSheets)) s.BuffManager.RemoveElement(BuffNames.CleanSheets);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("cleansheetsstay", kNvreSheets, e); }
            }
            public void Orig(bool value, bool autoGameSpeed) { }  // receives Sim.SetIsSleeping's original body
        }

        // The Store sleep pod's nap gives the moodlet, but never marks the Sim as asleep: nobody wakes up.
        public class NvrePodNapHook  // `this` is SleepPodFuture.SuperNapTM
        {
            public void Hook()
            {
                Orig();
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (NvreHas(s, BuffNames.CleanSheets) && !s.IsSleeping && NvreCase("cleansheetsstay", kNvreSheets)) s.BuffManager.RemoveElement(BuffNames.CleanSheets);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("cleansheetsstay", kNvreSheets, e); }
            }
            public void Orig() { }  // receives SleepPodFuture.SuperNapTM.Cleanup's original body
        }

        // Asleep, or in an order around a sleep. The sleep pod's nap carries no mark of a sleep, so its object counts.
        static bool NvreInBed(Sim s)
        {
            InteractionInstance i = s.CurrentInteraction;
            return s.IsSleeping || i is ISleeping || NvreBedOrder(i) || (i != null && i.Target is SleepPodFuture);
        }

        // ---- doingmoodlets

        // None of these has a time limit; EA adds them at the start of streaking, the bull ride and watching TV, and takes them off after it.
        static readonly BuffNames[] kNvreDoingBuffs = { BuffNames.Streaker, BuffNames.AttentionFrenzy, BuffNames.StaticSignal, BuffNames.PristinePicture, BuffNames.HighQualityVideo, BuffNames.PoorQualityVideo };

        public class NvreResetHook  // `this` is the Sim
        {
            protected void Hook(object resetInformation)
            {
                Orig(resetInformation);
                try
                {
                    Sim s = (Sim)(object)this;
                    if (s.HasBeenDestroyed || s.BuffManager == null || !s.BuffManager.HasAnyElement(kNvreDoingBuffs)) return;
                    if (GameStates.IsEarlyDepartureSim(s.SimDescription.SimDescriptionId)) return;  // EA's reset did nothing
                    if (!NvreCase("doingmoodlets", kNvreDoing)) return;
                    foreach (BuffNames b in kNvreDoingBuffs) s.BuffManager.RemoveElement(b);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("doingmoodlets", kNvreDoing, e); }
            }
            protected void Orig(object resetInformation) { }  // receives Sim.DoReset's original body
        }

        // ---- fireenginewish

        // The level is full and EA has raised it, but the stage clock was first: EA sends its event only for ExitReason.Finished.
        static bool NvreEngineCase(bool rose, bool stage, bool finished) { return rose && stage && !finished; }

        public class NvreEngineHook
        {
            protected bool Hook()
            {
                InteractionInstance<Sim, FireEngine> order = (InteractionInstance<Sim, FireEngine>)(object)this;
                int before = order.Target == null ? -1 : (int)order.Target.CurrentEngineLevel;
                bool ok = Orig();
                try
                {
                    Sim s = order.Actor;
                    if (before >= 0 && s != null && order.Target != null
                        && NvreEngineCase((int)order.Target.CurrentEngineLevel > before, s.HasExitReason(ExitReason.StageComplete), s.HasExitReason(ExitReason.Finished))
                        && NvreCase("fireenginewish", kNvreEngine)) EventTracker.SendEvent(EventTypeId.kFirefighterImproveFireEngine, s);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("fireenginewish", kNvreEngine, e); }
                return ok;
            }
            protected bool Orig() { return false; }  // receives FireEngine.ImproveHoresPower.Run's original body
        }

        // ---- old saves, once after a load

        // Is he part of a protest? Two proofs, the protests' own lists and the Sim's own situations; one is enough to leave him alone.
        static bool NvreInProtest(Sim s, List<ImprovedProtestSituation> running)
        {
            foreach (ImprovedProtestSituation p in running) if (NvreListed(p, s)) return true;
            return s.GetSituationOfType<ImprovedProtestSituation>() != null;
        }

        static string NvreHeal()
        {
            int strikes = 0, sheets = 0;
            List<ImprovedProtestSituation> running = new List<ImprovedProtestSituation>();
            bool known = true;  // every running protest is there with its lists; otherwise nobody loses the strike moodlet
            foreach (Situation x in new List<Situation>(Situation.sAllSituations))
            {
                ImprovedProtestSituation p = x as ImprovedProtestSituation;
                if (p == null || p.SituationExited) continue;
                if (p.Protesters == null) known = false;
                running.Add(p);
            }
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try
                {
                    if (known && NvreHas(s, BuffNames.HungerStrike) && !NvreInProtest(s, running) && NvreCase("hungerstrikeleft", kNvreStrike))
                    {
                        s.BuffManager.RemoveElement(BuffNames.HungerStrike);
                        strikes++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("hungerstrikeleft", kNvreStrike, e); }
                try
                {
                    if (NvreHas(s, BuffNames.CleanSheets) && !NvreInBed(s) && NvreCase("cleansheetsstay", kNvreSheets))
                    {
                        s.BuffManager.RemoveElement(BuffNames.CleanSheets);
                        sheets++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { NvreError("cleansheetsstay", kNvreSheets, e); }
            }
            string line = "neverends heal: " + running.Count + " protest(s) running; hunger strike moodlets removed " + strikes + ", clean sheets moodlets removed " + sheets;
            if (strikes + sheets > 0) DiagLine(line);
            return line;
        }
    }
}
