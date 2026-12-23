using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two things players have reported (docs/12212). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   towniepoolid  [112300-112302] ON: a roommate who leaves never joins a family found by an old household id
    //   ambrosiabowl  [112303-112305] off: the food replicator refuses Ambrosia in the mixing bowl too
    public static partial class Fixes
    {
        const int kRp2Pool = 112300, kRp2Bowl = 112303;
        const BindingFlags kRp2All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). Rp2Done counts fixed, or an error when the changed state
        // read back is not there.
        static bool Rp2Try(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void Rp2Done(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool Rp2Have(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sRp2PoolId = typeof(RoommateManager).GetField("mLastHouseholdId", kRp2All);

        static void ApplyReported2()
        {
            if (ShortcutOn("towniepoolid") && Rp2Have("towniepoolid", sRp2PoolId, "RoommateManager.mLastHouseholdId"))
            {
                if (Rp2Simler()) AppliedLog().Add("towniepoolid: simler90's core mod has its own PutRoommateInTowniePool; left as the mod has it");
                else
                {
                    Patch(typeof(RoommateManager), "PutRoommateInTowniePool", new Type[] { typeof(SimDescription) }, typeof(Rp2PoolHook), "PoolHook", "PoolOrig");
                    World.OnWorldQuitEventHandler -= Rp2Quit;
                    World.OnWorldQuitEventHandler += Rp2Quit;
                }
            }
            if (ShortcutOn("ambrosiabowl"))
                Patch(typeof(ServingContainer), "get_Replicatable", Type.EmptyTypes, typeof(Rp2FoodHook), "CopyHook", "CopyOrig");
        }

        static bool Rp2Simler()
        {
            foreach (AssemblyName an in typeof(RoommateManager).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May a roommate who leaves join this household? Only one like EA makes for him: without a home, not played, not special.
        internal static bool Rp2PoolOk(bool home, bool active, bool special) { return !home && !active && !special; }

        internal static bool Rp2Copy(bool ea, string recipe) { return ea && recipe != "Ambrosia"; }

        // ---- towniepoolid ------------------------------------------------------------------------------------------------

        // The id belongs to the game that is being left; household ids start again in every save.
        static void Rp2Quit(object sender, EventArgs e)
        {
            try { if (ShortcutOn("towniepoolid")) sRp2PoolId.SetValue(null, 0UL); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRp2Pool + 2]++; }
        }

        public class Rp2PoolHook
        {
            public static void PoolHook(SimDescription simDescription)
            {
                Household wrong = null;
                try
                {
                    Household h = Household.Find((ulong)sRp2PoolId.GetValue(null));
                    if (h != null && h.CanAddSimDescriptionToHousehold(simDescription)
                        && !Rp2PoolOk(h.LotHome != null || h.VirtualLotHome != null, h.IsActive || h.IsTravelHousehold, h.IsSpecialHousehold) && Rp2Try("towniepoolid", kRp2Pool))
                    {
                        sRp2PoolId.SetValue(null, 0UL);  // no household has the id 0: EA's body makes a new one and keeps its id
                        wrong = h;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRp2Pool + 2]++; }
                PoolOrig(simDescription);
                if (wrong != null) Rp2Done(simDescription.Household != null && simDescription.Household != wrong, kRp2Pool);
            }
            public static void PoolOrig(SimDescription simDescription) { }
        }

        // ---- ambrosiabowl ------------------------------------------------------------------------------------------------

        // EA's finished plate has its own answer and refuses Ambrosia itself. This is the answer of every other dish.
        public class Rp2FoodHook
        {
            public bool CopyHook()
            {
                bool ea = CopyOrig();
                try
                {
                    CookingProcess c = ((ServingContainer)(object)this).CookingProcess;
                    if (c != null && c.Recipe != null && Rp2Copy(ea, c.Recipe.Key) != ea && !((object)this is Plate) && Rp2Try("ambrosiabowl", kRp2Bowl))
                    {
                        Rp2Done(true, kRp2Bowl);
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRp2Bowl + 2]++; }
                return ea;
            }
            public bool CopyOrig() { return true; }
        }
    }
}
