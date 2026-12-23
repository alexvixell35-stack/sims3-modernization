using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12320: small finds. All ON by default, read per call. [verified, decompiled]
    //
    // callpetpass: "Pets..." on a door gives the pet a pass through locked doors for that one order (GoOutside has the same code). The clean-up of an
    //   order writes back what the order saw at its start; one that never started saw nothing and takes the pass from the order that is walking.
    //   The pass stays only while another order that EA gave the pass to is running and turned it on itself; that order's own clean-up ends it.
    // tipexact: with exactly the tip in the family funds the pool table and the mural took nothing, and counted the tip as received.
    //   EA's other tip (street performers) pays at exactly enough. EA's order runs in full; a tip it left unpaid at exactly enough is paid right after.
    // moundtrout: the rainbow trout is the only find in the rainbow mound without the celebration.
    // moundtwo: nothing in the game refuses a second Sim at the mound; the first to finish destroys it, which breaks off the other dig. The second
    //   order ends after the walk when somebody digs there (EA's own "in use" walk) or the mound is dug out.
    // pedestalwalk: the PlumBot pedestal ignores the "check in use" its orders ask for, and the buy order asks for room and money only before the
    //   walk: two buyers could get a bot over EA's household limit. In use: the order ends, as at EA's other pedestals. The buy
    //   order's own test runs again after the walk; when it fails, EA's text for it is shown.
    // Counters: callpetpass [116876] pass taken (off), [116877] pass kept, [116878] errors; tipexact [116879] unpaid tip (off), [116880] paid at exactly
    //   enough; moundtrout [116883] no celebration (off), [116884] celebrated;
    //   moundtwo [116886] second Sim digs (off), [116887] ended; pedestalwalk [116889] went on (off), [116890] in use, ended,
    //   [116891] errors, [116892] own test failed after the walk, ended.
    public static partial class Fixes
    {
        const int kSmfPassWould = 116876, kSmfPassFixed = 116877, kSmfPassErr = 116878;
        const int kSmfTipWould = 116879, kSmfTipFixed = 116880;
        const int kSmfTroutWould = 116883, kSmfTroutFixed = 116884;
        const int kSmfMoundWould = 116886, kSmfMoundFixed = 116887;
        const int kSmfBotWould = 116889, kSmfBotFixed = 116890, kSmfBotErr = 116891, kSmfBotTest = 116892;

        const BindingFlags kSmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kSmfTrout = 4;  // ConspicuousMound.ObjectTypes.RainbowTrout (private enum)

        static FieldInfo sSmfRunning, sSmfDoorPass, sSmfDoorWas, sSmfOutWas, sSmfTipAmount, sSmfShooter, sSmfPainter, sSmfPainterLevel, sSmfTipLevels, sSmfTipFrom, sSmfDigNear;
        static readonly WeakReference sSmfDugOut = new WeakReference(null);  // the last mound dug out, compared by identity only: a mound of another save is another object

        // Nothing may leave this step: an exception here would keep every later fix out
        static void ApplySmallFinds()
        {
            try { ApplySmallFindHooks(); }
            catch (Exception e) { AppliedLog().Add("smallfinds: " + e.Message); }
        }

        static bool SmfHave(string sw, params object[] members)
        {
            foreach (object m in members) if (m == null) { AppliedLog().Add(sw + ": an EA member was not found, not patched"); return false; }
            return true;
        }

        static void ApplySmallFindHooks()
        {
            Type doorOrder = typeof(CommonDoor).GetNestedType("GoToSideOfDoor", kSmfAll);
            sSmfRunning = typeof(InteractionQueue).GetField("mRunningInteractions", kSmfAll);
            sSmfOutWas = typeof(GoOutside).GetField("mActorWasPreviouslyIgnoringDoorLocks", kSmfAll);
            if (doorOrder != null)
            {
                sSmfDoorPass = doorOrder.GetField("IgnoreDoorLocks", kSmfAll);
                sSmfDoorWas = doorOrder.GetField("mActorWasPreviouslyIgnoringDoorLocks", kSmfAll);
            }
            if (SmfHave("callpetpass", doorOrder, sSmfDoorPass, sSmfDoorWas, sSmfOutWas, sSmfRunning))
            {
                Patch(doorOrder, "Cleanup", Type.EmptyTypes, typeof(SmfDoorHook), "Hook", "Orig");
                Patch(typeof(GoOutside), "Cleanup", Type.EmptyTypes, typeof(SmfOutsideHook), "Hook", "Orig");
            }

            Type poolTip = typeof(PoolTable).GetNestedType("Tip", kSmfAll);
            Type muralTip = typeof(GraffitiSurface).GetNestedType("Tip", kSmfAll);
            if (poolTip != null) sSmfTipAmount = poolTip.GetField("mTipAmount", kSmfAll);
            sSmfShooter = typeof(PoolTable).GetField("mCurrentShooter", kSmfAll);
            if (SmfHave("tipexact", poolTip, sSmfTipAmount, sSmfShooter)) Patch(poolTip, "Run", Type.EmptyTypes, typeof(SmfPoolTipHook), "Hook", "Orig");
            sSmfPainter = typeof(GraffitiSurface).GetField("mPainter", kSmfAll);
            sSmfPainterLevel = typeof(GraffitiSurface).GetField("mPainterSkillLevel", kSmfAll);
            sSmfTipLevels = typeof(GraffitiSurface).GetField("kTipAmountPerLevel", kSmfAll);
            sSmfTipFrom = typeof(GraffitiSurface).GetField("kSkillToBeTippable", kSmfAll);
            if (SmfHave("tipexact", muralTip, sSmfPainter, sSmfPainterLevel, sSmfTipLevels, sSmfTipFrom)) Patch(muralTip, "Run", Type.EmptyTypes, typeof(SmfMuralTipHook), "Hook", "Orig");

            Patch(typeof(ConspicuousMound.Dig), "CreateFoundObject", typeof(SmfFindHook), "Hook", "Orig");
            sSmfDigNear = typeof(ConspicuousMound.Dig).GetField("kRoutingDistance", kSmfAll);
            if (SmfHave("moundtwo", sSmfDigNear)) Patch(typeof(ConspicuousMound.Dig), "Run", Type.EmptyTypes, typeof(SmfDigHook), "Hook", "Orig");

            Patch(typeof(ServoBotPedestal), "RouteToPedestal", new Type[] { typeof(Sim), typeof(bool) }, typeof(SmfPedestalHook), "Hook", "Orig");
        }

        // Another Sim uses it
        static bool SmfUsedByOther(GameObject o, Sim me)
        {
            foreach (Sim s in o.ActorsUsingMe) if (s != null && s != me) return true;
            return false;
        }

        // ---- callpetpass
        // EA gave this order the pass and the order turned it on itself when it started
        static bool SmfOwnsPass(object order)
        {
            GoOutside go = order as GoOutside;
            if (go != null) return go.IgnoreDoorLocks && !(bool)sSmfOutWas.GetValue(go);
            return order != null && order.GetType() == sSmfDoorPass.DeclaringType && (bool)sSmfDoorPass.GetValue(order) && !(bool)sSmfDoorWas.GetValue(order);
        }

        // Before EA's clean-up: the pass is on and belongs to another order that runs now. An order that ended has left the running list already.
        static bool SmfPassOfOther(InteractionInstance self)
        {
            try
            {
                Sim a = self.InstanceActor;
                if (a == null || a.HasBeenDestroyed || a.InteractionQueue == null || !a.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks)) return false;
                IEnumerable running = sSmfRunning.GetValue(a.InteractionQueue) as IEnumerable;
                if (running == null) return false;
                foreach (object o in running) if (o != self && SmfOwnsPass(o)) return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmfPassErr]++; }
            return false;
        }

        static void SmfPassBack(InteractionInstance self)
        {
            try
            {
                Sim a = self.InstanceActor;
                if (a == null || a.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks)) return;
                if (!ShortcutOn("callpetpass")) { PatchCounters()[kSmfPassWould]++; return; }
                a.FlagSet(Sim.SimFlags.IgnoreDoorLocks, true);
                PatchCounters()[kSmfPassFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmfPassErr]++; }
        }

        public class SmfDoorHook
        {
            public void Hook()
            {
                InteractionInstance self = (InteractionInstance)(object)this;
                bool other = SmfPassOfOther(self);
                Orig();
                if (other) SmfPassBack(self);
            }
            public void Orig() { }
        }

        public class SmfOutsideHook
        {
            public void Hook()
            {
                InteractionInstance self = (InteractionInstance)(object)this;
                bool other = SmfPassOfOther(self);
                Orig();
                if (other) SmfPassBack(self);
            }
            public void Orig() { }
        }

        // ---- tipexact
        // The tipper's family funds before EA's order; -1: no family, nothing to compare
        static int SmfFunds(Sim tipper) { return tipper != null && tipper.Household != null ? tipper.FamilyFunds : -1; }

        // After EA's order: exactly the tip was there at the start and is still there, so EA's check (more than the tip) refused it. EA asks after the
        //   last wait, so nothing can come between. Other changes of the funds during the order are left to EA. True: pay it now.
        static bool SmfTipLeft(Sim tipper, float tip, int before)
        {
            if (tip <= 0f || before != tip || SmfFunds(tipper) != before) return false;
            bool on = ShortcutOn("tipexact");
            PatchCounters()[on ? kSmfTipFixed : kSmfTipWould]++;
            return on;
        }

        public class SmfPoolTipHook
        {
            public bool Hook()
            {
                InteractionInstance self = (InteractionInstance)(object)this;
                int before = SmfFunds(self.InstanceActor);
                if (!Orig()) return false;
                PoolTable table = self.Target as PoolTable;
                Sim player = table != null ? sSmfShooter.GetValue(table) as Sim : null;
                float tip = (float)sSmfTipAmount.GetValue(this);
                if (player == null || !SmfTipLeft(self.InstanceActor, tip, before)) return true;
                self.InstanceActor.ModifyFunds(-(int)tip);
                player.ModifyFunds((int)tip);
                return true;
            }
            public bool Orig() { return false; }
        }

        // The mural's tip for the painter's level, as EA's order reads it
        static float SmfMuralTip(GraffitiSurface mural)
        {
            float[] levels = sSmfTipLevels.GetValue(null) as float[];
            int i = (int)sSmfPainterLevel.GetValue(mural) - (int)sSmfTipFrom.GetValue(null);
            return levels == null || i < 0 || i >= levels.Length ? 0f : levels[i];
        }

        public class SmfMuralTipHook
        {
            public bool Hook()
            {
                InteractionInstance self = (InteractionInstance)(object)this;
                int before = SmfFunds(self.InstanceActor);
                if (!Orig()) return false;
                GraffitiSurface mural = self.Target as GraffitiSurface;
                Sim painter = mural != null ? sSmfPainter.GetValue(mural) as Sim : null;
                if (painter == null) return true;
                float tip = SmfMuralTip(mural);
                if (!SmfTipLeft(self.InstanceActor, tip, before)) return true;
                // EA's own steps for a paid tip
                self.InstanceActor.ModifyFunds(-(int)tip);
                painter.ModifyFunds((int)tip);
                StreetArtSkill skill = painter.SkillManager.GetElement(SkillNames.StreetArt) as StreetArtSkill;
                if (skill != null) skill.MoneyEarned((int)tip);
                EventTracker.SendEvent(new StreetArtEvent(EventTypeId.kGotTips, painter, mural, (int)tip));
                return true;
            }
            public bool Orig() { return false; }
        }

        // ---- moundtrout
        public class SmfFindHook
        {
            public bool Hook(int objType)
            {
                bool celebrate = Orig(objType);
                if (celebrate || objType != kSmfTrout) return celebrate;
                bool on = ShortcutOn("moundtrout");
                PatchCounters()[on ? kSmfTroutFixed : kSmfTroutWould]++;
                return on;
            }
            public bool Orig(int objType) { return false; }
        }

        // ---- moundtwo
        public class SmfDigHook
        {
            public bool Hook()
            {
                InteractionInstance self = (InteractionInstance)(object)this;
                ConspicuousMound mound = self.Target as ConspicuousMound;
                Sim digger = self.InstanceActor;
                if (mound == null || digger == null) return Orig();
                if (ShortcutOn("moundtwo"))
                {
                    // EA's body walks again from here, which is no walk any more
                    bool there = digger.RouteToObjectRadiusAndCheckInUse(mound, (float)sSmfDigNear.GetValue(null));
                    if (mound.HasBeenDestroyed || sSmfDugOut.Target == mound || SmfUsedByOther(mound, digger))
                    {
                        PatchCounters()[kSmfMoundFixed]++;
                        return false;
                    }
                    if (!there) return false;
                }
                else if (SmfUsedByOther(mound, digger)) PatchCounters()[kSmfMoundWould]++;
                bool dug = Orig();
                if (dug) sSmfDugOut.Target = mound;  // EA's clean-up fades it out and destroys it a moment later
                return dug;
            }
            public bool Orig() { return false; }
        }

        // ---- pedestalwalk
        // The buy order's own test, after the walk. False: it fails now, and EA's reason is shown to the player.
        static bool SmfBuyStillAllowed(InteractionInstance order, bool say)
        {
            InteractionInstanceParameters p = order.GetInteractionParameters();
            GreyedOutTooltipCallback why = null;
            if (IUtil.IsPass(order.InteractionDefinition.Test(ref p, ref why))) return true;
            if (say && why != null)
            {
                string text = why();
                if (!string.IsNullOrEmpty(text)) order.InstanceActor.ShowTNSIfSelectable(text, StyledNotification.NotificationStyle.kSystemMessage);
            }
            return false;
        }

        public class SmfPedestalHook
        {
            public bool Hook(Sim actor, bool checkInUse)
            {
                bool there = Orig(actor, checkInUse);
                if (!there || !checkInUse) return there;
                try
                {
                    ServoBotPedestal pedestal = (ServoBotPedestal)(object)this;
                    bool on = ShortcutOn("pedestalwalk");
                    if (SmfUsedByOther(pedestal, actor))
                    {
                        PatchCounters()[on ? kSmfBotFixed : kSmfBotWould]++;
                        if (!on) return true;
                        actor.AddExitReason(ExitReason.ObjectInUse);
                        return false;
                    }
                    ServoBotPedestal.PurchaseBot buy = actor.CurrentInteraction as ServoBotPedestal.PurchaseBot;
                    if (buy == null || buy.Target != pedestal || SmfBuyStillAllowed(buy, on)) return true;
                    PatchCounters()[on ? kSmfBotTest : kSmfBotWould]++;
                    return !on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmfBotErr]++; return true; }
            }
            public bool Orig(Sim actor, bool checkInUse) { return false; }
        }
    }
}
