using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // petownfail (docs/12786), ON by default. Counters: 125960 would (marks the game set on an animal after a failed walk, switch off) / 125961 done (not set, a note kept instead) / 125962 errors / 125963 offers
    // refused for an animal's own note / 125964 for somebody's note about an animal / 125965 marks let through after three failures in a row / 125966 notes ended early (order worked, other place, lock, build mode).
    //
    // [verified, decompiled; simler90's core has the same text] After a failed order InteractionQueue (ProcessOneInteraction, OnValidInteractionFailed) marks the order's target with the time
    // (GameObject.UpdateBlockTime). For kBlockingTimeToTestOut (4 sim-minutes in the shipped files) free will refuses every offer of that object (Common_Blocked), and until kBlockingTimeToLowerScore (15) every score
    // is multiplied by minutes / 15. The target of a solo order (RunAround, CatScratchSelf, ...) is the animal itself. One failed walk thus takes all its solo offers away, and those of everybody who wants to play
    // with it. A person who cannot reach the animal does the same to it.
    // Fix: when the target is an animal and the reason is a failed walk, no mark is set. A note is kept instead: own order = (order, room) for 20 sim-minutes, the second within six hours 60, the third 180;
    // somebody else's order = (that Sim, this animal) for 15. A note only refuses free will (search type Autonomy), never an order of the player, a clicked moodlet or a situation.
    // Three failed walks of its own within 10 sim-minutes: the game's mark is set as before, so an animal that is shut in gets the old pause. In use, called off, other reasons: the game's way.
    // Left to the others: autonomyfailcooldown (two failures, two hours, every room) works on beside this, the longer refusal wins. Notes are in memory only.
    //
    // petpicklog (docs/12786), OFF by default, for test runs only. Counters: 125950 would (picks of family animals not written, switch off) / 125951 done (lines written) / 125952 errors / 125953 lines over the cap /
    // 125954 searches that paused in the middle (not timed), and per group from 125970 (family animals), 125976 (other animals), 125982 (people): searches / microseconds / offers scored / found nothing /
    // own-will orders over within a minute / idle minutes before a pick. Writes what an animal of the played family picked, out of what, and how each of its orders ended. Changes nothing.
    public static partial class Fixes
    {
        const int kPof = 125960, kPkl = 125950, kPklGroups = 125970;
        const float kPofFar = 10f;     // out of doors a note holds within this many metres of the place
        const int kPofMaxSims = 256, kPofMaxRows = 32;

        sealed class PofRow
        {
            public Type Offer;         // own order: the offer that is refused; null: every order on Animal
            public Type Follow;        // the order that failed, when the offer only handed over to it
            public ulong Animal, Lot;
            public int Room, Count;
            public Vector3 At;
            public long Last, Until;
        }
        sealed class PofBook
        {
            public readonly List<PofRow> Rows = new List<PofRow>();
            public long Until;         // latest of the rows
            public long Fail1, Fail2;  // the last two failed walks of its own
            public ulong Order;        // the order judged last (the game asks up to three times per order)
            public bool Kept;
            public Type Prev;          // the first order of the group below, when it went well
            public ulong Group;        // the game gives a follow-up order the group of the order that pushed it
        }

        static readonly Dictionary<ulong, PofBook> sPofBooks = new Dictionary<ulong, PofBook>();
        static long sPofUntil;         // no note holds after this: the scoring hook's only cost then

        static void ApplyPetMind()
        {
            Patch(typeof(InteractionQueue), "ShouldUpdateBlockTime", new Type[] { typeof(InteractionInstance) }, typeof(PofMarkHook), "MarkHook", "MarkOrig");
            Patch(typeof(InteractionQueue), "DeQueue", new Type[] { typeof(bool) }, typeof(PofEndHook), "EndHook", "EndOrig");
            Patch(typeof(InteractionObjectPair), "TestAndCalculateScore", new Type[] { typeof(AutonomyT), typeof(AutonomySearchType), typeof(InteractionFlags) }, typeof(PofScoreHook), "ScoreHook", "ScoreOrig");
            Patch(typeof(CommonDoor), "SetLockTypeAndOwner", new Type[] { typeof(CommonDoor.tLock), typeof(SimDescription), typeof(int) }, typeof(PofDoorHook), "LockHook", "LockOrig");
            Patch(typeof(AutonomyT), "ConsiderPerformingAutonomousAction", new Type[] { typeof(InteractionInstance) }, typeof(PklPickHook), "PickHook", "PickOrig");
            Patch(typeof(AutonomyT), "RunAutonomy", new Type[] { typeof(bool) }, typeof(PklRunHook), "RunHook", "RunOrig");
        }

        static bool PofAnimal(Sim s) { return s != null && s.SimDescription != null && s.SimDescription.IsPet; }
        static long PofTicks(float minutes) { return SimClock.ConvertToTicks(minutes, TimeUnit.Minutes); }

        static void PofClear() { sPofBooks.Clear(); sPofUntil = 0; }
        static void PofWorldQuit(object sender, EventArgs e) { PofClear(); }

        // ---- the mark ------------------------------------------------------------------------------------------------------

        public class PofMarkHook
        {
            public bool MarkHook(InteractionInstance i)
            {
                bool mark = MarkOrig(i);
                if (mark && PofTakes((InteractionQueue)(object)this, i)) return false;
                return mark;
            }
            public bool MarkOrig(InteractionInstance i) { return false; }   // receives InteractionQueue.ShouldUpdateBlockTime
        }

        // True: no mark on the animal, a note is kept.
        static bool PofTakes(InteractionQueue q, InteractionInstance i)
        {
            try
            {
                Sim animal = i.Target as Sim, actor = i.InstanceActor;
                if (!PofAnimal(animal) || actor == null || !actor.HasExitReason(ExitReason.RouteFailed) || actor.HasExitReason(ExitReason.ObjectInUse | ExitReason.CancelExternal)) return false;
                if (!ShortcutOn("petownfail")) { PatchCounters()[kPof]++; return false; }
                InteractionInstance head = q.GetHeadInteraction();
                if (head == null) head = i;
                PofBook b = PofBookOf(actor.ObjectId.Value, true);
                if (b.Order == head.Id) return !b.Kept;
                long now = SimClock.CurrentTicks;
                bool own = animal == actor;
                b.Order = head.Id;
                b.Kept = false;
                if (own)
                {
                    b.Kept = b.Fail1 != 0 && now - b.Fail1 <= PofTicks(10f);
                    b.Fail1 = b.Fail2;
                    b.Fail2 = now;
                    if (head.Target == animal && head.InteractionDefinition != null) PofOwn(b, actor, head.InteractionDefinition.GetType(), head.GroupId, now);
                }
                else PofNote(b, null, null, animal.ObjectId.Value, actor, now);
                PatchCounters()[b.Kept ? kPof + 5 : kPof + 1]++;
                return !b.Kept;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPof + 2]++; return false; }
        }

        static PofBook PofBookOf(ulong sim, bool make)
        {
            PofBook b;
            if (sPofBooks.TryGetValue(sim, out b) || !make) return b;
            LotManager.ExitingBuildBuyMode -= PofClear;
            LotManager.ExitingBuildBuyMode += PofClear;
            World.OnWorldQuitEventHandler -= PofWorldQuit;
            World.OnWorldQuitEventHandler += PofWorldQuit;
            if (sPofBooks.Count >= kPofMaxSims) PofClear();   // bounded: whoever is forgotten fails once more
            b = new PofBook();
            sPofBooks[sim] = b;
            return b;
        }

        // Some offers only hand over to the real order (DogPeeStart to DogPee, CatPeeStart to CatPee: TryPushAsContinuation, same group). Then the offer that began the group is the one to refuse.
        // Offers that hand over to an order on the ground (HorseGrazeAutonomy, DogDigAutonomy, PetPlayOnCarpet, ...) never come here: their target is the terrain, and the game marks that as before.
        static void PofOwn(PofBook b, Sim s, Type order, ulong group, long now)
        {
            if (!PofOffered(s, order) && b.Prev != null && b.Prev != order && b.Group == group) PofNote(b, b.Prev, order, 0, s, now);
            else PofNote(b, order, null, 0, s, now);
        }

        static bool PofOffered(Sim s, Type order)
        {
            List<InteractionObjectPair> offers = s.SoloInteractions;
            for (int k = 0; offers != null && k < offers.Count; k++)
                if (offers[k] != null && offers[k].InteractionDefinition != null && offers[k].InteractionDefinition.GetType() == order) return true;
            return false;
        }

        static bool PofHere(PofRow r, Sim s)
        {
            if (r.Animal != 0) return true;
            Lot lot = s.LotCurrent;
            return lot != null && lot.LotId == r.Lot && s.RoomId == r.Room && (r.Room != 0 || (s.Position - r.At).Length() <= kPofFar);
        }

        static void PofNote(PofBook b, Type offer, Type follow, ulong animal, Sim s, long now)
        {
            PofRow r = null;
            int oldest = 0;
            for (int k = b.Rows.Count - 1; k >= 0; k--)
            {
                PofRow o = b.Rows[k];
                if (o.Until <= now && now - o.Last > PofTicks(360f)) { b.Rows.RemoveAt(k); continue; }
                if (o.Offer == offer && o.Animal == animal && PofHere(o, s)) r = o;
            }
            if (r == null)
            {
                for (int k = 1; k < b.Rows.Count; k++) if (b.Rows[k].Last < b.Rows[oldest].Last) oldest = k;
                if (b.Rows.Count >= kPofMaxRows) b.Rows.RemoveAt(oldest);
                r = new PofRow();
                r.Offer = offer;
                r.Animal = animal;
                r.Lot = s.LotCurrent == null ? 0 : s.LotCurrent.LotId;
                r.Room = s.RoomId;
                r.At = s.Position;
                b.Rows.Add(r);
            }
            r.Follow = follow;
            r.Count++;
            r.Last = now;
            r.Until = now + PofTicks(animal != 0 ? 15f : r.Count == 1 ? 20f : r.Count == 2 ? 60f : 180f);
            if (r.Until > b.Until) b.Until = r.Until;
            if (r.Until > sPofUntil) sPofUntil = r.Until;
        }

        // ---- the offer -----------------------------------------------------------------------------------------------------

        public class PofScoreHook
        {
            public float ScoreHook(AutonomyT autonomy, AutonomySearchType autonomySearchType, InteractionFlags flags)
            {
                if (sPofUntil != 0 && PofRefuses((InteractionObjectPair)(object)this, autonomy, autonomySearchType, flags)) return 0f;
                if (!sPklTiming) return ScoreOrig(autonomy, autonomySearchType, flags);
                float score = ScoreOrig(autonomy, autonomySearchType, flags);
                PklScored(autonomy, score);
                return score;
            }
            public float ScoreOrig(AutonomyT autonomy, AutonomySearchType autonomySearchType, InteractionFlags flags) { return 0f; }   // receives InteractionObjectPair.TestAndCalculateScore
        }

        static bool PofRefuses(InteractionObjectPair p, AutonomyT a, AutonomySearchType search, InteractionFlags flags)
        {
            try
            {
                if (search != AutonomySearchType.Autonomy) return false;
                Sim t = p.Target as Sim;
                if (t == null) return false;
                long now = SimClock.CurrentTicks;
                if (now >= sPofUntil) { sPofUntil = 0; return false; }
                Sim s = a.Actor;
                PofBook b;
                if (s == null || p.InteractionDefinition == null || !PofAnimal(t) || !sPofBooks.TryGetValue(s.ObjectId.Value, out b) || now >= b.Until) return false;
                if (a.OverrideInteractionParameters.HasValue) flags |= a.OverrideInteractionParameters.Value.Flags;   // as the game's body does
                if ((flags & InteractionFlags.Autonomous) == 0 || (flags & InteractionFlags.UserDirected) != 0) return false;
                Type offer = t == s ? p.InteractionDefinition.GetType() : null;
                ulong animal = t == s ? 0 : t.ObjectId.Value;
                for (int k = 0; k < b.Rows.Count; k++)
                {
                    PofRow r = b.Rows[k];
                    if (r.Until <= now || r.Animal != animal || r.Offer != offer) continue;
                    if (!PofHere(r, s)) { r.Until = 0; PatchCounters()[kPof + 6]++; continue; }   // it has moved: the walk may work here
                    if (!ShortcutOn("petownfail")) return false;
                    PatchCounters()[animal == 0 ? kPof + 3 : kPof + 4]++;
                    return true;
                }
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPof + 2]++; return false; }
        }

        // ---- the end of an order -------------------------------------------------------------------------------------------

        public class PofEndHook
        {
            public void EndHook(bool succeeded)
            {
                if (succeeded) PofWorked((InteractionQueue)(object)this);
                if (ShortcutOn("petpicklog")) PklEnded((InteractionQueue)(object)this, succeeded);
                EndOrig(succeeded);
            }
            public void EndOrig(bool succeeded) { }   // receives InteractionQueue.DeQueue(bool)
        }

        static void PofWorked(InteractionQueue q)
        {
            try
            {
                InteractionInstance i = q.GetHeadInteraction();
                if (i == null || i.InteractionDefinition == null) return;
                Sim animal = i.Target as Sim, actor = i.InstanceActor;
                if (!PofAnimal(animal) || actor == null || !ShortcutOn("petownfail")) return;
                bool own = animal == actor;
                PofBook b = PofBookOf(actor.ObjectId.Value, own && i.Autonomous);
                if (b == null) return;
                Type order = i.InteractionDefinition.GetType();
                for (int k = b.Rows.Count - 1; k >= 0; k--)
                {
                    PofRow r = b.Rows[k];
                    if (own ? r.Animal != 0 || (r.Follow == null ? r.Offer : r.Follow) != order : r.Animal != animal.ObjectId.Value) continue;
                    b.Rows.RemoveAt(k);
                    PatchCounters()[kPof + 6]++;
                }
                if (!own) return;
                if (q.GetNextInteraction() == null) b.Fail1 = b.Fail2 = 0;   // an order that only handed over says nothing about the walk
                if (b.Group == i.GroupId && b.Prev != null) return;
                b.Group = i.GroupId;
                b.Prev = order;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPof + 2]++; }
        }

        public class PofDoorHook
        {
            public void LockHook(CommonDoor.tLock lockType, SimDescription lockOwner, int oneWayDestinationRoomId)
            {
                LockOrig(lockType, lockOwner, oneWayDestinationRoomId);
                if (sPofUntil != 0) PofLotChanged(((GameObject)(object)this).LotCurrent);
            }
            public void LockOrig(CommonDoor.tLock lockType, SimDescription lockOwner, int oneWayDestinationRoomId) { }   // receives CommonDoor.SetLockTypeAndOwner
        }

        static void PofLotChanged(Lot lot)
        {
            if (lot == null) return;
            try
            {
                foreach (KeyValuePair<ulong, PofBook> b in sPofBooks)
                    for (int k = 0; k < b.Value.Rows.Count; k++)
                    {
                        PofRow r = b.Value.Rows[k];
                        if (r.Lot != lot.LotId || r.Until == 0) continue;
                        r.Until = 0;
                        PatchCounters()[kPof + 6]++;
                    }
            }
            catch (Exception) { PatchCounters()[kPof + 2]++; }   // reads only its own lists: nothing of the game can throw here
        }

        // ==== petpicklog ====================================================================================================

        static readonly FieldInfo sPklBest = typeof(AutonomyT).GetField("mBestScores", BindingFlags.Instance | BindingFlags.NonPublic),
            sPklQueue = typeof(BestScores).GetField("mPriorityQueue", BindingFlags.Instance | BindingFlags.NonPublic),
            sPklTop = typeof(BestScores).GetField("mBestRememberedScores", BindingFlags.Instance | BindingFlags.NonPublic),
            sPklResult = typeof(SocialInteraction).GetField("mResultCode", BindingFlags.Instance | BindingFlags.NonPublic);
        static bool sPklTiming;            // a search is being counted
        static ulong sPklWho;              // whose: the search begun last
        static int sPklPairs, sPklOpen;    // offers scored in it, and those above 0
        static int sPklMinute, sPklInMinute;
        static readonly Dictionary<ulong, long> sPklFrom = new Dictionary<ulong, long>();   // Sim -> when its running order can have begun: its last pick or the end of the order before
        static ulong sPklTestSim;          // set by the check only: the animal whose last lines are kept
        static string sPklTestPick = "", sPklTestEnd = "";

        // 0 animals of the played family, 1 other animals, 2 people
        static int PklGroup(Sim s) { return !PofAnimal(s) ? 2 : s.Household != null && s.Household == Household.ActiveHousehold ? 0 : 1; }

        static void PklScored(AutonomyT a, float score)
        {
            if (a.Actor == null || a.Actor.ObjectId.Value != sPklWho) return;
            sPklPairs++;
            if (score > 0f) sPklOpen++;
        }

        public class PklRunHook
        {
            public bool RunHook(bool addToQueue)
            {
                if (!ShortcutOn("petpicklog")) return RunOrig(addToQueue);
                ulong who = PklStart((AutonomyT)(object)this);
                uint t0 = SrcNowUs();
                long tick = SimClock.CurrentTicks;
                bool r = RunOrig(addToQueue);
                PklStop((AutonomyT)(object)this, who, t0, tick);
                return r;
            }
            public bool RunOrig(bool addToQueue) { return false; }   // receives Autonomy.RunAutonomy(bool)
        }

        static ulong PklStart(AutonomyT a)
        {
            sPklWho = a.Actor == null ? 0 : a.Actor.ObjectId.Value;
            sPklPairs = 0;
            sPklOpen = 0;
            sPklTiming = true;
            return sPklWho;
        }

        static void PklStop(AutonomyT a, ulong who, uint t0, long tick)
        {
            try
            {
                if (who != sPklWho || tick != SimClock.CurrentTicks) { PatchCounters()[kPkl + 4]++; if (who == sPklWho) sPklTiming = false; return; }
                sPklTiming = false;
                int c = kPklGroups + 6 * PklGroup(a.Actor);
                PatchCounters()[c]++;
                PatchCounters()[c + 1] += (int)unchecked(SrcNowUs() - t0);
                PatchCounters()[c + 2] += sPklPairs;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPkl + 2]++; }
        }

        public class PklPickHook
        {
            public bool PickHook(InteractionInstance best)
            {
                PklPicked(((AutonomyT)(object)this), best);
                return PickOrig(best);
            }
            public bool PickOrig(InteractionInstance best) { return false; }   // receives Autonomy.ConsiderPerformingAutonomousAction
        }

        static string PklName(InteractionObjectPair p)
        {
            if (p == null || p.InteractionDefinition == null) return "?";
            Type t = p.InteractionDefinition.GetType();
            string n = (t.DeclaringType == null ? t.Name : t.DeclaringType.Name), at = p.Target == null ? "none" : p.Target.GetType().Name;
            SocialInteractionA.Definition social = p.InteractionDefinition as SocialInteractionA.Definition;
            if (social != null) n += ":" + social.ActionKey;
            return n + "@" + at;
        }

        static void PklPicked(AutonomyT a, InteractionInstance best)
        {
            try
            {
                Sim s = a.Actor;
                if (!ShortcutOn("petpicklog")) { if (PofAnimal(s) && PklGroup(s) == 0) PatchCounters()[kPkl]++; return; }
                if (s == null) return;
                if (s.InteractionQueue != null && s.InteractionQueue.Count == 0) PklBegun(s);
                int g = PklGroup(s), c = kPklGroups + 6 * g;
                bool idle = s.InteractionQueue != null && s.InteractionQueue.Count == 0;
                float waited = idle ? a.TimeSinceInteractionQueueBecameEmpty : 0f;
                if (best == null) PatchCounters()[c + 3]++;
                else if (waited > 0f && waited < 1440f) PatchCounters()[c + 5] += (int)(waited + 0.5f);
                if (g != 0) return;
                string line = "petpick " + s.SimDescription.FirstName + " " + s.SimDescription.Species + " " + s.SimDescription.Age + " at " + SimClock.HoursPassedOfDay.ToString("0.00") + " room " + s.RoomId + " floor " + s.Level
                    + ": " + (s.ObjectId.Value == sPklWho ? sPklOpen + " of " + sPklPairs : "?") + " offers, best " + PklBest(a) + "; pick " + (best == null ? "none" : PklName(best.InteractionObjectPair))
                    + (idle ? ", idle for " + waited.ToString("0.0") + " min" : ", beside a running order") + "; hunger " + PklNeed(s, CommodityKind.Hunger) + " energy " + PklNeed(s, CommodityKind.Energy) + " bladder " + PklNeed(s, CommodityKind.Bladder);
                if (s.ObjectId.Value == sPklTestSim) sPklTestPick = line;
                PklWrite(line);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPkl + 2]++; }
        }

        static void PklBegun(Sim s)
        {
            if (sPklFrom.Count >= 2048) sPklFrom.Clear();
            sPklFrom[s.ObjectId.Value] = SimClock.CurrentTicks;
        }

        static string PklNeed(Sim s, CommodityKind k) { return s.Motives == null || !s.Motives.HasMotive(k) ? "-" : s.Motives.GetValue(k).ToString("0"); }

        // The best three the draw will choose from: the ten best offers and those of which only the best one counts.
        static string PklBest(AutonomyT a)
        {
            List<KeyValuePair<float, string>> all = new List<KeyValuePair<float, string>>();
            object best = sPklBest == null ? null : sPklBest.GetValue(a), queue = best == null || sPklQueue == null ? null : sPklQueue.GetValue(best);
            if (queue != null)
            {
                InteractionCandidate[] top = (InteractionCandidate[])queue.GetType().GetField("mArray", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(queue);
                int n = (int)queue.GetType().GetField("mCurrentNumElements", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(queue);
                for (int k = 0; k < n && k < top.Length; k++) all.Add(new KeyValuePair<float, string>(top[k].InteractionScore, PklName(top[k].InteractionObjectPair)));
            }
            List<Pair<InteractionObjectPair, float>> kept = best == null || sPklTop == null ? null : sPklTop.GetValue(best) as List<Pair<InteractionObjectPair, float>>;
            for (int k = 0; kept != null && k < kept.Count; k++) all.Add(new KeyValuePair<float, string>(kept[k].Second, PklName(kept[k].First)));
            all.Sort(delegate(KeyValuePair<float, string> x, KeyValuePair<float, string> y) { return y.Key.CompareTo(x.Key); });
            string r = "";
            for (int k = 0; k < 3 && k < all.Count; k++) r += (k == 0 ? "" : ", ") + all[k].Value + " " + all[k].Key.ToString("0.00");
            return r == "" ? "none" : r;
        }

        static void PklEnded(InteractionQueue q, bool ok)
        {
            try
            {
                InteractionInstance i = q.GetHeadInteraction(), next = null;
                Sim s = i == null ? null : i.InstanceActor;
                if (s == null) return;
                int g = PklGroup(s);
                long from, now = SimClock.CurrentTicks;
                if (!sPklFrom.TryGetValue(s.ObjectId.Value, out from) || from > now) from = 0;
                from = Math.Max(from, i.InteractionStartedAt.Ticks);   // many orders never set it
                PklBegun(s);
                bool known = from != 0 && from <= now;
                float took = known ? SimClock.ElapsedTime(TimeUnit.Minutes, new DateAndTime(from)) : 0f;
                if (known && i.Autonomous && !i.Hidden && took < 1f) PatchCounters()[kPklGroups + 6 * g + 4]++;
                if (g != 0) return;
                int at = 0;
                foreach (InteractionInstance x in q.InteractionList) if (at++ == 1) { next = x; break; }
                object result = i is SocialInteraction && sPklResult != null ? sPklResult.GetValue(i) : null;
                string line = "petend " + s.SimDescription.FirstName + " at " + SimClock.HoursPassedOfDay.ToString("0.00") + ": " + PklName(i.InteractionObjectPair) + (i.Autonomous ? " own will" : " by order") + (i.Hidden ? " hidden" : "")
                    + ", " + (known ? took.ToString("0.0") + " min" : "begin not known") + ", " + (ok ? "done" : "not done") + ", reason " + s.ExitReason + (i.Cancelled ? " cancelled" : "") + (result == null ? "" : ", social " + result)
                    + "; next " + (next == null ? "none" : PklName(next.InteractionObjectPair) + " " + next.GetPriority().Level + " " + next.GetPriority().Value.ToString("0.00"));
                if (s.ObjectId.Value == sPklTestSim) sPklTestEnd = line;
                PklWrite(line);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPkl + 2]++; }
        }

        // At most 60 lines in a minute of real time.
        static void PklWrite(string line)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sPklMinute) { sPklMinute = minute; sPklInMinute = 0; }
            if (++sPklInMinute > 60) { PatchCounters()[kPkl + 3]++; return; }
            DiagLine(line);
            PatchCounters()[kPkl + 1]++;
        }
    }
}
