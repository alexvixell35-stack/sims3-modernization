using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Prom, kissing booth, bachelor party, celebrity invitation (docs/12232). Five switches, all ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   promdateage       [114650-114652] a prom date is no date while one of the two is a teen and the other is not
    //   boothflirty       [114653-114655] a flirting, attractive Sim draws with the larger of EA's two values
    //   bachelorleft      [114656-114658] a bachelor party that is cut short takes costume and party mood off its guests
    //   bachelorretry     [114659-114661] a bachelor party cancelled before it began can be planned again (a flag EA saves)
    //   celebinvitelost   [114662-114664] the invitation to a celebrity's party waits until such a party exists, also over a load
    public static partial class Fixes
    {
        const int kEvrProm = 114650, kEvrBooth = 114653, kEvrLeft = 114656, kEvrRetry = 114659, kEvrCeleb = 114662;
        const BindingFlags kEvrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). EvrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool EvrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void EvrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool EvrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void EvrSimFn(Sim sim);
        delegate void EvrBoolFn(bool value);
        static readonly FieldInfo sEvrFlirty = typeof(KissingBooth).GetField("kBeFlirtyScoringMultiplier", kEvrAll);
        static readonly FieldInfo sEvrAttractive = typeof(KissingBooth).GetField("kAttractiveScoringMultiplier", kEvrAll);
        static readonly MethodInfo sEvrRemove = typeof(BachelorParty).GetMethod("RemoveBachelorPartyEffects", kEvrAll);
        static readonly MethodInfo sEvrSetHad = typeof(SimDescription).GetMethod("set_HadBachelorParty", kEvrAll);
        static readonly FieldInfo sEvrAsked = typeof(NpcParty).GetField("sPendingRequestHighestCelebrityLevelForForcedNpcParty", kEvrAll);
        static readonly MethodInfo sEvrRoll = typeof(NpcParty).GetMethod("ScheduleTodaysParty", kEvrAll);
        static readonly FieldInfo sEvrTimers = typeof(AlarmManager).GetField("mTimers", kEvrAll);
        static readonly Type sEvrTimer = typeof(AlarmManager).GetNestedType("Timer", kEvrAll);
        static FieldInfo sEvrCall, sEvrLength, sEvrHandle;
        static PropertyInfo sEvrRepeats;

        // From Apply, not ApplyTuned: at app startup EA builds its delegates for the scoring functions, and Patch refuses a method that is
        // compiled by then (seen in game). The hook is always in and reads its switch per call.
        static void ApplyEventRestBooth()
        {
            Patch(typeof(KissingBooth), "BeFlirtyScoringFunction", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(EvrBoothHook), "ScoreHook", "ScoreOrig");
        }

        static void ApplyEventRest()
        {
            if (ShortcutOn("promdateage"))
                Patch(typeof(PromSituation), "GetPromDate", new Type[] { typeof(SimDescription) }, typeof(EvrPromHook), "DateHook", "DateOrig");
            if (ShortcutOn("boothflirty") && EvrHave("boothflirty", sEvrFlirty, "KissingBooth.kBeFlirtyScoringMultiplier")) EvrHave("boothflirty", sEvrAttractive, "KissingBooth.kAttractiveScoringMultiplier");  // the hook: ApplyEventRestBooth
            if ((ShortcutOn("bachelorleft") || ShortcutOn("bachelorretry")) && EvrHave("bachelorleft", sEvrRemove, "BachelorParty.RemoveBachelorPartyEffects") && EvrHave("bachelorretry", sEvrSetHad, "SimDescription.HadBachelorParty"))
                Patch(typeof(BachelorParty), "CleanUp", Type.EmptyTypes, typeof(EvrBachelorHook), "CleanHook", "CleanOrig");
            if (ShortcutOn("celebinvitelost") && EvrFindFields())
            {
                Patch(typeof(NpcParty), "CleanUp", Type.EmptyTypes, typeof(EvrNpcHook), "CleanHook", "CleanOrig");
                Patch(typeof(NpcParty), "ReadyNpcPartyHostAndGuests", new Type[] { typeof(Party.PartyType), typeof(List<SimDescription>), typeof(Sim).MakeByRefType(), typeof(List<SimDescription>).MakeByRefType() }, typeof(EvrReadyHook), "ReadyHook", "ReadyOrig");
                Patch(typeof(NpcParty), "ForceNpcPartyFromGreatHouseParty", new Type[] { typeof(uint) }, typeof(EvrAskHook), "AskHook", "AskOrig");
                World.OnWorldLoadFinishedEventHandler -= EvrLoaded;
                World.OnWorldLoadFinishedEventHandler += EvrLoaded;
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A teen and somebody who is not one. EA's CanHaveRomanceWith draws the same line. Two who both grew up stay a pair.
        internal static bool EvrApart(bool teen, bool otherTeen) { return teen != otherTeen; }

        internal static float EvrLarger(float a, float b) { return a > b ? a : b; }

        // Cancelled before it began. A party nobody came to has begun: EA starts it at its hour, with or without guests.
        internal static bool EvrCancelled(bool started, bool used) { return used && !started; }

        // ---- promdateage -------------------------------------------------------------------------------------------------

        // Every path of the prom asks here for the date: first kiss, going steady, the picture, the visit before the prom. Without
        // a date EA picks among the Sims there with CanHaveRomanceWith, which keeps teens and adults apart.
        public class EvrPromHook
        {
            public static SimDescription DateHook(SimDescription sim)
            {
                SimDescription date = DateOrig(sim);
                try
                {
                    if (date != null && EvrApart(sim.Teen, date.Teen) && EvrTry("promdateage", kEvrProm))
                    {
                        EvrDone(true, kEvrProm);
                        return null;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvrProm + 2]++; }
                return date;
            }
            public static SimDescription DateOrig(SimDescription sim) { return null; }
        }

        // ---- boothflirty -------------------------------------------------------------------------------------------------

        public class EvrBoothHook
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float ScoreHook(Sim actor, InteractionObjectPair pair)
            {
                float score = ScoreOrig(actor, pair);
                try
                {
                    KissingBooth booth = pair.Target as KissingBooth;
                    if (booth == null || sEvrFlirty == null || sEvrAttractive == null || !booth.IsFlirty || !booth.IsAttractive) return score;
                    float larger = EvrLarger((float)sEvrFlirty.GetValue(null), (float)sEvrAttractive.GetValue(null));
                    if (larger > score && EvrTry("boothflirty", kEvrBooth))
                    {
                        EvrDone(true, kEvrBooth);
                        return larger;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvrBooth + 2]++; }
                return score;
            }
            public static float ScoreOrig(Sim actor, InteractionObjectPair pair) { return 1f; }
        }

        // ---- bachelorleft, bachelorretry -----------------------------------------------------------------------------------

        public class EvrBachelorHook
        {
            public void CleanHook()
            {
                BachelorParty p = (BachelorParty)(object)this;
                EvrFreeGuests(p);
                EvrGiveBack(p);
                CleanOrig();
            }
            public void CleanOrig() { }
        }

        // At a normal end every guest has left the list by going home, and EA's own step ran for him. The topic tells who arrived.
        static void EvrFreeGuests(BachelorParty p)
        {
            try
            {
                foreach (Sim s in p.Guests.ToArray())
                {
                    if (s == null || s.HasBeenDestroyed || s.SocialComponent == null || !s.SocialComponent.HasActiveTopic("Bachelor Party") || !EvrTry("bachelorleft", kEvrLeft)) continue;
                    ((EvrSimFn)Bind(typeof(EvrSimFn), p, sEvrRemove))(s);
                    EvrDone(!s.SocialComponent.HasActiveTopic("Bachelor Party"), kEvrLeft);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEvrLeft + 2]++; }
        }

        static void EvrGiveBack(BachelorParty p)
        {
            try
            {
                SimDescription host = p.Host == null ? null : p.Host.SimDescription;
                if (host == null || !EvrCancelled(p.Started, host.HadBachelorParty) || !EvrTry("bachelorretry", kEvrRetry)) return;
                ((EvrBoolFn)Bind(typeof(EvrBoolFn), host, sEvrSetHad))(false);
                EvrDone(!host.HadBachelorParty, kEvrRetry);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEvrRetry + 2]++; }
        }

        // ---- celebinvitelost ---------------------------------------------------------------------------------------------

        // EA keeps the asked-for level in a plain static, so a load loses it. It is noted in the save as an alarm of EA's own kind
        // that calls EA's own daily party roll: the save gets no type of ours, and without this mod the alarm runs once, asks for
        // one more roll and is gone. The level stands in the alarm's repeat length, which EA saves and does not read for an alarm
        // that does not repeat. 28 days is our own number: a request is normally used within days, and the note is written again
        // at every daily roll that finds it missing.
        const float kEvrNoteDays = 28f;

        static bool EvrFindFields()
        {
            if (!EvrHave("celebinvitelost", sEvrAsked, "NpcParty.sPendingRequestHighestCelebrityLevelForForcedNpcParty") || !EvrHave("celebinvitelost", sEvrRoll, "NpcParty.ScheduleTodaysParty")
                || !EvrHave("celebinvitelost", sEvrTimers, "AlarmManager.mTimers") || !EvrHave("celebinvitelost", sEvrTimer, "AlarmManager.Timer")) return false;
            sEvrCall = sEvrTimer.GetField("CallBack", kEvrAll);
            sEvrLength = sEvrTimer.GetField("RepeatLength", kEvrAll);
            sEvrHandle = sEvrTimer.GetField("Handle", kEvrAll);
            sEvrRepeats = sEvrTimer.GetProperty("Repeating", kEvrAll);
            return EvrHave("celebinvitelost", sEvrCall, "Timer.CallBack") && EvrHave("celebinvitelost", sEvrLength, "Timer.RepeatLength")
                && EvrHave("celebinvitelost", sEvrHandle, "Timer.Handle") && EvrHave("celebinvitelost", sEvrRepeats, "Timer.Repeating");
        }

        static uint EvrLevel() { return (uint)sEvrAsked.GetValue(null); }

        // EA's daily roll, also while another fix hooks it: the hooked method then answers to the class of that hook, so a comparison
        // of DeclaringType with NpcParty finds no note. The method itself stays the same one (docs/576).
        static bool EvrIsRoll(Delegate call) { return call != null && call.Method.MethodHandle.Value == sEvrRoll.MethodHandle.Value; }

        // The notes in the alarm list; one at most, more only from a build that did not find its own. EA's own daily roll repeats.
        static List<object> EvrNotes()
        {
            List<object> notes = new List<object>();
            foreach (IList timers in ((IDictionary)sEvrTimers.GetValue(AlarmManager.Global)).Values)
                foreach (object t in timers)
                    if ((float)sEvrLength.GetValue(t) > 0f && !(bool)sEvrRepeats.GetValue(t, null) && EvrIsRoll((Delegate)sEvrCall.GetValue(t))) notes.Add(t);
            return notes;
        }

        // Makes the note say what the static says.
        static void EvrWriteNote()
        {
            try
            {
                if (!ShortcutOn("celebinvitelost") || AlarmManager.Global == null) return;
                uint level = EvrLevel();
                bool there = false;
                foreach (object note in EvrNotes())
                {
                    if (!there && level != 0 && (float)sEvrLength.GetValue(note) == level) there = true;
                    else AlarmManager.Global.RemoveAlarm((AlarmHandle)sEvrHandle.GetValue(note));
                }
                if (level == 0 || there) return;
                AlarmHandle h = AlarmManager.Global.AddAlarm(kEvrNoteDays, TimeUnit.Days, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), null, sEvrRoll), "Ts3Fixes celebinvitelost", AlarmType.AlwaysPersisted, null);
                foreach (object t in (IList)((IDictionary)sEvrTimers.GetValue(AlarmManager.Global))[h]) sEvrLength.SetValue(t, (float)level);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEvrCeleb + 2]++; }
        }

        // Puts the request back when EA cleared it without a party for it.
        static void EvrKeep(uint before)
        {
            try
            {
                if (before == 0 || EvrLevel() != 0 || !EvrTry("celebinvitelost", kEvrCeleb)) return;
                sEvrAsked.SetValue(null, before);
                EvrDone(EvrLevel() == before, kEvrCeleb);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEvrCeleb + 2]++; }
        }

        // The save decides: without a note a request left over from the save played before is not taken along.
        static void EvrLoaded(object sender, EventArgs e)
        {
            try
            {
                if (!ShortcutOn("celebinvitelost") || AlarmManager.Global == null) return;
                List<object> notes = EvrNotes();
                uint level = notes.Count == 0 ? 0u : (uint)(float)sEvrLength.GetValue(notes[0]), now = EvrLevel();
                if (level == now) return;
                sEvrAsked.SetValue(null, level);
                if (level != 0) EvrDone(EvrLevel() == level, kEvrCeleb);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEvrCeleb + 2]++; }
        }

        // The end of one party has nothing to do with the request for the next one.
        public class EvrNpcHook
        {
            public void CleanHook()
            {
                uint before = EvrLevel();
                try { CleanOrig(); }
                finally { EvrKeep(before); EvrWriteNote(); }
            }
            public void CleanOrig() { }
        }

        // Clears the request first and looks for a host then; no host, no party.
        public class EvrReadyHook
        {
            public static bool ReadyHook(Party.PartyType type, List<SimDescription> hosts, out Sim host, out List<SimDescription> guests)
            {
                uint before = EvrLevel();
                bool ready = ReadyOrig(type, hosts, out host, out guests);
                if (!ready) EvrKeep(before);
                EvrWriteNote();
                return ready;
            }
            public static bool ReadyOrig(Party.PartyType type, List<SimDescription> hosts, out Sim host, out List<SimDescription> guests) { host = null; guests = null; return false; }
        }

        public class EvrAskHook
        {
            public static void AskHook(uint level)
            {
                AskOrig(level);
                EvrWriteNote();
            }
            public static void AskOrig(uint level) { }
        }
    }
}
