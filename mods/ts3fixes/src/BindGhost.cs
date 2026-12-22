using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Philosopher's Stone "Bind Ghost" (docs/5800). Three switches, each ON by default (EA bug fixes that restore EA's own rules;
    // every Sim, no teleport, fake or save-path change). The hooks go in only when a switch that needs them is on at load.
    //
    // bindghostalarm (tuning kBindGhostAlarm) [verified, decompiled Urnstone / PhilosopherStone]: the Bind Ghost picker lists every
    //   urn in the world, also one whose NPC ghost is out. Urnstone.GhostToPlayableGhost then reuses the ghost that is out
    //   (DeadSimsDescription.CreatedSim) and never touches mGhostAlarm, which still holds the "Return To Grave" alarm that
    //   GhostSpawn's CreateAlarmReturnToGrave put on the ghost (MyGhost.AddAlarm: the global alarm manager). Up to
    //   kGhostSpawnDuration hours later the alarm pushes EA's MaxDeath ReturnToGrave on the ghost, its Test passes for the new
    //   playable ghost, and EA's Run/Cleanup removes it from the world and destroys it: the player loses the ghost just bound.
    //   Fix: after EA's GhostToPlayableGhost succeeds, a held handle the global manager knows (EA's own GetTimeLeft idiom from
    //   Urnstone.OnLoad) is removed through the ghost's own RemoveAlarm and the field cleared. The same idiom as ghostreturnalarm
    //   (docs/2095, GhostToSim): both can be on together, they hook different methods.
    // bindghostplayable (tuning kBindGhostPlayable): EA sets Urnstone.CanBecomePlayable = false when a playable elder ghost ages
    //   out and goes back to its grave (AgingManager.AgeTransitionWithoutCake); the Science Lab and the opportunity restore
    //   honour it, the Bind Ghost picker does not, so the ghost can be bound again and sent back by the next aging pass, daily.
    //   Fix: such urns are left out of the Bind Ghost picker list.
    // bindghostcap (tuning kBindGhostCap): GhostToPlayableGhost tests CanAddSpeciesToHousehold(Human) for every species, so a
    //   household with EA's pet cap (6) full binds a 7th pet ghost. Fix: EA's own CanAddSpeciesToHousehold(dead Sim's species)
    //   (what the Science Lab tests before it calls GhostToPlayableGhost): a pet urn the household cannot take is left out of
    //   the picker, and GhostToPlayableGhost refuses it (returns false before EA's body). No cap value is ours: EA's 6 / 8 / 10.
    //   EA's Human test still runs for a pet that passes (one-sided: the fix only refuses, never admits more).
    //
    // Counters (fixes-48400): [48400] alarm removed, [48401] would (alarm left, switch off), [48402] errors;
    //   [48403] unplayable urns left out, [48404] would, [48405] errors;
    //   [48406] urns over the species cap left out of the picker, [48407] binds refused, [48408] would, [48409] errors.
    public static partial class Fixes
    {
        const int kBgAlarm = 48400, kBgAlarmWould = 48401, kBgAlarmErr = 48402, kBgPlay = 48403, kBgPlayWould = 48404, kBgPlayErr = 48405,
            kBgCapPick = 48406, kBgCapBind = 48407, kBgCapWould = 48408, kBgCapErr = 48409;
        static FieldInfo sBgAlarm;
        static string sBgWhy = "";

        static void ApplyBindGhost()
        {
            bool alarm = ShortcutOn("bindghostalarm"), play = ShortcutOn("bindghostplayable"), cap = ShortcutOn("bindghostcap");
            sBgAlarm = typeof(Urnstone).GetField("mGhostAlarm", kInstAll);
            if (sBgAlarm == null) { sBgWhy += "Urnstone.mGhostAlarm not found; "; AppliedLog().Add("bindghostalarm: Urnstone.mGhostAlarm not found"); }
            if (alarm || cap) Patch(typeof(Urnstone), "GhostToPlayableGhost", new Type[] { typeof(Household), typeof(Vector3) }, typeof(BgBindHook), "BindHook", "BindOrig");
            if (play || cap)
            {
                Type bind = typeof(PhilosopherStone).GetNestedType("BindGhost", BindingFlags.NonPublic | BindingFlags.Public);
                if (bind == null) { sBgWhy += "PhilosopherStone.BindGhost not found; "; AppliedLog().Add("bindghost: PhilosopherStone.BindGhost not found, picker not patched"); }
                else Patch(bind, "PopPicker", new Type[] { typeof(List<Urnstone>) }, typeof(BgPickerHook), "PickHook", "PickOrig");
            }
        }

        static bool BgIsHuman(CASAgeGenderFlags s) { return s == CASAgeGenderFlags.Human || s == CASAgeGenderFlags.None; }

        // true: the bind must not run (EA's own cap refuses this species).
        static bool BgCapRefuses(Urnstone urn, Household hh)
        {
            int[] c = PatchCounters();
            try
            {
                SimDescription d = urn.DeadSimsDescription;
                if (d == null || hh == null) return false;
                CASAgeGenderFlags sp = d.Species;
                int act = BindGhostCore.BgCapRule(ShortcutOn("bindghostcap"), BgIsHuman(sp), BgIsHuman(sp) || hh.CanAddSpeciesToHousehold(sp),
                    hh.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human));
                if (act == BindGhostCore.kBgWould) { c[kBgCapWould]++; return false; }
                if (act != BindGhostCore.kBgFix) return false;
                c[kBgCapBind]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBgCapErr]++; return false; }
        }

        static void BgAfterBind(Urnstone urn, bool bound)
        {
            if (sBgAlarm == null) return;
            int[] c = PatchCounters();
            try
            {
                AlarmHandle h = (AlarmHandle)sBgAlarm.GetValue(urn);
                bool valid = h != AlarmHandle.kInvalidHandle;
                bool inGlobal = valid && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                int act = BindGhostCore.BgAlarmRule(ShortcutOn("bindghostalarm"), bound, valid, inGlobal);
                if (act == BindGhostCore.kBgWould) { c[kBgAlarmWould]++; return; }
                if (act != BindGhostCore.kBgFix) return;
                Sim ghost = urn.DeadSimsDescription != null ? urn.DeadSimsDescription.CreatedSim : null;
                if (ghost != null) ghost.RemoveAlarm(h); else AlarmManager.Global.RemoveAlarm(h);
                sBgAlarm.SetValue(urn, AlarmHandle.kInvalidHandle);
                c[kBgAlarm]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBgAlarmErr]++; }
        }

        // The Bind Ghost picker list, in place: urns EA's own rules refuse leave it. Also called by the repro (BindGhostCheck).
        internal static void BgFilter(Sim actor, List<Urnstone> urns)
        {
            if (urns == null) return;
            int[] c = PatchCounters();
            bool play = ShortcutOn("bindghostplayable"), cap = ShortcutOn("bindghostcap");
            Household hh = actor != null ? actor.Household : null;
            for (int i = urns.Count - 1; i >= 0; i--)
            {
                Urnstone u = urns[i];
                if (u == null) continue;
                bool drop = false;
                try
                {
                    int a = BindGhostCore.BgPlayableRule(play, u.CanBecomePlayable);
                    if (a == BindGhostCore.kBgWould) c[kBgPlayWould]++;
                    else if (a == BindGhostCore.kBgFix) { c[kBgPlay]++; drop = true; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBgPlayErr]++; }
                if (!drop && hh != null)
                {
                    try
                    {
                        SimDescription d = u.DeadSimsDescription;
                        if (d != null && d.Household != hh)  // EA's picker skips the actor's own household's urns itself
                        {
                            CASAgeGenderFlags sp = d.Species;
                            int a = BindGhostCore.BgCapRule(cap, BgIsHuman(sp), BgIsHuman(sp) || hh.CanAddSpeciesToHousehold(sp), hh.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human));
                            if (a == BindGhostCore.kBgWould) c[kBgCapWould]++;
                            else if (a == BindGhostCore.kBgFix) { c[kBgCapPick]++; drop = true; }
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kBgCapErr]++; }
                }
                if (drop) urns.RemoveAt(i);
            }
        }

        public class BgBindHook
        {
            public bool BindHook(Household newHousehold, Vector3 ghostPosition)
            {
                Urnstone urn = (Urnstone)(object)this;
                if (BgCapRefuses(urn, newHousehold)) return false;
                bool r = BindOrig(newHousehold, ghostPosition);
                BgAfterBind(urn, r);
                return r;
            }
            public bool BindOrig(Household newHousehold, Vector3 ghostPosition) { return false; } // receives Urnstone.GhostToPlayableGhost's original body
        }

        public class BgPickerHook
        {
            public Urnstone PickHook(List<Urnstone> possibleUrns)
            {
                InteractionInstance self = (InteractionInstance)(object)this;
                BgFilter(self.InstanceActor as Sim, possibleUrns);
                return PickOrig(possibleUrns);
            }
            public Urnstone PickOrig(List<Urnstone> possibleUrns) { return null; } // receives PhilosopherStone.BindGhost.PopPicker's original body
        }
    }
}
