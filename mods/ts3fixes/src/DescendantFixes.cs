using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Hud;
using Sims3.UI.Dialogs;

namespace Ts3Fixes
{
    // Descendants in Oasis Landing (docs/8401). Six switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   descwealthkeep   [71030-71032] opening the almanac no longer cancels a move of the descendants to another home
    //   descalmanacsafe  [71033-71035] opening the almanac takes no descendants off the list (EA kills those on the next trip)
    //   descoccultkeep   [71036-71038] vampires, fairies and others pass to descendants also when the occult Sim stayed home
    //   descemptyhome    [71039-71041] descendants take an empty home of their class first; residents are moved out only without one
    //   descleaveoldhome [71042-71044] a home the descendants moved out of is free again
    //   deschomebands    [71045-71047] the classes of homes follow the borders EA's tuning text names
    public static partial class Fixes
    {
        const int kFdhWealth = 71030, kFdhSafe = 71033, kFdhOccult = 71036, kFdhEmpty = 71039, kFdhOld = 71042, kFdhBands = 71045;
        const BindingFlags kFdhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FdhDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FdhTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FdhDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FdhHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static FieldInfo FdhGone()
        {
            FieldInfo d = typeof(FutureDescendantService).GetField("sPersistableData", kFdhAll);
            return d == null ? null : d.FieldType.GetField("InvalidDescendantHouseholdsInfo", kFdhAll);
        }

        delegate FutureDescendantService.WealthTypes FdhNextFn(FutureDescendantService.WealthTypes w);
        // By a method: sFdData lies in a file that is compiled after this one, so it is still null when this line runs.
        static readonly FieldInfo sFdhGone = FdhGone(), sFdhIndices = typeof(FutureDescendantService).GetField("kHouseholdWorthUiIndices", kFdhAll), sFdhBorders = typeof(FutureDescendantService).GetField("kHouseholdWorthUiThresholds", kFdhAll);
        static readonly MethodInfo sFdhNext = typeof(FutureDescendantService).GetMethod("FindNextAvailableLotWealth", kFdhAll), sFdhClass = typeof(FutureDescendantService).GetMethod("CalculateWealthType", kFdhAll);
        static readonly FieldInfo[] sFdhLots = { typeof(FutureDescendantService).GetField("mAvailableUltraPoorLots", kFdhAll), typeof(FutureDescendantService).GetField("mAvailablePoorLots", kFdhAll),
            typeof(FutureDescendantService).GetField("mAvailableMiddleLots", kFdhAll), typeof(FutureDescendantService).GetField("mAvailableRichLots", kFdhAll) };

