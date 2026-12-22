using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Fans of a star, and friends at the velvet ropes (docs/10900). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors. An order of the player is OrdIs, a Sim of the player OrdPlayer (QueueOrders.cs, docs/9000).
    //
    //   fanwaits    [96000-96002] a fan who wants an autograph or a photo with the star waits until neither of them has an order of the player
    //   fanagain    [96003-96005] a fan who could not react is taken off the star's list, so that he can react another time
    //   ropesgroup  [96006-96008] a friend who is stopped at the ropes stays with the player's Sim and does not go home
    public static partial class Fixes
    {
        const int kFanWait = 96000, kFanAgain = 96003, kFanRopes = 96006;
        const BindingFlags kFanAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FanDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FanTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FanDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FanHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sFanStar = typeof(Celebrity).GetField("mOwner", kFanAll), sFanList = typeof(Celebrity).GetField("mWaitingToReact", kFanAll);
        static readonly MethodInfo sFanPush = typeof(Celebrity).GetMethod("PushReactionToCelebrityInteraction", kFanAll);
        delegate bool FanPushFn(Sim actor, InteractionDefinition interactionDefinition, InteractionPriorityLevel priorityLevel);

        static void ApplyFansAndRopes()
        {
            bool members = FanHave("fanwaits", sFanStar, "Celebrity.mOwner") && FanHave("fanwaits", sFanList, "Celebrity.mWaitingToReact") && FanHave("fanwaits", sFanPush, "Celebrity.PushReactionToCelebrityInteraction");
            if (ShortcutOn("fanwaits") && members)
            {
                Patch(typeof(Celebrity), "PushReactionToCelebrityInteraction", new Type[] { typeof(Sim), typeof(InteractionDefinition), typeof(InteractionPriorityLevel) }, typeof(FanPushHook), "PushHook", "PushOrig");
                World.OnWorldQuitEventHandler -= FanWorldQuit;
                World.OnWorldQuitEventHandler += FanWorldQuit;
            }
            if (ShortcutOn("fanagain") && members)
                Patch(typeof(Celebrity), "OnEntered", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(FanNearHook), "NearHook", "NearOrig");
            if (ShortcutOn("ropesgroup"))
            {
                Patch(typeof(Sim), "MakeSimGoHome", new Type[] { typeof(Sim), typeof(bool), typeof(InteractionPriority), typeof(Sim.WalkStyle), typeof(Callback), typeof(Callback), typeof(Callback) }, typeof(FanHomeHook), "HomeHook", "HomeOrig");
                Patch(typeof(VelvetRopes.EmergencyExit), "Run", Type.EmptyTypes, typeof(FanExitHook), "ExitHook", "ExitOrig");
                Patch(typeof(SocialCallback), "BouncerAskToGetInFailure", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(FanNoHook), "NoHook", "NoOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // What becomes of a request that waits? 0 it goes on waiting, 1 now, 2 forgotten: they are not in one place any more.
        internal static int FanNext(bool together, bool starBusy, bool fanBusy) { return !together ? 2 : starBusy || fanBusy ? 0 : 1; }

        // ---- fanwaits ----------------------------------------------------------------------------------------------------

        sealed class FanAsk { public Celebrity C; public Sim Star, Fan; public InteractionDefinition What; public InteractionPriorityLevel Level; }
        static readonly List<FanAsk> sFanAsks = new List<FanAsk>();
        static readonly Dictionary<Sim, Sim> sFanTurn = new Dictionary<Sim, Sim>();  // star -> the fan who was let go last: one after the other
        static AlarmHandle sFanAlarm = AlarmHandle.kInvalidHandle;

        static void FanWorldQuit(object sender, EventArgs e) { sFanAsks.Clear(); sFanTurn.Clear(); sFanAlarm = AlarmHandle.kInvalidHandle; }

        static bool FanBusy(Sim s)
        {
            if (!OrdPlayer(s) || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (OrdIs(i)) return true;
            return false;
        }

        // The request goes with the priority High or that of an order, and the star's side of it takes that over: the running order of the
        // star would end, and so would the one of a household Sim who is the fan. True: it waits.
        static bool FanHold(Celebrity c, Sim fan, InteractionDefinition what, InteractionPriorityLevel level)
        {
            Sim star = sFanStar.GetValue(c) as Sim;
            if (level < InteractionPriorityLevel.UserDirected || star == null || fan == null || !FanBusy(star) && !FanBusy(fan) || !FanTry("fanwaits", kFanWait)) return false;
            c.RemoveSimFromWaitingToReactList(fan);  // that list is saved with the game, the request is not
            foreach (FanAsk had in sFanAsks) if (had.Star == star && had.Fan == fan) return true;
            FanAsk a = new FanAsk();
            a.C = c; a.Star = star; a.Fan = fan; a.What = what; a.Level = level;
            sFanAsks.Add(a);
            if (sFanAlarm == AlarmHandle.kInvalidHandle)
                sFanAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, FanTick, 1f, TimeUnit.Minutes, "ts3fixes: fans who wait", AlarmType.NeverPersisted, null);
            FanDone(FanBusy(star) || FanBusy(fan), kFanWait);
            return true;
        }

        // Is somebody who waited before on his way to this star, or with him?
        static bool FanTurnTaken(Sim star)
        {
            Sim f;
            if (!sFanTurn.TryGetValue(star, out f)) return false;
            if (!f.HasBeenDestroyed && f.InteractionQueue != null) foreach (InteractionInstance i in f.InteractionQueue.InteractionList) if (i.Target == star) return true;
            sFanTurn.Remove(star);
            return false;
        }

        // Still in one place: the same lot, and out in the street within the distance at which EA lets people notice the star.
        static bool FanTogether(FanAsk a)
        {
            if (a.Star.HasBeenDestroyed || a.Fan.HasBeenDestroyed || a.Star.LotCurrent == null || a.Star.LotCurrent != a.Fan.LotCurrent) return false;
            return !a.Star.LotCurrent.IsWorldLot || a.Star.GetDistanceToObject(a.Fan) <= Celebrity.kBroadcasterParamsEp3Celebrity.PulseRadius;
        }

        public static void FanTick()
        {
            for (int i = sFanAsks.Count - 1; i >= 0; i--)
            {
                FanAsk a = sFanAsks[i];
                try
                {
                    int next = FanNext(FanTogether(a), FanBusy(a.Star) || FanTurnTaken(a.Star), FanBusy(a.Fan));
                    if (next == 0) continue;
                    sFanAsks.RemoveAt(i);
                    if (next != 1 || !((FanPushFn)Bind(typeof(FanPushFn), a.C, sFanPush))(a.Fan, a.What, a.Level)) continue;  // EA's Test is asked again
                    ((List<Sim>)sFanList.GetValue(a.C)).Add(a.Fan);  // as after EA's own push
                    sFanTurn[a.Star] = a.Fan;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFanWait + 2]++; sFanAsks.Remove(a); }
            }
            if (sFanAsks.Count > 0) return;
            sFanTurn.Clear();
            AlarmManager.Global.RemoveAlarm(sFanAlarm);
            sFanAlarm = AlarmHandle.kInvalidHandle;
        }

        public class FanPushHook
        {
            public bool PushHook(Sim actor, InteractionDefinition interactionDefinition, InteractionPriorityLevel priorityLevel)
            {
                try { if (FanHold((Celebrity)(object)this, actor, interactionDefinition, priorityLevel)) return true; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFanWait + 2]++; }
                return PushOrig(actor, interactionDefinition, priorityLevel);
            }
            public bool PushOrig(Sim actor, InteractionDefinition interactionDefinition, InteractionPriorityLevel priorityLevel) { return false; }
        }

        // ---- fanagain ----------------------------------------------------------------------------------------------------

        // EA puts a Sim who comes near on the list and takes him off when he has reacted, or when the reaction was refused; but not when the
        // photo was not even tried (he has two things in his queue, or an order) and not when a wave or a boo was refused. On the list
        // he never reacts to this star again; the list is saved with the game.
        static void FanStuck(Celebrity c, Sim fan)
        {
            try
            {
                List<Sim> l = (List<Sim>)sFanList.GetValue(c);
                if (fan == null || fan.InteractionQueue == null || !l.Contains(fan)) return;
                Sim star = sFanStar.GetValue(c) as Sim;
                foreach (InteractionInstance i in fan.InteractionQueue.InteractionList)
                    if (i is ReactionInteraction || i.Target == star) return;  // it is still to come
                if (!FanTry("fanagain", kFanAgain)) return;
                l.Remove(fan);
                FanDone(!l.Contains(fan), kFanAgain);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFanAgain + 2]++; }
        }

        public class FanNearHook
        {
            public void NearHook(Sim actor, ReactionBroadcaster broadcaster)
            {
                FanStuck((Celebrity)(object)this, actor);  // from an earlier time, or from an old save
                NearOrig(actor, broadcaster);
                FanStuck((Celebrity)(object)this, actor);
            }
            public void NearOrig(Sim actor, ReactionBroadcaster broadcaster) { }
        }

        // ---- ropesgroup --------------------------------------------------------------------------------------------------

        static readonly List<Sim> sFanStays = new List<Sim>();  // stopped at the ropes at this moment

        // Is this NPC out with a Sim of the player who is on the lot too?
        static bool FanWithPlayer(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.IsSelectable) return false;
            GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
            if (g != null) foreach (Sim m in g.Participants) if (m != s && OrdPlayer(m) && m.LotCurrent == s.LotCurrent) return true;
            return false;
        }

        public class FanHomeHook
        {
            public static bool HomeHook(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, Callback startedCallback, Callback completedCallback, Callback failedCallback)
            {
                try
                {
                    if (sFanStays.Count > 0 && sFanStays.Contains(sim) && FanWithPlayer(sim) && FanTry("ropesgroup", kFanRopes))
                    {
                        PatchCounters()[kFanRopes + 1]++;
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFanRopes + 2]++; }
                return HomeOrig(sim, drivenSimsGoHomeWith, priority, walkStyle, startedCallback, completedCallback, failedCallback);
            }
            public static bool HomeOrig(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, Callback startedCallback, Callback completedCallback, Callback failedCallback) { return false; }
        }

        // The bouncer is talking to somebody else: EA sends every NPC home at once. The method walks, so a reset may end it: the finally runs then too.
        public class FanExitHook
        {
            public bool ExitHook()
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor;
                bool stays = s != null && !s.IsSelectable;
                if (stays) sFanStays.Add(s);
                try { return ExitOrig(); }
                finally { if (stays) sFanStays.Remove(s); }
            }
            public bool ExitOrig() { return false; }
        }

        // The bouncer says no.
        public class FanNoHook
        {
            public static void NoHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                sFanStays.Add(actor); sFanStays.Add(target);
                try { NoOrig(actor, target, interaction, topic, i); }
                finally { sFanStays.Remove(actor); sFanStays.Remove(target); }
            }
            public static void NoOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }
    }
}
