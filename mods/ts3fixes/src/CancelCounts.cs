using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12679, five switches, ON by default (EA bugs). No tuning change, nothing new in a save. A cancelled order does nothing, an accepted one works.
    //   epitaphkeep     Engrave on a grave stores the empty answer of Cancel over the text that is there. Cancel keeps it now.
    //                   The game greys out OK on an empty box, so Cancel was the only way to take a text away: OK works on an empty box now and clears it.
    //   geniedead       The wish to raise the dead asks the chosen ghost's current action without a null test: a ghost that stands idle ends the wish in an error.
    //   cancelnoeffect  Break Up Party (teen party, juice kegger), the call to the feast and the apology to a doll ignore the result of their walk.
    //   jobback         Begging the old boss casts every former job to Career; a former profession in front of the right job ends it in an error.
    //   ditchgrown      Doorbell ditch may draw a baby or toddler to answer the door. The game refuses them that order, so the prank ends without its moodlets.
    // The hooks go around those of GhostLife.cs, EpBatch4bLogic.cs, CloudedRabbitHoleHousehold.cs and Batch582Logic.cs, whose bodies are untouched.
    public static partial class Fixes
    {
        const BindingFlags kCacAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kEpk = 122080;  // texts lost to Cancel (off) / kept (on) / errors
        const int kGd = 122090;   // wishes on an idle ghost that end in an error (off) / done (on) / errors
        const int kCne = 122100;  // orders done without the walk (off) / given up (on) / errors
        const int kJb = 122110;   // beggings that end in an error (off) / carried out without one (on) / errors
        const int kDg = 122120;   // times a small one could be drawn (off) / was left out (on) / errors

        // ---- epitaphkeep ---------------------------------------------------------------------------------------------------

        static readonly Type sEpkRun = typeof(Urnstone).GetNestedType("Engrave", kCacAll);
        static readonly FieldInfo sEpkText = typeof(Urnstone).GetField("mEpitaph", kInstAll);
        static readonly Type[] kEpkShow = { typeof(string), typeof(string), typeof(string), typeof(int), typeof(ThumbnailKey), typeof(Vector2), typeof(StringInputDialog.Validation),
            typeof(bool), typeof(ModalDialog.PauseMode), typeof(bool), typeof(bool) };
        static ObjectGuid sEpkTask = ObjectGuid.InvalidObjectGuid;  // the script task that is in Engrave
        static bool sEpkCancelled, sEpkPress;  // the second for the harness check only: Cancel is pressed in place of the window

        static void ApplyEpitaphKeep()
        {
            if (sEpkRun == null || sEpkText == null) { AppliedLog().Add("epitaphkeep: not found: Urnstone.Engrave or mEpitaph"); return; }
            Patch(typeof(StringInputDialog), "Show", kEpkShow, typeof(EpkShowHook), "ShowHook", "ShowOrig");
            Patch(sEpkRun, "Run", Type.EmptyTypes, typeof(EpkHook), "RunHook", "RunOrig");
        }

        public class EpkShowHook
        {
            public static string ShowHook(string title, string prompt, string text, int max, ThumbnailKey thumb, Vector2 at, StringInputDialog.Validation rule, bool lines, ModalDialog.PauseMode pause, bool force, bool nullOnCancel)
            {
                if (sEpkTask == ObjectGuid.InvalidObjectGuid || Simulator.CurrentTask != sEpkTask) return ShowOrig(title, prompt, text, max, thumb, at, rule, lines, pause, force, nullOnCancel);
                // the window itself tells Cancel (null) from an emptied text when it is asked to, and has a rule that leaves OK on for an empty box
                // (the marker of a seasonal lot uses both). Without that rule nobody could take a text away any more.
                if (rule == StringInputDialog.Validation.None && ShortcutOn("epitaphkeep")) rule = StringInputDialog.Validation.NoneAllowEmptyOK;
                string r = sEpkPress ? null : ShowOrig(title, prompt, text, max, thumb, at, rule, lines, pause, force, true);
                sEpkCancelled = r == null;
                return r ?? "";
            }
            public static string ShowOrig(string title, string prompt, string text, int max, ThumbnailKey thumb, Vector2 at, StringInputDialog.Validation rule, bool lines, ModalDialog.PauseMode pause, bool force, bool nullOnCancel) { return null; } // receives StringInputDialog.Show
        }

        public class EpkHook
        {
            public bool RunHook()
            {
                Urnstone grave = ((Interaction<Sim, Urnstone>)(object)this).Target;
                string had = (string)sEpkText.GetValue(grave);
                ObjectGuid was = sEpkTask;
                sEpkTask = Simulator.CurrentTask;
                sEpkCancelled = false;
                bool r, cancelled;
                try { r = RunOrig(); cancelled = sEpkCancelled; } finally { sEpkTask = was; sEpkCancelled = false; }
                if (!cancelled || string.IsNullOrEmpty(had)) return r;
                if (!ShortcutOn("epitaphkeep")) { PatchCounters()[kEpk]++; return r; }
                sEpkText.SetValue(grave, had);
                PatchCounters()[kEpk + 1]++;
                return r;
            }
            public bool RunOrig() { return false; } // receives Urnstone.Engrave.Run
        }

        // ---- geniedead -----------------------------------------------------------------------------------------------------

        delegate void GdPre(Sim z, GenieWishTypes wish);
        delegate void GdPost(EventTypeId what, Sim z);
        static readonly Type[] kGdShow = { typeof(bool), typeof(ModalDialog.PauseMode), typeof(string), typeof(string), typeof(string), typeof(List<ObjectPicker.TabInfo>), typeof(List<ObjectPicker.HeaderInfo>), typeof(int) };
        static readonly MethodInfo sGdPre = typeof(OccultGenie.MakeWish).GetMethod("PreMakeWishProcessing", kInstAll, null, new Type[] { typeof(Sim), typeof(GenieWishTypes) }, null),
            sGdPost = typeof(OccultGenie.MakeWish).GetMethod("PostMakeWishProcessing", kInstAll, null, new Type[] { typeof(EventTypeId), typeof(Sim) }, null);
        static ObjectGuid sGdTask = ObjectGuid.InvalidObjectGuid;  // the script task that is in the wish
        static Urnstone sGdPick, sGdAnswer;  // chosen: the grave of an idle ghost. The second for the harness check only: the row chosen in place of the window,
                                             // and the genie's own part (show, lamp, event) is left out

        static void ApplyGenieDead()
        {
            if (sGdPre == null || sGdPost == null) { AppliedLog().Add("geniedead: not found: OccultGenie.MakeWish.PreMakeWishProcessing or PostMakeWishProcessing"); return; }
            Patch(typeof(ObjectPickerDialog), "Show", kGdShow, typeof(GdShowHook), "ShowHook", "ShowOrig");
            Patch(typeof(OccultGenie.MakeWish), "RessurectSim", Type.EmptyTypes, typeof(GdWishHook), "WishHook", "WishOrig");
        }

        // A ghost in the world that does nothing: the game's next line would end in an error.
        static bool GdIdle(Urnstone u)
        {
            Sim ghost = u == null ? null : u.MyGhost;
            return ghost != null && ghost.InteractionQueue != null && ghost.InteractionQueue.GetCurrentInteraction() == null;
        }

        public class GdShowHook
        {
            public static List<ObjectPicker.RowInfo> ShowHook(bool modal, ModalDialog.PauseMode pause, string title, string yes, string no, List<ObjectPicker.TabInfo> tabs, List<ObjectPicker.HeaderInfo> heads, int count)
            {
                if (sGdTask == ObjectGuid.InvalidObjectGuid || Simulator.CurrentTask != sGdTask) return ShowOrig(modal, pause, title, yes, no, tabs, heads, count);
                List<ObjectPicker.RowInfo> rows;
                if (sGdAnswer == null) rows = ShowOrig(modal, pause, title, yes, no, tabs, heads, count);
                else
                {
                    rows = new List<ObjectPicker.RowInfo>();
                    rows.Add(new ObjectPicker.RowInfo(sGdAnswer, new List<ObjectPicker.ColumnInfo>()));
                }
                Urnstone u = rows == null || rows.Count == 0 ? null : rows[0].Item as Urnstone;
                if (!GdIdle(u)) return rows;
                if (!ShortcutOn("geniedead")) { PatchCounters()[kGd]++; return rows; }
                sGdPick = u;
                return null;  // as if nobody was chosen: the game ends its part there, GdRaise does the rest
            }
            public static List<ObjectPicker.RowInfo> ShowOrig(bool modal, ModalDialog.PauseMode pause, string title, string yes, string no, List<ObjectPicker.TabInfo> tabs, List<ObjectPicker.HeaderInfo> heads, int count) { return null; } // receives ObjectPickerDialog.Show
        }

        // What the game does with a chosen ghost that is not idle, after the window.
        static bool GdRaise(OccultGenie.MakeWish wish, Urnstone u)
        {
            Sim me = wish.Actor, ghost = u.MyGhost;
            if (ghost == null || !ghost.IsSelectable)
            {
                GlEnter();  // ghostspawnresurrect (GhostLife.cs): the limit of ghosts in town does not count here
                try
                {
                    Vector3 pos = me.Position, fwd = me.ForwardVector;
                    if (Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(u, ref pos, ref fwd)) u.GhostSpawn(false, pos, me.LotCurrent, false);
                    else u.GhostSpawn(false);
                }
                finally { GlLeave(); }
                ghost = u.MyGhost;
            }
            if (ghost == null) { PatchCounters()[kGd + 2]++; return false; }  // the wish is not spent
            bool show = sGdAnswer == null;
            if (ghost.InteractionQueue != null) ghost.InteractionQueue.CancelAllInteractions();
            if (show) ((GdPre)Bind(typeof(GdPre), wish, sGdPre))(ghost, GenieWishTypes.Ressurect);
            u.GhostToSim(ghost, true, true);
            if (ghost.InteractionQueue != null) ghost.InteractionQueue.CancelAllInteractions();
            ghost.UpdateWalkStyle();
            if (show) ((GdPost)Bind(typeof(GdPost), wish, sGdPost))(EventTypeId.kResurrectedSim, ghost);
            PatchCounters()[kGd + 1]++;
            return true;
        }

        public class GdWishHook
        {
            public bool WishHook()
            {
                ObjectGuid was = sGdTask;
                sGdTask = Simulator.CurrentTask;
                sGdPick = null;
                bool r;
                Urnstone u;
                try { r = WishOrig(); u = sGdPick; } finally { sGdTask = was; sGdPick = null; }
                return u == null ? r : GdRaise((OccultGenie.MakeWish)(object)this, u);
            }
            public bool WishOrig() { return false; } // receives OccultGenie.MakeWish.RessurectSim (with GlGenieHook of GhostLife.cs around it)
        }

        // ---- cancelnoeffect ------------------------------------------------------------------------------------------------

        static readonly Type sCneDoll = typeof(ImaginaryDoll).GetNestedType("Apologize", kCacAll);

        static void ApplyCancelNoEffect()
        {
            if (sCneDoll == null) { AppliedLog().Add("cancelnoeffect: not found: ImaginaryDoll.Apologize"); return; }
            Patch(typeof(TeenParty.BreakUpParty), "Run", Type.EmptyTypes, typeof(CneTeenHook), "RunHook", "RunOrig");
            Patch(typeof(JuiceKeggerParty.BreakUpParty), "Run", Type.EmptyTypes, typeof(CneKegHook), "RunHook", "RunOrig");
            Patch(typeof(FeastParty.CallPartyToEat), "Run", Type.EmptyTypes, typeof(CneFeastHook), "RunHook", "RunOrig");
            Patch(sCneDoll, "Run", Type.EmptyTypes, typeof(CneDollHook), "RunHook", "RunOrig");
        }

        // The walk of the order, made before the game's own code: that one finds the Sim there already. False = no walk, no effect.
        static bool CneThere(Sim me, bool walked)
        {
            if (walked && !me.HasExitReason(ExitReason.UserCanceled)) return true;
            PatchCounters()[kCne + 1]++;
            return false;
        }

        const float kCneCall = 4f;  // m, from here the host can call to a dish that has no free place beside it

        // Is there a place to walk to, 0.5 m to "far" from the thing? Asked as Sim.RouteToObjectRadialRange asks.
        static bool CneReach(Sim me, IGameObject g, float far)
        {
            Route r = me.CreateRoute();
            r.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
            r.SetOption(Route.RouteOption.OffsetDestinationForLongAnimals, false);
            return r.PlanToPointRadialRange(g, g.Position, 0.5f, far, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject,
                g.LotCurrent == null ? 0 : g.LotCurrent.LotId, new int[] { g.RoomId }).Succeeded();
        }

        // The dish may stand in the middle of a table with chairs all around, or in a corner: no place within the 1 m the game asks for, whoever walks.
        // Then a place in the same room near it does. The game's own walk fails after that and it goes on, as it always did.
        static bool CneToDish(Sim me, IGameObject dish)
        {
            if (me.RouteToObjectRadialRange(dish, 0.5f, CneReach(me, dish, 1f) ? 1f : kCneCall)) return true;
            return !me.HasExitReason(ExitReason.CancelExternal) && me.LotCurrent == dish.LotCurrent && me.RoomId == dish.RoomId && me.Level == dish.Level
                && (me.Position - dish.Position).Length() <= kCneCall;
        }

        // Switch off: counts the orders that were done by a Sim who was stopped or is not there.
        static bool CneCount(Sim me, IGameObject at, bool done)
        {
            try { if (done && (me.HasExitReason(ExitReason.UserCanceled) || (me.Position - at.Position).Length() > 10f)) PatchCounters()[kCne]++; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCne + 2]++; }
            return done;
        }

        public class CneTeenHook
        {
            public bool RunHook()
            {
                Interaction<Sim, Sim> i = (Interaction<Sim, Sim>)(object)this;
                if (!ShortcutOn("cancelnoeffect")) return CneCount(i.Actor, i.Target, RunOrig());
                return CneThere(i.Actor, i.Actor.RouteToDynamicObjectRadius(i.Target, 1f, null, null)) && RunOrig();
            }
            public bool RunOrig() { return false; } // receives TeenParty.BreakUpParty.Run (with BEp4TpHook of EpBatch4bLogic.cs around it)
        }

        public class CneKegHook
        {
            public bool RunHook()
            {
                Interaction<Sim, Sim> i = (Interaction<Sim, Sim>)(object)this;
                if (!ShortcutOn("cancelnoeffect")) return CneCount(i.Actor, i.Target, RunOrig());
                return CneThere(i.Actor, i.Actor.RouteToDynamicObjectRadius(i.Target, 1f, null, null)) && RunOrig();
            }
            public bool RunOrig() { return false; } // receives JuiceKeggerParty.BreakUpParty.Run
        }

        public class CneFeastHook
        {
            public bool RunHook()
            {
                Interaction<Sim, IFoodContainer> i = (Interaction<Sim, IFoodContainer>)(object)this;
                if (!ShortcutOn("cancelnoeffect")) return CneCount(i.Actor, i.Target, RunOrig());
                return CneThere(i.Actor, CneToDish(i.Actor, i.Target)) && RunOrig();
            }
            public bool RunOrig() { return false; } // receives FeastParty.CallPartyToEat.Run
        }

        public class CneDollHook
        {
            public bool RunHook()
            {
                Interaction<Sim, ImaginaryDoll> i = (Interaction<Sim, ImaginaryDoll>)(object)this;
                if (!ShortcutOn("cancelnoeffect")) return CneCount(i.Actor, i.Target, RunOrig());
                return CneThere(i.Actor, i.Actor.RouteToObjectRadius(i.Target, 0.7f)) && RunOrig();
            }
            public bool RunOrig() { return false; } // receives ImaginaryDoll.Apologize.Run
        }

        // ---- jobback -------------------------------------------------------------------------------------------------------

        static void ApplyJobBack()
        {
            Patch(typeof(SocialCallback), "BeggedForJobBack", null, typeof(JbHook), "BegHook", "BegOrig");
        }

        // Does the game's loop come to a former profession and end in an error there? "match": the job that is begged for is in the list. It may be missing:
        // the boss can change his job between the offer and the answer.
        static bool JbBlocked(Sim actor, Sim boss, out bool match)
        {
            match = false;
            Occupation job = boss.CareerManager.Occupation;
            if (job == null) return false;
            bool profession = false;
            foreach (Occupation o in actor.CareerManager.QuitCareers.Values)
            {
                if (!(o is Career)) profession = true;
                else if (o.Boss != null && o.Boss == boss.SimDescription && o.Guid == job.Guid)
                {
                    match = true;
                    if (job.CareerLoc != null) break;  // the game stops here; without a work place it reads on
                }
            }
            return profession;
        }

        static void JbHire(Sim actor, Sim boss, bool match)
        {
            PatchCounters()[kJb + 1]++;
            if (!match) return;  // nothing to give back: the game does nothing either when the list has only careers
            RhHhWaitSim(actor, boss);  // rhclouds: the boss's work place may be a cloud that has to be loaded first
            Occupation job = boss.CareerManager == null ? null : boss.CareerManager.Occupation;
            if (job == null || job.CareerLoc == null) return;
            actor.AcquireOccupation(new AcquireOccupationParameters(job.CareerLoc, true, true));
        }

        public static class JbHook
        {
            public static void BegHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                bool match;
                if (!JbBlocked(actor, target, out match)) { BegOrig(actor, target, interaction, topic, i); return; }
                if (ShortcutOn("jobback")) { JbHire(actor, target, match); return; }
                PatchCounters()[kJb]++;
                BegOrig(actor, target, interaction, topic, i);
            }
            public static void BegOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.BeggedForJobBack (with RhHhBegHook around it)
        }

        // ---- ditchgrown ----------------------------------------------------------------------------------------------------
        // The game makes its list of who is at home in the middle of the prank. During the prank, and in the test of its menu entry, somebody too young for the door
        // does not count as at home. With only such a one there the prank ends as in an empty house (prankditchempty), and the menu says that nobody is home.

        static readonly Type sDgDef = typeof(Door.PrankDoorbellDitch).GetNestedType("Definition", kCacAll);
        static readonly List<ObjectGuid> sDgTasks = new List<ObjectGuid>();  // script tasks in the prank
        static string sDgRan = "";  // for the check: how far the last prank got
        static bool sDgTest;  // in the menu test, which never waits
        static int sDgForce;  // harness check only. 1: the draw falls on a small one when the game would let it; 2: nobody grown is at home

        static void ApplyDitchGrown()
        {
            if (sDgDef == null) { AppliedLog().Add("ditchgrown: not found: Door.PrankDoorbellDitch.Definition"); return; }
            Patch(typeof(Sim), "get_IsAtHome", Type.EmptyTypes, typeof(DgHomeHook), "HomeHook", "HomeOrig");
            Patch(sDgDef, "Test", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DgTestHook), "TestHook", "TestOrig");
            Patch(typeof(Door.PrankDoorbellDitch), "Run", Type.EmptyTypes, typeof(DgRunHook), "RunHook", "RunOrig");
        }

        static bool DgCounts(Sim s)
        {
            bool on = ShortcutOn("ditchgrown");
            if (s.SimDescription == null || s.SimDescription.ChildOrAbove) return sDgForce == 0 || (sDgForce == 1 && on);
            if (!sDgTest) PatchCounters()[on ? kDg + 1 : kDg]++;
            return !on;
        }

        public class DgHomeHook
        {
            public bool HomeHook()
            {
                bool home = HomeOrig();
                if (!home || (sDgTasks.Count == 0 && !sDgTest) || OnWorker()) return home;  // the autonomy worker asks this too: for it nothing changes
                if (!sDgTest && !sDgTasks.Contains(Simulator.CurrentTask)) return home;
                return DgCounts((Sim)(object)this);
            }
            public bool HomeOrig() { return false; } // receives Sim.get_IsAtHome
        }

        public class DgTestHook
        {
            public bool TestHook(Sim a, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tip)
            {
                bool was = sDgTest;
                sDgTest = ShortcutOn("ditchgrown") || sDgForce != 0;
                try { return TestOrig(a, target, autonomous, ref tip); } finally { sDgTest = was; }
            }
            public bool TestOrig(Sim a, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives Door.PrankDoorbellDitch.Definition.Test
        }

        // The game's draw from an empty list, when prankditchempty has not taken it.
        static bool DgNobody(ArgumentException e) { return e.Message == "The list is empty." && ShortcutOn("ditchgrown"); }

        public class DgRunHook
        {
            public bool RunHook()
            {
                ObjectGuid task = Simulator.CurrentTask;
                sDgTasks.Add(task);
                sDgRan = "begun";
                if (sDgForce != 0) DgLetIn();
                try { bool r = RunOrig(); sDgRan = "ended " + r; return r; }
                catch (ArgumentException e)
                {
                    if (!DgNobody(e)) throw;
                    new InteractionInstanceShim(this).Exit();
                    return true;
                }
                finally { sDgTasks.Remove(task); }
            }
            public bool RunOrig() { return false; } // receives Door.PrankDoorbellDitch.Run (with BPdHook of Batch582Logic.cs around it)
        }
    }
}
