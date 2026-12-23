using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.Store.Objects;
using Sims3.UI;

namespace Ts3Fixes
{
    // Computer reports, overclocking and the store playpen (docs/12278). Six switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   overclockcancel [115973-115975] a cancelled "Overclock" neither upgrades nor breaks the computer
    //   reportonce      [115976-115978] a report, story or review that is written already is not written and paid again by a second order
    //   reportcount     [115979-115981] a negative number of waiting stakeout reports in a save is set to 0 at load
    //   talkcastghost   [115982-115984] "watch him talk" circles of a playpen nobody babbles in are ended, also the ones in a save
    //   penplayown      [115985-115987] a grown-up who stops playing at the playpen ends only the play of his own toddler
    //   laptopmouse     [115988-115990] the mouse goes back into the laptop after "Upgrade Graphics"
    public static partial class Fixes
    {
        const int kRpwClock = 115973, kRpwOnce = 115976, kRpwCount = 115979, kRpwCast = 115982, kRpwPlay = 115985, kRpwMouse = 115988;
        const BindingFlags kRpwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void RpwIdleFn(Sim toddler);

        static readonly FieldInfo sRpwBreak = typeof(Computer.Overclock).GetField("kChanceToBreak", kRpwAll);
        static readonly FieldInfo sRpwNothing = typeof(Computer.Overclock).GetField("kChanceToDoNothing", kRpwAll);
        static readonly Type sRpwReportDef = typeof(Computer.WriteReport).GetNestedType("Definition", kRpwAll);
        static readonly Type sRpwReviewDef = typeof(Computer.WriteRabbitHoleReview).GetNestedType("Definition", kRpwAll);
        static readonly FieldInfo sRpwNegative = RpwF(sRpwReportDef, "IsNegativeReport"), sRpwGoesOn = RpwF(sRpwReportDef, "IsContinuing"),
            sRpwScrap = RpwF(sRpwReportDef, "Scrap"), sRpwReview = RpwF(sRpwReviewDef, "Review");
        static readonly Type sRpwTalk = typeof(PlaypenClassic).GetNestedType("LearnToTalk", kRpwAll);
        static readonly Type sRpwAdult = typeof(PlaypenClassic).GetNestedType("PlayWithOutsideSim", kRpwAll);
        static readonly Type sRpwToddler = typeof(PlaypenClassic).GetNestedType("PlayingWithOutsideSim", kRpwAll);
        static readonly FieldInfo sRpwChild = RpwF(sRpwAdult == null ? null : sRpwAdult.GetNestedType("Definition", kRpwAll), "mChild");
        static readonly FieldInfo sRpwCastOf = typeof(PlaypenClassic).GetField("mLearnToTalkBroadcaster", kRpwAll);
        static readonly MethodInfo sRpwIdle = typeof(PlaypenClassic).GetMethod("StartToddlerPenIdle", kRpwAll);
        static readonly FieldInfo sRpwOnEnter = typeof(ReactionBroadcaster).GetField("mOnEnterCallback", kRpwAll);
        static readonly FieldInfo sRpwSaved = typeof(Lot).GetField("mSavedData", kRpwAll);
        static readonly FieldInfo sRpwReactions = sRpwSaved == null ? null : RpwF(sRpwSaved.FieldType, "mReactions");

        static FieldInfo RpwF(Type t, string name) { return t == null ? null : t.GetField(name, kRpwAll); }

        static bool RpwHave(string sw, params object[] members)
        {
            foreach (object m in members) if (m == null) { AppliedLog().Add(sw + ": EA members not found, not patched"); return false; }
            return true;
        }

