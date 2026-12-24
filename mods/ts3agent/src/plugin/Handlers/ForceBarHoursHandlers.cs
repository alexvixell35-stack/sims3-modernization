using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12274 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceBarHours()
        {
            Dispatcher.Register("werewolfhours_force", delegate (Args a) { return FbjRun(a, 0); });
            Dispatcher.Register("bribekickedout_force", delegate (Args a) { return FbjRun(a, 1); });
            Dispatcher.Register("jamstereohours_force", delegate (Args a) { return FbjRun(a, 2); });
        }

        static readonly string[] kFbjSwitch = { "werewolfhours", "bribekickedout", "jamstereohours" };
        static readonly string[] kFbjAlarms = { "mVenueOpenAlarm", "mVenueCloseAlarm", "mVenueStaggeredExitAlarm", "mRemindVenueGuestsToLeave", "mRemindVenueNpcGuestsToLeave", "mExtendedClosingTimeAlarm" };
        const int kFbjFirstSlot = 115853;
        const BindingFlags kFbjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        static int[] sFbjBase;
        static bool sFbjSet, sFbjBug;
        static string sFbjWhat;
        static VenueFlowUtility sFbjHelper;
        static bool sFbjRestarted;
        static Sim sFbjSim, sFbjBouncer;
        static VelvetRopes sFbjRopes;
        static bool sFbjKicked, sFbjProud;
        static int sFbjPaid;
        static Lot sFbjLot;
        static readonly List<StereoCommunity> sFbjStereos = new List<StereoCommunity>();
        static readonly List<object[]> sFbjOld = new List<object[]>();  // per stereo: on hour, off hour, players, wanted by the user, on

        static object FbjGet(object o, Type t, string f) { return t.GetField(f, kFbjAll).GetValue(o); }
        static void FbjPut(object o, Type t, string f, object v) { t.GetField(f, kFbjAll).SetValue(o, v); }
        static Exception FbjStop(string s) { return new McpException("setup: " + s); }

        static object FbjRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbjSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbjUndo(); sFbjSet = true; if (part != 1) FbjSetup(part); return r; }  // bribekickedout: all in trigger, the test Sims do not stand still
            if (op == "undo") { r["undone"] = sFbjSet; FbjUndo(); return r; }
            if (!sFbjSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int ws = kFbjFirstSlot + 3 * part;
            if (c == null || c.Length <= ws + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFbjBase = (int[])c.Clone();
                if (part == 0) FbjHours(); else if (part == 1) { FbjSetup(1); FbjBribe(); } else FbjJam();
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbjBase == null || sFbjWhat == null) throw new McpException(sw + "_force: run op trigger before read");
            int would = c[ws] - sFbjBase[ws], fixd = c[ws + 1] - sFbjBase[ws + 1], err = c[ws + 2] - sFbjBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFbjBug ? "BROKEN" : fixd > 0 && would == 0 && !sFbjBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFbjWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbjSetup(int part)
        {
            if (part == 0)
            {
                foreach (VenueFlowUtility v in (List<VenueFlowUtility>)FbjGet(null, typeof(VenueFlowUtility), "sVenueHelpers"))
                    if (((MetaAutonomyTuning)FbjGet(v, typeof(VenueFlowUtility), "mData")).Type == MetaAutonomyVenueType.WerewolfBar) sFbjHelper = v;
                if (sFbjHelper == null) throw FbjStop("no closing helper for the werewolf bar (Supernatural is not installed)");
                return;
            }
            if (part == 1)
            {
                foreach (Sim s in Household.ActiveHousehold.Sims)
                    if (sFbjSim == null && s.InWorld && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.HasActiveRole && !s.BuffManager.HasElement(BuffNames.KickedOut) && !s.TraitManager.HasElement(TraitNames.AlwaysOnTheList)) sFbjSim = s;
                if (sFbjSim == null) throw FbjStop("no grown Sim of the household for the test");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (sFbjBouncer == null && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && s.LotCurrent.IsCommunityLot && !s.LotCurrent.IsWorldLot
                        && Household.ActiveHousehold.RealEstateManager.FindProperty(s.LotCurrent) == null) sFbjBouncer = s;
                if (sFbjBouncer == null) throw FbjStop("no grown NPC on a community lot");
                // by its resource key: the ropes are not found by a name
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A11C, 0x319E4F1D, 0x28000000)) as GameObject;
                sFbjRopes = g as VelvetRopes;
                if (sFbjRopes == null) { if (g != null) g.Destroy(); throw FbjStop("Late Night's velvet ropes could not be made"); }
                sFbjRopes.SetPosition(sFbjBouncer.Position);
                sFbjRopes.AddToWorld();
                return;
            }
            foreach (StereoCommunity s in Sims3.Gameplay.Queries.GetObjects<StereoCommunity>())
                if (sFbjLot == null && s.InWorld && s.LotCurrent != null && s.LotCurrent.IsCommunityLot && !s.LotCurrent.IsWorldLot && (int)FbjGet(s, typeof(StereoCommunity), "mNumJammersInRoom") == 0) sFbjLot = s.LotCurrent;
            if (sFbjLot == null) throw FbjStop("no community lot with community speakers");
            foreach (StereoCommunity s in sFbjLot.GetObjects<StereoCommunity>())
            {
                Type t = typeof(StereoCommunity);
                sFbjStereos.Add(s);
                sFbjOld.Add(new object[] { FbjGet(s, t, "mOnHour"), FbjGet(s, t, "mOffHour"), FbjGet(s, t, "mNumJammersInRoom"), FbjGet(s, t, "mUserHasAutoEnabled"), s.TurnedOn });
                FbjPut(s, t, "mNumJammersInRoom", 0);
                FbjPut(s, t, "mUserHasAutoEnabled", true);
                if (s.TurnedOn) s.TurnOff();
            }
        }

        // The alarms of this helper are set again by EA's own Initialize; its closing hour is read from the alarm.
        static float FbjClosingHour()
        {
            foreach (string n in kFbjAlarms)
            {
                AlarmManager.Global.RemoveAlarm((AlarmHandle)FbjGet(sFbjHelper, typeof(VenueFlowUtility), n));
                FbjPut(sFbjHelper, typeof(VenueFlowUtility), n, AlarmHandle.kInvalidHandle);
            }
            sFbjHelper.Initialize();
            float left = AlarmManager.Global.GetTimeLeft((AlarmHandle)FbjGet(sFbjHelper, typeof(VenueFlowUtility), "mVenueCloseAlarm"), TimeUnit.Hours);
            return (float)Math.Round((SimClock.HoursPassedOfDay + left) % 24f, 1) % 24f;
        }

        static void FbjHours()
        {
            Bartending.BarData bar;
            if (!Bartending.TryGetBarData(Lot.MetaAutonomyType.WerewolfBar, out bar) || !bar.HasHours()) throw FbjStop("no bar hours for the werewolf bar");
            sFbjRestarted = true;
            float closes = FbjClosingHour();
            sFbjBug = Math.Abs(closes - bar.HourClose) > 0.15f;
            sFbjWhat = "the werewolf bar is emptied at " + closes + ", its sign says open until " + bar.HourClose;
        }

        static void FbjBribe()
        {
            Type t = typeof(VelvetRopes);
            FieldInfo offers = t.GetField("mBribeDictionary", kFbjAll), price = t.GetField("mCurrentBribeAmount", kFbjAll), level = t.GetField("mCurrentAccessLevel", kFbjAll);
            // SIMULATED: ropes and bouncer count as on the lot he was found on, for this command only; nobody walks.
            FieldInfo where = typeof(GameObject).GetField("mLotCurrent", kFbjAll);
            Lot lot = sFbjBouncer.LotCurrent;
            object ropesWere = where.GetValue(sFbjRopes), bouncerWas = where.GetValue(sFbjBouncer);
            Bouncer role = (Bouncer)Activator.CreateInstance(typeof(Bouncer), true);
            FbjPut(role, typeof(Role), "mSim", sFbjBouncer.SimDescription);
            FbjPut(role, typeof(Role), "mType", Role.RoleType.Bouncer);
            FbjPut(role, typeof(Role), "mIsActive", true);
            FbjPut(role, typeof(Role), "mRoleGivingObject", sFbjRopes);
            level.SetValue(sFbjRopes, Enum.Parse(level.FieldType, "Limited"));
            price.SetValue(sFbjRopes, Enum.Parse(price.FieldType, "Low"));
            FbjPut(sFbjRopes, t, "mMinimumCelebLevel", 99u);  // nobody gets in by his stars
            SimDescription d = sFbjSim.SimDescription;
            sFbjProud = !sFbjSim.BuffManager.HasElement(BuffNames.FightThePower);
            sFbjKicked = true;
            sFbjSim.BuffManager.AddElement(BuffNames.KickedOut, Origin.FromMeanBouncer);
            if (!sFbjSim.BuffManager.HasElement(BuffNames.KickedOut)) throw FbjStop("the Sim did not take the moodlet Kicked Out");
            sFbjBouncer.SimDescription.AssignedRole = role;
            FbjPut(sFbjRopes, t, "mCurrentRole", role);
            try
            {
                where.SetValue(sFbjRopes, lot);
                where.SetValue(sFbjBouncer, lot);
                if (!sFbjRopes.IsBouncerAvailable()) throw FbjStop("the bouncer does not count as there");
                if (sFbjRopes.CanSimEnter(d, false)) throw FbjStop("the Sim may enter without a bribe");
                IDictionary table = (IDictionary)Activator.CreateInstance(offers.FieldType);
                table.Add(d.SimDescriptionId, Enum.Parse(price.FieldType, "Low"));
                offers.SetValue(sFbjRopes, table);
                int before = sFbjSim.FamilyFunds;
                SocialCallback.BouncerBribeSuccess(sFbjSim, sFbjBouncer, "", null, null);
                sFbjSim.InteractionQueue.CancelAllInteractions();
                sFbjPaid = before - sFbjSim.FamilyFunds;
                if (sFbjPaid <= 0) throw FbjStop("the bribe was not paid (too little money in the household)");
                bool may = sFbjRopes.CanSimEnter(d, false);
                sFbjSim.BuffManager.RemoveElement(BuffNames.KickedOut);
                if (!sFbjRopes.CanSimEnter(d, false)) throw new McpException("control: a Sim who was not thrown out is refused after the bribe");
                bool asked = FbjAsk(d);
                if (may != asked) throw new McpException("only one of the two: in after the bribe " + may + ", in after a yes to asking " + asked);
                sFbjBug = !may;
                sFbjWhat = "thrown out, bribe of " + sFbjPaid + " taken, still refused at the ropes " + sFbjBug + ", still refused after a yes to asking " + !asked;
            }
            finally
            {
                where.SetValue(sFbjRopes, ropesWere);
                where.SetValue(sFbjBouncer, bouncerWas);
                sFbjBouncer.SimDescription.AssignedRole = null;
                FbjPut(sFbjRopes, t, "mCurrentRole", null);
            }
        }

        // Thrown out again, then the bouncer says yes to "Ask to get in": EA's own callback, with that social as the running one.
        static bool FbjAsk(SimDescription d)
        {
            sFbjRopes.NightlyCleanUp();
            sFbjSim.BuffManager.AddElement(BuffNames.KickedOut, Origin.FromMeanBouncer);
            if (!sFbjSim.BuffManager.HasElement(BuffNames.KickedOut)) throw FbjStop("the Sim did not take the moodlet Kicked Out again");
            sFbjRopes.AddSimToTempList(d.SimDescriptionId);  // what sneaking in and an earlier evening leave behind
            if (sFbjRopes.CanSimEnter(d, false)) throw new McpException("control: an entry on the list without asking lets the Sim in");
            SocialInteractionA talk = (SocialInteractionA)new SocialInteractionA.Definition("Bouncer Ask To Get In", new string[0], null, false).CreateInstance(sFbjBouncer, sFbjSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            talk.ActorWinsFight = false;  // the bouncer is the one who was asked
            sFbjSim.InteractionQueue.PushRunningInteraction(talk);
            try { SocialCallback.BouncerAskToGetInSuccess(sFbjSim, sFbjBouncer, "", null, talk); }
            finally { sFbjSim.InteractionQueue.PopRunningInteraction(talk); }
            sFbjSim.InteractionQueue.CancelAllInteractions();
            return sFbjRopes.CanSimEnter(d, false);
        }

        // Moves the hours of the speakers so that now is inside or outside them, pauses them as for a player on an instrument, and releases them.
        static bool FbjPlays(bool inHours, bool onBefore)
        {
            float now = SimClock.HoursPassedOfDay;
            foreach (StereoCommunity s in sFbjStereos)
            {
                FbjPut(s, typeof(StereoCommunity), "mOnHour", (now + (inHours ? 23f : 2f)) % 24f);
                FbjPut(s, typeof(StereoCommunity), "mOffHour", (now + (inHours ? 1f : 23f)) % 24f);
                if (s.TurnedOn) s.TurnOff();
                if (onBefore) s.AutoTurnOnCommunityStereo();
                if (s.TurnedOn != onBefore || s.IsOnHours() != inHours) throw FbjStop("the speakers do not follow (on " + s.TurnedOn + ", in hours " + s.IsOnHours() + ")");
            }
            StereoCommunity.RequestDisableOnCommunityLot(sFbjLot);
            bool silent = true, plays = false;
            foreach (StereoCommunity s in sFbjStereos) if (s.TurnedOn) silent = false;
            StereoCommunity.RequestEnableOnCommunityLot(sFbjLot);
            foreach (StereoCommunity s in sFbjStereos) if (s.TurnedOn) plays = true;
            if (!silent) throw new McpException("control: the speakers play on beside the instrument");
            return plays;
        }

        static void FbjJam()
        {
            if (!FbjPlays(true, true)) throw new McpException("control: inside their hours the speakers do not start again");
            if (!FbjPlays(false, true)) throw new McpException("control: speakers that were on at night by an order do not start again");
            sFbjBug = FbjPlays(false, false);
            sFbjWhat = "an instrument was played outside the hours of the speakers, they start afterwards " + sFbjBug;
        }

        static void FbjUndo()
        {
            if (sFbjHelper != null && sFbjRestarted) FbjClosingHour();  // the hour of the switch as it is now
            if (sFbjSim != null && !sFbjSim.HasBeenDestroyed)
            {
                if (sFbjKicked) sFbjSim.BuffManager.RemoveElement(BuffNames.KickedOut);
                if (sFbjProud) sFbjSim.BuffManager.RemoveElement(BuffNames.FightThePower);
                if (sFbjPaid > 0) sFbjSim.ModifyFunds(sFbjPaid);
            }
            if (sFbjRopes != null && !sFbjRopes.HasBeenDestroyed) sFbjRopes.Destroy();
            for (int i = 0; i < sFbjStereos.Count; i++)
            {
                StereoCommunity s = sFbjStereos[i];
                object[] o = sFbjOld[i];
                if (s == null || s.HasBeenDestroyed) continue;
                Type t = typeof(StereoCommunity);
                if (s.TurnedOn) s.TurnOff();
                FbjPut(s, t, "mOnHour", o[0]); FbjPut(s, t, "mOffHour", o[1]); FbjPut(s, t, "mNumJammersInRoom", 0); FbjPut(s, t, "mUserHasAutoEnabled", true);
                if ((bool)o[4]) s.AutoTurnOnCommunityStereo();
                FbjPut(s, t, "mNumJammersInRoom", o[2]); FbjPut(s, t, "mUserHasAutoEnabled", o[3]);
            }
            sFbjStereos.Clear(); sFbjOld.Clear();
            sFbjHelper = null; sFbjSim = sFbjBouncer = null; sFbjRopes = null; sFbjLot = null; sFbjWhat = null; sFbjBase = null;
            sFbjPaid = 0;
            sFbjSet = sFbjBug = sFbjRestarted = sFbjKicked = sFbjProud = false;
        }
    }
}
