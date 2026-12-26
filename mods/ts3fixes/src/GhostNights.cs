using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Ghosts at night and haunted things (docs/12223). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   ghosthomeagain  [113500-113502] a ghost whose way home was interrupted is asked again, every hour and after a load
    //   protectedcoward [113503-113505] a Sim under a promise of protection reacts to a ghost or a mummy without a script error
    //   gnomehauntload  [113506-113508] the haunted gnome keeps the time it has waited, over a load and a reset
    public static partial class Fixes
    {
        const int kGntHome = 113500, kGntCalm = 113503, kGntGnome = 113506;
        const BindingFlags kGntAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GntDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GntTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GntDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GntHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sGntStoneAlarm = typeof(Urnstone).GetField("mGhostAlarm", kGntAll);
        static readonly FieldInfo sGntHologram = typeof(Urnstone).GetField("mSimDescId", kGntAll);
        static readonly FieldInfo sGntGnomeAlarm = typeof(HauntedGnome).GetField("mGhostAlarm", kGntAll);
        const float kGntRepeatHours = 1f;  // our number: how long after an unanswered call home the next one comes

        static void ApplyGhostNights()
        {
            // Not behind its switch: GntMend asks for it at each load.
            World.OnWorldLoadFinishedEventHandler -= GntLoaded;
            World.OnWorldLoadFinishedEventHandler += GntLoaded;
            if (ShortcutOn("ghosthomeagain") && GntHave("ghosthomeagain", sGntStoneAlarm, "Urnstone.mGhostAlarm") && GntHave("ghosthomeagain", sGntHologram, "Urnstone.mSimDescId"))
                Patch(typeof(Urnstone), "AlarmCallbackReturnToGrave", Type.EmptyTypes, typeof(GntCallHook), "CallHook", "CallOrig");
            if (ShortcutOn("protectedcoward"))
            {
                Patch(typeof(Sim.GhostReaction), "Run", Type.EmptyTypes, typeof(GntGhostHook), "RunHook", "RunOrig");
                Patch(typeof(OccultMummy.MummyReaction), "Run", Type.EmptyTypes, typeof(GntMummyHook), "RunHook", "RunOrig");
                Patch(typeof(GhostHunter.ReactToAngryGhost), "Run", Type.EmptyTypes, typeof(GntAngryHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("gnomehauntload") && GntHave("gnomehauntload", sGntGnomeAlarm, "HauntedGnome.mGhostAlarm"))
            {
                Patch(typeof(HauntedGnome), "CreateGhostSpawnAlarm", new Type[] { typeof(float) }, typeof(GntWaitHook), "WaitHook", "WaitOrig");
                Patch(typeof(HauntedGnome), "OnLoad", Type.EmptyTypes, typeof(GntGnomeLoadHook), "LoadHook", "LoadOrig");
                Patch(typeof(HauntedGnome), "OnStartup", Type.EmptyTypes, typeof(GntGnomeStartHook), "StartHook", "StartOrig");
                Type info = typeof(GameObject).GetNestedType("ResetInformation", kGntAll);  // protected: the hook takes it as object
                if (GntHave("gnomehauntload", info, "GameObject.ResetInformation"))
                    Patch(typeof(HauntedGnome), "DoReset", new Type[] { info }, typeof(GntGnomeResetHook), "ResetHook", "ResetOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Only a ghost that EA's spawn put into the household of the townspeople. One without a household is ghosthomeback's case
        // (docs/12220): sent home as he is, he would end in an error.
        internal static bool GntOurs(bool playable, bool selectable, bool npcHousehold, bool angry, bool hologram) { return !playable && !selectable && npcHousehold && !angry && !hologram; }

        // The wait after a load or a reset: what was left of the old one, never more than EA's own.
        internal static float GntWait(float left, float full) { return left > 0f && left < full ? left : full; }

        // ---- ghosthomeagain ----------------------------------------------------------------------------------------------

        static bool GntOurs(Urnstone stone)
        {
            Sim g = stone.MyGhost;
            return g != null && !g.HasBeenDestroyed && g.SimDescription.IsGhost
                && GntOurs(g.SimDescription.IsPlayableGhost, g.IsSelectable, g.Household != null && g.Household == Household.NpcHousehold, g.Motives != null && g.Motives.HasMotive(CommodityKind.BeAngryGhost), (ulong)sGntHologram.GetValue(stone) != 0);
        }

        // Is no call home pending? The alarm belongs to the ghost, so it runs in the global manager.
        static bool GntSilent(Urnstone stone) { return AlarmManager.Global.GetTimeLeft((AlarmHandle)sGntStoneAlarm.GetValue(stone), TimeUnit.Minutes) <= 0f; }

        public class GntCallHook
        {
            public void CallHook()
            {
                Urnstone stone = (Urnstone)(object)this;
                bool again = false, asked = false;
                try
                {
                    again = GntOurs(stone) && GntTry("ghosthomeagain", kGntHome);
                    asked = again && stone.MyGhost.InteractionQueue != null && stone.MyGhost.InteractionQueue.HasInteractionOfType(Urnstone.ReturnToGrave.Singleton);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGntHome + 2]++; }
                if (!asked) CallOrig();
                if (!again) return;
                try
                {
                    // EA's own alarm with EA's own callback, so a save does not need this fix. It goes with the ghost.
                    if (stone.MyGhost == null || !GntSilent(stone)) return;
                    stone.CreateAlarmReturnToGrave(false, kGntRepeatHours);
                    GntDone(!GntSilent(stone), kGntHome);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGntHome + 2]++; }
            }
            public void CallOrig() { }
        }

        static void GntLoaded(object sender, EventArgs e)
        {
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, GntMend, "Ts3Fixes.GhostHomeAgain", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGntHome + 2]++; }
        }

        // Urnstone.OnLoad's repair for horses, for everybody.
        public static void GntMend()
        {
            if (GameStates.IsTravelling || sGntStoneAlarm == null || sGntHologram == null) return;
            foreach (Urnstone stone in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                try
                {
                    if (stone.DeadSimsDescription == null || !GntOurs(stone) || !GntSilent(stone) || Urnstone.FindGhostsGrave(stone.DeadSimsDescription) != stone) continue;
                    if (!GntTry("ghosthomeagain", kGntHome)) continue;
                    stone.CreateAlarmReturnToGrave(false);
                    GntDone(!GntSilent(stone), kGntHome);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGntHome + 2]++; }
            }
        }

        // ---- protectedcoward ---------------------------------------------------------------------------------------------

        // Would BuffManager refuse Scared, and does he not have it yet? Then EA's reaction writes into a moodlet that is not there.
        static bool GntRefused(Sim a)
        {
            BuffManager bm = a.BuffManager;
            if (bm.HasElement(BuffNames.Scared)) return false;
            BuffInstance proto;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.Scared, out proto) || proto == null) return true;
            Buff b = proto.mBuff;
            if ((a.SimDescription.GetCASAGSAvailabilityFlags() & b.AvailabilityFlags) == 0) return true;
            if (a.IsEP11Bot)
            {
                bool may = false;
                foreach (TraitNames t in b.NeededTraitList) if (a.TraitManager.HasElement(t)) may = true;
                if (!may) return true;
            }
            if (a.SimDescription.DeathStyle != SimDescription.DeathType.None && !a.SimDescription.IsGhost) return true;
            if (!b.ShouldAdd(bm, MoodAxis.None, int.MaxValue)) return true;
            foreach (BuffInstance other in bm.List) if (other.mBuff.ShouldBlock(b)) return true;
            return false;
        }

        static object GntTuned(Type t, string field) { return t.GetField(field, kGntAll).GetValue(null); }

        // The reaction of a Sim who is not scared: glad or uneasy, by EA's rules, without the moodlet and without fainting.
        static void GntReact(InteractionInstance i, Sim a, Sim ghost, bool glad)
        {
            i.BeginCommodityUpdates();
            if (glad) a.GhostReactionPositive(ghost);
            else a.GhostReactionNegative(ghost);
            i.EndCommodityUpdates(true);
            GntDone(!a.BuffManager.HasElement(BuffNames.Scared), kGntCalm);
        }

        static bool GntGlad(Sim a, bool brave, int mood)
        {
            return (brave || a.TraitManager.HasAnyElement(TraitNames.Childish, TraitNames.Daredevil, TraitNames.PartyAnimal) || a.BuffManager.HasAnyElement(BuffNames.OddlyPowerful, BuffNames.Blizzard)) && a.MoodManager.MoodValue >= mood;
        }

        static bool GntCalmCoward(Sim a)
        {
            try { return a != null && a.HasTrait(TraitNames.Coward) && GntRefused(a) && GntTry("protectedcoward", kGntCalm); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGntCalm + 2]++; }
            return false;
        }

        public class GntGhostHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = i.InstanceActor, ghost = i.Target as Sim;
                if (ghost == null || !GntCalmCoward(a)) return RunOrig();
                ActiveTopic.AddToSim(a, "Tell Ghost Story");
                if (ghost.SimsReactedToGhost != null) ghost.SimsReactedToGhost.Add(a);
                GntReact(i, a, ghost, GntGlad(a, a.IsBrave, (int)GntTuned(typeof(Sim), "kMinMoodGhostReactionPositive")));
                return true;
            }
            public bool RunOrig() { return false; }
        }

        public class GntMummyHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = i.InstanceActor, mummy = i.Target as Sim;
                if (mummy == null || !GntCalmCoward(a)) return RunOrig();
                GntReact(i, a, mummy, GntGlad(a, a.TraitManager.HasElement(TraitNames.Brave), (int)GntTuned(typeof(OccultMummy), "kMinMoodMummyReactionPositive")));
                return true;
            }
            public bool RunOrig() { return false; }
        }

        delegate bool GntMayReact(Sim actor, bool shouldReact);

        // EA's own question, and with start its cooldown.
        static bool GntAsk(Sim a, bool start)
        {
            GntMayReact may = (GntMayReact)Delegate.CreateDelegate(typeof(GntMayReact), typeof(GhostHunter.ReactToAngryGhost).GetMethod("ShouldReactToAngryGhost", kGntAll));  // bind-ok: static, not hooked
            return may(a, start);
        }

        // An angry ghost scares everybody, not only a Coward. The delegate stays in GntAsk: this hook waits, and a save cannot write one.
        public class GntAngryHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = i.InstanceActor, ghost = i.Target as Sim;
                bool may = false;
                try
                {
                    may = a != null && ghost != null && GntRefused(a) && GntAsk(a, false) && GntTry("protectedcoward", kGntCalm);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGntCalm + 2]++; may = false; }
                if (!may) return RunOrig();
                GntAsk(a, true);  // EA's cooldown starts
                ActiveTopic.AddToSim(a, "Tell Ghost Story");
                Type t = typeof(GhostHunter.ReactToAngryGhost);
                if ((a.TraitManager.HasAnyElement(TraitNames.Brave, TraitNames.Daredevil) || a.BuffManager.HasElement(BuffNames.Blizzard)) && RandomUtil.RandomChance01((float)GntTuned(t, "kNotScaredChance")))
                {
                    GntDone(true, kGntCalm);
                    return true;
                }
                bool glad = (a.TraitManager.HasAnyElement(TraitNames.Childish, TraitNames.Daredevil) || a.BuffManager.HasAnyElement(BuffNames.OddlyPowerful, BuffNames.Blizzard))
                    && a.MoodManager.MoodValue >= (int)GntTuned(t, "kPositiveReactionMinimumMood") && RandomUtil.RandomChance01((float)GntTuned(t, "kPositiveReactionChance"));
                GntReact(i, a, ghost, glad);
                return true;
            }
            public bool RunOrig() { return false; }
        }

        // ---- gnomehauntload ----------------------------------------------------------------------------------------------

        // EA's load of an object: OnLoad while it has no lot yet, then it is put on its lot, then OnStartup. The saved alarm is in the
        // lot's manager, so in OnLoad nobody finds it, and OnStartup starts the wait once more. The time left is taken over there.
        static HauntedGnome sGntLoading;  // the gnome whose OnLoad runs right now
        static HauntedGnome sGntGnome;  // the gnome EA is starting or resetting right now
        static float sGntLeft;          // and what was left of its wait, in hours

        // The object's own lot, as EA's AddAlarm: LotCurrent would ask what it stands on, which may not have its lot yet.
        static AlarmManager GntManager(GameObject o) { return o.InternalLotCurrent == null || o.InternalLotCurrent.AlarmManager == null ? AlarmManager.Global : o.InternalLotCurrent.AlarmManager; }

        static float GntLeft(HauntedGnome g) { return GntManager(g).GetTimeLeft((AlarmHandle)sGntGnomeAlarm.GetValue(g), TimeUnit.Hours); }

        // Before EA's method: notes what is left. False: nothing to keep.
        static bool GntNote(HauntedGnome g)
        {
            try
            {
                float left = GntLeft(g);
                if (left <= 0f || left >= HauntedGnome.kGhostIdleTime || !GntTry("gnomehauntload", kGntGnome)) return false;
                sGntGnome = g;
                sGntLeft = left;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGntGnome + 2]++; }
            return false;
        }

        static void GntNoted(HauntedGnome g)
        {
            float left = sGntLeft;
            sGntGnome = null;
            GntDone(Math.Abs(GntLeft(g) - left) < 0.1f, kGntGnome);
        }

        public class GntWaitHook
        {
            public void WaitHook(float hours)
            {
                HauntedGnome g = (HauntedGnome)(object)this;
                bool on = ShortcutOn("gnomehauntload");
                if (on && sGntLoading == g) return;  // OnStartup, right after, makes the alarm; until then the saved handle stays
                WaitOrig(on && sGntGnome == g ? GntWait(sGntLeft, hours) : hours);
                if (!on) return;
                // EA's alarm is not saved, and EA's reset deletes it right after it was made. As a saved one it survives both.
                try { GntManager(g).SetAlarmType((AlarmHandle)sGntGnomeAlarm.GetValue(g), AlarmType.AlwaysPersisted); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGntGnome + 2]++; }
            }
            public void WaitOrig(float hours) { }
        }

        public class GntGnomeLoadHook
        {
            public void LoadHook()
            {
                sGntLoading = (HauntedGnome)(object)this;
                try { LoadOrig(); }
                finally { sGntLoading = null; }
            }
            public void LoadOrig() { }
        }

        public class GntGnomeStartHook
        {
            public void StartHook()
            {
                HauntedGnome g = (HauntedGnome)(object)this;
                bool keep = GntNote(g);
                try { StartOrig(); }
                finally { if (keep) GntNoted(g); }
                try
                {
                    // In a pocket it neither calls nor frightens: EA stops both when it is put there, and starts them again when it is taken out.
                    if (!g.InInventory || !GntTry("gnomehauntload", kGntGnome)) return;
                    ((GntPocket)Bind(typeof(GntPocket), g, typeof(HauntedGnome).GetMethod("HauntedAddToInventoryEvent", kGntAll)))(g, null);
                    GntManager(g).RemoveAlarm((AlarmHandle)sGntGnomeAlarm.GetValue(g));  // EA's own call does nothing for an object without a lot
                    GntDone(GntLeft(g) <= 0f, kGntGnome);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGntGnome + 2]++; }
            }
            public void StartOrig() { }
        }

        delegate void GntPocket(Sims3.Gameplay.Interfaces.IGameObject gnome, Inventory inventory);

        public class GntGnomeResetHook
        {
            public void ResetHook(object info)
            {
                HauntedGnome g = (HauntedGnome)(object)this;
                bool keep = GntNote(g);
                try { ResetOrig(info); }
                finally { if (keep) GntNoted(g); }
            }
            public void ResetOrig(object info) { }
        }
    }
}
