using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // State that outlives its world, and a lifetime wish that is not paid (docs/12685). Five switches, all ON by default (EA bugs).
    // No tuning change, nothing new in a save. Counters are would (off) / done (on) / errors. Checks: LeftAfterChecks.cs.
    //
    //   scavengerage      [122430-122432] the list for scavenger hunt calls follows birthdays again after a trip; grown Sims leave it
    //   deadlisteners     [122440-122442] a new fire drives off mosquitoes, and a wedding counts for magic gnomes, also after a trip or in a second save
    //   consigntrip       [122450-122452] goods on consignment at home are not sold again in a holiday world
    //   problemchildgone  [122460-122462] the id of a daycare problem child nobody of the played household looks after is forgotten
    //   madethemost       [122470-122472] the lifetime wish "Made the Most of My Time" is paid when the time statue completes it
    public static partial class Fixes
    {
        const int kSvg = 122430, kDls = 122440, kCgt = 122450, kLpc = 122460, kMtm = 122470;
        static bool sLaIn;

        static void ApplyLeftAfter()
        {
            if (sLaIn) return;
            sLaIn = true;
            if (sSvgListener == null || sSvgList == null || sSvgOwner == null || sSvgAlarm == null || sSvgTimers == null)
                AppliedLog().Add("scavengerage: not found: ScavengerManager.sAgeUpListener, sScavangerManagers, mOwnerDescriptionId, mScavengerHuntAlarm or AlarmManager.mTimers");
            if (sDlsFire == null || sDlsWedding == null) AppliedLog().Add("deadlisteners: not found: InsectSpawnerMosquito.sFireLitListener or MagicGnome.sSimsGotMarriedListener");
            foreach (Type t in kCgtShops)
                if (CgtField(t, "sConsignedObjects") == null || CgtField(t, "sConsignAttempts") == null) AppliedLog().Add("consigntrip: not found: " + t.Name + ".sConsignedObjects or sConsignAttempts");
            if (sLpcId == null) AppliedLog().Add("problemchildgone: not found: DaycareChildManagerProblemChild.ProblemChildSimDescId");
            World.OnWorldQuitEventHandler += LaQuit;
            World.OnWorldLoadFinishedEventHandler += LaLoaded;
            Patch(typeof(TimeStatueRecordData), "MakeSimBreakTheRecord", new Type[] { typeof(Sim) }, typeof(MtmHook), "BreakHook", "BreakOrig");
        }

        // Raised on a trip, on the way to the main menu and before another save, each time after the old world was saved. Each step has its own catch.
        static void LaQuit(object sender, EventArgs e)
        {
            SvgQuit();
            DlsQuit();
            CgtQuit();
            LpcQuit();
        }

        // The listeners are put right at once. What looks for Sims waits for the first minute of play, when every household is there.
        static void LaLoaded(object sender, EventArgs e)
        {
            SvgListen();
            DlsLoaded();
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, LaPlaying, "Ts3Fixes.LeftAfter", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSvg + 2]++; }
        }

        static void LaPlaying()
        {
            SvgGrown();
            LpcLoaded();
            MtmLoaded();
        }

        // A dead listener of static code is registered again (LoadRelisten.cs).
        static void LaListen(FieldInfo f, string sw, int slot)
        {
            try
            {
                if (f == null) return;
                int did = LrReadd((EventListener)f.GetValue(null), ShortcutOn(sw));
                if (did == kLrWould) PatchCounters()[slot]++;
                else if (did == kLrReadded) PatchCounters()[slot + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; }
        }

        // ---- scavengerage --------------------------------------------------------------------------------------------------
        // ScavengerManager hears of birthdays by one listener, added when its static is empty. A trip makes a new event tracker and leaves the static, so after it
        // a child who grows up stays on the list and is called for hunts for good, and a toddler who becomes a child does not get on it.
        static readonly FieldInfo sSvgListener = typeof(ScavengerManager).GetField("sAgeUpListener", kStaticAll), sSvgList = typeof(ScavengerManager).GetField("sScavangerManagers", kStaticAll),
            sSvgOwner = typeof(ScavengerManager).GetField("mOwnerDescriptionId", kInstAll), sSvgAlarm = typeof(ScavengerManager).GetField("mScavengerHuntAlarm", kInstAll),
            sSvgTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);

        static void SvgListen() { LaListen(sSvgListener, "scavengerage", kSvg); }

        static List<ScavengerManager> SvgAll()
        {
            return sSvgList == null || sSvgOwner == null || sSvgAlarm == null || sSvgTimers == null ? null : sSvgList.GetValue(null) as List<ScavengerManager>;
        }

        // An alarm handle is a running number of one world. A world file that does not name the list keeps the one from home, and a birthday there would remove
        // whatever alarm has that number. So the numbers are forgotten when a world is left: the save was written before and has its own.
        static void SvgQuit()
        {
            try
            {
                List<ScavengerManager> all = SvgAll();
                if (all == null || !ShortcutOn("scavengerage")) return;  // without the listener nobody uses the old numbers
                foreach (ScavengerManager m in all) if (m != null) sSvgAlarm.SetValue(m, AlarmHandle.kInvalidHandle);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSvg + 2]++; }
        }

        // Does this entry's handle lead to its own hunt alarm, and not to one of somebody else?
        static bool SvgOwnAlarm(ScavengerManager m)
        {
            IDictionary all = sSvgTimers.GetValue(AlarmManager.Global) as IDictionary;
            object h = sSvgAlarm.GetValue(m);
            IList list = all != null && all.Contains(h) ? all[h] as IList : null;
            if (list == null) return false;
            foreach (object t in list)
            {
                FieldInfo f = t == null ? null : t.GetType().GetField("CallBack", kInstAll);
                Delegate cb = f == null ? null : f.GetValue(t) as Delegate;
                if (cb == null || cb.Method.DeclaringType != typeof(ScavengerManager)) continue;
                ScavengerManager of = cb.Target as ScavengerManager;
                if (of == null || (ulong)sSvgOwner.GetValue(of) == (ulong)sSvgOwner.GetValue(m)) return true;
            }
            return false;
        }

        // Entries of Sims who grew up before (the list is saved), and handles from another world that a save took along. EA's own RemoveSimFromManager leaves
        // out Sims who are not played.
        static void SvgGrown()
        {
            try
            {
                List<ScavengerManager> all = SvgAll();
                if (all == null || AlarmManager.Global == null) return;
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    ScavengerManager m = all[i];
                    if (m == null) continue;
                    if (ShortcutOn("scavengerage") && !SvgOwnAlarm(m)) sSvgAlarm.SetValue(m, AlarmHandle.kInvalidHandle);
                    SimDescription d = SimDescription.Find((ulong)sSvgOwner.GetValue(m));
                    if (d == null || d.CreatedSim == null || !d.TeenOrAbove) continue;  // who is away or has no body is left to EA's own clean-up
                    if (!ShortcutOn("scavengerage")) { PatchCounters()[kSvg]++; continue; }
                    d.CreatedSim.RemoveAlarm((AlarmHandle)sSvgAlarm.GetValue(m));  // its own, or none
                    sSvgAlarm.SetValue(m, AlarmHandle.kInvalidHandle);
                    all.RemoveAt(i);
                    PatchCounters()[kSvg + 1]++;
                }
                if (all.Count == 0) sSvgList.SetValue(null, null);  // as EA leaves an empty list
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSvg + 2]++; }
        }

        // ---- deadlisteners -------------------------------------------------------------------------------------------------
        // The same for the mosquitoes' "a fire was lit" and the magic gnomes' "two Sims married". Neither static is cleared on the way to the main menu, so a
        // second save in one start of the game is deaf too. The first is static code and is registered again. The second holds a gnome of the old world: it is
        // forgotten when the world is left, and the next world's first gnome adds its own.
        static readonly FieldInfo sDlsFire = typeof(InsectSpawnerMosquito).GetField("sFireLitListener", kStaticAll), sDlsWedding = typeof(MagicGnome).GetField("sSimsGotMarriedListener", kStaticAll);

        static void DlsLoaded() { LaListen(sDlsFire, "deadlisteners", kDls); }

        static void DlsQuit()
        {
            try
            {
                if (sDlsWedding == null || sDlsWedding.GetValue(null) == null) return;
                if (!ShortcutOn("deadlisteners")) { PatchCounters()[kDls]++; return; }
                sDlsWedding.SetValue(null, null);
                PatchCounters()[kDls + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDls + 2]++; }
        }

        // ---- consigntrip ---------------------------------------------------------------------------------------------------
        // What is on consignment is a saved static. A world file that does not name it (France, China, Egypt on the first visit) leaves the old value: the daily
        // sale there finds the traveller and the goods from home, which are gone. The home save was written before this and brings its own list back.
        static readonly Type[] kCgtShops = { typeof(ConsignmentRegister), typeof(PotionShopConsignmentRegister), typeof(BotShopRegister) };

        static FieldInfo CgtField(Type shop, string name) { return shop.GetField(name, kStaticAll); }

        static void CgtQuit()
        {
            foreach (Type t in kCgtShops)
            {
                try
                {
                    FieldInfo goods = CgtField(t, "sConsignedObjects"), tries = CgtField(t, "sConsignAttempts");
                    if (goods == null || tries == null) continue;
                    IDictionary g = goods.GetValue(null) as IDictionary, n = tries.GetValue(null) as IDictionary;
                    if ((g == null || g.Count == 0) && (n == null || n.Count == 0)) continue;
                    if (!ShortcutOn("consigntrip")) { PatchCounters()[kCgt]++; continue; }
                    // New ones, as at the start of the game: the old ones may still be read by whoever holds them.
                    goods.SetValue(null, Activator.CreateInstance(goods.FieldType));
                    tries.SetValue(null, Activator.CreateInstance(tries.FieldType));
                    PatchCounters()[kCgt + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCgt + 2]++; }
            }
        }

        // ---- problemchildgone ----------------------------------------------------------------------------------------------
        // One saved static holds the daycare's problem child. A new game in a town whose file does not name it keeps the id of the last save, and then no
        // problem child ever comes. It is forgotten when a world is left (the home save has its own), and after a load when no daycare of the played household has that
        // child as its unsolved problem child. That the child lives in town says nothing: residents have the same ids in every new game of a town.
        static readonly FieldInfo sLpcId = typeof(DaycareChildManagerProblemChild).GetField("ProblemChildSimDescId", kStaticAll);

        static void LpcForget()
        {
            if (!ShortcutOn("problemchildgone")) { PatchCounters()[kLpc]++; return; }
            sLpcId.SetValue(null, 0uL);
            PatchCounters()[kLpc + 1]++;
        }

        static void LpcQuit()
        {
            try { if (sLpcId != null && DaycareChildManagerProblemChild.HasProblemChild()) LpcForget(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLpc + 2]++; }
        }

        static void LpcLoaded()
        {
            try
            {
                if (sLpcId != null && DaycareChildManagerProblemChild.HasProblemChild() && !GameUtils.IsAnyTravelBasedWorld()
                    && Household.ActiveHousehold != null && !LpcInCare(DaycareChildManagerProblemChild.GetProblemChildSimDescriptionId())) LpcForget();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLpc + 2]++; }
        }

        // The game sets the id only together with such an entry, and clears it when the child is solved, leaves the daycare or the owner is no longer played.
        static bool LpcInCare(ulong id)
        {
            foreach (SimDescription d in Household.ActiveHousehold.AllSimDescriptions)
            {
                Daycare job = d == null ? null : d.Occupation as Daycare;
                DaycareChildManagerProblemChild c = job == null ? null : job.GetChildManager(id) as DaycareChildManagerProblemChild;
                if (c != null && !c.IsSolved) return true;
            }
            return false;
        }

        // ---- madethemost ---------------------------------------------------------------------------------------------------
        // The wish asks for both other futures and a time statue. Its only event is sent on arrival in the future, so a statue earned last does not pay it. The
        // event is sent once more after the statue, and for old saves after a load; EA's own check decides.
        const uint kMtmWish = 203587376u;  // "*Made the Most of My Time" in the wish data

        // Returns the Sim's wish when it is that one and still open.
        static ActiveDreamNode MtmOpen(Sim s)
        {
            ActiveDreamNode n = s == null || s.HasBeenDestroyed || s.DreamsAndPromisesManager == null || s.SimDescription.HasCompletedLifetimeWish ? null : s.DreamsAndPromisesManager.LifetimeWishNode;
            return n != null && n.NodeInstance != null && n.NodeInstance.PrimitiveId == kMtmWish && n.IsPromised && !n.IsComplete ? n : null;
        }

        static void MtmPay(Sim s)
        {
            try
            {
                ActiveDreamNode n = MtmOpen(s);
                if (n == null || n.RunCheckFunction() != ActiveNodeBase.CheckResult.kMajorDreamComplete) return;
                if (!ShortcutOn("madethemost")) { PatchCounters()[kMtm]++; return; }
                EventTracker.SendEvent(EventTypeId.kMadeMostLifetime, s);
                // The wish manager runs within the event: it pays and takes the listener off, and then IsComplete is false again.
                PatchCounters()[s.SimDescription.HasCompletedLifetimeWish || n.IsComplete ? kMtm + 1 : kMtm + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMtm + 2]++; }
        }

        static void MtmLoaded()
        {
            if (Household.ActiveHousehold == null) return;
            foreach (Sim s in new List<Sim>(Household.ActiveHousehold.AllActors)) MtmPay(s);
        }

        public class MtmHook
        {
            public void BreakHook(Sim sim)
            {
                BreakOrig(sim);
                MtmPay(sim);
            }
            public void BreakOrig(Sim sim) { } // receives TimeStatueRecordData.MakeSimBreakTheRecord
        }
    }
}