        static void ApplyDescendantFixes()
        {
            Type info = typeof(FutureDescendantService.FutureDescendantHouseholdInfo);
            bool data = FdhHave("descwealthkeep, descalmanacsafe", sFdData, "FutureDescendantService.sPersistableData") && FdhHave("descwealthkeep, descalmanacsafe", sFdInfos, "ActiveDescendantHouseholdsInfo")
                && FdhHave("descwealthkeep, descalmanacsafe", sFdhGone, "InvalidDescendantHouseholdsInfo");
            bool lots = sFdhNext != null && sFdhClass != null && sFdhIndices != null && sFdhBorders != null;
            foreach (FieldInfo f in sFdhLots) lots &= f != null;
            FdhHave("descemptyhome, descleaveoldhome, deschomebands", lots ? sFdhNext : null, "lot lists, borders or class methods of FutureDescendantService");
            if (data && (ShortcutOn("descwealthkeep") || ShortcutOn("descalmanacsafe")))
                Patch(typeof(FutureDescendantService), "GetTimeAlmanacDescendantHouseholdData", Type.EmptyTypes, typeof(FdhAlmanacHook), "GetHook", "GetOrig");  // for descalmanacsafe
            if (ShortcutOn("descoccultkeep"))
            {
                Patch(info, "CreateAndAddDescendant", Type.EmptyTypes, typeof(FdhNewHook), "AddHook", "AddOrig");
                Patch(typeof(FutureDescendantService), "FixupOccults", new Type[] { info }, typeof(FdhOccultHook), "FixupHook", "FixupOrig");
            }
            if (lots && (ShortcutOn("descemptyhome") || ShortcutOn("descleaveoldhome")))
                Patch(typeof(FutureDescendantService), "UpdateHouseholdHomeLot", new Type[] { info.MakeByRefType() }, typeof(FdhHomeHook), "UpdateHook", "UpdateOrig");  // for descemptyhome
            if (lots && (ShortcutOn("deschomebands") || ShortcutOn("descleaveoldhome")))
                Patch(typeof(FutureDescendantService), "BuildAvailableLotLists", Type.EmptyTypes, typeof(FdhListHook), "BuildHook", "BuildOrig");  // for deschomebands
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's loop reads entries 1 to 3 as the borders between the four classes; its tuning text names entries 0 to 2.
        internal static int[] FdhShift(int[] idx) { return idx == null || idx.Length < 4 ? idx : new int[] { idx[0], idx[0], idx[1], idx[2] }; }

        // Class of a home by its cost, as EA's loop does it: 0 ultra poor .. 3 rich.
        internal static int FdhBand(int cost, int[] borders, int[] idx) { return cost < borders[idx[1]] ? 0 : cost < borders[idx[2]] ? 1 : cost < borders[idx[3]] ? 2 : 3; }

        // Does this lot name a household that lives somewhere else?
        internal static bool FdhLeft(bool descendants, bool hasHome, bool homeIsThis) { return descendants && hasHome && !homeIsThis; }

        // Must the occult step be done here? EA's own roll works only when nobody of interest is missing in this world.
        internal static bool FdhRoll(bool due, bool occultStayedHome, bool memberMissing) { return due && (occultStayedHome || memberMissing); }

        // ---- descwealthkeep, descalmanacsafe -----------------------------------------------------------------------------

        public class FdhAlmanacHook
        {
            public List<IDescendantHouseholdUiData> GetHook()
            {
                List<FutureDescendantService.FutureDescendantHouseholdInfo> was = null;
                int[] n = null;
                try
                {
                    object d = sFdData.GetValue(null);
                    if (d != null)
                    {
                        was = new List<FutureDescendantService.FutureDescendantHouseholdInfo>((List<FutureDescendantService.FutureDescendantHouseholdInfo>)sFdInfos.GetValue(d));
                        n = new int[was.Count * 5];
                        for (int i = 0; i < was.Count; i++)
                        {
                            n[5 * i] = was[i].mPreviousHouseholdWealthScore; n[5 * i + 1] = was[i].mCurrentHouseholdWealthScore;
                            n[5 * i + 2] = was[i].mPreviousDesiredHouseholdSize; n[5 * i + 3] = was[i].mCurrentDesiredHouseholdSize;
                            n[5 * i + 4] = was[i].mPreviousHouseholdWealthScoreOnTNS;  // what the notice of a money change compares
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhWealth + 2]++; }
                List<IDescendantHouseholdUiData> r = GetOrig();
                if (n == null) return r;
                try { FdhRestoreList(was); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhSafe + 2]++; }
                try
                {
                    // the texts are made; what a trip compares stays what the last trip wrote
                    bool changed = false;
                    for (int i = 0; i < was.Count && !changed; i++)
                        changed = was[i].mPreviousHouseholdWealthScore != n[5 * i] || was[i].mCurrentHouseholdWealthScore != n[5 * i + 1] || was[i].mPreviousDesiredHouseholdSize != n[5 * i + 2] || was[i].mCurrentDesiredHouseholdSize != n[5 * i + 3]
                            || was[i].mPreviousHouseholdWealthScoreOnTNS != n[5 * i + 4];
                    if (!changed || !FdhTry("descwealthkeep", kFdhWealth)) return r;
                    for (int i = 0; i < was.Count; i++)
                    {
                        was[i].mPreviousHouseholdWealthScore = n[5 * i]; was[i].mCurrentHouseholdWealthScore = n[5 * i + 1];
                        was[i].mPreviousDesiredHouseholdSize = n[5 * i + 2]; was[i].mCurrentDesiredHouseholdSize = n[5 * i + 3];
                        was[i].mPreviousHouseholdWealthScoreOnTNS = n[5 * i + 4];
                    }
                    FdhDone(true, kFdhWealth);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhWealth + 2]++; }
                return r;
            }
            public List<IDescendantHouseholdUiData> GetOrig() { return null; }
        }

        // Households that this look at the almanac moved from the active to the invalid list go back.
        static void FdhRestoreList(List<FutureDescendantService.FutureDescendantHouseholdInfo> was)
        {
            object d = sFdData.GetValue(null);
            List<FutureDescendantService.FutureDescendantHouseholdInfo> active = (List<FutureDescendantService.FutureDescendantHouseholdInfo>)sFdInfos.GetValue(d),
                gone = (List<FutureDescendantService.FutureDescendantHouseholdInfo>)sFdhGone.GetValue(d);
            int lost = 0;
            foreach (FutureDescendantService.FutureDescendantHouseholdInfo i in was) if (!active.Contains(i)) lost++;
            if (lost == 0 || !FdhTry("descalmanacsafe", kFdhSafe)) return;
            foreach (FutureDescendantService.FutureDescendantHouseholdInfo i in was)
            {
                if (active.Contains(i)) continue;
                while (gone.Remove(i)) lost--;
                active.Add(i);
            }
            FdhDone(lost <= 0, kFdhSafe);
        }

