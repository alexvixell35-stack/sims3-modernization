using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12750, three bugs of the game, each ON by default. No tuning change, nothing new in a save.
    // oilpuddle: the oil puddle of a Plumbot with the Fear of Humans chip is no dirt for Lot.DoesObjectNeedCleaning, and it has no alarm of its own. So the nightly cleaning
    //   leaves it on every lot and a maid does not stay for it. Here it counts as dirt after EA's own tests (home, in use, blocked), and the nightly cleaning fades it out.
    // vegbuffet: ResortBuffetTable.DineHere and ConsumeMoreFood draw any dish of the table. Here a vegetarian draws among the dishes without meat, if there are any.
    // gnomenight: a magic gnome in a pocket is "busy" each night, and MagicGnomeBase.RescheduleTrickery then moves its daily alarm 15 minutes later for good. Here the alarm
    //   stays while the gnome is carried, a busy gnome on a lot is asked again 15 minutes later the same night, and an alarm that has drifted away goes back to the night.
    public static partial class Fixes
    {
        const int kPbf = 124830;  // would / done / errors / faded by the nightly cleaning
        const int kVgb = 124840;  // would / done / errors
        const int kGnn = 124850;  // would / done / errors / back to the night
        static readonly Type sVgbDine = typeof(ResortBuffetTable).GetNestedType("DineHere", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sGnnAlarm = typeof(MagicGnomeBase).GetField("mTrickeryAlarm", kInstAll), sGnnHour = typeof(MagicGnomeBase).GetField("mCurrentTrickeryTime", kInstAll),
            sGnnStart = typeof(MagicGnomeBase).GetField("kTrickeryStartHour", kStaticAll), sGnnEnd = typeof(MagicGnomeBase).GetField("kTrickeryEndHour", kStaticAll),
            sGnnRetry = typeof(MagicGnomeBase).GetField("kTrickeryRescheduleHours", kStaticAll);
        static readonly PropertyInfo sGnnEngaged = typeof(MagicGnomeBase).GetProperty("IsEngaged", kInstAll);  // virtual: the evil and the sculpting gnome have their own

        // One Apply method per switch, every swap a statement of its own: CheckLiveMap.cs is generated from them and then knows each hook of each switch.

        // ---- oilpuddle ----

        static void ApplyOilPuddle()
        {
            Patch(typeof(Lot), "DoesObjectNeedCleaning", new Type[] { typeof(GameObject), typeof(bool) }, typeof(PbfDirtHook), "DirtHook", "DirtOrig");
            Patch(typeof(Lot), "MagicallyCleanUp", new Type[] { typeof(bool), typeof(bool) }, typeof(PbfNightHook), "NightHook", "NightOrig");  // asks the test above, so it does nothing without it
        }

        // EA's own tests of DoesObjectNeedCleaning in front of the kinds of dirt.
        static bool PbfDirty(ServoBotOilPuddle p, bool auto)
        {
            int[] c = PatchCounters();
            try
            {
                Lot lot = p.LotCurrent;
                if (!p.InWorld || p.HasBeenDestroyed || lot == null || p.IsBlocked || p.InUse || p.Parent is Sim) return false;
                if (lot.CanSimTreatAsHome(Sim.ActiveActor) && (p.IsInPublicResidentialRoom || p.IsInHiddenResidentialRoom) != auto) return false;
                if (lot.IsJunkyardLot && p.IsOutside) return false;
                if (!ShortcutOn("oilpuddle")) { c[kPbf]++; return false; }
                c[kPbf + 1]++;
                return true;
            }
            catch (Exception) { c[kPbf + 2]++; return false; }
        }

        // Fade this one out in the nightly cleaning? Also asked by easpreadlots (EaSpread.cs) and cloudedborn (CloudedDayReplay.cs), which have the steps of MagicallyCleanUp of their own.
        static bool PbfNightly(GameObject o)
        {
            if (!(o is ServoBotOilPuddle) || !ShortcutOn("oilpuddle")) return false;
            PatchCounters()[kPbf + 3]++;
            return true;
        }

        static void PbfNight(Lot lot)
        {
            try
            {
                if (!ShortcutOn("oilpuddle") || Occupation.DoesLotHaveAnyActiveJobs(lot)) return;
                foreach (ServoBotOilPuddle p in lot.GetObjects<ServoBotOilPuddle>())
                    if (Lot.DoesObjectNeedCleaning(p, false) && PbfNightly(p)) p.FadeOut(false, true);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPbf + 2]++; }
        }

        public class PbfDirtHook
        {
            public static bool DirtHook(GameObject o, bool auto)
            {
                if (DirtOrig(o, auto)) return true;
                ServoBotOilPuddle p = o as ServoBotOilPuddle;
                return p != null && PbfDirty(p, auto);
            }
            public static bool DirtOrig(GameObject o, bool auto) { return false; } // receives Lot.DoesObjectNeedCleaning(GameObject, bool)
        }

        public class PbfNightHook
        {
            public void NightHook(bool repair, bool checkLots)
            {
                PbfNight((Lot)(object)this);
                NightOrig(repair, checkLots);
            }
            public void NightOrig(bool repair, bool checkLots) { } // receives Lot.MagicallyCleanUp(bool, bool)
        }

        // ---- vegbuffet ----

        static void ApplyVegBuffet()
        {
            Patch(typeof(ResortBuffetTable), "ConsumeMoreFood", new Type[] { typeof(Sim) }, typeof(VgbMoreHook), "MoreHook", "MoreOrig");
            if (sVgbDine == null) { AppliedLog().Add("vegbuffet: not found: ResortBuffetTable.DineHere"); return; }
            Patch(sVgbDine, "Run", Type.EmptyTypes, typeof(VgbDineHook), "RunHook", "RunOrig");
        }

        static bool VgbEats(Sim s) { return s != null && s.HasTrait(TraitNames.Vegetarian); }

        // The dishes of a table: with food left and without meat (EA's own property), and all.
        static List<ServingContainerGroup> VgbGreen(ResortBuffetTable t, out int all)
        {
            List<ServingContainerGroup> dishes = t.GetContainedObjectList<ServingContainerGroup>(ResortBuffetTable.kFoodSlots), green = new List<ServingContainerGroup>();
            all = dishes.Count;
            foreach (ServingContainerGroup g in dishes)
                if (g.HasFoodLeft() && g.IsVegetarian) green.Add(g);
            return green;
        }

        // The first plate. Everybody of the order gets a dish here; false = EA's draw (no vegetarian, no choice on the table, switch off).
        static bool VgbServed(InteractionInstance i)
        {
            List<Sim> who = new List<Sim>();
            List<ServingContainerGroup> what = new List<ServingContainerGroup>();
            int[] c = PatchCounters();
            try
            {
                ResortBuffetTable t = i.Target as ResortBuffetTable;
                if (t == null) return false;
                who.Add(i.InstanceActor as Sim);
                List<Sim> more = i.GetSelectedObjectsAsSims();
                if (more != null) who.AddRange(more);
                int eaters = 0, all;
                foreach (Sim s in who) if (VgbEats(s)) eaters++;
                if (eaters == 0) return false;
                List<ServingContainerGroup> green = VgbGreen(t, out all);
                if (green.Count == 0 || green.Count == all) return false;
                if (!ShortcutOn("vegbuffet")) { c[kVgb] += eaters; return false; }
                List<ServingContainerGroup> dishes = t.GetContainedObjectList<ServingContainerGroup>(ResortBuffetTable.kFoodSlots);
                foreach (Sim s in who) what.Add(RandomUtil.GetRandomObjectFromList(VgbEats(s) ? green : dishes));
                c[kVgb + 1] += eaters;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kVgb + 2]++; return false; }
            for (int k = 0; k < who.Count; k++) who[k].InteractionQueue.PushAsContinuation(ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton, what[k], false);
            return true;
        }

        // A further plate: EA looks at the tables of the room, and on the whole lot when the room has none (here: none with food, as buffetemptypick does).
        static ServingContainerGroup VgbNext(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                if (!VgbEats(s) || s.LotCurrent == null) return null;
                int dishes, free;
                List<List<ServingContainerGroup>> tables = VgbTables(s.LotCurrent.GetObjectsInRoom<ResortBuffetTable>(s.RoomId), out dishes, out free);
                if (dishes == 0) tables = VgbTables(s.LotCurrent.GetObjects<ResortBuffetTable>(), out dishes, out free);
                if (tables.Count == 0 || free == dishes) return null;
                if (!ShortcutOn("vegbuffet")) { c[kVgb]++; return null; }
                ServingContainerGroup g = RandomUtil.GetRandomObjectFromList(RandomUtil.GetRandomObjectFromList(tables));
                c[kVgb + 1]++;
                return g;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kVgb + 2]++; return null; }
        }

        // The meat-free dishes of each table that has some; dishes and free: all and the meat-free ones of all tables.
        static List<List<ServingContainerGroup>> VgbTables(IEnumerable<ResortBuffetTable> from, out int dishes, out int free)
        {
            List<List<ServingContainerGroup>> r = new List<List<ServingContainerGroup>>();
            dishes = 0;
            free = 0;
            foreach (ResortBuffetTable t in from)
            {
                int all;
                List<ServingContainerGroup> green = VgbGreen(t, out all);
                dishes += all;
                free += green.Count;
                if (green.Count > 0) r.Add(green);
            }
            return r;
        }

        static bool VgbMoreServed(Sim s)
        {
            ServingContainerGroup g = VgbNext(s);
            if (g == null) return false;
            s.InteractionQueue.PushAsContinuation(ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton, g, false);
            return true;
        }

        public class VgbDineHook
        {
            public bool RunHook() { return VgbServed((InteractionInstance)(object)this) || RunOrig(); }
            public bool RunOrig() { return false; } // receives ResortBuffetTable.DineHere.Run
        }

        public class VgbMoreHook
        {
            public static void MoreHook(Sim s) { if (!VgbMoreServed(s)) MoreOrig(s); }
            public static void MoreOrig(Sim s) { } // receives ResortBuffetTable.ConsumeMoreFood
        }

        // ---- gnomenight ----

        static void ApplyGnomeNight()
        {
            if (sGnnAlarm == null || sGnnHour == null || sGnnStart == null || sGnnEnd == null || sGnnRetry == null || sGnnEngaged == null) { AppliedLog().Add("gnomenight: not found: a trickery field of MagicGnomeBase"); return; }
            Patch(typeof(MagicGnomeBase), "ScheduleTrickery", Type.EmptyTypes, typeof(GnnPlanHook), "PlanHook", "PlanOrig");
            Patch(typeof(MagicGnomeBase), "RescheduleTrickery", Type.EmptyTypes, typeof(GnnLaterHook), "LaterHook", "LaterOrig");
        }

        static float GnnLate(float hour) { return hour < 12f ? hour + 24f : hour; }

        static bool GnnAtNight(float hour)
        {
            float h = GnnLate(hour);
            return h >= GnnLate((float)sGnnStart.GetValue(null)) && h <= GnnLate((float)sGnnEnd.GetValue(null));
        }

        // EA notes in mCurrentTrickeryTime the night hour it chose, and moves the alarm only by the difference to the hour before. When the alarm stands at another hour, it
        // goes to the noted one, by the shorter way. This also brings back a gnome of an older save.
        static void GnnToNight(MagicGnomeBase g)
        {
            AlarmHandle a = (AlarmHandle)sGnnAlarm.GetValue(g);
            float left = g.GetTimeLeft(a, TimeUnit.Hours), want = (float)sGnnHour.GetValue(g);
            if (left <= 0f || !GnnAtNight(want)) return;
            float off = (want - SimClock.HoursPassedOfDay - left) % 24f;
            if (off > 12f) off -= 24f;
            if (off < -12f) off += 24f;
            if (off > -0.1f && off < 0.1f) return;
            left += off;
            if (left < 0.1f) left += 24f;
            g.SetNewAlarmTime(a, left, TimeUnit.Hours);
            PatchCounters()[kGnn + 3]++;
        }

        // A gnome that is carried, dragged or in use when its time comes. false = EA's own code (angry, not busy, switch off).
        static bool GnnBusy(MagicGnomeBase g)
        {
            int[] c = PatchCounters();
            try
            {
                if (g.IsAngry || !(bool)sGnnEngaged.GetValue(g, null)) return false;
                if (!ShortcutOn("gnomenight")) { c[kGnn]++; return false; }
                if (g.InInventory) GnnToNight(g);  // the alarm is a daily one: it comes again tomorrow by itself
                else
                {
                    float wait = (float)sGnnRetry.GetValue(null), hour = (SimClock.HoursPassedOfDay + wait) % 24f;
                    if (GnnAtNight(hour))
                    {
                        g.SetNewAlarmTime((AlarmHandle)sGnnAlarm.GetValue(g), wait, TimeUnit.Hours);
                        sGnnHour.SetValue(g, hour);
                    }
                    else g.ScheduleTrickery();  // EA's way when the night is over
                }
                c[kGnn + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGnn + 2]++; return false; }
        }

        static void GnnPlanned(MagicGnomeBase g)
        {
            try { if (!g.IsAngry && ShortcutOn("gnomenight")) GnnToNight(g); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGnn + 2]++; }
        }

        public class GnnPlanHook
        {
            public void PlanHook()
            {
                PlanOrig();
                GnnPlanned((MagicGnomeBase)(object)this);
            }
            public void PlanOrig() { } // receives MagicGnomeBase.ScheduleTrickery
        }

        public class GnnLaterHook
        {
            public void LaterHook() { if (!GnnBusy((MagicGnomeBase)(object)this)) LaterOrig(); }
            public void LaterOrig() { } // receives MagicGnomeBase.RescheduleTrickery
        }
    }
}