        static void RpwError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // Behind ApplyPenWait: penwait waits in the same method of the playpen. This hook lies on top and passes on what it doesn't take.
        static void ApplyReportsPlaypen()
        {
            if (ShortcutOn("overclockcancel") && RpwHave("overclockcancel", sRpwBreak, sRpwNothing))
                Patch(typeof(Computer.Overclock), "Run", Type.EmptyTypes, typeof(RpwClockHook), "RunHook", "RunOrig");
            if (ShortcutOn("reportonce") && RpwHave("reportonce", sRpwNegative, sRpwGoesOn, sRpwScrap, sRpwReview))
            {
                Patch(typeof(Computer.WriteStakeoutReport), "Run", Type.EmptyTypes, typeof(RpwStakeoutHook), "RunHook", "RunOrig");
                Patch(typeof(Computer.WriteReport), "Run", Type.EmptyTypes, typeof(RpwReportHook), "RunHook", "RunOrig");
                Patch(typeof(Computer.WriteRabbitHoleReview), "Run", Type.EmptyTypes, typeof(RpwReviewHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("talkcastghost") && RpwHave("talkcastghost", sRpwTalk, sRpwCastOf, sRpwOnEnter, sRpwReactions))
                Patch(typeof(PlaypenClassic).GetNestedType("LearnToTalk", kRpwAll), "Run", Type.EmptyTypes, typeof(RpwTalkHook), "RunHook", "RunOrig");
            if (ShortcutOn("penplayown") && RpwHave("penplayown", sRpwAdult, sRpwToddler, sRpwChild, sRpwIdle))
                Patch(typeof(PlaypenClassic).GetNestedType("PlayingWithOutsideSim", kRpwAll), "Run", Type.EmptyTypes, typeof(RpwPlayHook), "RunHook", "RunOrig");
            if (ShortcutOn("laptopmouse"))
                Patch(typeof(Computer.UpgradeGraphics), "Run", Type.EmptyTypes, typeof(RpwMouseHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Which end of an overclock: 0 none (given up), 1 broken, 2 nothing happens, 3 upgraded. EA's order and EA's chances.
        internal static int RpwRoll(bool finished, float dice, float breaks, float nothing) { return !finished ? 0 : dice < breaks ? 1 : dice < breaks + nothing ? 2 : 3; }

        // Has a story or police report nothing left to write about? open: "Continue" or "Scrap", which need the one that is begun; else the Sim picked must still be on offer.
        internal static bool RpwDone(bool open, bool begun, bool onOffer) { return open ? !begun : !onOffer; }

        // Does a talk circle belong to nobody? current: it is the one its playpen knows; babbles: a toddler in it is at it.
        internal static bool RpwGhost(bool current, bool babbles) { return !current || !babbles; }

        // ---- overclockcancel ---------------------------------------------------------------------------------------------

        // EA throws the dice in the middle of Run without asking whether the hour is over; its sister Sabotage asks. The steps are EA's, the end asks.
        static bool RpwClock(Computer.Overclock i)
        {
            Computer pc = i.Target;
            HoloComputer holo = pc as HoloComputer;
            i.StandardEntry();
            bool there = holo != null ? pc.StartComputing(i, SurfaceHeight.Table, false) : pc.StartWorkingWithComputer(i, SurfaceHeight.Table);
            if (!there || pc.Upgradable == null || pc.Upgradable.Graphics || pc.Upgradable.Unbreakable) { i.StandardExit(); return false; }
            i.StartStages();
            i.BeginCommodityUpdates();
            i.AnimateSim("Upgrade");
            bool finished = i.DoLoop(ExitReason.Default);
            if (pc.Upgradable != null)
            {
                int end = RpwRoll(finished, RandomUtil.GetFloat(1f), (float)sRpwBreak.GetValue(null), (float)sRpwNothing.GetValue(null));
                if (end == 0) PatchCounters()[kRpwClock + 1]++;
                else if (end == 1)
                {
                    if (pc.Repairable != null) { pc.Repairable.BreakObject(i.Actor, true); RpwSay(i.Actor, "BreakComputer", true); }
                }
                else if (end == 2) RpwSay(i.Actor, "NothingHappens", false);
                else
                {
                    bool graphics = RandomUtil.CoinFlip();
                    pc.Upgradable.CurrentUpgrade = graphics ? Upgrade.Graphics : Upgrade.Unbreakable;
                    RpwSay(i.Actor, graphics ? "GraphicsUpgrade" : "UnbreakableUpgrade", false);
                }
            }
            i.AnimateSim("Exit");
            if (holo != null) holo.FinishUpgrading();
            if (pc is ComputerLaptop) pc.SetGeometryState("LaptopOnly");
            i.EndCommodityUpdates(finished);
            i.StandardExit();
            return finished;
        }

        static void RpwSay(Sim s, string key, bool named)
        {
            string text = Localization.LocalizeString("Gameplay/Objects/Electronics/Computer/Overclock:" + key, named ? new object[] { s } : new object[0]);
            s.ShowTNSIfSelectable(text, StyledNotification.NotificationStyle.kGameMessagePositive, ObjectGuid.InvalidObjectGuid, named ? s.ObjectId : ObjectGuid.InvalidObjectGuid);
        }

        public class RpwClockHook
        {
            public bool RunHook()
            {
                Computer.Overclock i = (Computer.Overclock)(object)this;
                if (ShortcutOn("overclockcancel")) return RpwClock(i);
                Computer pc = i.Target;
                bool plain = pc.Upgradable != null && !pc.Upgradable.Graphics && !pc.Upgradable.Unbreakable && pc.Repairable != null && !pc.Repairable.Broken;
                bool ok = RunOrig();
                if (!ok && plain && pc.Upgradable != null && (pc.Upgradable.Graphics || pc.Upgradable.Unbreakable || pc.Repairable.Broken)) PatchCounters()[kRpwClock]++;
                return ok;
            }
            public bool RunOrig() { return false; } // receives Computer.Overclock.Run's original body
        }

        // ---- reportonce --------------------------------------------------------------------------------------------------

        // What can be written is asked when the menu is made and not again when the order begins. True: this order has nothing left to write.
        static bool RpwStale(InteractionInstance i)
        {
            try
            {
                Sim s = i.InstanceActor;
                bool stale = false;
                if (i is Computer.WriteStakeoutReport)
                {
                    PrivateEye eye = s.Occupation as PrivateEye;
                    stale = eye != null && eye.ReportsToWrite <= 0;
                }
                else if (i is Computer.WriteRabbitHoleReview)
                {
                    Journalism.ReviewedRabbitHole review = sRpwReview.GetValue(i.InteractionDefinition) as Journalism.ReviewedRabbitHole;
                    stale = review != null && review.ReviewCompletion >= 100f;
                }
                else
                {
                    Career job = s.OccupationAsCareer;
                    if (job == null) return false;
                    object d = i.InteractionDefinition;
                    bool open = (bool)sRpwGoesOn.GetValue(d) || (bool)sRpwScrap.GetValue(d), offer = false;
                    if (!open)
                    {
                        Sim about = i.GetSelectedObject() as Sim;
                        List<SimDescription> l = (bool)sRpwNegative.GetValue(d) ? job.ValidNegativeReportSubjects() : job.ValidPositiveReportSubjects();
                        offer = about != null && l != null && l.Contains(about.SimDescription);
                    }
                    stale = RpwDone(open, job.GetCurrentReportSubject() != null, offer);
                }
                if (!stale) return false;
                if (ShortcutOn("reportonce"))
                {
                    // a laptop from the pocket stands on the desk by now; EA marks it for the way back only when the work starts
                    Computer.ComputerInteraction c = i as Computer.ComputerInteraction;
                    if (c != null && c.ComputerInteractionOrigin == Computer.InteractionOrigin.Inventory) c.DoLaptopCleanup = true;
                    PatchCounters()[kRpwOnce + 1]++;
                    return true;
                }
                PatchCounters()[kRpwOnce]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RpwError("reportonce", kRpwOnce, e); }
            return false;
        }

        public class RpwStakeoutHook
        {
            public bool RunHook() { return !RpwStale((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; } // receives Computer.WriteStakeoutReport.Run's original body
        }

        public class RpwReportHook
        {
            public bool RunHook() { return !RpwStale((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; } // receives Computer.WriteReport.Run's original body
        }

        public class RpwReviewHook
        {
            public bool RunHook() { return !RpwStale((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; } // receives Computer.WriteRabbitHoleReview.Run's original body
        }

        // ---- world load: reportcount and talkcastghost -------------------------------------------------------------------

        public static void RpwWorldLoad()
        {
            try { RpwCounts(); } catch (Exception e) { RpwError("reportcount", kRpwCount, e); }
            try { RpwGhosts(); } catch (Exception e) { RpwError("talkcastghost", kRpwCast, e); }
        }

        // Only a stakeout adds to this number and only a written report takes from it, so below 0 is always a report too many. Quit jobs are kept with their numbers.
        static void RpwCounts()
        {
            if (Household.sHouseholdList == null) return;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.AllSimDescriptions == null) continue;
                foreach (SimDescription sd in h.AllSimDescriptions)
                {
                    if (sd == null || sd.CareerManager == null) continue;
                    RpwCountOf(sd.CareerManager.Occupation as PrivateEye);
                    if (sd.CareerManager.QuitCareers == null) continue;
                    foreach (Occupation o in sd.CareerManager.QuitCareers.Values) RpwCountOf(o as PrivateEye);
                }
            }
        }

        static void RpwCountOf(PrivateEye eye)
        {
            if (eye == null || eye.ReportsToWrite >= 0) return;
            if (!ShortcutOn("reportcount")) { PatchCounters()[kRpwCount]++; return; }
            eye.ReportsToWrite = 0;
            PatchCounters()[kRpwCount + 1]++;
        }

        static bool RpwBabbles(PlaypenClassic pen, Sim but)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(pen.Position, 3f))
            {
                InteractionInstance i = s == null || s == but || s.HasBeenDestroyed || s.InteractionQueue == null ? null : s.CurrentInteraction;
                if (i != null && i.Target == pen && sRpwTalk.IsInstanceOfType(i)) return true;
            }
            return false;
        }

        // The circles are in the save with their lot. playpentalkcast stops new ones; those of older saves would react for good.
        static void RpwGhosts()
        {
            if (!RpwHave("talkcastghost", sRpwTalk, sRpwCastOf, sRpwOnEnter, sRpwReactions)) return;
            foreach (Lot lot in LotManager.AllLots)
            {
                object saved = lot == null ? null : sRpwSaved.GetValue(lot);
                IList all = saved == null ? null : sRpwReactions.GetValue(saved) as IList;
                if (all == null) continue;
                for (int k = all.Count - 1; k >= 0; k--)
                {
                    ReactionBroadcaster b = k < all.Count ? all[k] as ReactionBroadcaster : null;
                    PlaypenClassic pen = b == null ? null : b.BroadcastingObject as PlaypenClassic;
                    Delegate call = pen == null ? null : sRpwOnEnter.GetValue(b) as Delegate;
                    if (call == null || call.Method.Name != "LearnToTalkReaction") continue;
                    bool current = object.ReferenceEquals(sRpwCastOf.GetValue(pen), b);
                    if (!RpwGhost(current, RpwBabbles(pen, null))) continue;
                    if (!ShortcutOn("talkcastghost")) { PatchCounters()[kRpwCast]++; continue; }
                    b.Dispose();
                    if (all.Contains(b)) all.Remove(b);  // EA takes it off the lot the playpen is on now, which can be another one
                    if (current) sRpwCastOf.SetValue(pen, null);
                    PatchCounters()[kRpwCast + 1]++;
                }
            }
        }

        // The playpen has no clean-up of its own: a toddler who is reset while he babbles leaves the circle on.
        public class RpwTalkHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                PlaypenClassic pen = i.Target as PlaypenClassic;
                Sim toddler = i.InstanceActor;
                bool ended = false;
                try { bool r = RunOrig(); ended = true; return r; }
                finally { if (!ended && pen != null) RpwTalkEnd(pen, toddler); }
            }
            public bool RunOrig() { return false; } // receives PlaypenClassic.LearnToTalk.Run's original body
        }

        static void RpwTalkEnd(PlaypenClassic pen, Sim toddler)
        {
            try
            {
                ReactionBroadcaster b = sRpwCastOf.GetValue(pen) as ReactionBroadcaster;
                if (b == null || RpwBabbles(pen, toddler)) return;
                if (!ShortcutOn("talkcastghost")) { PatchCounters()[kRpwCast]++; return; }
                b.Dispose();
                sRpwCastOf.SetValue(pen, null);
                PatchCounters()[kRpwCast + 1]++;
            }
            catch (Exception e) { RpwError("talkcastghost", kRpwCast, e); }
        }

        // ---- penplayown --------------------------------------------------------------------------------------------------

        // The grown-up who plays with this toddler now. EA keeps one mark and one name for both sides of the playpen.
        static Sim RpwPartner(PlaypenClassic pen, Sim toddler)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(pen.Position, 8f)) if (RpwPlaysWith(s, toddler)) return s;
            return null;
        }

        // In the toddler's use list only between EA's StandardEntry and StandardExit: a grown-up who still waits for this toddler to be free doesn't count.
        static bool RpwPlaysWith(Sim s, Sim toddler)
        {
            InteractionInstance i = s == null || s.HasBeenDestroyed || s.InteractionQueue == null ? null : s.CurrentInteraction;
            return i != null && sRpwAdult.IsInstanceOfType(i) && sRpwChild.DeclaringType.IsInstanceOfType(i.InteractionDefinition)
                && object.ReferenceEquals(sRpwChild.GetValue(i.InteractionDefinition), toddler) && toddler.IsActorUsingMe(s);
        }

        public class RpwPlayHook
        {
            public bool RunHook()
            {
                Interaction<Sim, PlaypenClassic> i = (object)this as Interaction<Sim, PlaypenClassic>;
                PlaypenClassic pen = i == null ? null : i.Target;
                Sim partner = pen == null ? null : RpwPartner(pen, i.Actor);
                if (partner == null) return RunOrig();
                if (!ShortcutOn("penplayown"))
                {
                    bool r = RunOrig();
                    if (RpwPlaysWith(partner, i.Actor) && !partner.HasExitReason(ExitReason.Default)) PatchCounters()[kRpwPlay]++;
                    return r;
                }
                i.BeginCommodityUpdates();
                bool other = false;
                while (RpwPlaysWith(partner, i.Actor))
                {
                    if (!other && !RpwPlaying(pen)) { other = true; PatchCounters()[kRpwPlay + 1]++; }  // EA's mark is off: here EA would have ended this play
                    Simulator.Sleep(1u);
                }
                ((RpwIdleFn)Bind(typeof(RpwIdleFn), pen, sRpwIdle))(i.Actor);
                i.EndCommodityUpdates(true);
                return true;
            }
            public bool RunOrig() { return false; } // receives PlaypenClassic.PlayingWithOutsideSim.Run's body (EA's, or penwait's on top of it)
        }

        static readonly FieldInfo sRpwMark = typeof(PlaypenClassic).GetField("mPlayingWithOutsideSim", kRpwAll);
        static bool RpwPlaying(PlaypenClassic pen) { return sRpwMark == null || (bool)sRpwMark.GetValue(pen); }

        // ---- laptopmouse -------------------------------------------------------------------------------------------------

        // EA's code has no way to read the shape of a laptop. Work that has begun has put the mouse out, and EA's Run never puts it back.
        public class RpwMouseHook
        {
            public bool RunHook()
            {
                Computer.UpgradeGraphics i = (Computer.UpgradeGraphics)(object)this;
                Computer pc = i.Target;
                bool ok = RunOrig();
                try
                {
                    if (pc is ComputerLaptop && !pc.HasBeenDestroyed && i.mCurrentStateMachine != null)
                    {
                        if (ShortcutOn("laptopmouse")) { pc.SetGeometryState("LaptopOnly"); PatchCounters()[kRpwMouse + 1]++; }
                        else PatchCounters()[kRpwMouse]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RpwError("laptopmouse", kRpwMouse, e); }
                return ok;
            }
            public bool RunOrig() { return false; } // receives Computer.UpgradeGraphics.Run's original body
        }
    }
}
