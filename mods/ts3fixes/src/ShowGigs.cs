using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.HUD;

namespace Ts3Fixes
{
    // Gigs of singers, magicians and acrobats (docs/8601). Eight switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   steadygigowner   [73030-73032] a steady gig belongs to the proprietor of its venue, also after a new one took over
    //   steadygigvenue   [73033-73035] a steady gig whose venue is gone is dropped at the load
    //   steadygigday     [73036-73038] a steady gig is booked for the day the show began, not the day it ended
    //   steadygigskip    [73039-73041] a SimFest or a show about to start skips a steady gig for that day, it does not end it
    //   steadygigtime    [73042-73044] the schedule shows the half hour of a steady gig
    //   gigoldalarm      [73045-73047] the alarms of a cancelled gig do not start the next gig of that day hours early
    //   stagelayoutown   [73048-73050] every performer keeps saved stage set-ups of their own
    //   gigtravelkeep    [73051-73053] steady gigs survive a trip
    public static partial class Fixes
    {
        const int kSgsOwner = 73030, kSgsVenue = 73033, kSgsDay = 73036, kSgsSkip = 73039, kSgsTime = 73042, kSgsAlarm = 73045, kSgsLayout = 73048, kSgsTrip = 73051;
        const BindingFlags kSgsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SgsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SgsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SgsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SgsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSgsGigs = typeof(PerformanceCareer).GetField("mSteadyGigs", kSgsAll), sSgsLayouts = typeof(PerformanceCareer).GetField("mStageLayouts", kSgsAll);
        static readonly FieldInfo sSgsLead = typeof(Occupation).GetField("kHoursBeforeAutonomyPushesToGoWork", kSgsAll), sSgsForce = typeof(PerformanceCareer).GetField("kForceStartGigMinutes", kSgsAll);
        static readonly uint sSgsTripId = ResourceUtils.HashString32("ts3fixes.PerformanceCareer.SteadyGigs");
        // steady gigs of Sims who are away, so that the way home can still name them (not kept over a save made abroad)
        static readonly Dictionary<ulong, string> sSgsAway = new Dictionary<ulong, string>();

