using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Six fixes for becoming and being a PlantSim (docs/7102), each behind its own switch, all ON by default. No tuning value changes,
    // no player order is touched, every Sim (docs/1024). [verified, decompiled and shipped tuning] each.
    //
    // plantwoohoonull (kPlantWooHooNull): with a PlantSim, Pregnancy.Start gives a forbidden fruit and returns true although no Pregnancy
    //   exists. Six places then use SimDescription.Pregnancy (shower, all-in-one bathroom, hot tub, leaf pile, tree house, sauna) and throw
    //   in the middle of the WooHoo. Fix in the one method they share: the fruit is given, the answer is "no pregnancy". [60040] would,
    //   [60041] fixed, [60042] errors.
    // poisonkissturn (kPoisonKissTurn): the end of the Poisoned moodlet plays the change into a PlantSim after a test of IsPlantSim only, so
    //   Sims that cannot turn play it for nothing and a pregnant Sim turns. Fix: the tests of the sibling moodlet (Botinitus) and EA's own
    //   CanAdd first, else EA's nausea branch. [60043] would, [60044] fixed, [60045] errors.
    // occultcanbecome (kOccultCanBecome): CanBecomeWerewolf / Witch / Fairy / Vampire leave out PlantSims, mermaids and more, so a story
    //   action or a social picks a Sim that AddOccultType then refuses. Fix: also no for a Sim that EA's CanAdd refuses for its occult or
    //   alien blood. [60046] would, [60047] fixed, [60048] errors.
    // planthaircolor (kPlantHairColor): OccultPlantSim.OnAddition rolls a new green for the Sim's hair colour on every restore too (each
    //   trip). Fix: the colour stays. [60049] would, [60050] fixed, [60051] errors.
    // plantoutfitwait (kPlantOutfitWait): turning and the cure wait up to 50,000 sleeps for a callback that CASUtils never registers while
    //   another outfit change of the Sim is still open. Fix: a check each sim-minute drops the open change and ends the wait then.
    //   [60052] would, [60053] fixed, [60054] errors.
    // plantsprinkler (kPlantSprinkler, improvement): playing in the sprinkler waters a mermaid (120 an hour in EA's data) and not a
    //   PlantSim. Fix: the PlantSim gets the mermaid's rate. [60055] would, [60056] fixed, [60057] errors. 60058-60059 spare.
    public static partial class Fixes
    {
        const int kPwnWould = 60040, kPwnErrors = 60042;
        const int kPktWould = 60043, kPktErrors = 60045;
        const int kOcbWould = 60046, kOcbErrors = 60048;
        const int kPhcWould = 60049, kPhcErrors = 60051;
        const int kPowWould = 60052, kPowErrors = 60054;
        const int kPspWould = 60055, kPspErrors = 60057;
        static readonly FieldInfo sPowReady = typeof(OccultPlantSim).GetField("mOutfitIsReady", kInstAll);
        static readonly FieldInfo sPowWaiting = typeof(CASUtils).GetField("sClothingSwapDelegates", kStaticAll);

        static void ApplyPlantSimTurn()
        {
            if (ShortcutOn("plantwoohoonull")) Patch(typeof(Pregnancy), "Start", new Type[] { typeof(Sim), typeof(Sim) }, typeof(PwnHook), "StartHook", "StartOrig");
            if (ShortcutOn("poisonkissturn")) Patch(typeof(BuffPoisoned), "OnTimeout", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(Buff.OnTimeoutReasons) }, typeof(PktHook), "EndHook", "EndOrig");
            if (ShortcutOn("occultcanbecome"))
            {
                Type[] a = new Type[] { typeof(SimDescription), typeof(bool), typeof(bool) };
                Patch(typeof(OccultWerewolf), "CanBecomeWerewolf", a, typeof(OcbHook), "WolfHook", "WolfOrig");
                Patch(typeof(OccultWitch), "CanBecomeWitch", a, typeof(OcbWitchHook), "WitchHook", "WitchOrig");
                Patch(typeof(OccultFairy), "CanBecomeFairy", a, typeof(OcbFairyHook), "FairyHook", "FairyOrig");
                Patch(typeof(OccultVampire), "CanBecomeVampire", a, typeof(OcbVampHook), "VampHook", "VampOrig");
            }
            bool wait = ShortcutOn("plantoutfitwait");
            if (wait && (sPowReady == null || sPowWaiting == null)) { AppliedLog().Add("plantoutfitwait: not found: OccultPlantSim.mOutfitIsReady / CASUtils.sClothingSwapDelegates"); wait = false; }
            Type[] add = new Type[] { typeof(SimDescription), typeof(bool), typeof(bool), typeof(bool) };
            if (ShortcutOn("planthaircolor")) Patch(typeof(OccultPlantSim), "OnAddition", add, typeof(PhcHook), "AddHook", "AddOrig");
            if (wait)
            {
                Patch(typeof(OccultPlantSim), "OnAddition", add, typeof(PowAddHook), "AddHook", "AddOrig");
                Patch(typeof(OccultPlantSim), "OnRemoval", new Type[] { typeof(SimDescription) }, typeof(PowRemHook), "RemHook", "RemOrig");
            }
            if (ShortcutOn("plantsprinkler"))
            {
                Type play = typeof(Sims3.Gameplay.Objects.Environment.Sprinkler).GetNestedType("PlayWithSprinkler", BindingFlags.Public | BindingFlags.NonPublic);
                if (play == null) AppliedLog().Add("plantsprinkler: not found: Sprinkler+PlayWithSprinkler");
                else Patch(play, "StartPlaying", Type.EmptyTypes, typeof(PspHook), "PlayHook", "PlayOrig");
            }
        }

        // Counts one case; true = the switch is on and the caller acts.
        static bool PtAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // As PtAct, for a change that can fail: counts only "would". PtDone counts fixed, or errors when the changed state read back is not there.
        static bool PtTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PtDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        // Pure (also used by the check): EA's CanAdd refuses this Sim for good: it has an occult already or is an alien. A restore
        // (ignoreCheck) and EA's own no stay as they are.
        internal static bool OcbRefused(bool ea, bool ignoreCheck, bool anyOccult, bool alien) { return ea && !ignoreCheck && (anyOccult || alien); }

        // Pure (also used by the check): the wait can never end by itself: not ready, and the engine will not call back this waiter although
        // it was asked for an outfit (pending), or an hour has passed without that.
        internal static bool PowStuck(bool ready, bool registered, bool pending, int minutes) { return !ready && !registered && (pending || minutes >= 60); }

        // ---- plantwoohoonull --------------------------------------------------------------------------------------
        public class PwnHook
        {
            public static bool StartHook(Sim s1, Sim s2)
            {
                bool r = StartOrig(s1, s2);
                try
                {
                    if (r && (s1.SimDescription.IsPlantSim || s2.SimDescription.IsPlantSim) && PtAct("plantwoohoonull", kPwnWould)) return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPwnErrors]++; }
                return r;
            }
            public static bool StartOrig(Sim s1, Sim s2) { return false; }
        }

        // ---- poisonkissturn ---------------------------------------------------------------------------------------
        static bool PktCanTurn(Sim a)
        {
            SimDescription d = a.SimDescription;
            return !(a.Service is GrimReaper) && !d.OccultManager.HasAnyOccultType() && !d.IsPregnant && !a.BuffManager.HasElement(BuffNames.MalePregnancy)
                && new OccultPlantSim().CanAdd(d, false);
        }

        public class PktHook
        {
            public void EndHook(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                try
                {
                    Sim a = bm.Actor;
                    if (a.RabbitHoleCurrent == null && (a.Occupation == null || !a.Occupation.IsAtWork) && !a.SimDescription.IsPlantSim && !PktCanTurn(a) && PtTry("poisonkissturn", kPktWould))
                    {
                        // EA's branch for a poisoned Sim that does not turn
                        InteractionInstance i = a.Autonomy.FindBestActionForCommodityOnLot(CommodityKind.RelieveNausea, a.LotCurrent, AutonomySearchType.BuffAutoSolve);
                        if (i != null)
                        {
                            i.CancellableByPlayer = false;
                            i.SetPriority(InteractionPriorityLevel.High);
                        }
                        else i = BuffNauseous.ThrowUpOutside.Singleton.CreateInstance(a, a, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                        PtDone(a.InteractionQueue.AddNext(i), kPktWould);  // false: the action's own test refused it, as it can for EA
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPktErrors]++; }
                EndOrig(bm, bi, reason);
            }
            public void EndOrig(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason) { }
        }

        // ---- occultcanbecome --------------------------------------------------------------------------------------
        static bool OcbTest(bool ea, SimDescription d, bool ignore)
        {
            try
            {
                if (ea && !ignore && OcbRefused(true, false, d.OccultManager != null && d.OccultManager.HasAnyOccultType(), d.IsAlien) && PtAct("occultcanbecome", kOcbWould)) return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOcbErrors]++; }
            return ea;
        }

        public class OcbHook
        {
            public static bool WolfHook(SimDescription simDes, bool forImmediateChange, bool ignoreWerewolfCheck) { return OcbTest(WolfOrig(simDes, forImmediateChange, ignoreWerewolfCheck), simDes, ignoreWerewolfCheck); }
            public static bool WolfOrig(SimDescription simDes, bool forImmediateChange, bool ignoreWerewolfCheck) { return false; }
        }

        public class OcbWitchHook
        {
            public static bool WitchHook(SimDescription simDes, bool forImmediateChange, bool ignoreWitchCheck) { return OcbTest(WitchOrig(simDes, forImmediateChange, ignoreWitchCheck), simDes, ignoreWitchCheck); }
            public static bool WitchOrig(SimDescription simDes, bool forImmediateChange, bool ignoreWitchCheck) { return false; }
        }

        public class OcbFairyHook
        {
            public static bool FairyHook(SimDescription simDes, bool forImmediateChange, bool ignoreFairyCheck) { return OcbTest(FairyOrig(simDes, forImmediateChange, ignoreFairyCheck), simDes, ignoreFairyCheck); }
            public static bool FairyOrig(SimDescription simDes, bool forImmediateChange, bool ignoreFairyCheck) { return false; }
        }

        public class OcbVampHook
        {
            public static bool VampHook(SimDescription simDes, bool forImmediateChange, bool ignoreVampireCheck) { return OcbTest(VampOrig(simDes, forImmediateChange, ignoreVampireCheck), simDes, ignoreVampireCheck); }
            public static bool VampOrig(SimDescription simDes, bool forImmediateChange, bool ignoreVampireCheck) { return false; }
        }

        // ---- planthaircolor ---------------------------------------------------------------------------------------
        public class PhcHook
        {
            public void AddHook(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore)
            {
                GeneticColor[] hair = null, beard = null;
                GeneticColor body = null, brow = null;
                if (fromRestore && simDes != null)
                    try { hair = simDes.HairColors; beard = simDes.FacialHairColors; body = simDes.BodyHairColor; brow = simDes.EyebrowColor; }  // EA's getters copy
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPhcErrors]++; hair = null; }
                AddOrig(simDes, addOutfit, isReward, fromRestore);
                if (hair == null || hair[0].ActiveColor.ARGB == 0u) return;  // never set: EA's roll stays
                try
                {
                    if (simDes.HairColors[0].ActiveColor.ARGB == hair[0].ActiveColor.ARGB || !PtTry("planthaircolor", kPhcWould)) return;
                    simDes.HairColors = hair; simDes.FacialHairColors = beard; simDes.BodyHairColor = body; simDes.EyebrowColor = brow;
                    PtDone(simDes.HairColors[0].ActiveColor.ARGB == hair[0].ActiveColor.ARGB, kPhcWould);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPhcErrors]++; }
            }
            public void AddOrig(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore) { }
        }

        // ---- plantoutfitwait --------------------------------------------------------------------------------------
        // Watches one turn or cure. EA clears the ready flag right before it asks for the outfit, so an early mark does no harm.
        sealed class PowWatch
        {
            readonly OccultPlantSim mOccult;
            readonly Sim mSim;
            bool mSeen, mCounted;
            int mMinutes;
            AlarmHandle mAlarm = AlarmHandle.kInvalidHandle;

            public static PowWatch Start(OccultPlantSim o, Sim s)
            {
                try
                {
                    if (s == null || AlarmManager.Global == null) return null;
                    PowWatch w = new PowWatch(o, s);
                    w.mAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, w.Tick, 1f, TimeUnit.Minutes, "Ts3Fixes.PlantOutfitWait", AlarmType.NeverPersisted, null);
                    return w;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPowErrors]++; return null; }
            }

            PowWatch(OccultPlantSim o, Sim s) { mOccult = o; mSim = s; }

            void Tick()
            {
                try
                {
                    Dictionary<ulong, CASUtils.SwapReadyCallback> d = (Dictionary<ulong, CASUtils.SwapReadyCallback>)sPowWaiting.GetValue(null);
                    CASUtils.SwapReadyCallback cb;
                    bool ours = d.TryGetValue(mSim.ObjectId.Value, out cb) && cb != null && ReferenceEquals(cb.Target, mOccult);
                    bool stuck = PowStuck((bool)sPowReady.GetValue(mOccult), ours, mSim.IsOutfitPending(), ++mMinutes);
                    if (!stuck || !mSeen) { mSeen = stuck; return; }  // stuck in two checks in a row
                    bool first = !mCounted;  // one count a wait
                    mCounted = true;
                    if (first ? !PtTry("plantoutfitwait", kPowWould) : !ShortcutOn("plantoutfitwait")) return;
                    mSim.AbortOutfitDelayedSwap();  // drops the open change, as EA's SwitchOutfitHelper.Start does; else EA's next step waits on it too
                    sPowReady.SetValue(mOccult, true);
                    if (first) PtDone((bool)sPowReady.GetValue(mOccult) && !mSim.IsOutfitPending(), kPowWould);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPowErrors]++; }
            }

            public void Stop()
            {
                try { AlarmManager.Global.RemoveAlarm(mAlarm); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPowErrors]++; }
            }
        }

        public class PowAddHook
        {
            public void AddHook(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore)
            {
                PowWatch w = addOutfit && simDes != null && simDes.ToddlerOrAbove ? PowWatch.Start((OccultPlantSim)(object)this, simDes.CreatedSim) : null;
                try { AddOrig(simDes, addOutfit, isReward, fromRestore); }
                finally { if (w != null) w.Stop(); }
            }
            public void AddOrig(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore) { }
        }

        public class PowRemHook
        {
            public void RemHook(SimDescription simDes)
            {
                PowWatch w = PowWatch.Start((OccultPlantSim)(object)this, simDes.CreatedSim);
                try { RemOrig(simDes); }
                finally { if (w != null) w.Stop(); }
            }
            public void RemOrig(SimDescription simDes) { }
        }

        // ---- plantsprinkler ---------------------------------------------------------------------------------------
        public class PspHook
        {
            public void PlayHook()
            {
                PlayOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim a = i.InstanceActor;
                    InteractionTuning t = i.InteractionObjectPair.Tuning;
                    if (!a.SimDescription.IsPlantSim || t == null || t.mTradeoff == null) return;
                    foreach (CommodityChange c in t.mTradeoff.mOutputs)
                        if (c.Commodity == CommodityKind.MermaidDermalHydration)
                        {
                            if (c.mActualValue > 0f && PtTry("plantsprinkler", kPspWould)) PtDone(i.AddMotiveDelta(CommodityKind.Hygiene, c.mActualValue) != null, kPspWould);  // ends with the interaction
                            break;
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPspErrors]++; }
            }
            public void PlayOrig() { }
        }
    }
}
