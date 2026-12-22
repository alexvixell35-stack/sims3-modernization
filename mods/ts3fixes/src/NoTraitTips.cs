using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // notraittips (docs/2013): EA's trait tips ("Lydell is an Evil Sim, which means he gets Fiendishly Delighted ...") are
    // hints for a new player. EA shows each trait's tip once per save (TraitTipsManager.sDisplayedTraitTips is
    // [PersistableStatic]), but there are about 40 of them, so a long save keeps showing new ones as new traits come into play.
    // With the switch on, TraitTipsManager.ShowTraitTip(ulong, Sim) returns at once: no notice, and the trait is not added to
    // sDisplayedTraitTips, so the save is the same as with the tip never triggered, and switching off brings EA's tips back.
    // The counting overload (TraitTipCounterIndex) still counts and then calls this one. The switch is read on every call.
    public static partial class Fixes
    {
        static void ApplyNoTraitTips()
        {
            Patch(typeof(TraitTipsManager), "ShowTraitTip", new Type[] { typeof(ulong), typeof(Sim) }, typeof(NttHook), "ShowHook", "ShowOrig");
        }

        public static class NttHook
        {
            public static void ShowHook(ulong traitID, Sim actor)
            {
                if (ShortcutOn("notraittips")) return;
                ShowOrig(traitID, actor);
            }

            public static void ShowOrig(ulong traitID, Sim actor) { }  // receives TraitTipsManager.ShowTraitTip's original body
        }
    }
}
