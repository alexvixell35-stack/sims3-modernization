using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12802 part 4. needafterwakelow, ON. Counters 126300 would / 126301 orders given / 126302 searches that found nothing / 126303 errors.
    //
    // [decompiled] BuffManager looks for a cure once, in the moment a moodlet comes. While the Sim sleeps, eats or relieves itself it does not look and notes nothing; at work the search is refused, but an empty
    // note stays and blocks the next one. At full free will the ordinary search makes up for it. With free will on Low there is no ordinary search: that one question was all.
    // Now: when an order of a played Sim or animal has ended and such a moodlet is still there with no order for it, the game's own search runs again. An idle one ends no order: the game's question itself
    // (NalAsked) and the look after loading (NalSweep) set an alarm that asks an hour later. Only on Low: full free will costs one comparison.
    public static partial class Fixes
    {
        const int kNal = 126300, kNalNone = 126302, kNalErr = 126303, kNalTries = 3;
        const float kNalWaitMin = 60f, kNalLongMin = 360f;

        sealed class NalRow { public long Next; public int Tries; public float Need; }
        sealed class NalSim { public readonly NalRow[] Rows = new NalRow[sNalNeeds.Length]; public AlarmHandle Alarm = AlarmHandle.kInvalidHandle; }

        static readonly CommodityKind[] sNalNeeds = { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.VampireThirst, CommodityKind.HorseThirst, CommodityKind.MermaidDermalHydration, CommodityKind.Maintenence };
        static readonly Dictionary<ulong, NalSim> sNalSims = new Dictionary<ulong, NalSim>();   // only played Sims on Low with such a moodlet
        static readonly FieldInfo sNalNotes = typeof(BuffManager).GetField("mAutosolvableBuffs", kInstAll);
        static readonly Type sNalNote = typeof(BuffManager).GetNestedType("AutoSolveRecord", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sNalNoteId = sNalNote == null ? null : sNalNote.GetField("mInteractionId", kInstAll);
        static readonly ConstructorInfo sNalNoteNew = sNalNote == null ? null : sNalNote.GetConstructor(new Type[] { typeof(InteractionInstance) });
        static bool sNalReady;

        // The hook is NawQueueHook (NeedAfterWake.cs).
        static void ApplyNeedAfterWakeLow()
        {
            if (sNalNotes == null || sNalNoteId == null || sNalNoteNew == null || sNawFind == null || sNawAdd == null) { AppliedLog().Add("needafterwakelow: not found: a part of BuffManager"); return; }
            World.OnWorldLoadStartedEventHandler -= NalLoad;
            World.OnWorldLoadStartedEventHandler += NalLoad;
            World.OnWorldLoadFinishedEventHandler -= NalLoaded;
            World.OnWorldLoadFinishedEventHandler += NalLoaded;
            sNalReady = true;
        }

        static void NalLoad(object sender, EventArgs e) { sNalSims.Clear(); }   // the alarms go with the old world

        static void NalLoaded(object sender, EventArgs e)
        {
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, NalSweep, "Ts3Fixes.NeedAfterWakeLow", AlarmType.NeverPersisted, null); }   // once per load
            catch (ResetException) { throw; }
            catch (Exception x) { NalError(x); }
        }

        // The moodlets are saved, the alarms are not. No search here, only the alarm.
        static void NalSweep()
        {
            try
            {
                Household family = Household.ActiveHousehold;
                if (family == null || AutonomyRestrictions.GetLevel(true) != AutonomyLevel.Two && AutonomyRestrictions.GetLevel(false) != AutonomyLevel.Two) return;
                foreach (Sim a in family.AllActors) if (a != null && NalLow(a) && NalFit(a) && NalBad(a) != null) NalWait(a);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NalError(e); }
        }

        // Called by ScaCureHook (ScratchAgain.cs) for every search for a cure, also one that is refused at work. No search here: the alarm finds the moodlet gone, or asks again.
        static void NalAsked(Sim a, CommodityKind c)
        {
            try { if (sNalReady && a != null && NalLow(a) && Array.IndexOf(sNalNeeds, c) >= 0 && NalFit(a)) NalWait(a); }
            catch (ResetException) { throw; }
            catch (Exception e) { NalError(e); }
        }

        static NalSim NalWait(Sim a)
        {
            NalSim s;
            ulong id = a.ObjectId.Value;
            if (!sNalSims.TryGetValue(id, out s)) sNalSims[id] = s = new NalSim();
            if (s.Alarm == AlarmHandle.kInvalidHandle && AlarmManager.Global != null)
                s.Alarm = AlarmManager.Global.AddAlarm(kNalWaitMin + 1f, TimeUnit.Minutes, delegate { NalRing(id); }, "Ts3Fixes.NeedAfterWakeLow", AlarmType.NeverPersisted, null);
            return s;
        }

        static void NalError(Exception e)
        {
            if (PatchCounters()[kNalErr]++ < 5) DiagLine("needafterwakelow: error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static bool NalLow(Sim a) { return a.SimDescription != null && AutonomyRestrictions.GetLevel(a.IsHuman) == AutonomyLevel.Two && a.IsSelectable; }

        // Called after every ended order (ended) and by the alarm (null).
        static void NalEnded(Sim a, InteractionInstance ended)
        {
            try { if (sNalReady && NalLow(a)) NalLook(a, ended); }
            catch (ResetException) { throw; }
            catch (Exception e) { NalError(e); }
        }

        static void NalRing(ulong id)
        {
            NalSim s;
            if (!sNalSims.TryGetValue(id, out s)) return;
            s.Alarm = AlarmHandle.kInvalidHandle;
            Sim a = GameObject.GetObject<Sim>(new ObjectGuid(id));
            if (a == null || a.HasBeenDestroyed || !NalLow(a)) { sNalSims.Remove(id); return; }
            NalEnded(a, null);
        }

        static void NalForget(ulong id)
        {
            NalSim s;
            if (!sNalSims.TryGetValue(id, out s)) return;
            if (s.Alarm != AlarmHandle.kInvalidHandle && AlarmManager.Global != null) AlarmManager.Global.RemoveAlarm(s.Alarm);
            sNalSims.Remove(id);
        }

        static long NalIn(float minutes) { return SimClock.CurrentTicks + SimClock.ConvertToTicks(minutes, TimeUnit.Minutes); }

        // No order for this moodlet is in the queue. noted: the game did ask when the moodlet came.
        static bool NalOpen(Sim a, CommodityKind c, out bool noted)
        {
            IDictionary notes = (IDictionary)sNalNotes.GetValue(a.BuffManager);
            object note = notes.Contains(c) ? notes[c] : null;
            noted = note != null;
            if (!noted) return true;
            ulong id = (ulong)sNalNoteId.GetValue(note);
            if (id != 0) foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i.Id == id) return false;
            return true;
        }

        static bool NalFit(Sim a) { return !a.HasBeenDestroyed && a.SimDescription != null && a.Motives != null && a.BuffManager != null && (a.IsHuman ? a.SimDescription.ChildOrAbove : a.SimDescription.AdultOrAbove); }

        // Per need the moodlet that asks for a cure, the extreme one first. null = none at all.
        static BuffInstance[] NalBad(Sim a)
        {
            BuffInstance[] bad = null;
            foreach (BuffInstance b in a.BuffManager.List)
            {
                int n = b.mBuff == null || !b.mBuff.AttemptAutoSolve ? -1 : Array.IndexOf(sNalNeeds, b.mBuff.SolveCommodity);
                if (n < 0) continue;
                if (bad == null) bad = new BuffInstance[sNalNeeds.Length];
                if (bad[n] == null || b.mBuff.IsExtreme) bad[n] = b;
            }
            return bad;
        }

        static void NalLook(Sim a, InteractionInstance ended)
        {
            if (!NalFit(a)) return;
            ulong id = a.ObjectId.Value;
            BuffInstance[] bad = NalBad(a);
            if (bad == null) { NalForget(id); return; }
            NalSim s;
            if (!sNalSims.TryGetValue(id, out s)) sNalSims[id] = s = new NalSim();
            bool stopped = ended != null && NawPlayerStopped(a, ended), rest = stopped && NawBusy(ended), open = false;
            bool[] may = new bool[bad.Length];
            for (int n = 0; n < bad.Length; n++)
            {
                if (bad[n] == null) { s.Rows[n] = null; continue; }
                NalRow r = s.Rows[n];
                if (r == null) { s.Rows[n] = r = new NalRow(); r.Need = -200f; }
                // An order for the need has just ended (the next part of a meal may still come), or the player stopped it, a rest or a meal: an hour of peace.
                if (rest || ended != null && ended.SatisfiesCommodity(sNalNeeds[n])) r.Next = Math.Max(r.Next, NalIn(kNalWaitMin));
                bool noted;
                if (!NalOpen(a, sNalNeeds[n], out noted)) continue;
                open = true;
                if (noted) r.Next = Math.Max(r.Next, bad[n].mStartTime + SimClock.ConvertToTicks(kNalWaitMin, TimeUnit.Minutes));   // the game's own question counts too
                may[n] = !stopped && NalWhyNot(a, sNalNeeds[n], r, bad[n]) == null;
            }
            if (open) NalWait(a);   // on Low no other order may come for a long time: ask again in an hour
            // One order at most. An extreme moodlet goes first; a need that nothing helps does not keep the next one waiting.
            for (int extreme = 1; extreme >= 0; extreme--)
                for (int n = 0; n < may.Length; n++)
                    if (may[n] && bad[n].mBuff.IsExtreme == (extreme == 1) && NalSearch(a, sNalNeeds[n], s.Rows[n], bad[n])) return;
        }

        // False = nothing found.
        static bool NalSearch(Sim a, CommodityKind c, NalRow r, BuffInstance moodlet)
        {
            float need = a.Motives.GetValue(c);
            r.Tries = need > r.Need + 1f ? 1 : r.Tries + 1;
            r.Need = need;
            r.Next = NalIn(r.Tries >= kNalTries ? kNalLongMin : kNalWaitMin);
            if (!ShortcutOn("needafterwakelow")) { PatchCounters()[kNal]++; return true; }
            InteractionInstance found = ((NawFindFn)Bind(typeof(NawFindFn), a.BuffManager, sNawFind))(c, moodlet.mBuff.IsExtreme);  // bind-ok
            if (found != null) ((NawAddFn)Bind(typeof(NawAddFn), a.BuffManager, sNawAdd))(found, moodlet);  // bind-ok
            if (found != null && !a.InteractionQueue.HasInteraction(found)) found = null;
            ((IDictionary)sNalNotes.GetValue(a.BuffManager))[c] = sNalNoteNew.Invoke(new object[] { found });   // the game takes the order back when the moodlet goes
            PatchCounters()[found == null ? kNalNone : kNal + 1]++;
            return found != null;
        }

        // null = the search may run now; else the reason why not.
        static string NalWhyNot(Sim a, CommodityKind c, NalRow r, BuffInstance moodlet)
        {
            if (SimClock.CurrentTicks < r.Next) return "hour";
            if (a.LotHome == null || a.LotCurrent != a.LotHome) return "home";
            if (!AutonomyRestrictions.IsAutoSolveEnabled(a, moodlet.mBuff.IsExtreme)) return "free will";   // also at work
            if (a.HasExitReason(ExitReason.SuspensionRequested) || a.Posture is BeingCarriedPetPosture || a.Posture is BeingRiddenPosture || a.Posture is RidingPosture) return "held";
            if (a.IsDying() || a.IsHuman && OccultMermaid.IsDehydrated(a)) return "collapse";
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList)
            {
                if (!i.Autonomous || i.GetPriority().Level >= InteractionPriorityLevel.UserDirected || i.LinkedInteractionInstance != null || i is SocialInteractionB || i.MustRun) return "order";
                if (NawBusy(i)) return "busy";
                if (i.SatisfiesCommodity(c)) return "cure";
            }
            return a.LotHome.IsFireOnLot() ? "fire" : null;
        }
    }
}
