using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Reactions that never end after a reset (docs/12400). No tuning value changes. [verified, decompiled]. Counters are would /
    // fixed / errors.
    //
    //   simbroadcastreset  [111000-111002] a Sim reset while vomiting, howling, streaking ... no longer makes everybody near react for good
    //   simbroadcastold    [111003-111005] after a load: the same for a trigger that sits in the save already (changes saved data; save test simbroadcastold-save)
    //
    // The actions keep their ReactionBroadcaster in a local variable or a field no Cleanup touches and end it only on the normal way
    // out. The lot keeps it (Lot.mSavedData.mReactions), also in the save. After InteractionQueue.OnReset none of the actions of this
    // Sim runs any more, so what they started can go. Orders that another fix keeps in the queue never began and own none.
    public static partial class Fixes
    {
        const int kSbrReset = 111000, kSbrOld = 111003;
        const BindingFlags kSbrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SbrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SbrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SbrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SbrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSbrActor = typeof(InteractionQueue).GetField("mActor", kSbrAll), sSbrSaved = typeof(Lot).GetField("mSavedData", kSbrAll),
            sSbrDone = typeof(ReactionBroadcaster).GetField("bReadyToDispose", kSbrAll);
        static readonly FieldInfo sSbrList = sSbrSaved != null ? sSbrSaved.FieldType.GetField("mReactions", kSbrAll) : null;

        static readonly FieldInfo sSbrRunning = typeof(InteractionQueue).GetField("mRunningInteractions", kSbrAll);

        // Class and callback | actions that start it (for the look after a load). "+": a moodlet uses it too and keeps its own (SbrOfBuff).
        // Without actions the callback is a method of the action itself, so the delegate's Target tells which action and whose it is,
        // also for the three that broadcast from an object (doll house, trailer, business planner).
        static readonly string[] kSbrSites =
        {
            "Sims3.Gameplay.ActorSystems.BuffNauseous.AddRepelReaction|Vomit,ThrowUpOutside,MedicalEmergency",
            "+Sims3.Gameplay.ActorSystems.BuffSickAndTired.DisgustSims|CoughingFit",
            "+Sims3.Gameplay.ActorSystems.BuffSmelly.OnEnterBroadcastCallback|LickClean",
            "Sims3.Gameplay.Objects.Insect.Terrarium+EatBug.BroadcastCallback|EatBug",
            "Sims3.Gameplay.ActorSystems.OccultWerewolf+TerrifyingHowl.ReactToTerrifyingHowl|TerrifyingHowl",
            "Sims3.Gameplay.ActorSystems.OccultWerewolf+HowlAtTheMoon.PushHowlAtTheMoon|HowlAtTheMoon",
            "Sims3.Gameplay.ActorSystems.OccultWerewolf+WerewolfScratchObject.PushAskToBehave|WerewolfScratchObject",
            "Sims3.Gameplay.ActorSystems.OccultWerewolf+TransformationBase.AddTerrifiedBuff|",
            "Sims3.Gameplay.Actors.Sim+Streak.ReactToStreaker|",
            "Sims3.Gameplay.Actors.Sim+Streak.CheckForChild|",
            "Sims3.Gameplay.Socializing.SocialInteractionA.ReactToSocialCallback|",
            "Sims3.Gameplay.Objects.CookingObjects.EatHeldFood.OnEnterCreepedOut|",
            "Sims3.Gameplay.Objects.Toys.DollHouse+Play.EnjoyBroadcastCallback|",
            "Sims3.Gameplay.Objects.Miscellaneous.ActorTrailer+WooHoo.PublicWooHooReactionCallback|",
            "Sims3.Gameplay.Academics.AcademicBusinessPlanner+UseBusinessPlanner.BroadcastCallback|",
        };
        static readonly Dictionary<IntPtr, string> sSbrByMethod = new Dictionary<IntPtr, string>();

        static void ApplyBroadcastReset()
        {
            if (!ShortcutOn("simbroadcastreset") && !ShortcutOn("simbroadcastold")) return;
            if (!SbrReady()) return;
            if (ShortcutOn("simbroadcastreset"))
                Patch(typeof(InteractionQueue), "OnReset", Type.EmptyTypes, typeof(SbrResetHook), "ResetHook", "ResetOrig");
            if (ShortcutOn("simbroadcastold"))
            {
                World.OnWorldLoadFinishedEventHandler -= SbrWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += SbrWorldLoaded;
            }
        }

        // The callbacks by method, because another fix may have changed the body of one (its class name then differs).
        static bool SbrReady()
        {
            if (sSbrByMethod.Count > 0) return true;
            if (!SbrHave("simbroadcastreset", sSbrActor, "InteractionQueue.mActor") || !SbrHave("simbroadcastreset", sSbrList, "Lot.mSavedData.mReactions")
                || !SbrHave("simbroadcastreset", sSbrDone, "ReactionBroadcaster.bReadyToDispose") || !SbrHave("simbroadcastreset", sSbrRunning, "InteractionQueue.mRunningInteractions")) return false;
            foreach (string k in kSbrSites)
            {
                string n = k.TrimStart('+').Split('|')[0];
                int dot = n.LastIndexOf('.');
                Type t = typeof(Sim).Assembly.GetType(n.Substring(0, dot)) ?? typeof(Toilet).Assembly.GetType(n.Substring(0, dot));
                MethodInfo m = t != null ? t.GetMethod(n.Substring(dot + 1), kSbrAll) : null;
                if (SbrHave("simbroadcastreset", m, n)) sSbrByMethod[m.MethodHandle.Value] = k;
            }
            return sSbrByMethod.Count > 0;
        }

        // End it? Started by one of the listed actions of this Sim, not ended yet, not a moodlet's own, and the action is over.
        internal static bool SbrEnd(bool listed, bool ofThisSim, bool ended, bool ofBuff, bool stillRuns) { return listed && ofThisSim && !ended && !ofBuff && !stillRuns; }

        // Does a moodlet of the Sim hold it (Irb, mDisgustBroadcaster ...)?
        static bool SbrOfBuff(Sim s, ReactionBroadcaster b)
        {
            if (s.BuffManager == null) return false;
            foreach (BuffInstance i in s.BuffManager.Buffs)
                for (Type t = i != null ? i.GetType() : null; t != null && t != typeof(object); t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(kSbrAll | BindingFlags.DeclaredOnly))
                        if (f.FieldType == typeof(ReactionBroadcaster) && !f.IsStatic && f.GetValue(i) == b) return true;
            return false;
        }

        static string SbrSite(ReactionBroadcaster b)
        {
            Delegate d = b != null ? b.OnEnterCallback : null;
            string k = null;
            if (d != null && d.Method != null) sSbrByMethod.TryGetValue(d.Method.MethodHandle.Value, out k);
            return k;
        }

        static InteractionInstance SbrAction(ReactionBroadcaster b) { return b.OnEnterCallback != null ? b.OnEnterCallback.Target as InteractionInstance : null; }

        // The Sim whose action started it: the actor of the action, else the Sim it broadcasts from.
        static Sim SbrOwner(ReactionBroadcaster b)
        {
            InteractionInstance i = SbrAction(b);
            return i != null ? i.InstanceActor : b.BroadcastingObject as Sim;
        }

        // Is the action that started it still in the queue of the Sim? By the action itself, or by its class for a shared callback.
        static bool SbrRuns(Sim s, InteractionInstance action, string makers)
        {
            List<InteractionInstance> all = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
            all.AddRange((IEnumerable<InteractionInstance>)sSbrRunning.GetValue(s.InteractionQueue));
            foreach (InteractionInstance i in all)
            {
                if (i == null) continue;
                if (i == action) return true;
                if (action == null)
                    for (Type t = i.GetType(); t != null; t = t.BaseType)
                        if (Array.IndexOf(makers.Split(','), t.Name) >= 0) return true;
            }
            return false;
        }

        static List<ReactionBroadcaster> SbrOn(Lot lot) { return new List<ReactionBroadcaster>((List<ReactionBroadcaster>)sSbrList.GetValue(sSbrSaved.GetValue(lot))); }

        public class SbrResetHook
        {
            public void ResetHook()
            {
                ResetOrig();
                try
                {
                    Sim s = sSbrActor.GetValue(this) as Sim;
                    if (s == null || s.HasBeenDestroyed) return;
                    Lot lot = s.LotCurrent ?? LotManager.GetWorldLot();  // where ReactionBroadcaster.Init puts it; MoveReactions keeps it with the Sim
                    foreach (ReactionBroadcaster b in SbrOn(lot))
                    {
                        string k = SbrSite(b);
                        if (k == null || !SbrEnd(true, SbrOwner(b) == s, (bool)sSbrDone.GetValue(b), k[0] == '+' && SbrOfBuff(s, b), false) || !SbrTry("simbroadcastreset", kSbrReset)) continue;
                        b.EndBroadcast();  // the lot drops it at its next look
                        SbrDone((bool)sSbrDone.GetValue(b), kSbrReset);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbrReset + 2]++; }
            }
            public void ResetOrig() { }
        }

        // ---- simbroadcastold ---------------------------------------------------------------------------------------------------

        static void SbrWorldLoaded(object sender, EventArgs e)
        {
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, delegate { SbrSweepSave("load"); }, "Ts3Fixes.simbroadcastold", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kSbrOld + 2]++; }
        }

        // One look over all lots: ends what an action that no longer runs left behind. A Sim saved in the middle of the action keeps it.
        public static object SbrSweepSave(string why)
        {
            int left = 0, runs = 0;
            try
            {
                if (!SbrReady()) return "simbroadcastold sweep: not ready";
                List<Lot> lots = new List<Lot>();
                foreach (Lot l in LotManager.AllLots) lots.Add(l);
                if (!lots.Contains(LotManager.GetWorldLot())) lots.Add(LotManager.GetWorldLot());
                foreach (Lot lot in lots)
                    foreach (ReactionBroadcaster b in lot != null ? SbrOn(lot) : new List<ReactionBroadcaster>())
                    {
                        string k = SbrSite(b);
                        if (k == null) continue;
                        InteractionInstance act = SbrAction(b);
                        Sim s = SbrOwner(b);
                        if (act == null && s == null) continue;  // broadcast by an object with a callback of its own, as the rubbish heap does
                        bool gone = s == null || s.HasBeenDestroyed, run = !gone && SbrRuns(s, act, k.Split('|')[1]);
                        if (run) runs++;
                        if (!SbrEnd(true, true, (bool)sSbrDone.GetValue(b), k[0] == '+' && !gone && SbrOfBuff(s, b), run)) continue;
                        left++;
                        if (!SbrTry("simbroadcastold", kSbrOld)) continue;
                        b.EndBroadcast();
                        SbrDone((bool)sSbrDone.GetValue(b), kSbrOld);
                    }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSbrOld + 2]++; }
            string line = "simbroadcastold sweep (switch " + (ShortcutOn("simbroadcastold") ? "on" : "off") + ", " + why + "): left behind " + left + ", action runs " + runs;
            DiagLine(line);
            return line;
        }
    }
}
