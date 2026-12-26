using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // catpresentlot (tuning kCatPresentLot, ON by default, restores EA intent; docs/5400).
    //
    // [verified, decompiled CatHuntingComponent.PresentTo] A cat holding caught prey in its inventory may autonomously
    // "Present To" a Sim. The Test asks GetValidSims(cat, cat.LotCurrent): acquainted Sims on the lot the cat is on (or
    // within a radius on the world lot). RunFromInventory then picks the Sim from a different set: it loops over
    // Actor.LotHome.GetAllActors(), so
    //   - a cat away from home picks a Sim at its home lot (and routes across town to it) or nobody, while the Sims the
    //     Test found stand next to it;
    //   - a cat with no home lot (a stray or an NPC cat) throws a NullReferenceException (LotHome is null);
    //   - the cat itself is a candidate (no allActor != Actor check): when the 70% "highest liking" roll fails it may pick
    //     itself from the list.
    // Fix: when the autonomous pick runs (Autonomous, no Sim chosen yet), the same EA selection (humans and cats, highest
    // current liking, then kChanceOfAutonomyChooseHighestLTR, else a random other candidate) runs over the actors of the lot
    // the cat is on, without the cat. On the world lot the candidates are EA's own GetValidSims list. The chosen Sim is
    // stored in mSimToPresent, so EA's body skips its own loop and does the rest unchanged. Nobody found: false, as EA.
    // Player orders (the non-autonomous path with a picked Sim) are not touched.
    //
    // Counters: [46000] would (switch off: EA's pick ran from the wrong lot, with no home lot, or with the cat in the list),
    // [46001] fixed (our pick ran in such a case), [46002] errors, [46003] nobody on the cat's lot (false, as EA),
    // [46004] cat had no home lot (EA would have thrown; part of 46000 / 46001).
    // Check: CatPresentLotChecks.cs.
    public static partial class Fixes
    {
        const int kCtpWould = 46000, kCtpFixed = 46001, kCtpErrors = 46002, kCtpNobody = 46003, kCtpNoHome = 46004;

        static readonly Type sCtpType = typeof(CatHuntingComponent).GetNestedType("PresentTo", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sCtpSim = sCtpType == null ? null : sCtpType.GetField("mSimToPresent", kInstAll);
        static readonly FieldInfo sCtpChance = sCtpType == null ? null : sCtpType.GetField("kChanceOfAutonomyChooseHighestLTR", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sCtpValid = sCtpType == null ? null : sCtpType.GetMethod("GetValidSims", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(Lot) }, null);

        static void ApplyCatPresentLot()
        {
            if (!ShortcutOn("catpresentlot")) return;
            if (sCtpType == null || sCtpSim == null || sCtpChance == null || sCtpValid == null) { AppliedLog().Add("catpresentlot: CatHuntingComponent.PresentTo members not found, not patched"); return; }
            Patch(sCtpType, "RunFromInventory", Type.EmptyTypes, typeof(CtpHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): would EA's home-lot pick differ from the pick on the cat's own lot?
        internal static bool CtpEaWrong(bool hasHome, bool homeIsCurrent, bool selfInHomeList)
        {
            return !hasHome || !homeIsCurrent || selfInHomeList;
        }

        // Candidates: EA's filter (humans and cats) over the actors of the cat's lot, without the cat. World lot: EA's
        // GetValidSims (the Test's own list).
        internal static List<Sim> CtpCandidates(Sim cat)
        {
            List<Sim> list = new List<Sim>();
            Lot lot = cat == null ? null : cat.LotCurrent;
            if (lot == null) return list;
            IEnumerable<Sim> src = lot.IsWorldLot ? sCtpValid.Invoke(null, new object[] { cat, lot }) as List<Sim> : lot.GetAllActors();
            if (src == null) return list;
            foreach (Sim s in src)
                if (s != null && s != cat && (s.IsHuman || s.IsCat) && !list.Contains(s)) list.Add(s);
            return list;
        }

        // EA's selection rule from RunFromInventory, on a given candidate list.
        internal static Sim CtpPick(Sim cat, List<Sim> list, float chanceHighest)
        {
            Sim pick = null;
            float best = float.MinValue;
            foreach (Sim s in list)
            {
                Relationship r = cat.GetRelationship(s, false);
                if (r == null) continue;
                float liking = r.CurrentLTRLiking;
                if (pick == null || liking > best) { pick = s; best = liking; }
            }
            if (pick == null) return null;
            if (list.Count > 1)
            {
                List<Sim> rest = new List<Sim>(list);
                rest.Remove(pick);
                if (!RandomUtil.RandomChance01(chanceHighest)) pick = RandomUtil.GetRandomObjectFromList(rest);
            }
            return pick;
        }

        static bool CtpSelfInHome(Sim cat, Lot home)
        {
            if (home == null) return false;
            int n = 0;
            bool self = false;
            foreach (Sim s in home.GetAllActors())
            {
                if (s == null || (!s.IsHuman && !s.IsCat)) continue;
                n++;
                if (s == cat) self = true;
            }
            return self && n > 1;
        }

        public class CtpHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                int[] c = PatchCounters();
                try
                {
                    Sim cat = ii.InstanceActor as Sim;
                    if (ii.Autonomous && cat != null && sCtpSim.GetValue(this) == null)
                    {
                        Lot home = cat.LotHome;
                        bool wrong = CtpEaWrong(home != null, home == cat.LotCurrent, CtpSelfInHome(cat, home));
                        if (!ShortcutOn("catpresentlot"))
                        {
                            if (wrong) { c[kCtpWould]++; if (home == null) c[kCtpNoHome]++; }
                        }
                        else
                        {
                            if (wrong) { c[kCtpFixed]++; if (home == null) c[kCtpNoHome]++; }
                            Sim pick = CtpPick(cat, CtpCandidates(cat), (float)sCtpChance.GetValue(null));
                            if (pick == null) { c[kCtpNobody]++; return false; }
                            sCtpSim.SetValue(this, pick);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCtpErrors]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives CatHuntingComponent.PresentTo.RunFromInventory
        }
    }
}
