using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Round the fire (docs/12377). Four switches, ON by default. No tuning value changes. [verified, decompiled]. Counters are
    // would / fixed / errors.
    //
    //   bonfirecold     [118831-118833] a bonfire that was put out, reset or deleted stops warming; one look at world load
    //   firepitjoin     [118834-118836] "Ask to join" at a lit fire pit gives marshmallows instead of a roast without food
    //   ghoststoryend   [118837-118839] listeners of a ghost story whose teller is gone get free
    //   calljarsfree    [118840-118842] calling a mummy with six or more canopic jars takes five, not none
    public static partial class Fixes
    {
        const int kBnfCold = 118831, kBnfJoin = 118834, kBnfStory = 118837, kBnfJars = 118840;
        const BindingFlags kBnfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sBnfCast = typeof(BonFire).GetField("mCozyFireEffectBroadcast", kBnfAll);
        static readonly FieldInfo sBnfPit = typeof(FirePit.AskToJoinFirePit).GetField("mFirePit", kBnfAll);
        static readonly FieldInfo sBnfMarsh = BnfNested(typeof(FirePit), "RoastMarshmallow", "RoastMarshmallowSingleton");
        static readonly FieldInfo sBnfPoke = BnfNested(typeof(FirePit), "PokeFire", "Singleton");

        static FieldInfo BnfNested(Type outer, string type, string field)
        {
            Type t = outer.GetNestedType(type, BindingFlags.Public | BindingFlags.NonPublic);
            return t == null ? null : t.GetField(field, kBnfAll);
        }

        static void ApplyBonfireSmall()
        {
            if (sBnfCast != null) Patch(typeof(BonFire), "SetFireState", typeof(BnfFireHook), "StateHook", "StateOrig");
            else AppliedLog().Add("bonfirecold: not found: BonFire.mCozyFireEffectBroadcast");
            if (sBnfPit != null && sBnfMarsh != null && sBnfPoke != null) Patch(typeof(FirePit.AskToJoinFirePit), "PushSitAndWait", new Type[] { typeof(Sim) }, typeof(BnfPitHook), "PushHook", "PushOrig");
            else AppliedLog().Add("firepitjoin: not found: a member of FirePit");
            Patch(typeof(Sim.TellGhostStory), "add_AudienceDisperseEvent", new Type[] { typeof(Sim.TellGhostStory.ExitListenToGhostStoryInteraction) }, typeof(BnfStoryHook), "AddHook", "AddOrig");
            Patch(typeof(Sim.TellGhostStory), "GetParticipants", new Type[] { typeof(Sim) }, typeof(BnfListHook), "ListHook", "ListOrig");
            Patch(typeof(Sarcophagus), "GetMummyIngredients", new Type[] { typeof(Sim), typeof(bool) }, typeof(BnfJarHook), "JarHook", "JarOrig");
        }

        // ---- bonfirecold -------------------------------------------------------------------------------------------------

        // EA ends the warmth only when the fire burns out by itself (ReduceFireLevel). Same end here: Dispose, then null; Dispose takes
        // the moodlet from the Sims it had reached. Lighting makes a new one because the field is null.
        static void BnfCool(BonFire b)
        {
            try
            {
                ReactionBroadcaster r = b == null ? null : sBnfCast.GetValue(b) as ReactionBroadcaster;
                if (r == null) return;
                if (!ShortcutOn("bonfirecold")) { PatchCounters()[kBnfCold]++; return; }
                sBnfCast.SetValue(b, null);
                r.Dispose();
                PatchCounters()[kBnfCold + 1]++;
            }
            catch (Exception) { PatchCounters()[kBnfCold + 2]++; }
        }

        public class BnfFireHook
        {
            public void StateHook(int state)
            {
                object self = this;
                // 0 = FireState.Out. EA's own burn-out has the field at null already.
                if (state == 0) BnfCool(self as BonFire);
                StateOrig(state);
            }
            public void StateOrig(int state) { }
        }

        // Warmth left over in a save from before: bonfires that are out, in the world and in the pockets of Sims.
        internal static int BonfireColdWorldLoad()
        {
            if (sBnfCast == null || !ShortcutOn("bonfirecold")) return 0;
            int before = PatchCounters()[kBnfCold + 1];
            try
            {
                foreach (BonFire b in Sims3.Gameplay.Queries.GetObjects<BonFire>()) if (b != null && !b.IsFireLit()) BnfCool(b);
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.Inventory == null) continue;
                    foreach (BonFire b in s.Inventory.FindAll<BonFire>(false)) if (b != null && !b.IsFireLit()) BnfCool(b);
                }
            }
            catch (Exception) { PatchCounters()[kBnfCold + 2]++; }
            return PatchCounters()[kBnfCold + 1] - before;
        }

        // ---- firepitjoin -------------------------------------------------------------------------------------------------

        // EA tosses a coin: Roast or PokeFire. Roast is made without chosen food and ends at once. Its place takes EA's
        // RoastMarshmallow, which brings its own; the queue asks its test, and where that says no the guest pokes the fire.
        // An unlit pit is left to EA: nothing for a seated Sim fits there (docs/12377).
        static bool BnfPush(object self, Sim s)
        {
            try
            {
                FirePit p = sBnfPit.GetValue(self) as FirePit;
                if (p == null || s == null || s.InteractionQueue == null || !p.CanEnjoy || !ShortcutOn("firepitjoin")) return false;
                bool roast = RandomUtil.CoinFlip();
                if (!roast || !BnfAdd(sBnfMarsh, p, s)) BnfAdd(sBnfPoke, p, s);
                if (roast) PatchCounters()[kBnfJoin + 1]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kBnfJoin + 2]++; return false; }
        }

        static bool BnfAdd(FieldInfo singleton, FirePit p, Sim s)
        {
            return s.InteractionQueue.Add(((InteractionDefinition)singleton.GetValue(null)).CreateInstance(p, s, s.InheritedPriority(), false, true));
        }

        static InteractionInstance BnfLast(Sim s)
        {
            InteractionInstance last = null;
            if (s != null && s.InteractionQueue != null) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) last = i;
            return last;
        }

        // Switch off: EA's body has run at a lit pit; anything but a new PokeFire is the roast without food (or its refusal).
        static void BnfPushOff(object self, Sim s, InteractionInstance before)
        {
            try
            {
                FirePit p = sBnfPit.GetValue(self) as FirePit;
                if (p == null || !p.CanEnjoy || ShortcutOn("firepitjoin")) return;
                InteractionInstance last = BnfLast(s);
                if (last == null || last == before || last.InteractionDefinition != sBnfPoke.GetValue(null)) PatchCounters()[kBnfJoin]++;
            }
            catch (Exception) { PatchCounters()[kBnfJoin + 2]++; }
        }

        public class BnfPitHook
        {
            public void PushHook(Sim sim)
            {
                if (BnfPush(this, sim)) return;
                InteractionInstance before = BnfLast(sim);
                PushOrig(sim);
                BnfPushOff(this, sim, before);
            }
            public void PushOrig(Sim sim) { }
        }

        // ---- ghoststoryend -----------------------------------------------------------------------------------------------

        // A listener subscribes only after the waiting time. If the story has ended without him by then (teller reset, dead or
        // deleted), EA's call to disperse is over and nothing ends his loop. He gets the exit reason EA gives when a story is broken off.
        static void BnfLate(Sim.TellGhostStory story, Delegate value)
        {
            try
            {
                Sim.ListenToGhostStory l = value == null ? null : value.Target as Sim.ListenToGhostStory;
                if (story == null || l == null || l.InstanceActor == null) return;
                Sim teller = story.InstanceActor;
                if (teller != null && teller.InteractionQueue != null && teller.InteractionQueue.IsRunning(story, false)) return;
                bool on = ShortcutOn("ghoststoryend");
                PatchCounters()[on ? kBnfStory + 1 : kBnfStory]++;
                if (on) l.InstanceActor.AddExitReason(ExitReason.CanceledByScript);
            }
            catch (Exception) { PatchCounters()[kBnfStory + 2]++; }
        }

        public class BnfStoryHook
        {
            public void AddHook(Sim.TellGhostStory.ExitListenToGhostStoryInteraction value)
            {
                AddOrig(value);
                object self = this;
                BnfLate(self as Sim.TellGhostStory, value);
            }
            public void AddOrig(Sim.TellGhostStory.ExitListenToGhostStoryInteraction value) { }
        }

        // On his way out the listener asks for the teller's audience; a deleted teller has no lot and EA's body would throw.
        public class BnfListHook
        {
            public static List<Sim> ListHook(Sim actor)
            {
                if ((actor == null || actor.LotCurrent == null) && ShortcutOn("ghoststoryend")) return new List<Sim>();
                return ListOrig(actor);
            }
            public static List<Sim> ListOrig(Sim actor) { return null; }
        }

        // ---- calljarsfree ------------------------------------------------------------------------------------------------

        // EA marks the first five jars as in use, but returns every jar in the pocket; the order wants exactly five and fails with six,
        // and its Cleanup frees nothing. Only those five are returned now, so the order works and its Cleanup does its part.
        public class BnfJarHook
        {
            public List<CollectableRelic> JarHook(Sim sim, bool setInUse)
            {
                List<CollectableRelic> l = JarOrig(sim, setInUse);
                if (setInUse && l != null && l.Count > 5)
                {
                    bool on = ShortcutOn("calljarsfree");
                    PatchCounters()[on ? kBnfJars + 1 : kBnfJars]++;
                    if (on) l.RemoveRange(5, l.Count - 5);
                }
                return l;
            }
            public List<CollectableRelic> JarOrig(Sim sim, bool setInUse) { return null; }
        }

        // ---- harness checks: "run" EA's members and the hooks, "result" the counters (also to ts3native.log), "sweep" the load check --

        public static object BonfirecoldCheck(string what)
        {
            if (what == "sweep") return "bonfirecold sweep: ended " + BonfireColdWorldLoad();
            return BnfCheck("bonfirecold", what, kBnfCold, sBnfCast != null && EpSwapCount(typeof(BnfFireHook)) == 1);
        }
        public static object FirepitjoinCheck(string what) { return BnfCheck("firepitjoin", what, kBnfJoin, sBnfPit != null && sBnfMarsh != null && sBnfPoke != null && EpSwapCount(typeof(BnfPitHook)) == 1); }
        public static object GhoststoryendCheck(string what) { return BnfCheck("ghoststoryend", what, kBnfStory, EpSwapCount(typeof(BnfStoryHook)) == 1 && EpSwapCount(typeof(BnfListHook)) == 1); }
        public static object CalljarsfreeCheck(string what) { return BnfCheck("calljarsfree", what, kBnfJars, EpSwapCount(typeof(BnfJarHook)) == 1); }

        static object BnfCheck(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}