        // ---- descoccultkeep ----------------------------------------------------------------------------------------------

        static readonly List<ulong> sFdhNew = new List<ulong>();  // members added on this arrival to a household that had its roll before

        // The occult type of a Sim who is not in this world, from the small record EA keeps of him.
        static OccultTypes FdhTypeOf(MiniSimDescription m)
        {
            return m == null ? OccultTypes.None : m.IsVampire ? OccultTypes.Vampire : m.IsWerewolf ? OccultTypes.Werewolf : m.IsFairy ? OccultTypes.Fairy : m.IsWitch ? OccultTypes.Witch
                : m.IsGenie ? OccultTypes.Genie : m.IsMermaid ? OccultTypes.Mermaid : m.IsUnicorn ? OccultTypes.Unicorn : m.IsMummy ? OccultTypes.Mummy : m.IsFrankenstein ? OccultTypes.Frankenstein : OccultTypes.None;
        }

        public class FdhNewHook
        {
            public void AddHook()
            {
                List<ulong> was = null;
                FutureDescendantService.FutureDescendantHouseholdInfo i = (FutureDescendantService.FutureDescendantHouseholdInfo)(object)this;
                try { if (!i.mFutureDescendantHouseholdInfoDirty) was = new List<ulong>(i.mHouseholdMembers); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhOccult + 2]++; }
                AddOrig();
                try
                {
                    if (was == null) return;
                    if (sFdhNew.Count > 200) sFdhNew.Clear();
                    foreach (ulong id in i.mHouseholdMembers) if (!was.Contains(id)) sFdhNew.Add(id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhOccult + 2]++; }
            }
            public void AddOrig() { }
        }

        public class FdhOccultHook
        {
            public void FixupHook(FutureDescendantService.FutureDescendantHouseholdInfo info)
            {
                try
                {
                    if (info != null && info.DescendantHousehold != null)
                    {
                        List<OccultTypes> types = new List<OccultTypes>();
                        List<SimDescription> parents = new List<SimDescription>();
                        bool home = false, missing = false;
                        foreach (ulong id in info.mProgenitorSimIds)
                        {
                            SimDescription p = SimDescription.Find(id);
                            if (p == null)
                            {
                                OccultTypes t = FdhTypeOf(MiniSimDescription.Find(id));
                                if (t != OccultTypes.None) { types.Add(t); home = true; }
                            }
                            else if (p.OccultManager != null && p.OccultManager.HasAnyOccultType() && p.SupernaturalData != null) { types.Add(p.SupernaturalData.OccultType); parents.Add(p); }
                        }
                        List<ulong> all = info.mHouseholdMembers, some = new List<ulong>();
                        foreach (ulong id in all)
                        {
                            if (SimDescription.Find(id) == null) missing = true;
                            if (sFdhNew.Contains(id)) some.Add(id);
                        }
                        bool due = info.mFutureDescendantHouseholdInfoDirty;
                        if (FdhRoll(due, home, missing && types.Count > 0) && FdhTry("descoccultkeep", kFdhOccult))
                        {
                            info.mFutureDescendantHouseholdInfoDirty = false;
                            FdhPass(new List<ulong>(all), types, parents);
                            FdhDone(!info.mFutureDescendantHouseholdInfoDirty, kFdhOccult);
                        }
                        else if (!due && some.Count > 0 && types.Count > 0 && FdhTry("descoccultkeep", kFdhOccult))
                        {
                            FdhPass(some, types, parents);
                            FdhDone(true, kFdhOccult);
                        }
                        foreach (ulong id in some) sFdhNew.Remove(id);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhOccult + 2]++; }
                FixupOrig(info);  // does nothing more once the household had its roll
            }
            public void FixupOrig(FutureDescendantService.FutureDescendantHouseholdInfo info) { }
        }

        // EA's roll (FixupOccults: 25 % for each occult ancestor, one type of theirs), for these members.
        static void FdhPass(List<ulong> members, List<OccultTypes> types, List<SimDescription> parents)
        {
            float chance = types.Count * 25f;
            foreach (ulong id in members)
            {
                SimDescription s = SimDescription.Find(id);
                if (s == null || s.OccultManager == null || !RandomUtil.RandomChance(chance)) continue;
                OccultTypes t = RandomUtil.GetRandomObjectFromList(types);
                if (!OccultManager.DoesOccultTransferToOffspring(t)) continue;
                if (t == OccultTypes.Fairy)
                {
                    s.RemoveSupernaturalData();
                    s.AddSupernaturalData(OccultTypes.Fairy);
                    CASFairyData w = s.SupernaturalData as CASFairyData;
                    if (w != null)
                    {
                        List<SimDescription> moms = new List<SimDescription>(), dads = new List<SimDescription>();
                        foreach (SimDescription p in parents) (p.IsFemale ? moms : dads).Add(p);
                        Vector3 color;
                        WingTypes shape;
                        Genetics.InheritWings(s, moms.Count > 0 ? RandomUtil.GetRandomObjectFromList(moms) : null, dads.Count > 0 ? RandomUtil.GetRandomObjectFromList(dads) : null, new Random(RandomUtil.GetInt(1, 1000000)), out color, out shape);
                        w.WingType = shape;
                        w.WingColor = color;
                    }
                }
                s.SetAlienDNAPercentage(0f);
                s.OccultManager.AddOccultType(t, false, false, false);
            }
        }