        static void ApplyShowGigs()
        {
            bool gigs = sSgsGigs != null;
            if (ShortcutOn("steadygigowner") && SgsHave("steadygigowner", sSgsGigs, "PerformanceCareer.mSteadyGigs"))
                Patch(typeof(PerformanceCareer), "TryToGetSteadyGigOwnedBySim", new Type[] { typeof(Sim) }, typeof(SgsOwnerHook), "OwnerHook", "OwnerOrig");
            if (ShortcutOn("steadygigday") && SgsHave("steadygigday", sSgsGigs, "PerformanceCareer.mSteadyGigs"))
                Patch(typeof(PerformanceCareer), "CompletedShowCallback", new Type[] { typeof(PerformanceMeter.PerformanceResult), typeof(Lot) }, typeof(SgsShowHook), "ShowHook", "ShowOrig");
            if (ShortcutOn("steadygigskip"))
                Patch(typeof(PerformanceCareer), "CreateGigFromSteadyGig", new Type[] { typeof(Occupation), typeof(SteadyGig) }, typeof(SgsSkipHook), "MakeHook", "MakeOrig");
            if (ShortcutOn("steadygigtime") && SgsHave("steadygigtime", sSgsGigs, "PerformanceCareer.mSteadyGigs"))
                Patch(typeof(PerformanceCareer), "GetAllScheduledGigs", Type.EmptyTypes, typeof(SgsListHook), "ListHook", "ListOrig");
            if (ShortcutOn("gigoldalarm") && SgsHave("gigoldalarm", sSgsLead, "Occupation.kHoursBeforeAutonomyPushesToGoWork") && SgsHave("gigoldalarm", sSgsForce, "PerformanceCareer.kForceStartGigMinutes"))
            {
                Patch(typeof(PerformanceCareer), "PushToGigLocation", Type.EmptyTypes, typeof(SgsAlarmHook), "GoHook", "GoOrig");
                Patch(typeof(PerformanceCareer), "ForceStartGig", Type.EmptyTypes, typeof(SgsAlarmHook), "StartHook", "StartOrig");
            }
            if (ShortcutOn("stagelayoutown") && SgsHave("stagelayoutown", sSgsLayouts, "PerformanceCareer.mStageLayouts"))
                Patch(typeof(PerformanceCareer), "Clone", Type.EmptyTypes, typeof(SgsCloneHook), "CloneHook", "CloneOrig");
            if (ShortcutOn("gigtravelkeep") && SgsHave("gigtravelkeep", sSgsGigs, "PerformanceCareer.mSteadyGigs")
                && Patch(typeof(PerformanceCareer), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(SgsTripHook), "ExportHook", "ExportOrig"))
                Patch(typeof(PerformanceCareer), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(SgsTripHook), "ImportHook", "ImportOrig");
            if (gigs && ShortcutOn("steadygigvenue") || sSgsLayouts != null && ShortcutOn("stagelayoutown"))
            {
                World.OnWorldLoadFinishedEventHandler -= SgsWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += SgsWorldLoaded;
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this alarm the one of an older gig? It rings long before today's gig wants it.
        internal static bool SgsTooEarly(float hoursUntilStart, float lead) { return hoursUntilStart > lead + 0.1f; }

        // One steady gig as text, and back. The text is what a trip carries.
        internal static string SgsWrite(int type, int day, float hour, int length, ulong lot, int missed, ulong owner)
        {
            System.Globalization.CultureInfo c = System.Globalization.CultureInfo.InvariantCulture;
            return type.ToString(c) + "," + day.ToString(c) + "," + hour.ToString("R", c) + "," + length.ToString(c) + "," + lot.ToString(c) + "," + missed.ToString(c) + "," + owner.ToString(c);
        }

        internal static bool SgsRead(string s, out int type, out int day, out float hour, out int length, out ulong lot, out int missed, out ulong owner)
        {
            type = day = length = missed = 0; hour = 0f; lot = owner = 0uL;
            string[] p = s != null ? s.Split(',') : new string[0];
            if (p.Length != 7) return false;
            System.Globalization.CultureInfo c = System.Globalization.CultureInfo.InvariantCulture;
            type = int.Parse(p[0], c); day = int.Parse(p[1], c); hour = float.Parse(p[2], c); length = int.Parse(p[3], c); lot = ulong.Parse(p[4], c); missed = int.Parse(p[5], c); owner = ulong.Parse(p[6], c);
            return true;
        }

        // A gig written and read again is the same gig.
        internal static bool SgsRound()
        {
            int type, day, length, missed; float hour; ulong lot, owner;
            return SgsRead(SgsWrite(3, 8, 19.5f, 4, ulong.MaxValue, 1, 7uL), out type, out day, out hour, out length, out lot, out missed, out owner) && type == 3 && day == 8 && hour == 19.5f && length == 4 && lot == ulong.MaxValue && missed == 1 && owner == 7uL
                && !SgsRead("1,2", out type, out day, out hour, out length, out lot, out missed, out owner) && !SgsRead(null, out type, out day, out hour, out length, out lot, out missed, out owner);
        }

        // ---- steadygigowner ------------------------------------------------------------------------------------------------

        public class SgsOwnerHook
        {
            public SteadyGig OwnerHook(Sim proprietor)
            {
                SteadyGig r = OwnerOrig(proprietor);
                if (r != null || proprietor == null) return r;
                try
                {
                    // the phone and the notices name the proprietor the venue has now; EA compares with the one it had at the booking
                    foreach (SteadyGig g in (List<SteadyGig>)sSgsGigs.GetValue(this))
                    {
                        if (g.Venue == null || LotManager.GetLot(g.Venue.LotId) == null || (g.Venue.mProprietor != proprietor && PerformanceCareer.GetProprietorFromLot(g.Venue) != proprietor)) continue;
                        if (!SgsTry("steadygigowner", kSgsOwner)) return null;
                        SgsDone(true, kSgsOwner);
                        return g;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgsOwner + 2]++; }
                return r;
            }
            public SteadyGig OwnerOrig(Sim proprietor) { return null; }
        }

        // ---- steadygigvenue, stagelayoutown: saves that hold the old state ---------------------------------------------------

        static void SgsWorldLoaded(object sender, EventArgs e) { SgsLoadPass(); }

        // Once per load (also from the forced repro).
        public static void SgsLoadPass()
        {
            try
            {
                Dictionary<object, PerformanceCareer> seen = new Dictionary<object, PerformanceCareer>();
                List<PerformanceCareer> all = new List<PerformanceCareer>();
                foreach (SimDescription d in Household.EverySimDescription())
                {
                    PerformanceCareer c = d != null ? d.Occupation as PerformanceCareer : null;
                    if (c == null) continue;
                    if (d.Household != null && d.Household.IsActive) all.Insert(0, c); else all.Add(c);  // the played household keeps a shared set-up
                }
                foreach (PerformanceCareer c in all)
                {
                    List<SteadyGig> list = (List<SteadyGig>)sSgsGigs.GetValue(c);
                    for (int n = list != null ? list.Count - 1 : -1; n >= 0; n--)
                    {
                        // abroad every home venue is unknown
                        if (GameUtils.IsOnVacation() || GameUtils.IsFutureWorld() || (list[n].Venue != null && LotManager.GetLot(list[n].Venue.LotId) != null) || !SgsTry("steadygigvenue", kSgsVenue)) continue;
                        list.RemoveAt(n);
                        SgsDone(true, kSgsVenue);
                    }
                    object own = sSgsLayouts.GetValue(c);
                    if (own == null) continue;
                    if (!seen.ContainsKey(own)) { seen[own] = c; continue; }
                    if (!SgsTry("stagelayoutown", kSgsLayout)) continue;
                    sSgsLayouts.SetValue(c, Activator.CreateInstance(sSgsLayouts.FieldType));
                    SgsDone(sSgsLayouts.GetValue(c) != own, kSgsLayout);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSgsVenue + 2]++; }
        }

        // ---- steadygigday --------------------------------------------------------------------------------------------------

        public class SgsShowHook
        {
            public void ShowHook(PerformanceMeter.PerformanceResult showQuality, Lot lot)
            {
                List<SteadyGig> before = null;
                Gig gig = null;
                try { before = new List<SteadyGig>((List<SteadyGig>)sSgsGigs.GetValue(this)); gig = ((PerformanceCareer)(object)this).GetGigOnLot(lot); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgsDay + 2]++; }
                ShowOrig(showQuality, lot);
                try
                {
                    if (gig == null || before == null) return;
                    foreach (SteadyGig g in (List<SteadyGig>)sSgsGigs.GetValue(this))
                    {
                        if (before.Contains(g) || g.Day == gig.StartTime.DayOfWeek || !SgsTry("steadygigday", kSgsDay)) continue;
                        g.Day = gig.StartTime.DayOfWeek;
                        SgsDone(g.Day == gig.StartTime.DayOfWeek, kSgsDay);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgsDay + 2]++; }
            }
            public void ShowOrig(PerformanceMeter.PerformanceResult showQuality, Lot lot) { }
        }

        // ---- steadygigskip -------------------------------------------------------------------------------------------------

        public class SgsSkipHook
        {
            public void MakeHook(Occupation occ, SteadyGig steadyGig)
            {
                try
                {
                    PerformanceCareer c = (PerformanceCareer)(object)this;
                    if (steadyGig != null && steadyGig.Venue != null && c.IsSteadyGigValid(steadyGig) && SgsTaken(steadyGig) && SgsTry("steadygigskip", kSgsSkip))
                    {
                        SgsDone(true, kSgsSkip);
                        return;  // the venue is busy today; EA would refuse the gig and end the arrangement for good
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgsSkip + 2]++; }
                MakeOrig(occ, steadyGig);
            }
            public void MakeOrig(Occupation occ, SteadyGig steadyGig) { }
        }

        // The two reasons of today for which EA's CreateGigFromSpec refuses a gig.
        static bool SgsTaken(SteadyGig g)
        {
            foreach (IShowController s in g.Venue.GetObjects<IShowController>()) if (s.InSimFest) return true;
            Gig other = g.Venue.GetScheduledGigForToday();
            return other != null && other.StartTime.Ticks - SimClock.ConvertToTicks(Gig.kHoursBeforeGigToPullAudience, TimeUnit.Hours) <= SimClock.CurrentTicks;
        }

        // ---- steadygigtime -------------------------------------------------------------------------------------------------

        public class SgsListHook
        {
            public List<UiGigInfo> ListHook()
            {
                List<UiGigInfo> r = ListOrig();
                try
                {
                    foreach (SteadyGig g in (List<SteadyGig>)sSgsGigs.GetValue(this))
                    {
                        int minute = (int)Math.Round((g.StartHour - (int)g.StartHour) * 60f);
                        if (minute == 0 || g.Venue == null) continue;
                        for (int n = 0; r != null && n < r.Count; n++)
                        {
                            UiGigInfo i = r[n];
                            if (!i.IsSteady || i.GigDayOfWeek != (int)g.Day || i.VenueName != g.Venue.Name || !SgsTry("steadygigtime", kSgsTime)) continue;
                            i.GigStartTime = SimClockUtils.GetText((int)g.StartHour, minute);
                            i.GigEndTime = SimClockUtils.GetText((int)g.StartHour + g.Duration, minute);
                            r[n] = i;
                            SgsDone(true, kSgsTime);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgsTime + 2]++; }
                return r;
            }
            public List<UiGigInfo> ListOrig() { return null; }
        }

        // ---- gigoldalarm ---------------------------------------------------------------------------------------------------

        // Does this alarm belong to a gig that is no longer there? Each gig has alarms of its own, so the right one still comes.
        static bool SgsOld(object me, float lead)
        {
            try
            {
                Gig g = ((PerformanceCareer)me).GetTodaysGig();
                if (g == null || !SgsTooEarly(SimClock.HoursUntil(g.StartTime), lead) || !SgsTry("gigoldalarm", kSgsAlarm)) return false;
                SgsDone(true, kSgsAlarm);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSgsAlarm + 2]++; }
            return false;
        }

        public class SgsAlarmHook
        {
            public void GoHook() { if (!SgsOld(this, (float)sSgsLead.GetValue(null))) GoOrig(); }
            public void GoOrig() { }
            public void StartHook() { if (!SgsOld(this, 0f - (float)sSgsForce.GetValue(null) / 60f)) StartOrig(); }
            public void StartOrig() { }
        }

        // ---- stagelayoutown ------------------------------------------------------------------------------------------------

        public class SgsCloneHook
        {
            public Occupation CloneHook()
            {
                try
                {
                    // EA gives the copy new lists by renewing them here before it copies; this one it left out
                    if (SgsTry("stagelayoutown", kSgsLayout)) { sSgsLayouts.SetValue(this, Activator.CreateInstance(sSgsLayouts.FieldType)); SgsDone(true, kSgsLayout); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgsLayout + 2]++; }
                return CloneOrig();
            }
            public Occupation CloneOrig() { return null; }
        }

        // ---- gigtravelkeep -------------------------------------------------------------------------------------------------

        static ulong SgsWho(object me) { SimDescription d = ((PerformanceCareer)me).OwnerDescription; return d != null ? d.SimDescriptionId : 0uL; }

        // Puts the gigs of this text back whose venue is in this world. Returns how many.
        static int SgsGive(PerformanceCareer c, string text)
        {
            List<SteadyGig> list = (List<SteadyGig>)sSgsGigs.GetValue(c);
            int got = 0;
            foreach (string s in text.Split(';'))
            {
                int type, day, length, missed; float hour; ulong lot, owner;
                if (!SgsRead(s, out type, out day, out hour, out length, out lot, out missed, out owner)) continue;
                Lot l = LotManager.GetLot(lot);
                if (l == null || c.HasSteadyGigOnDay((DaysOfTheWeek)day)) continue;
                SteadyGig g = new SteadyGig();
                g.Type = (JobId)type; g.Day = (DaysOfTheWeek)day; g.StartHour = hour; g.Duration = length; g.Venue = l; g.TimesMissed = missed; g.ProprietorId = owner;
                if (!c.IsSteadyGigValid(g)) continue;
                list.Add(g);
                got++;
            }
            return got;
        }

        public class SgsTripHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try
                {
                    string text = "";
                    foreach (SteadyGig g in (List<SteadyGig>)sSgsGigs.GetValue(this))
                        if (g.Venue != null) text += (text.Length > 0 ? ";" : "") + SgsWrite((int)g.Type, (int)g.Day, g.StartHour, g.Duration, g.Venue.LotId, g.TimesMissed, g.ProprietorId);
                    if (text.Length == 0) sSgsAway.TryGetValue(SgsWho(this), out text);
                    if (!string.IsNullOrEmpty(text)) writer.WriteString(sSgsTripId, text);  // also with the switch off: the import only counts then
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgsTrip + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                try
                {
                    string text;
                    PerformanceCareer c = (PerformanceCareer)(object)this;
                    if (!reader.ReadString(sSgsTripId, out text, string.Empty) || string.IsNullOrEmpty(text) || !SgsTry("gigtravelkeep", kSgsTrip)) return r;
                    ulong who = SgsWho(this);
                    if (SgsGive(c, text) > 0) { sSgsAway.Remove(who); SgsDone(true, kSgsTrip); }
                    else sSgsAway[who] = text;  // abroad: named again on the way back
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgsTrip + 2]++; }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }
    }
}
