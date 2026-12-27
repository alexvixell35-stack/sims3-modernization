using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Snowmen built by two, and chairs at three parties (docs/12237). All ON by default. No tuning value changes. [verified,
    // decompiled]. Counters are would / fixed / errors.
    //
    //   snowtogether  [114830-114832] the invited Sim who is there first waits for the one who asked, while that one is on the way
    //   snowhelper    [114833-114835] both builders are recorded, and both know the new kind of snowman
    //   partychairs   [114836-114838] a chair on the lot gives the bonus that EA's tuning asks for
    public static partial class Fixes
    {
        const int kSnwWait = 114830, kSnwHelper = 114833, kSnwChairs = 114836;

        const BindingFlags kSnwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void SnwLearn(Sim sim, Snowman.SnowmanType type);
        static readonly FieldInfo sSnwOf = typeof(Snowman.MakeSnowman).GetField("mSnowman", kSnwAll), sSnwState = typeof(Snowman).GetField("mCurrentState", kSnwAll), sSnwKind = typeof(Snowman).GetField("mSnowmanType", kSnwAll),
            sSnwHelperId = typeof(Snowman).GetField("mHelperSimID", kSnwAll), sSnwLimit = typeof(InteractionInstance).GetField("kNumMinToWaitOnSyncStart", kSnwAll), sSnwPoints = typeof(HouseParty).GetField("mBonusPartyPoints", kSnwAll);
        static readonly MethodInfo sSnwLearn = typeof(Snowman).GetMethod("UpdateKnownSnowmanTypesForSim", kSnwAll);
        const int kSnwNothing = 0, kSnwPropsAdded = 4;  // Snowman.SnowmanState, a private enum

        static bool SnwHave(string sw, params object[] members)
        {
            foreach (object m in members) if (m == null) { AppliedLog().Add(sw + ": a field or method of EA's was not found"); return false; }
            return true;
        }

        static Snowman SnwOf(Snowman.MakeSnowman m) { return (Snowman)sSnwOf.GetValue(m); }
        static int SnwState(Snowman s) { return Convert.ToInt32(sSnwState.GetValue(s)); }

        static bool SnwTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SnwDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static void ApplySnowman2()
        {
            if (ShortcutOn("snowtogether") && SnwHave("snowtogether", sSnwOf, sSnwState, sSnwLimit))
            {
                Patch(typeof(Snowman.MakeSnowman), "LoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SnwLoopHook), "LoopHook", "LoopOrig");
                Patch(typeof(Snowman.MakeSnowman), "Cleanup", Type.EmptyTypes, typeof(SnwCleanHook), "CleanHook", "CleanOrig");
            }
            if (ShortcutOn("snowhelper") && SnwHave("snowhelper", sSnwOf, sSnwState, sSnwKind, sSnwHelperId, sSnwLearn))
            {
                Patch(typeof(Snowman.MakeSnowman), "SendBuildEvents", Type.EmptyTypes, typeof(SnwEventsHook), "EventsHook", "EventsOrig");
                Patch(typeof(Snowman.MakeSnowman), "OnAnimationEvent", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(SnwAnimHook), "AnimHook", "AnimOrig");
            }
            if (ShortcutOn("partychairs") && SnwHave("partychairs", sSnwPoints))
            {
                Patch(typeof(TailgatingParty), "OnHappening", Type.EmptyTypes, typeof(SnwTailHook), "TailHook", "TailOrig");
                Patch(typeof(VictoryParty), "OnHappening", Type.EmptyTypes, typeof(SnwVictoryHook), "VictoryHook", "VictoryOrig");
                Patch(typeof(MasqueradeBall), "OnHappening", Type.EmptyTypes, typeof(SnwBallHook), "BallHook", "BallOrig");
            }
        }

        // ---- snowtogether

        // Pure rule (also used by the check): only a helper who came through the invitation, who is alone at a snowman that nobody
        // has begun, and only while the one who asked is on the way and EA's limit for a partner is not over.
        internal static bool SnwWaits(bool invited, bool begun, int there, bool coming, float waited, float limit)
        {
            return invited && !begun && there == 1 && coming && waited < limit;
        }

        // Is the Sim who asked on the way to this snowman? started: only when his action runs. Otherwise it may also be the next one
        // in his queue (he is still ending the talk).
        static bool SnwComing(Snowman snowman, Snowman.MakeSnowman not, bool started)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                int at = 0;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    Snowman.MakeSnowman m = i as Snowman.MakeSnowman;
                    if (m != null && m != not && m.PushedFromSocial && !m.IsHelper && m.Target == snowman && !m.Cancelled)
                    {
                        if (s.InteractionQueue.IsRunning(m, true)) return !s.HasExitReason(ExitReason.Default);
                        return !started && at <= 1;
                    }
                    at++;
                }
            }
            return false;
        }

        static bool SnwHold(Snowman.MakeSnowman m, float waited)
        {
            Snowman snowman = SnwOf(m);
            if (snowman == null || !m.IsHelper) return false;
            bool begun = SnwState(snowman) != kSnwNothing;
            // the search over all Sims only when everything else fits
            if (!SnwWaits(m.PushedFromSocial, begun, snowman.ActorsUsingMe.Count, true, waited, (int)sSnwLimit.GetValue(null)) || !SnwComing(snowman, m, false)) return false;
            if (!SnwTry("snowtogether", kSnwWait)) return false;
            SnwDone(true, kSnwWait);
            return true;
        }

        public class SnwLoopHook
        {
            // Once per sim minute (EA's tuning) for each builder.
            private void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                bool hold = false;
                try { hold = SnwHold((Snowman.MakeSnowman)(object)this, loopData.mLifeTime); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSnwWait + 2]++; }
                if (hold) { ((Snowman.MakeSnowman)(object)this).Actor.TryGroupTalk(); return; }  // the rest of EA's callback, as while two are there
                LoopOrig(smc, loopData);
            }
            private void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // The last one leaves a snowman that nobody has begun: EA removes it. Not while the one who asked is walking to it; his own
        // cleanup removes it when he gives up.
        static void SnwKeep(Snowman.MakeSnowman m)
        {
            Snowman snowman = SnwOf(m);
            if (snowman == null || snowman.HasBeenDestroyed || SnwState(snowman) != kSnwNothing) return;
            foreach (Sim s in snowman.ActorsUsingMe) if (s != m.Actor) return;
            if (!SnwComing(snowman, m, true) || !SnwTry("snowtogether", kSnwWait)) return;
            if (snowman.ActorsUsingMe.Contains(m.Actor)) snowman.RemoveFromUseList(m.Actor);
            sSnwOf.SetValue(m, null);  // EA's cleanup then only does its general part
            SnwDone(true, kSnwWait);
        }

        public class SnwCleanHook
        {
            public void CleanHook()
            {
                try { SnwKeep((Snowman.MakeSnowman)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSnwWait + 2]++; }
                CleanOrig();
            }
            public void CleanOrig() { }
        }

        // ---- snowhelper

        static void SnwRecord(Snowman.MakeSnowman m)
        {
            Snowman snowman = SnwOf(m);
            foreach (Sim s in snowman.ActorsUsingMe)
            {
                if (s == m.Actor) continue;  // everybody else there has helped: EA's own rule for the wish in this method
                ulong id = s.SimDescription.SimDescriptionId;
                if ((ulong)sSnwHelperId.GetValue(snowman) == id || !SnwTry("snowhelper", kSnwHelper)) return;
                sSnwHelperId.SetValue(snowman, id);
                SnwDone((ulong)sSnwHelperId.GetValue(snowman) == id, kSnwHelper);
                return;
            }
        }

        public class SnwEventsHook
        {
            // Called once by the maker, right after EA has recorded him.
            private void EventsHook()
            {
                try { SnwRecord((Snowman.MakeSnowman)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSnwHelper + 2]++; }
                EventsOrig();
            }
            private void EventsOrig() { }
        }

        public class SnwAnimHook
        {
            // The snowman is finished: the kind is known now. The helper may have ended his action before.
            public void AnimHook(StateMachineClient sender, IEvent evt)
            {
                AnimOrig(sender, evt);
                try
                {
                    Snowman snowman = SnwOf((Snowman.MakeSnowman)(object)this);
                    if (snowman == null || SnwState(snowman) != kSnwPropsAdded || !ShortcutOn("snowhelper")) return;
                    ulong id = (ulong)sSnwHelperId.GetValue(snowman);
                    if (id == 0) return;
                    SimDescription d = SimDescription.Find(id);
                    if (d != null && d.CreatedSim != null) ((SnwLearn)Bind(typeof(SnwLearn), null, sSnwLearn))(d.CreatedSim, (Snowman.SnowmanType)sSnwKind.GetValue(snowman));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSnwHelper + 2]++; }
            }
            public void AnimOrig(StateMachineClient sender, IEvent evt) { }
        }

        // ---- partychairs

        // Pure rules (also used by the check). EA asks for objects with exactly the tuned name; the catalogue's chairs are called
        // chairDining..., chairLiving..., chairLounge... So the tuned name is taken as the beginning of the object's name.
        internal static bool SnwNamed(string name, string wanted)
        {
            return !string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(wanted) && name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool SnwMissed(string[] names, string[] wanted)
        {
            if (wanted == null || wanted.Length == 0) return false;
            int exact = 0;
            bool[] have = new bool[wanted.Length];
            foreach (string n in names)
                for (int i = 0; i < wanted.Length; i++)
                {
                    if (n == wanted[i]) exact++;
                    if (SnwNamed(n, wanted[i])) have[i] = true;
                }
            if (exact == wanted.Length) return false;  // EA gives the bonus itself
            foreach (bool h in have) if (!h) return false;
            return true;
        }

        static void SnwChairs(HouseParty party, Type kind)
        {
            try
            {
                string[] wanted = (string[])kind.GetField("kObjectsNeededForParty", kSnwAll).GetValue(null);
                float bonus = (float)kind.GetField("kObjectsOnLotBonus", kSnwAll).GetValue(null);
                if (party.Lot == null) return;
                List<string> names = new List<string>();
                foreach (GameObject o in party.Lot.GetObjects<GameObject>()) if (o != null) names.Add(o.ObjectInstanceName);
                if (!SnwMissed(names.ToArray(), wanted) || !SnwTry("partychairs", kSnwChairs)) return;
                float before = (float)sSnwPoints.GetValue(party);
                party.AddBonusPointsToPartyScore(bonus);
                SnwDone((float)sSnwPoints.GetValue(party) == before + bonus, kSnwChairs);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSnwChairs + 2]++; }
        }

        // The parties of townies are subclasses and call these.
        public class SnwTailHook
        {
            public void TailHook() { SnwChairs((HouseParty)(object)this, typeof(TailgatingParty)); TailOrig(); }
            public void TailOrig() { }
        }
        public class SnwVictoryHook
        {
            public void VictoryHook() { SnwChairs((HouseParty)(object)this, typeof(VictoryParty)); VictoryOrig(); }
            public void VictoryOrig() { }
        }
        public class SnwBallHook
        {
            public void BallHook() { SnwChairs((HouseParty)(object)this, typeof(MasqueradeBall)); BallOrig(); }
            public void BallOrig() { }
        }
    }
}
