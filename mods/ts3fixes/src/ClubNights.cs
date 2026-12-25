using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using AutonomyClass = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // An evening in a bar or a club (docs/10902). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   clubchoice    [96060-96062] a townie does not set out for a club whose ropes would turn him away; EA's weights decide among the other places
    //   stayout       [96063-96065] a Sim of the player does not go home by himself out of a group, a talk, or with a drink in his hand
    //   barline       [96066-96068] an order at the bar keeps its place in the line as long as the line moves
    //   groupglasses  [96069-96071] a drink for the group calls as many members as there are glasses
    //   brawlstaff    [96072-96074] the barkeeper and the bouncer do not run over to watch a bar fight
    //   jampicker     [96075-96077] "Invite to jam" takes several Sims at once
    public static partial class Fixes
    {
        const int kClbChoice = 96060, kClbStay = 96063, kClbLine = 96066, kClbGlass = 96069, kClbFight = 96072, kClbJam = 96075;
        const BindingFlags kClbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ClbDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ClbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ClbDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ClbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        public static List<Sim> sClbTest = new List<Sim>();  // forced repros: these NPCs count as Sims of the player
        static bool ClbPlayer(Sim s) { return s != null && !s.HasBeenDestroyed && (s.IsSelectable || sClbTest.Contains(s)); }

        static readonly Type sClbInvite = typeof(BandInstrument).GetNestedType("InviteToJoin", kClbAll), sClbInviteDef = sClbInvite == null ? null : sClbInvite.GetNestedType("Definition", kClbAll);
        static readonly FieldInfo sClbLine = typeof(BarAdvanced).GetField("mInteractions", kClbAll), sClbOuter = typeof(VelvetRopes).GetField("mAreRopesOutside", kClbAll), sClbVip = typeof(VelvetRopes).GetField("mConnectsToVIPRoom", kClbAll),
            sClbLevel = typeof(VelvetRopes).GetField("mCurrentAccessLevel", kClbAll);
        static readonly MethodInfo sClbAccess = typeof(VelvetRopes).GetMethod("DoesSimHaveLimitedAccess", kClbAll);

        static void ApplyClubNights()
        {
            if (ShortcutOn("clubchoice") && ClbHave("clubchoice", sClbOuter, "VelvetRopes.mAreRopesOutside") && ClbHave("clubchoice", sClbVip, "VelvetRopes.mConnectsToVIPRoom")
                && ClbHave("clubchoice", sClbLevel, "VelvetRopes.mCurrentAccessLevel") && ClbHave("clubchoice", sClbAccess, "VelvetRopes.DoesSimHaveLimitedAccess"))
            {
                Patch(typeof(VisitCommunityLot), "SharedVisitTests", new Type[] { typeof(Sim), typeof(Lot), typeof(bool) }, typeof(ClbVisitHook), "VisitHook", "VisitOrig");
                World.OnWorldLoadFinishedEventHandler -= ClbWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += ClbWorldLoaded;
                World.OnWorldQuitEventHandler -= ClbWorldQuit;
                World.OnWorldQuitEventHandler += ClbWorldQuit;
            }
            if (ShortcutOn("stayout"))
                Patch(typeof(Lot), "SelectableSimsCanGoHomeAutonomously", new Type[] { typeof(Sim) }, typeof(ClbStayHook), "StayHook", "StayOrig");
            if (ShortcutOn("barline") && ClbHave("barline", sClbLine, "BarAdvanced.mInteractions"))
                Patch(typeof(BarAdvanced), "EnqueueInteractionAndWait", new Type[] { typeof(BarAdvanced.BarInteraction), typeof(float) }, typeof(ClbLineHook), "LineHook", "LineOrig");
            if (ShortcutOn("groupglasses"))
                Patch(typeof(InteractionQueue), "AddNextIfPossible", new Type[] { typeof(InteractionInstance) }, typeof(ClbGlassHook), "GlassHook", "GlassOrig");
            if (ShortcutOn("brawlstaff"))
                Patch(typeof(BarBrawlSituation.BarBrawlJig), "OnReact", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(ClbFightHook), "FightHook", "FightOrig");
            if (ShortcutOn("jampicker") && ClbHave("jampicker", sClbInviteDef, "BandInstrument+InviteToJoin+Definition"))
            {
                Patch(sClbInviteDef, "PopulatePieMenuPicker", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(List<ObjectPicker.TabInfo>).MakeByRefType(), typeof(List<ObjectPicker.HeaderInfo>).MakeByRefType(), typeof(int).MakeByRefType() }, typeof(ClbPickHook), "PickHook", "PickOrig");
                Patch(sClbInvite, "Run", Type.EmptyTypes, typeof(ClbInviteHook), "InviteHook", "InviteOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this Sim turned away at the outer ropes? Staff and owners always pass. When nobody in town may enter, EA's choice stays.
        internal static bool ClbRefused(bool staff, bool owner, bool onTheList, int fitting) { return !staff && !owner && !onTheList && fitting > 0; }

        // Does he stay out? EA would let him go; a low need still sends him home.
        internal static bool ClbStays(bool need, bool group, bool talks, bool drink) { return !need && (group || talks || drink); }

        // Does he give up the line? EA counts from the moment he joined it, with the switch it counts from the last step forward.
        internal static bool ClbGivesUp(bool on, float sinceStart, float sinceStep, float patience) { return (on ? sinceStep : sinceStart) > patience; }

        // Is one more member called to the tray? One glass is the buyer's.
        internal static bool ClbCalls(int glasses, int called) { return called < glasses - 1; }

        // ---- clubchoice --------------------------------------------------------------------------------------------------
        // The test runs for every autonomous Sim and every lot, also on the scoring worker thread (docs/128): it only reads one table, which is
        // made once an hour and then replaced as a whole. simler90's core mod lets such guests try a bribe or the back way; with it installed
        // the table stays empty.

        static Dictionary<ulong, Dictionary<ulong, bool>> sClbNo;  // club -> Sims it turns away
        static bool sClbOn;
        static AlarmHandle sClbAlarm = AlarmHandle.kInvalidHandle;
        delegate bool ClbAccessFn(SimDescription sim);

        static void ClbWorldLoaded(object sender, EventArgs e)
        {
            AlarmManager.Global.RemoveAlarm(sClbAlarm);
            sClbAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, ClbTable, 1f, TimeUnit.Hours, "ts3fixes: who may enter which club", AlarmType.NeverPersisted, null);
        }

        static void ClbWorldQuit(object sender, EventArgs e) { sClbNo = null; sClbAlarm = AlarmHandle.kInvalidHandle; }

        static bool ClbSimler()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "simler90Extras") return true;
            return false;
        }

        // The outer ropes that let only some people in. null: somebody who is on no list can get in too, or there are none.
        static List<ClbAccessFn> ClbDoors(Lot l)
        {
            List<ClbAccessFn> doors = null;
            foreach (VelvetRopes r in l.GetObjects<VelvetRopes>())
            {
                if (!(bool)sClbOuter.GetValue(r) || (bool)sClbVip.GetValue(r)) continue;
                int level = Convert.ToInt32(sClbLevel.GetValue(r));
                if (level == 0) return null;
                if (doors == null) doors = new List<ClbAccessFn>();
                if (level == 1) doors.Add((ClbAccessFn)Bind(typeof(ClbAccessFn), r, sClbAccess));  // EA's rule: level, kind, guest list, disgrace, thrown out
            }
            return doors;
        }

        public static void ClbTable()
        {
            try
            {
                sClbOn = ShortcutOn("clubchoice");
                Dictionary<ulong, Dictionary<ulong, bool>> all = new Dictionary<ulong, Dictionary<ulong, bool>>(new VmIdComparer());
                if (sClbTest.Count > 0 || !ClbSimler())
                    foreach (Lot l in LotManager.AllLots)
                    {
                        List<ClbAccessFn> doors = l != null && l.IsCommunityLot && !l.IsWorldLot ? ClbDoors(l) : null;
                        if (doors == null) continue;
                        List<Sim> out_ = new List<Sim>();
                        int fit = 0;
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        {
                            if (s == null || s.HasBeenDestroyed || s.IsSelectable || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.Household == null) continue;
                            bool staff = s.SimDescription.HasActiveRole || s.Service != null;
                            bool owner = s.Household.RealEstateManager != null && s.Household.RealEstateManager.FindProperty(l) != null, listed = false;
                            foreach (ClbAccessFn d in doors) if (d(s.SimDescription)) { listed = true; break; }
                            if (!staff && (owner || listed)) fit++;
                            if (ClbRefused(staff, owner, listed, 1)) out_.Add(s);
                        }
                        if (fit == 0) continue;  // nobody would come at all: EA's choice
                        Dictionary<ulong, bool> no = new Dictionary<ulong, bool>(new VmIdComparer());
                        foreach (Sim s in out_) no[s.SimDescription.SimDescriptionId] = true;
                        all[l.LotId] = no;
                    }
                sClbNo = all;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClbChoice + 2]++; }
        }

        public class ClbVisitHook
        {
            public static bool VisitHook(Sim a, Lot target, bool isAutonomous)
            {
                bool r = VisitOrig(a, target, isAutonomous);
                Dictionary<ulong, Dictionary<ulong, bool>> all = sClbNo;
                Dictionary<ulong, bool> no;
                if (!r || !isAutonomous || all == null || all.Count == 0 || a == null || target == null || a.SimDescription == null || !all.TryGetValue(target.LotId, out no) || !no.ContainsKey(a.SimDescription.SimDescriptionId)) return r;
                if (OnWorker()) return !sClbOn;  // no counters there
                if (a.IsSelectable || a.GetSituationOfType<GroupingSituation>() != null || !ClbTry("clubchoice", kClbChoice)) return r;  // a friend who may enter takes him in
                PatchCounters()[kClbChoice + 1]++;
                return false;
            }
            public static bool VisitOrig(Sim a, Lot target, bool isAutonomous) { return false; }
        }

        // ---- stayout -----------------------------------------------------------------------------------------------------

        // A vampire has thirst and a robot a battery instead: a need he does not have reads 0, and that is under EA's 5 for hunger.
        static bool ClbLow(Sim s, CommodityKind need, float limit) { return s.Motives.HasMotive(need) && s.Motives.GetValue(need) < limit; }

        // The needs for which EA sends him home after a shorter time.
        static bool ClbNeed(Sim s)
        {
            if (ClbLow(s, CommodityKind.Hunger, AutonomyClass.HungerThresholdForGoingHome) || ClbLow(s, CommodityKind.VampireThirst, AutonomyClass.HungerThresholdForGoingHome) || ClbLow(s, CommodityKind.Energy, AutonomyClass.EnergyThresholdForGoingHome)
                || ClbLow(s, CommodityKind.BatteryPower, AutonomyClass.EnergyThresholdForGoingHome) || ClbLow(s, CommodityKind.Bladder, AutonomyClass.BladderThresholdForGoingHome)) return true;
            if (!GameUtils.IsInstalled(ProductVersion.EP8)) return false;
            float t = s.Motives.GetValue(CommodityKind.Temperature);
            return t < AutonomyClass.SimTemperatureColdThresholdForGoingHome || t > AutonomyClass.SimTemperatureHotThresholdForGoingHome;
        }

        // A group the player is leading: somebody in it who is here has had an order within EA's own two hours.
        static bool ClbGroup(Sim s)
        {
            GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
            if (g == null) return false;
            float now = SimClock.ElapsedTime(TimeUnit.Hours);
            foreach (Sim m in g.Participants) if (m != s && ClbPlayer(m) && m.LotCurrent == s.LotCurrent && now - m.TimeOfLastUserDirectedAction < Lot.kTimeToWaitForInstructions) return true;
            return false;
        }

        public class ClbStayHook
        {
            public bool StayHook(Sim sim)
            {
                bool r = StayOrig(sim);
                try
                {
                    if (!r || sim == null || !ClbStays(ClbNeed(sim), ClbGroup(sim), sim.Conversation != null && sim.Conversation.NumMembers > 1, sim.GetObjectInRightHand() is IGlass) || !ClbTry("stayout", kClbStay)) return r;
                    PatchCounters()[kClbStay + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClbStay + 2]++; }
                return r;
            }
            public bool StayOrig(Sim sim) { return false; }
        }

        // ---- barline -----------------------------------------------------------------------------------------------------

        public class ClbLineHook
        {
            // EA's loop, with the patience counted from the last step forward. Only for an order the player gave.
            public bool LineHook(BarAdvanced.BarInteraction interaction, float giveupTime)
            {
                if (interaction == null || interaction.Autonomous || !ClbPlayer(interaction.InstanceActor)) return LineOrig(interaction, giveupTime);
                BarAdvanced bar = (BarAdvanced)(object)this;
                List<BarAdvanced.BarInteraction> line = (List<BarAdvanced.BarInteraction>)sClbLine.GetValue(bar);
                float start = SimClock.ElapsedTime(TimeUnit.Minutes), step = start;
                int at = line.Count;
                bool longer = false;
                line.Add(interaction);
                while (!interaction.InstanceActor.HasExitReason())
                {
                    int i = line.IndexOf(interaction);
                    float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                    if (i < at) { at = i; step = now; }
                    Sim b = bar.Bartender;
                    if (i == 0 && b != null && !b.Posture.HasBeenCanceled)
                    {
                        InteractionInstance serve = interaction.CreateBartenderInteractionInstance(b);
                        serve.LinkedInteractionInstance = interaction;
                        return b.InteractionQueue.Add(serve);
                    }
                    bool on = ShortcutOn("barline");
                    if (now - start > giveupTime && now - step <= giveupTime && !longer)
                    {
                        longer = true;  // here EA gives up
                        PatchCounters()[on ? kClbLine + 1 : kClbLine]++;
                    }
                    if (ClbGivesUp(on, now - start, now - step, giveupTime))
                    {
                        interaction.InstanceActor.AddExitReason(ExitReason.FailedToStart);
                        break;
                    }
                    Simulator.Sleep(0u);
                }
                line.Remove(interaction);
                return false;
            }
            public bool LineOrig(BarAdvanced.BarInteraction interaction, float giveupTime) { return false; }
        }

        // ---- groupglasses ------------------------------------------------------------------------------------------------

        // The tray has four places, but every member of the group is called; the ones who find no glass turn round again.
        static bool ClbNoGlass(InteractionInstance entry)
        {
            BarAdvanced.WaitForOrderedDrink w = entry as BarAdvanced.WaitForOrderedDrink;
            Sim buyer = w != null ? w.Target : null;
            BarAdvanced.WaitWithOrderedDrink tray = buyer != null ? buyer.CurrentInteraction as BarAdvanced.WaitWithOrderedDrink : null;
            if (tray == null || tray.SimOrderingADrinkFor != null || tray.Target == null) return false;
            int called = 0;
            GroupingSituation g = buyer.GetSituationOfType<GroupingSituation>();
            if (g != null)
                foreach (Sim m in g.Participants)
                    if (m != buyer && m.InteractionQueue != null)
                        foreach (InteractionInstance i in m.InteractionQueue.InteractionList) if (i is BarAdvanced.WaitForOrderedDrink && i.Target == buyer && !i.Cancelled) { called++; break; }
            return !ClbCalls(tray.Target.GetContainedObjectList<IGlass>(tray.Target.GetContainmentSlots()).Count, called);
        }

        public class ClbGlassHook
        {
            public bool GlassHook(InteractionInstance instance)
            {
                try
                {
                    if (instance is BarAdvanced.WaitForOrderedDrink && ClbNoGlass(instance) && ClbTry("groupglasses", kClbGlass))
                    {
                        PatchCounters()[kClbGlass + 1]++;
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClbGlass + 2]++; }
                return GlassOrig(instance);
            }
            public bool GlassOrig(InteractionInstance instance) { return false; }
        }

        // ---- brawlstaff --------------------------------------------------------------------------------------------------

        // EA marks the one who tends the bar and the bouncer "does not react" and asks for that mark everywhere but here.
        public class ClbFightHook
        {
            public void FightHook(Sim actor, ReactionBroadcaster broadcaster)
            {
                try
                {
                    if (actor != null && !actor.CanIndividualSimReact && ClbTry("brawlstaff", kClbFight))
                    {
                        PatchCounters()[kClbFight + 1]++;
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClbFight + 2]++; }
                FightOrig(actor, broadcaster);
            }
            public void FightOrig(Sim actor, ReactionBroadcaster broadcaster) { }
        }

        // ---- jampicker ---------------------------------------------------------------------------------------------------

        static int ClbPlaces(IGameObject o)
        {
            BandInstrument b = o as BandInstrument;
            return JamController.kMaxJammers - (b != null && b.JamController != null ? b.JamController.NumJammers : 1);
        }

        public class ClbPickHook
        {
            public void PickHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                PickOrig(ref parameters, out listObjs, out headers, out NumSelectableRows);
                try
                {
                    int places = ClbPlaces(parameters.Target);
                    if (NumSelectableRows != 1 || places < 2 || !ClbTry("jampicker", kClbJam)) return;
                    NumSelectableRows = places;
                    PatchCounters()[kClbJam + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClbJam + 2]++; }
            }
            public void PickOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows) { listObjs = null; headers = null; NumSelectableRows = 0; }
        }

        public class ClbInviteHook
        {
            public bool InviteHook()
            {
                bool r = InviteOrig();  // the first one
                try
                {
                    InteractionInstance me = (InteractionInstance)(object)this;
                    Sim a = me.InstanceActor;
                    List<object> who = me.SelectedObjects;
                    if (who == null || who.Count < 2 || a == null || !ShortcutOn("jampicker")) return r;
                    int places = ClbPlaces(me.Target) - 1;
                    for (int i = 1; i < who.Count && places > 0; i++)
                    {
                        SimDescription d = who[i] as SimDescription;
                        if (d == null || d.CreatedSim != null && d.CreatedSim.CurrentInteraction is GoHome) continue;  // EA's test
                        BandInstrumentSituation.JoinJamSessionInProgress(a, d, a.LotCurrent);
                        places--;
                        r = true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClbJam + 2]++; }
                return r;
            }
            public bool InviteOrig() { return false; }
        }
    }
}
