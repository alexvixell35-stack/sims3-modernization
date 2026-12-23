using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Small faults of home life (docs/12277). Five switches; no tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   putdownherefirst  [115943-115945] ON   "Put down here" with a child is done before the orders that wait
    //   petputdownfirst   [115946-115948] ON   the same with a pet in the arms
    //   coldfireplace     [115949-115951] ON   a fireplace that is out has no fire-danger alarm
    //   hackcancel        [115952-115954] OFF  a cancelled "Hack onto club listing" grants nothing
    //   forumreplyfirst   [115955-115957] ON   a forum post with a reply is shown before one that still waits
    public static partial class Fixes
    {
        const int kHlfChild = 115943, kHlfPet = 115946, kHlfCold = 115949, kHlfHack = 115952, kHlfForum = 115955;
        const BindingFlags kHlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sHlfAlarm = typeof(Fireplace).GetField("mCatchOnFireHandle", kHlfAll);

        // The case is there: count it; true when the switch is on.
        static bool HlfTry(string sw, int would) { PatchCounters()[would]++; return ShortcutOn(sw); }

        static void HlfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static void HlfError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyHomeLife()
        {
            Type PutDownChildHere = typeof(PutDownChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.PutDownChildHere");  // internal
            if (ShortcutOn("putdownherefirst"))
                Patch(PutDownChildHere, "Run", Type.EmptyTypes, typeof(HlfChildHook), "ChildHook", "ChildOrig");
            if (ShortcutOn("petputdownfirst"))
                Patch(typeof(Sim.PutDownPetHere), "Run", Type.EmptyTypes, typeof(HlfPetHook), "PetHook", "PetOrig");
            if (ShortcutOn("coldfireplace"))
                Patch(typeof(Fireplace), "UpgradeChangedCallback", new Type[] { typeof(Upgrade), typeof(Upgrade) }, typeof(HlfUpgradeHook), "UpgradeHook", "UpgradeOrig");
            if (ShortcutOn("coldfireplace"))
                Patch(typeof(Fireplace), "CheckForObjectsToCatchOnFire", Type.EmptyTypes, typeof(HlfDangerHook), "DangerHook", "DangerOrig");
            if (ShortcutOn("hackcancel"))
                Patch(typeof(Computer.HackOntoClubListing), "Run", Type.EmptyTypes, typeof(HlfHackHook), "HackHook", "HackOrig");
            if (ShortcutOn("forumreplyfirst"))
                Patch(typeof(Computer.ForumPosting), "TryGetPosting", new Type[] { typeof(Sim), typeof(Computer.ForumPosting).MakeByRefType() }, typeof(HlfForumHook), "ForumHook", "ForumOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The put-down goes in front of a waiting order of the same rank. Not in front of the running one, of what belongs to it, or of an
        // earlier put-down, and not in front of one that is done with the child in the arms ("Put in crib", "Go here"): it would find no
        // child. A more urgent one stays first.
        internal static bool HlfBefore(bool head, bool headsGroup, bool putDown, bool carries, int rank) { return !head && !headsGroup && !putDown && !carries && rank == 0; }

        // An alarm beside a cold hearth: EA starts it with the fire and ends it with the fire.
        internal static bool HlfCold(bool lit, bool alarm) { return alarm && !lit; }

        // A finished hack grants access; a cancelled one doesn't.
        internal static bool HlfGrants(bool finished, bool club) { return finished && club; }

        // ---- putdownherefirst, petputdownfirst ---------------------------------------------------------------------------

        static bool HlfPrecedes(InteractionInstance mine, InteractionInstance other)
        {
            InteractionInstance head = other.InstanceActor.InteractionQueue.GetHeadInteraction();
            // EA's own question before each order: is it done as the Sim stands, or is the child put down for it.
            CarryingChildPosture arms = other.InstanceActor.CarryingChildPosture;
            bool carries = arms != null && arms.Satisfies(other.PosturePreconditions, other.Target, arms.GetRequiredCheck());
            return HlfBefore(object.ReferenceEquals(other, head), other.GroupId == head.GroupId, other is PutDownChild, carries, other.GetPriority().CompareTo(mine.GetPriority()));
        }

        // A waiting order that is only done with the pet in the arms ("Give bath", "Hug"): EA's order of events stays, or it would find no pet.
        static bool HlfWantsPet(Sim a)
        {
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList)
                if (!object.ReferenceEquals(i, a.InteractionQueue.GetHeadInteraction()) && i.PosturePreconditions != null && i.PosturePreconditions.ContainsPosture(CommodityKind.CarryingPet)
                    && !i.PosturePreconditions.ContainsPosture(CommodityKind.Standing)) return true;
            return false;
        }

        public class HlfChildHook
        {
            // An immediate order: it runs beside the queue at the click. EA puts the real put-down behind every order that waits; one of
            // those that needs free hands then puts the child down where it likes, and the real one finds no child to put down.
            protected bool ChildHook()
            {
                try
                {
                    InteractionInstance me = (InteractionInstance)(object)this;
                    Sim a = me.InstanceActor;
                    if (a != null && a.CarryingChildPosture != null && !(a.IsActiveFirefighter && Occupation.SimIsWorkingAtJobOnLot(a, me.GetTargetLot())))
                    {
                        PutDownChild down = (PutDownChild)PutDownChild.Singleton.CreateInstance(a.CarryingChildPosture.Container, a, me.GetPriority(), false, true);
                        down.PutDownType = ChildUtils.Where.SpecificSpot;
                        down.PutDownTargetLocation = me.GetTargetPosition();
                        bool waits = false;
                        foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (HlfPrecedes(down, i)) { waits = true; break; }
                        if (waits && HlfTry("putdownherefirst", kHlfChild))
                        {
                            bool ok = a.InteractionQueue.AddNext(down, HlfPrecedes);
                            HlfDone(ok, kHlfChild);
                            if (ok) return true;
                        }
                    }
                }
                catch (Exception e) { HlfError("putdownherefirst", kHlfChild, e); }
                return ChildOrig();
            }
            protected bool ChildOrig() { return false; }
        }

        public class HlfPetHook
        {
            // An order in the queue: EA puts the real put-down at the end although this order is running. Now it is its continuation, as
            // "Let out" and "Put in crib" do it with a child.
            protected bool PetHook()
            {
                try
                {
                    Sim.PutDownPetHere me = (Sim.PutDownPetHere)(object)this;
                    Sim a = me.Actor;
                    if (a.Posture is CarryingPetPosture && a.InteractionQueue.Count > 1 && object.ReferenceEquals(a.InteractionQueue.GetHeadInteraction(), me) && !HlfWantsPet(a) && HlfTry("petputdownfirst", kHlfPet))
                    {
                        Sim.PutDownPet down = (Sim.PutDownPet)Sim.PutDownPet.Singleton.CreateInstance(a.Posture.Container, a, me.GetPriority(), false, true);
                        down.Destination = me.GetTargetPosition();
                        // EA refuses a continuation when the first waiting order must run: then EA's way
                        bool ok = a.InteractionQueue.PushAsContinuation(down, false);
                        HlfDone(ok, kHlfPet);
                        if (ok) return true;
                    }
                }
                catch (Exception e) { HlfError("petputdownfirst", kHlfPet, e); }
                return PetOrig();
            }
            protected bool PetOrig() { return false; }
        }

        // ---- coldfireplace -----------------------------------------------------------------------------------------------

        // Ends the alarm of a hearth that is out, as StopFire does. True when there was one and it is gone.
        static bool HlfCool(Fireplace f)
        {
            if (!HlfCold(f.IsLit, (AlarmHandle)sHlfAlarm.GetValue(f) != AlarmHandle.kInvalidHandle) || !HlfTry("coldfireplace", kHlfCold)) return false;
            f.RemoveAlarm((AlarmHandle)sHlfAlarm.GetValue(f));
            sHlfAlarm.SetValue(f, AlarmHandle.kInvalidHandle);
            HlfDone(true, kHlfCold);
            return true;
        }

        public class HlfUpgradeHook
        {
            public void UpgradeHook(Upgrade oldUpgrade, Upgrade newUpgrade)
            {
                UpgradeOrig(oldUpgrade, newUpgrade);
                try { HlfCool((Fireplace)(object)this); }
                catch (Exception e) { HlfError("coldfireplace", kHlfCold, e); }
            }
            public void UpgradeOrig(Upgrade oldUpgrade, Upgrade newUpgrade) { }
        }

        public class HlfDangerHook
        {
            // The alarm is in the save: one that already runs beside a cold hearth ends itself here. A lit fire goes to the installed body
            // (simler90's core has its own, with another chance and no question about the fire).
            public void DangerHook()
            {
                try { if (HlfCool((Fireplace)(object)this)) return; }
                catch (Exception e) { HlfError("coldfireplace", kHlfCold, e); }
                DangerOrig();
            }
            public void DangerOrig() { }
        }

        // ---- hackcancel --------------------------------------------------------------------------------------------------

        public class HlfHackHook
        {
            // EA's Run with one question more: was the hack finished. EA asks that only for the return value.
            protected bool HackHook()
            {
                Computer.HackOntoClubListing me = (Computer.HackOntoClubListing)(object)this;
                Sim a = me.Actor;
                Lot lot = me.GetSelectedObject() as Lot;
                bool club = lot != null && !lot.IsWorldLot;
                if (!ShortcutOn("hackcancel"))
                {
                    DateAndTime before = a.TraitManager.LastTimeHackIntoClubListings;
                    bool r = HackOrig();
                    if (!r && club && !a.HasExitReason(ExitReason.Finished) && a.TraitManager.LastTimeHackIntoClubListings != before) PatchCounters()[kHlfHack]++;
                    return r;
                }
                me.StandardEntry();
                if (!me.Target.StartComputing(me, Sims3.SimIFace.Enums.SurfaceHeight.Table, true))
                {
                    me.StandardExit();
                    return false;
                }
                me.Target.StartVideo(Computer.VideoType.Hacking);
                me.BeginCommodityUpdates();
                me.AnimateSim("WorkTyping");
                bool finished = me.DoLoop(ExitReason.Default, me.LoopDel, null), granted = false;
                if (HlfGrants(finished, club))
                {
                    VelvetRopes[] ropes = lot.GetObjects<VelvetRopes>();
                    granted = ropes != null && ropes.Length > 0;
                    if (granted) foreach (VelvetRopes v in ropes) if (v.GetIntoVeneuTest()) v.AddSimToTempList(a.SimDescription.SimDescriptionId);
                    a.ShowTNSIfSelectable(Localization.LocalizeString("Gameplay/Objects/Electronics/Computer/HackOntoClubListing:AccessGranted", lot.Name), StyledNotification.NotificationStyle.kGameMessagePositive);
                    a.TraitManager.LastTimeHackIntoClubListings = SimClock.CurrentTime();
                    EventTracker.SendEvent(EventTypeId.kHackedOntoClubListings, a);
                    a.BuffManager.AddElement(BuffNames.FightThePower, Origin.FromHackingComputer);
                }
                else if (club) { PatchCounters()[kHlfHack]++; HlfDone(true, kHlfHack); }
                me.Target.StopComputing(me, Computer.StopComputingAction.TurnOff, false);
                me.EndCommodityUpdates(finished);
                me.StandardExit();
                return finished && granted;
            }
            protected bool HackOrig() { return false; }
        }

        // ---- forumreplyfirst ---------------------------------------------------------------------------------------------

        public class HlfForumHook
        {
            // EA stops at the first post that waits, unless that one has the reply. A later one with a reply comes first now.
            public static bool ForumHook(Sim actor, out Computer.ForumPosting post)
            {
                bool any = ForumOrig(actor, out post);
                try
                {
                    if (any && post != null && !post.HasResponses)
                        foreach (Computer.ForumPosting p in Computer.ForumPosting.ForumPostings[actor.ObjectId])
                            if (p.HasResponses)
                            {
                                if (HlfTry("forumreplyfirst", kHlfForum)) { post = p; HlfDone(true, kHlfForum); }
                                break;
                            }
                }
                catch (Exception e) { HlfError("forumreplyfirst", kHlfForum, e); }
                return any;
            }
            public static bool ForumOrig(Sim actor, out Computer.ForumPosting post) { post = null; return false; }
        }
    }
}
