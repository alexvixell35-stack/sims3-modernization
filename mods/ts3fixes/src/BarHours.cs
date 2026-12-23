using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Opening hours and the velvet ropes (docs/12274). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled and shipped XML]. Counters are would / fixed / errors.
    //
    //   werewolfhours  [115853-115855] the werewolf bar is closed at the hour its own sign gives, not two hours before
    //   bribekickedout [115856-115858] a Sim who was thrown out gets in after a paid bribe or a yes to "Ask to get in"
    //   jamstereohours [115859-115861] music on an instrument at night does not start the speakers outside their hours
    public static partial class Fixes
    {
        const int kBhrWolf = 115853, kBhrBribe = 115856, kBhrJam = 115859;
        const BindingFlags kBhrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sBhrHelpers = typeof(VenueFlowUtility).GetField("sVenueHelpers", kBhrAll);
        static readonly FieldInfo sBhrData = typeof(VenueFlowUtility).GetField("mData", kBhrAll);
        static readonly FieldInfo sBhrTemp = typeof(VelvetRopes).GetField("mTempSimDescriptionIDs", kBhrAll);
        static readonly FieldInfo sBhrOffers = typeof(VelvetRopes).GetField("mBribeDictionary", kBhrAll);
        static readonly FieldInfo sBhrPrice = typeof(VelvetRopes).GetField("mCurrentBribeAmount", kBhrAll);
        static readonly FieldInfo sBhrPlayers = typeof(StereoCommunity).GetField("mNumJammersInRoom", kBhrAll);
        static readonly string[] kBhrAlarms = { "mVenueOpenAlarm", "mVenueCloseAlarm", "mVenueStaggeredExitAlarm", "mRemindVenueGuestsToLeave", "mRemindVenueNpcGuestsToLeave", "mExtendedClosingTimeAlarm" };

        static bool BhrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BhrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static void BhrError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyBarHours()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sBhrPlayed.Clear(); };  // orders of the game played before
            if (ShortcutOn("werewolfhours") && sBhrData != null && sBhrHelpers != null)
            {
                Patch(typeof(VenueFlowUtility), "GetHourOpenFromData", Type.EmptyTypes, typeof(BhrOpenHook), "OpenHook", "OpenOrig");
                Patch(typeof(VenueFlowUtility), "GetHourClosedFromData", Type.EmptyTypes, typeof(BhrCloseHook), "CloseHook", "CloseOrig");
                try { BhrRestartHelpers(); } catch (Exception e) { BhrError("werewolfhours", kBhrWolf, e); }
            }
            if (ShortcutOn("bribekickedout") && sBhrTemp != null && sBhrOffers != null && sBhrPrice != null)
                Patch(typeof(VelvetRopes), "DoesSimHaveLimitedAccess", new Type[] { typeof(SimDescription) }, typeof(BhrRopesHook), "AccessHook", "AccessOrig");
            if (ShortcutOn("jamstereohours") && sBhrPlayers != null)
            {
                Patch(typeof(StereoCommunity), "RequestToggleEnable", new Type[] { typeof(bool), typeof(Lot), typeof(int), typeof(bool) }, typeof(BhrToggleHook), "ToggleHook", "ToggleOrig");
                Patch(typeof(StereoCommunity), "AutoTurnOnCommunityStereo", Type.EmptyTypes, typeof(BhrStartHook), "StartHook", "StartOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The bribe was paid: the bouncer has put the Sim on tonight's list, and the offer was enough (both are EA's own records).
        internal static bool BhrPaid(bool onList, int offer, int price) { return onList && price > 0 && offer >= price; }

        // The bouncer said yes after the throwing out: he was asked while the Sim had this many entries on the list, now there is one more.
        internal static bool BhrAskedIn(int entriesAtAsking, int entries) { return entriesAtAsking >= 0 && entries > entriesAtAsking; }

        // Speakers that were paused for a player on an instrument stay off afterwards: outside their hours, unless they were on before.
        internal static bool BhrStaysOff(bool onHours, bool played) { return !onHours && !played; }

        // ---- werewolfhours -----------------------------------------------------------------------------------------------

        // The hours of the bar table for this kind of place, as Lot.GetHoursOfOperation asks them: bar table first, venue table second.
        static bool BhrBarHours(MetaAutonomyTuning t, out float open, out float close)
        {
            open = close = 0f;
            Lot.MetaAutonomyType kind;
            Bartending.BarData bar;
            if (t == null || !ParserFunctions.TryParseEnum<Lot.MetaAutonomyType>(t.Type.ToString(), out kind, Lot.MetaAutonomyType.None) || kind == Lot.MetaAutonomyType.None) return false;
            if (!Bartending.TryGetBarData(kind, out bar) || bar == null || !bar.HasHours()) return false;
            open = bar.HourOpen; close = bar.HourClose;
            return open != t.HourOpen || close != t.HourClose;
        }

        // The helpers take their hours once, when the world starts. When the hooks come later than that (settings read at the first world
        // load), a helper with other hours starts again: EA's own Initialize, after its alarms are gone.
        static void BhrRestartHelpers()
        {
            float open, close;
            List<VenueFlowUtility> all = (List<VenueFlowUtility>)sBhrHelpers.GetValue(null);
            if (all == null) return;
            foreach (VenueFlowUtility v in all)
            {
                if (v == null || !BhrBarHours((MetaAutonomyTuning)sBhrData.GetValue(v), out open, out close)) continue;
                foreach (string n in kBhrAlarms)
                {
                    FieldInfo f = typeof(VenueFlowUtility).GetField(n, kBhrAll);
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)f.GetValue(v));
                    f.SetValue(v, AlarmHandle.kInvalidHandle);
                }
                v.Initialize();
                DiagLine("werewolfhours: " + ((MetaAutonomyTuning)sBhrData.GetValue(v)).Type + " started again with the hours of the bar, " + open + " to " + close);
            }
        }

        static bool BhrHour(object v, bool closing, out float hour)
        {
            hour = 0f;
            try
            {
                float open, close;
                if (!BhrBarHours((MetaAutonomyTuning)sBhrData.GetValue(v), out open, out close) || !BhrTry("werewolfhours", kBhrWolf)) return false;
                hour = closing ? close : open;
                BhrDone(true, kBhrWolf);
                return true;
            }
            catch (Exception e) { BhrError("werewolfhours", kBhrWolf, e); return false; }
        }

        public class BhrOpenHook
        {
            public float OpenHook()
            {
                float h;
                return BhrHour(this, false, out h) ? h : OpenOrig();
            }
            public float OpenOrig() { return 0f; }
        }

        public class BhrCloseHook
        {
            public float CloseHook()
            {
                float h;
                return BhrHour(this, true, out h) ? h : CloseOrig();
            }
            public float CloseOrig() { return 0f; }
        }

        // ---- bribekickedout ----------------------------------------------------------------------------------------------

        // Ropes and Sim -> { start of the moodlet, entries on the list }, noted while he asks the bouncer. In memory only.
        static readonly Dictionary<string, long[]> sBhrAsks = new Dictionary<string, long[]>();

        static bool BhrAsks(Sim who, Sim sim, Sim bouncer)
        {
            SocialInteractionA talk = who == null ? null : who.InteractionQueue.RunningInteraction as SocialInteractionA;
            SocialInteractionA.Definition d = talk == null ? null : talk.InteractionDefinition as SocialInteractionA.Definition;
            return d != null && d.ActionKey == "Bouncer Ask To Get In" && (talk.Actor == sim && talk.Target == bouncer || talk.Actor == bouncer && talk.Target == sim);
        }

        // EA's callback for a yes asks the ropes once more, gets the no, and then adds an entry. A no outside of the asking ends the note, so an
        // entry from sneaking in or from an earlier evening does not count.
        static bool BhrAsked(VelvetRopes ropes, Sim sim, int entries)
        {
            string key = ropes.ObjectId.Value + "/" + sim.SimDescription.SimDescriptionId;
            long since = sim.BuffManager.GetElement(BuffNames.KickedOut).mStartTime;
            long[] n;
            if (sBhrAsks.TryGetValue(key, out n) && n[0] == since && BhrAskedIn((int)n[1], entries)) return true;
            Sim bouncer = ropes.CurrentRole == null ? null : ropes.CurrentRole.SimInRole;
            if (bouncer != null && (BhrAsks(sim, sim, bouncer) || BhrAsks(bouncer, sim, bouncer))) sBhrAsks[key] = new long[] { since, entries };
            else sBhrAsks.Remove(key);
            return false;
        }

        public class BhrRopesHook
        {
            // EA refuses a Sim with the moodlet Kicked Out before it reads tonight's list, on which the bouncer puts him when he takes the money or says yes.
            public bool AccessHook(SimDescription sim)
            {
                bool may = AccessOrig(sim);
                if (may) return true;
                try
                {
                    if (sim.CreatedSim == null || !sim.CreatedSim.BuffManager.HasElement(BuffNames.KickedOut)) return false;
                    List<ulong> list = (List<ulong>)sBhrTemp.GetValue(this);
                    IDictionary offers = (IDictionary)sBhrOffers.GetValue(this);
                    ulong id = sim.SimDescriptionId;
                    int offer = offers != null && offers.Contains(id) ? Convert.ToInt32(offers[id]) : 0;
                    int entries = 0;
                    if (list != null) foreach (ulong one in list) if (one == id) entries++;
                    if (!BhrPaid(entries > 0, offer, Convert.ToInt32(sBhrPrice.GetValue(this))) && !BhrAsked((VelvetRopes)(object)this, sim.CreatedSim, entries)) return false;
                    if (!BhrTry("bribekickedout", kBhrBribe)) return false;
                    BhrDone(true, kBhrBribe);
                    return true;
                }
                catch (Exception e) { BhrError("bribekickedout", kBhrBribe, e); return false; }
            }
            public bool AccessOrig(SimDescription sim) { return false; }
        }

        // ---- jamstereohours ----------------------------------------------------------------------------------------------

        static bool sBhrReleasing;  // EA is starting the speakers again after a player on an instrument or a hired dancer
        static readonly List<ObjectGuid> sBhrPlayed = new List<ObjectGuid>();  // on outside their hours (the player's order) when they were paused

        static void BhrNote(bool enable, Lot lot, int roomId, bool userRequested)
        {
            foreach (StereoCommunity s in lot.GetObjects<StereoCommunity>())
            {
                if (roomId != -1 && s.RoomId != roomId) continue;
                bool paused = (int)sBhrPlayers.GetValue(s) > 0;
                if (!userRequested && (enable || paused)) continue;  // paused already: what was noted first counts
                sBhrPlayed.Remove(s.ObjectId);
                if (userRequested ? enable && paused : s.TurnedOn && !s.IsOnHours()) sBhrPlayed.Add(s.ObjectId);
            }
        }

        public class BhrToggleHook
        {
            public static void ToggleHook(bool enable, Lot lot, int roomId, bool userRequested)
            {
                bool was = sBhrReleasing;
                try
                {
                    try { if (lot != null && !lot.IsWorldLot) BhrNote(enable, lot, roomId, userRequested); }
                    catch (Exception e) { BhrError("jamstereohours", kBhrJam, e); }
                    sBhrReleasing = enable && !userRequested;
                    ToggleOrig(enable, lot, roomId, userRequested);
                }
                finally { sBhrReleasing = was; }
            }
            public static void ToggleOrig(bool enable, Lot lot, int roomId, bool userRequested) { }
        }

        public class BhrStartHook
        {
            public void StartHook()
            {
                if (sBhrReleasing)
                    try
                    {
                        StereoCommunity s = (StereoCommunity)(object)this;
                        if (!s.TurnedOn && s.InWorld && s.LotCurrent.IsCommunityLot && s.AutoTurnOnOffEnabled())
                        {
                            bool played = sBhrPlayed.Remove(s.ObjectId);
                            if (BhrStaysOff(s.IsOnHours(), played) && BhrTry("jamstereohours", kBhrJam)) { BhrDone(true, kBhrJam); return; }
                        }
                    }
                    catch (Exception e) { BhrError("jamstereohours", kBhrJam, e); }
                StartOrig();
            }
            public void StartOrig() { }
        }
    }
}
