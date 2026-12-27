using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // memorynoticesim (docs/12540, on by default: EA bug fix). [read in decompiled LifeEventManager, LifeEventDialog]
    // A memory's notice opens the dialog with the memory only. The dialog takes the selected Sim for its owner: his name stands
    // in the text, and Delete lowers his count of memories instead of the owner's. Deleting the same memory again through its
    // old notice lowers the count once more.
    // Fix, at LifeEvent.Forget and LifeEvent.GetLocalizedString: when the given Sim does not have this memory, the Sim of the
    // played household who has it is used; a memory that is hidden already is not forgotten again. No owner found = as EA.
    // [120497-120499] would / fixed / errors
    public static partial class Fixes
    {
        const int kMnWould = 120497;
        const BindingFlags kMnAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sMnEvent = typeof(LifeEventManager).GetNestedType("LifeEvent", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sMnLists = typeof(LifeEventManager).GetField("mLifeEvents", kMnAll);

        // from ApplyTuned
        static void ApplyMemoryNotice()
        {
            if (!ShortcutOn("memorynoticesim")) return;
            if (sMnEvent == null || sMnLists == null) { AppliedLog().Add("memorynoticesim: not found: LifeEventManager.LifeEvent or mLifeEvents"); return; }
            Patch(sMnEvent, "Forget", new Type[] { typeof(ISimDescription) }, typeof(MnForgetHook), "ForgetHook", "ForgetOrig");
            Patch(sMnEvent, "GetLocalizedString", new Type[] { typeof(string), typeof(ISimDescription) }, typeof(MnTextHook), "TextHook", "TextOrig");
        }

        // Pure: 0 = as EA, 1 = use the owner, 2 = do nothing (forgotten before)
        internal static int MnChoice(bool forget, bool visible, bool givenHasIt, bool ownerFound)
        {
            return forget && !visible ? 2 : !givenHasIt && ownerFound ? 1 : 0;
        }

        // EA keeps a memory in the list of its id.
        static bool MnHas(ISimDescription d, ILifeEvent e)
        {
            object m = d != null ? d.LifeEventManager : null;
            IDictionary lists = m is LifeEventManager ? sMnLists.GetValue(m) as IDictionary : null;
            IList list = lists != null ? lists[e.Id] as IList : null;
            return list != null && list.Contains(e);
        }

        static ISimDescription MnOwner(ILifeEvent e)
        {
            Household h = Household.ActiveHousehold;
            if (h != null) foreach (SimDescription d in h.AllSimDescriptions) if (MnHas(d, e)) return d;
            return null;
        }

        // The Sim EA's method is to get; skip = do not call it.
        static ISimDescription MnActor(ILifeEvent e, ISimDescription given, bool forget, out bool skip)
        {
            skip = false;
            try
            {
                bool has = MnHas(given, e);
                ISimDescription owner = has ? given : MnOwner(e);
                int choice = MnChoice(forget, e.IsVisible, has, owner != null);
                if (choice == 0) return given;
                if (!ShortcutOn("memorynoticesim")) { PatchCounters()[kMnWould]++; return given; }
                PatchCounters()[kMnWould + 1]++;
                skip = choice == 2;
                return skip ? given : owner;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMnWould + 2]++; return given; }
        }

        public class MnForgetHook
        {
            public void ForgetHook(ISimDescription actor)
            {
                bool skip;
                ISimDescription owner = MnActor((object)this as ILifeEvent, actor, true, out skip);
                if (!skip) ForgetOrig(owner);
            }
            public void ForgetOrig(ISimDescription actor) { } // receives LifeEvent.Forget
        }

        public class MnTextHook
        {
            public string TextHook(string key, ISimDescription actor)
            {
                bool skip;
                return TextOrig(key, MnActor((object)this as ILifeEvent, actor, false, out skip));
            }
            public string TextOrig(string key, ISimDescription actor) { return null; } // receives LifeEvent.GetLocalizedString
        }
    }
}
