using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // dnasamplekeep (docs/12653), ON by default (EA bug). No tuning change, no new type in the save.
    // A DNA sample in the pocket is destroyed on arrival when its donor is not in that world: the import finds no SimDescription, and seconds later
    // GameObject.ValidateDataDrivenObjects asks IsDataValid. Here the sample stays while EA's own record of Sims in other worlds (MiniSimDescription)
    // knows the donor and this is not the donor's own world; a donor missing at home is really gone and stays EA's case.
    // Such a sample has no SimDescription to copy, so it cannot be cloned there: greyed out, a stack of nothing else is not in the station's list, and it is refused at the start of the run
    // (the refusal does not ask IsDataValid, so it holds beside any other fix on the same method, in either order).
    public static partial class Fixes
    {
        const int kDnkWould = 121300;  // samples lost (off) / kept at an import (on) / errors / kept at the validity check / named in the tooltip / cloning refused
        static readonly FieldInfo sDnkId = typeof(ScientificSample.DnaSampleSubject).GetField("mSubject", kInstAll);
        static readonly Type sDnkCloneDef = typeof(ScientificSample.CloneFromSample).GetNestedType("Definition", BindingFlags.NonPublic);
        static readonly Type sDnkStation = typeof(ScienceResearchStation).GetNestedType("CloneFromSample", BindingFlags.NonPublic);

        static void ApplyDnaSampleKeep()
        {
            if (sDnkId == null || sDnkCloneDef == null || sDnkStation == null) { AppliedLog().Add("dnasamplekeep: not found: DnaSampleSubject.mSubject or a CloneFromSample class"); return; }
            // the refusal first: no sample is kept unless cloning it without its donor is stopped
            bool refuses = Patch(typeof(ScientificSample.CloneFromSample), "RunFromInventory", Type.EmptyTypes, typeof(DnkRunHook), "RunHook", "RunOrig");
            if (!refuses) return;
            Patch(sDnkCloneDef, "Test", new Type[] { typeof(Sim), typeof(ScientificSample), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DnkTestHook), "TestHook", "TestOrig");
            Patch(sDnkStation, "IsObjectSampleTest", new Type[] { typeof(IGameObject) }, typeof(DnkListHook), "ListHook", "ListOrig");
            Patch(typeof(ScientificSample.DnaSampleSubject), "GetSubjectString", Type.EmptyTypes, typeof(DnkNameHook), "NameHook", "NameOrig");
            // the validity check before the import: a sample that is imported must also survive the check
            bool survives = Patch(typeof(ScientificSample), "IsDataValid", Type.EmptyTypes, typeof(DnkValidHook), "ValidHook", "ValidOrig");
            if (!survives) return;
            Patch(typeof(ScientificSample.DnaSampleSubject), "CreateFromImport", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(DnkImportHook), "ImportHook", "ImportOrig");
        }

        // EA's record of a donor who lives in another world, null when the donor is here, unknown, or missing in his own world.
        static MiniSimDescription DnkAway(ulong id)
        {
            if (id == 0uL) return null;
            MiniSimDescription m = MiniSimDescription.Find(id);
            if (m == null || SimDescription.Find(id) != null) return null;
            if (m.HomeWorld != GameUtils.GetCurrentWorld()) return m;
            return GameStates.TravelerIds != null && GameStates.TravelerIds.Contains(id) ? m : null;  // on his way with the household
        }

        static MiniSimDescription DnkAway(ScientificSample s)
        {
            ScientificSample.DnaSampleSubject d = s == null ? null : s.Subject as ScientificSample.DnaSampleSubject;
            return d == null ? null : DnkAway((ulong)sDnkId.GetValue(d));
        }

        // Is this a sample that must not be cloned here?
        static bool DnkRefuse(ScientificSample s)
        {
            try
            {
                if (DnkAway(s) == null || !ShortcutOn("dnasamplekeep")) return false;
                PatchCounters()[kDnkWould + 5]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDnkWould + 2]++; return false; }
        }

        // All DNA samples share one stack and the station asks about the first one only, then lists the whole stack:
        // is there one in this sample's stack that can be cloned here?
        static bool DnkOthers(ScientificSample s)
        {
            try
            {
                Inventory inv = s.ItemComp == null ? null : s.ItemComp.InventoryParent;
                if (inv == null) return false;
                foreach (InventoryStack stack in inv.InventoryItems.Values)
                {
                    if (stack == null) continue;
                    bool mine = false, other = false;
                    foreach (InventoryItem item in stack.List)
                    {
                        ScientificSample o = item.Object as ScientificSample;
                        if (o == s) mine = true;
                        else if (o != null && DnkAway(o) == null) other = true;
                    }
                    if (mine) return other;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDnkWould + 2]++; }
            return false;
        }

        public class DnkImportHook
        {
            public static ScientificSample.DnaSampleSubject ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                ScientificSample.DnaSampleSubject r = ImportOrig(resKeyTable, objIdTable, reader);
                if (r != null) return r;
                try
                {
                    ulong id;
                    reader.ReadUint64(245602819u, out id, 0uL);  // EA's key of the donor's id
                    if (DnkAway(id) == null) return null;
                    if (!ShortcutOn("dnasamplekeep")) { PatchCounters()[kDnkWould]++; return null; }
                    ScientificSample.DnaSampleSubject kept = new ScientificSample.DnaSampleSubject();
                    sDnkId.SetValue(kept, id);
                    PatchCounters()[kDnkWould + 1]++;
                    return kept;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnkWould + 2]++; }
                return null;
            }
            public static ScientificSample.DnaSampleSubject ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return null; } // receives DnaSampleSubject.CreateFromImport
        }

        public class DnkValidHook
        {
            public bool ValidHook()
            {
                if (ValidOrig()) return true;
                try
                {
                    if (DnkAway((ScientificSample)(object)this) == null || !ShortcutOn("dnasamplekeep")) return false;
                    PatchCounters()[kDnkWould + 3]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnkWould + 2]++; }
                return false;
            }
            public bool ValidOrig() { return false; } // receives ScientificSample.IsDataValid
        }

        public class DnkNameHook
        {
            public string NameHook()
            {
                string r = NameOrig();
                if (!string.IsNullOrEmpty(r)) return r;
                try
                {
                    MiniSimDescription m = DnkAway((ulong)sDnkId.GetValue(this));
                    if (m == null || !ShortcutOn("dnasamplekeep")) return r;
                    string name = m.FullName;
                    if (string.IsNullOrEmpty(name)) return r;
                    PatchCounters()[kDnkWould + 4]++;
                    return name;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnkWould + 2]++; }
                return r;
            }
            public string NameOrig() { return ""; } // receives DnaSampleSubject.GetSubjectString
        }

        public class DnkTestHook
        {
            public bool TestHook(Sim a, ScientificSample target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!TestOrig(a, target, isAutonomous, ref tip)) return false;
                if (!DnkRefuse(target)) return true;
                tip = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(a.IsFemale, "Gameplay/Actors/Sim:InteractionUnavailable"));  // EA's text for DNA at university
                return false;
            }
            public bool TestOrig(Sim a, ScientificSample target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives CloneFromSample.Definition.Test
        }

        public class DnkListHook
        {
            public static bool ListHook(IGameObject toTest)
            {
                if (!ListOrig(toTest)) return false;
                ScientificSample s = toTest as ScientificSample;
                return !DnkRefuse(s) || DnkOthers(s);  // an away sample picked from a mixed stack is refused at the start of the run
            }
            public static bool ListOrig(IGameObject toTest) { return false; } // receives ScienceResearchStation.CloneFromSample.IsObjectSampleTest
        }

        public class DnkRunHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                if (!DnkRefuse(i.Target as ScientificSample)) return RunOrig();
                i.InstanceActor.AddExitReason(ExitReason.FailedToStart);  // as EA when there is no station; nothing is used up, the sample stays in the pocket
                return false;
            }
            public bool RunOrig() { return false; } // receives CloneFromSample.RunFromInventory
        }
    }
}
