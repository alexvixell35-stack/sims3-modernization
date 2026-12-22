using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Small Seasons fixes (docs/8901). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   onlinedatekept  [76060-76062] accepted online dates and the chat at the first meeting survive a load
    //   snowtargetwait  [76063-76065] "target this player" with a Sim who has no place in the ring no longer stops the fight
    //   snowangelorder  [76066-76068] a cancelled "Destroy" order leaves the snow angel alone
    //   couplespinboth  [76069-76071] both Sims of a couple spin get skill, fun and social, not only the one who asked
    public static partial class Fixes
    {
        const int kWgmDate = 76060, kWgmTarget = 76063, kWgmAngel = 76066, kWgmSpin = 76069;
        const BindingFlags kWgmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WgmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WgmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WgmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WgmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void WgmVoidFn();
        static readonly Type sWgmRecord = typeof(OnlineDatingManager).GetNestedType("OnlineDatingRecord", kWgmAll), sWgmPlays = typeof(SnowWaterFight).GetNestedType("ISnowWaterFightInteraction", kWgmAll);
        static readonly FieldInfo sWgmDates = sWgmRecord == null ? null : sWgmRecord.GetField("mAcceptedDates", kWgmAll), sWgmHear = sWgmRecord == null ? null : sWgmRecord.GetField("mSimChangedLotEvent", kWgmAll),
            sWgmOwner = sWgmRecord == null ? null : sWgmRecord.GetField("mOwnerSimDescription", kWgmAll), sWgmSlots = typeof(SnowWaterFight).GetField("PlayerSlots", kWgmAll),
            sWgmMate = typeof(SkatingRink.Skate).GetField("mSpinWithPartner", kWgmAll), sWgmSkill = typeof(SkatingRink.Skate).GetField("mSkatingSkill", kWgmAll), sWgmLong = typeof(SkatingRink.Skate).GetField("kTimeToCouplesSpin", kWgmAll);
        static readonly MethodInfo sWgmMoved = sWgmRecord == null ? null : sWgmRecord.GetMethod("SimMovedToLot", kWgmAll), sWgmCheck = sWgmRecord == null ? null : sWgmRecord.GetMethod("CleanUpAcceptedDates", kWgmAll),
            sWgmGain = typeof(SkatingRink.Skate).GetMethod("UpdateSkillAndMotivesDuringSpin", kWgmAll);

        static void ApplyWinterGames()
        {
            if (ShortcutOn("onlinedatekept") && WgmHave("onlinedatekept", sWgmDates, "OnlineDatingRecord.mAcceptedDates") && WgmHave("onlinedatekept", sWgmHear, "OnlineDatingRecord.mSimChangedLotEvent")
                && WgmHave("onlinedatekept", sWgmOwner, "OnlineDatingRecord.mOwnerSimDescription") && WgmHave("onlinedatekept", sWgmMoved, "OnlineDatingRecord.SimMovedToLot") && WgmHave("onlinedatekept", sWgmCheck, "OnlineDatingRecord.CleanUpAcceptedDates"))
            {
                Patch(sWgmRecord, "FixUp", new Type[] { typeof(SimDescription) }, typeof(WgmFixHook), "FixHook", "FixOrig");
                Patch(sWgmRecord, "SimMovedToLot", new Type[] { typeof(Event) }, typeof(WgmMovedHook), "MovedHook", "MovedOrig");
            }
            if (ShortcutOn("snowtargetwait") && WgmHave("snowtargetwait", sWgmSlots, "SnowWaterFight.PlayerSlots") && WgmHave("snowtargetwait", sWgmPlays, "SnowWaterFight.ISnowWaterFightInteraction"))
                Patch(typeof(SnowWaterFight), "ControllerCallback", Type.EmptyTypes, typeof(WgmRingHook), "TickHook", "TickOrig");
            if (ShortcutOn("snowangelorder"))
                Patch(typeof(SnowAngel.DestroySnowAngel), "Cleanup", Type.EmptyTypes, typeof(WgmAngelHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("couplespinboth") && WgmHave("couplespinboth", sWgmMate, "Skate.mSpinWithPartner") && WgmHave("couplespinboth", sWgmSkill, "Skate.mSkatingSkill") && WgmHave("couplespinboth", sWgmLong, "Skate.kTimeToCouplesSpin") && WgmHave("couplespinboth", sWgmGain, "Skate.UpdateSkillAndMotivesDuringSpin"))
                Patch(typeof(SkatingRink.Skate), "CouplesSpinCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(WgmSpinHook), "SpinHook", "SpinOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Did a load lose something? had: accepted dates that EA's own check still accepts; has, hears: the list and the listener after EA's FixUp.
        internal static bool WgmLost(int had, bool has, bool hears) { return had > 0 && !(has && hears); }

        // Would EA look up the place of a targeted Sim that has none (index -1)? It empties the place of who is not at it first.
        internal static bool WgmNoPlace(bool targeted, bool hasPlace, bool plays, int players) { return targeted && players > 1 && !(hasPlace && plays); }

        // ---- onlinedatekept ----------------------------------------------------------------------------------------------

        public class WgmFixHook
        {
            public void FixHook(SimDescription sim)
            {
                List<ulong> had = sWgmDates.GetValue(this) as List<ulong>;
                if (had != null) had = new List<ulong>(had);
                FixOrig(sim);
                WgmDatesBack(this, had);
            }
            public void FixOrig(SimDescription sim) { }
        }

        static void WgmDatesBack(object record, List<ulong> had)
        {
            try
            {
                List<ulong> now = sWgmDates.GetValue(record) as List<ulong>;
                EventListener hear = sWgmHear.GetValue(record) as EventListener;
                int left = 0;
                SimDescription d;
                if (had != null) foreach (ulong id in had) if (OnlineDatingManager.ValidateSimDescriptionId(id, out d)) left++;
                if (!WgmLost(left, now != null, hear != null))
                {
                    if (left == 0 && hear != null && ShortcutOn("onlinedatekept"))  // EA adds one for a full inbox, also with no date to wait for
                    {
                        EventTracker.RemoveListener(hear);
                        sWgmHear.SetValue(record, null);
                    }
                    return;
                }
                if (!WgmTry("onlinedatekept", kWgmDate)) return;
                sWgmDates.SetValue(record, had);
                sWgmCheck.Invoke(record, null);  // EA's own check of the list; a list with a valid date stays
                if (sWgmHear.GetValue(record) == null) sWgmHear.SetValue(record, EventTracker.AddListener(EventTypeId.kEventSimMovedToLot, (ProcessEventDelegate)Bind(typeof(ProcessEventDelegate), record, sWgmMoved)));
                WgmDone(sWgmDates.GetValue(record) != null && sWgmHear.GetValue(record) != null, kWgmDate);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWgmDate + 2]++; }
        }

        public class WgmMovedHook
        {
            public ListenerAction MovedHook(Event e)
            {
                SimDescription owner = sWgmOwner.GetValue(this) as SimDescription;
                // the owner is not in town: EA reads his lot, and the error would take the listener away for good
                if ((owner == null || owner.CreatedSim == null) && WgmTry("onlinedatekept", kWgmDate)) return ListenerAction.Keep;
                return MovedOrig(e);
            }
            public ListenerAction MovedOrig(Event e) { return ListenerAction.Keep; }
        }

        // ---- snowtargetwait ----------------------------------------------------------------------------------------------

        static Sim WgmTargetOut(SnowWaterFight f)
        {
            try
            {
                Sim t = f.TargetedPlayer;
                if (t == null) return null;
                Sim[] slots = sWgmSlots.GetValue(f) as Sim[];
                if (slots == null) return null;
                int players = 0;
                bool place = false;
                foreach (Sim s in slots)
                {
                    if (s == null) continue;
                    if (s == t) place = true;
                    if (WgmPlays(s)) players++;
                }
                if (!WgmNoPlace(true, place, WgmPlays(t), players) || !WgmTry("snowtargetwait", kWgmTarget)) return null;
                f.TargetedPlayer = null;
                return t;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWgmTarget + 2]++; }
            return null;
        }

        static bool WgmPlays(Sim s) { return s.InteractionQueue != null && sWgmPlays.IsInstanceOfType(s.InteractionQueue.GetHeadInteraction()); }

        // The player's order stays while the target is still on his way into this fight.
        static void WgmTargetBack(SnowWaterFight f, Sim t)
        {
            try
            {
                if (!f.HasBeenDestroyed && f.TargetedPlayer == null && !t.HasBeenDestroyed && t.InteractionQueue != null)
                    foreach (InteractionInstance i in t.InteractionQueue.InteractionList) if (i.Target == f) { f.TargetedPlayer = t; break; }
                WgmDone(true, kWgmTarget);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWgmTarget + 2]++; }
        }

        public class WgmRingHook
        {
            public void TickHook()
            {
                SnowWaterFight f = (SnowWaterFight)(object)this;
                Sim t = WgmTargetOut(f);
                TickOrig();
                if (t != null) WgmTargetBack(f, t);
            }
            public void TickOrig() { }
        }

        // ---- snowangelorder ----------------------------------------------------------------------------------------------

        public class WgmAngelHook
        {
            public void CleanupHook()
            {
                if (!((InteractionInstance)(object)this).StandardEntryCalled && WgmTry("snowangelorder", kWgmAngel))
                {
                    // never at the angel: only the class above cleans up
                    PatchCounters()[kWgmAngel + 1]++;
                    ((WgmVoidFn)Bind(typeof(WgmVoidFn), this, typeof(SnowAngel.DestroySnowAngel).BaseType.GetMethod("Cleanup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null)))();
                    return;
                }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- couplespinboth ----------------------------------------------------------------------------------------------

        public class WgmSpinHook
        {
            public void SpinHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                SpinOrig(smc, loopData);
                WgmMateGains((SkatingRink.Skate)(object)this, loopData.mLifeTime);
            }
            public void SpinOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        static void WgmMateGains(SkatingRink.Skate me, float lifeTime)
        {
            try
            {
                Sim mate = sWgmMate.GetValue(me) as Sim;
                SkatingRink.Skate his = mate == null || mate.HasBeenDestroyed ? null : mate.CurrentInteraction as SkatingRink.Skate;
                // EA's last call only ends the spin and gives nothing
                if (his == null || lifeTime >= (float)sWgmLong.GetValue(null) || sWgmMate.GetValue(his) != me.InstanceActor || sWgmSkill.GetValue(his) == null || !WgmTry("couplespinboth", kWgmSpin)) return;
                sWgmGain.Invoke(his, null);
                PatchCounters()[kWgmSpin + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWgmSpin + 2]++; }
        }
    }
}
