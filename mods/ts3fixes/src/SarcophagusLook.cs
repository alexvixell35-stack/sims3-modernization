using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Controllers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2329 sarcophaguslook: a tomb sarcophagus can be looked into once in the life of the save, though its treasure comes back on every trip like a chest's and the last quest of the Necteaux puts a relic into one.
    //   "Look Inside" is offered again while something is there to find. The mark "looked in" stays: Hide, Sleep and WooHoo need it.
    public static partial class Fixes
    {
        static readonly FieldInfo sSlRegular = typeof(TreasureComponent).GetField("mRegularTreasureInfoKey", kInstAll), sSlOnce = typeof(TreasureComponent).GetField("mOneTimeTreasureInfoKey", kInstAll);

        static void ApplySarcophagusLook()
        {
            Type look = typeof(Sarcophagus.LookInside).GetNestedType("Definition", BindingFlags.NonPublic);
            if (look == null || sSlRegular == null || sSlOnce == null) { AppliedLog().Add("sarcophaguslook: not found, not patched"); return; }
            Patch(typeof(Sarcophagus.LookInside).GetNestedType("Definition", BindingFlags.NonPublic), "Test", new Type[] { typeof(Sim), typeof(Sarcophagus), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(SlTestHook), "LookHook", "LookOrig");
        }

        // a name the treasure table does not have gives nothing and would keep the order in the menu
        static bool SlNamed(FieldInfo key, TreasureComponent t)
        {
            string name = key.GetValue(t) as string;
            return !string.IsNullOrEmpty(name) && TreasureComponent.IsValidTreasureRow(name);
        }

        public class SlTestHook
        {
            protected bool LookHook(Sim a, Sarcophagus target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (LookOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                if (target == null || !ShortcutOn("sarcophaguslook")) return false;
                TreasureComponent t = target.TreasureComponent;
                if (t == null || !t.HasAdventureTreasure() && (t.NumberOfTreasuresGivenThisVisit > 0 || !SlNamed(sSlRegular, t) && !SlNamed(sSlOnce, t))) return false;
                return TombRoomManager.IsObjectInATombRoom(target);
            }

            protected bool LookOrig(Sim a, Sarcophagus target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }   // receives the body of Sarcophagus.LookInside.Definition.Test
        }
    }
}
