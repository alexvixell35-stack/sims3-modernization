using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.OnlineDating;

namespace Ts3Fixes
{
    // Harness check of DatingHonest.cs (docs/12641). Forced: a resident gets a hidden trait, then a reward trait, for the length of the call. Real: the
    // game's own honest profile and its answer IsLyingEnoughForRejection. The profiles are never given to the dating manager.
    // A changed body is 3 points and a lie about traits 2, 4 are needed: with the body changed, "turned down" says exactly whether traits count as a lie.
    public static partial class Fixes
    {
        static bool DthFit(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || s.SimDescription == null || !s.SimDescription.YoungAdultOrAbove) return false;
            if (s.Household == null || s.Household.IsSpecialHousehold || s.TraitManager == null) return false;
            int n = 0;
            foreach (Trait t in s.TraitManager.List) { if (!t.IsVisible) return false; n++; }
            return n > 0;
        }

        static OnlineDatingProfile DthProfile(Sim s)
        {
            OnlineDatingProfile p = new OnlineDatingProfile(s.SimDescription.SimDescriptionId, false);
            p.BodyType = (DatingBodyTypes)(((int)p.BodyType + 1) % 3);
            return p;
        }

        static TraitNames DthAdd(TraitManager tm, TraitNames[] names, bool hidden)
        {
            foreach (TraitNames n in names) if (tm.AddElement(n, hidden)) return n;
            return TraitNames.Unknown;
        }

        static string DthForce()
        {
            Sim sim = null;
            foreach (Sim s in LotManager.Actors) if (DthFit(s)) { sim = s; break; }
            if (sim == null) return "no resident without hidden and reward traits; verdict: SETUP";
            TraitManager tm = sim.TraitManager;
            bool plain = DthProfile(sim).IsLyingEnoughForRejection();

            OnlineDatingProfile lie = DthProfile(sim);  // as LieAboutTraits does it: a trait he does not have in place of one he has
            foreach (Trait t in TraitManager.GetDictionaryTraits)
                if (t.IsVisible && !lie.Traits.Contains(t)) { lie.Traits[0] = t; break; }
            bool real = lie.IsLyingEnoughForRejection();

            TraitNames hid = TraitNames.Unknown, rew = TraitNames.Unknown;
            bool left = false, forHidden = false, had = false, forReward = false;
            try
            {
                hid = DthAdd(tm, new TraitNames[] { TraitNames.MakesNoMesses, TraitNames.PizzaAppreciator, TraitNames.CanApprehendBurglar }, true);
                if (hid != TraitNames.Unknown)
                {
                    OnlineDatingProfile p = DthProfile(sim);
                    left = !p.Traits.Contains(tm.GetElement((ulong)hid));
                    forHidden = p.IsLyingEnoughForRejection();
                    tm.RemoveElement(hid);
                    hid = TraitNames.Unknown;
                }
                rew = DthAdd(tm, new TraitNames[] { TraitNames.SteelBladder, TraitNames.HardlyHungry }, false);
                if (rew != TraitNames.Unknown)
                {
                    OnlineDatingProfile p = DthProfile(sim);
                    had = p.Traits.Remove(tm.GetElement((ulong)rew));  // what the editor does
                    forReward = p.IsLyingEnoughForRejection();
                }
            }
            finally
            {
                if (hid != TraitNames.Unknown) tm.RemoveElement(hid);
                if (rew != TraitNames.Unknown) tm.RemoveElement(rew);
            }
            return "hidden trait not in the honest profile: " + left + ", reward trait was in it: " + had + ", turned down with no such trait: " + plain + ", with a false trait: " + real
                + ", with the hidden one: " + forHidden + ", with the reward one: " + forReward
                + "; verdict: " + (!left || !had || plain || !real || forHidden != forReward ? "SETUP" : forHidden ? "BROKEN" : "FIXED");
        }

        public static object DatingHonestCheck(string what)
        {
            string line = "datinghonest " + what + " (switch " + (ShortcutOn("datinghonest") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kDthWould + "=" + (c[kDthWould] > 0 ? 1 : 0) + ", done " + (kDthWould + 1) + "=" + (c[kDthWould + 1] > 0 ? 1 : 0) + ", errors " + (kDthWould + 2) + "=" + c[kDthWould + 2];
                else
                {
                    for (int i = 0; i < 3; i++) c[kDthWould + i] = 0;
                    line += DthForce();
                }
            }
            catch (Exception ex) { line += "failed: " + (ex.InnerException ?? ex).GetType().Name + " " + (ex.InnerException ?? ex).Message; }
            DiagLine(line);
            return line;
        }
    }
}