        // ---- descemptyhome, descleaveoldhome -----------------------------------------------------------------------------

        // Frees a lot that names h although h lives elsewhere: EA's own Lot.MoveOut, then the household keeps the home it has.
        static bool FdhFree(Lot old, Household h)
        {
            Lot home = h.LotHome;
            old.MoveOut(h);
            h.SetLot(home);
            h.UpdateSharedInventories(home, false);
            return old.Household == null && h.LotHome == home && home.Household == h;
        }

        public class FdhHomeHook
        {
            public bool UpdateHook(ref FutureDescendantService.FutureDescendantHouseholdInfo info)
            {
                List<Lot> list = null, taken = null;
                Lot old = null;
                Household h = null;
                try
                {
                    h = info.DescendantHousehold;
                    old = h == null ? null : h.LotHome;
                    int band = (int)((FdhNextFn)Bind(typeof(FdhNextFn), this, sFdhNext))((FutureDescendantService.WealthTypes)sFdhClass.Invoke(null, new object[] { info.mCurrentHouseholdWealthScore }));
                    list = band < 0 ? null : (List<Lot>)sFdhLots[band].GetValue(this);
                    if (h != null && list != null)
                    {
                        List<Lot> full = new List<Lot>();
                        foreach (Lot l in list) if (l.Household != null) full.Add(l);
                        if (full.Count > 0 && full.Count < list.Count && FdhTry("descemptyhome", kFdhEmpty))
                        {
                            taken = full;
                            foreach (Lot l in full) list.Remove(l);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhEmpty + 2]++; }
                bool r;
                try { r = UpdateOrig(ref info); }
                finally { if (taken != null) list.AddRange(taken); }
                try
                {
                    if (taken != null) FdhDone(r && !taken.Contains(h.LotHome), kFdhEmpty);
                    if (r && old != null && FdhLeft(old.Household == h, h.LotHome != null, h.LotHome == old) && FdhTry("descleaveoldhome", kFdhOld)) FdhDone(FdhFree(old, h), kFdhOld);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhOld + 2]++; }
                return r;
            }
            public bool UpdateOrig(ref FutureDescendantService.FutureDescendantHouseholdInfo info) { return false; }
        }

        // ---- deschomebands (and the repair of descleaveoldhome) -----------------------------------------------------------

        // CloudedWorldTypes replaces EA's loop by a copy that reads the same array. This hook goes in later (ApplyTuned), so it is
        // the outer one and the copy sees the shifted borders too.
        public class FdhListHook
        {
            public void BuildHook()
            {
                int[] was = null;
                try
                {
                    // homes that older saves still name after a move
                    List<Lot> all = new List<Lot>();
                    foreach (Lot l in LotManager.AllLots) all.Add(l);
                    foreach (Lot l in all)
                    {
                        Household h = l.Household;
                        if (h != null && FdhLeft(h.IsFutureDescendantHousehold, h.LotHome != null, h.LotHome == l) && FdhTry("descleaveoldhome", kFdhOld)) FdhDone(FdhFree(l, h), kFdhOld);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhOld + 2]++; }
                try
                {
                    int[] now = (int[])sFdhIndices.GetValue(null);
                    if (now != null && now.Length >= 4 && FdhTry("deschomebands", kFdhBands)) { sFdhIndices.SetValue(null, FdhShift(now)); was = now; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhBands + 2]++; }
                try { BuildOrig(); }
                finally { if (was != null) sFdhIndices.SetValue(null, was); }
                try
                {
                    if (was == null) return;
                    int[] b = (int[])sFdhBorders.GetValue(null), idx = FdhShift(was);
                    bool ok = true;
                    for (int i = 0; i < 4; i++) foreach (Lot l in (List<Lot>)sFdhLots[i].GetValue(this)) ok &= FdhBand(l.Cost, b, idx) == i;
                    FdhDone(ok, kFdhBands);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdhBands + 2]++; }
            }
            public void BuildOrig() { }
        }
    }
}
