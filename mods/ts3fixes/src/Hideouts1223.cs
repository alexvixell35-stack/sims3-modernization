using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12319: plumbobkeep, gemcutown. Both ON by default (EA bug fixes). All Sims. Rules verified in the decompiled code, not in game.
    //
    // plumbobkeep: there is one plumbob, and PlumbBob.HidePlumbBob / ShowPlumbBob take no Sim. EA's callers ask first whether the Sim
    //  that disappears is the active one (fairy house, treehouse, resort tower, all-in-one bathroom, UFO, repairs as a fairy, boat).
    //  Two don't: GeyserRift.ExploreRift.Run and the wormhole of the store's stasis chamber (WormholeSelf.EnterWormhole /
    //  ExitWormhole). With the switch on a call from one of these two for a Sim who is not the active one does nothing, for hiding
    //  and for showing (showing would put the plumbob over an active Sim who is hidden himself).
    //  The rift's calls come from Run, in the exploring Sim's own task: his running order tells them. The wormhole's come from
    //  events of its animation: the hooks on the two handlers mark them (no yield inside).
    //  Left alone on purpose: easel (portrait), phone, cell phone and video camera hide the plumbob only while the picture is taken;
    //  it has to be out of the picture whoever has it.
    //  A reset in the rift needs no fix: Sim.DoReset > AttemptToPutInSafeLocation takes the Sim out of the world and back, and
    //  Sim.AddToWorld shows the active Sim's plumbob.
    //
    // gemcutown: GemCuttingMachine.CutGemWithMachine.Run creates its cutting order from Gem.CutWithMachine.Singleton and writes the
    //  chosen cut and the gems into that one shared Definition; the cutting order reads the cut again after the walk and during the
    //  animation. A second Sim who chooses meanwhile changes the first one's cut. With the switch on the shared Definition is
    //  replaced by a new one right after the cut was chosen: Run creates its order from it in the next statement, without a yield,
    //  so every order has its own. Orders that already run keep the Definition they were created with.
    //  Singleton is `static readonly`. That is no obstacle in this game: MonoField.SetValue refuses only constants, its native part
    //  writes the static's own memory (docs/206 sec. 10), and the interpreter's ldsfld.o reads that memory on every execution
    //  (docs/data/mint-opcode-spec.csv 0x068), also in methods that already ran. A mod's own Definition in the field is left alone.
    //
    // Counters (block 116846-116875), would / fixed / errors: plumbobkeep 116846-116848, gemcutown 116849-116851; 116852-116875 spare.
    // Checks: Hideouts1223Checks.cs.
    public static partial class Fixes
    {
        const int kHdoPlumb = 116846, kHdoGem = 116849;
        static readonly FieldInfo sHdoCutDef = typeof(Gem.CutWithMachine).GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static bool sHdoWormOther;  // a wormhole handler of a Sim who isn't the active one runs now (set and cleared within one call)

        static void ApplyHideouts1223()
        {
            Patch(typeof(PlumbBob), "HidePlumbBob", Type.EmptyTypes, typeof(HdoHideHook), "HideHook", "HideOrig");
            Patch(typeof(PlumbBob), "ShowPlumbBob", Type.EmptyTypes, typeof(HdoShowHook), "ShowHook", "ShowOrig");
            Type worm = Type.GetType("Sims3.Store.Objects.StasisChamber+WormholeSelf, Sims3StoreObjects");
            if (worm == null) AppliedLog().Add("plumbobkeep: StasisChamber+WormholeSelf not found, not patched");
            else
            {
                Type[] ev = new Type[] { typeof(StateMachineClient), typeof(IEvent) };
                Patch(worm, "EnterWormhole", ev, typeof(HdoWormInHook), "InHook", "InOrig");
                Patch(worm, "ExitWormhole", ev, typeof(HdoWormOutHook), "OutHook", "OutOrig");
            }
            Type cutter = typeof(GemCuttingMachine).GetNestedType("CutGemWithMachine", BindingFlags.Public | BindingFlags.NonPublic);
            if (cutter == null || sHdoCutDef == null) AppliedLog().Add("gemcutown: CutGemWithMachine / Gem+CutWithMachine.Singleton not found, not patched");
            else Patch(cutter, "ShowGemCutSelectionDialog", new Type[] { typeof(Gem) }, typeof(HdoCutHook), "CutHook", "CutOrig");
        }

        // ---- plumbobkeep -------------------------------------------------------------------------------------------------------

        // is this call to hide or show the plumbob made for a Sim who isn't the active one, at one of the two places that don't ask?
        static bool HdoKeep()
        {
            try
            {
                if (!sHdoWormOther && !HdoRiftOther()) return false;
                bool on = ShortcutOn("plumbobkeep");
                PatchCounters()[on ? kHdoPlumb + 1 : kHdoPlumb]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHdoPlumb + 2]++; return false; }
        }

        static bool HdoRiftOther()
        {
            IScriptProxy p = Simulator.GetProxy(Simulator.CurrentTask);
            Sim s = p == null ? null : p.Target as Sim;
            return s != null && HdoOther(s) && s.InteractionQueue != null && s.InteractionQueue.RunningInteraction is GeyserRift.ExploreRift;
        }

        static bool HdoOther(Sim s) { return s != null && Sim.ActiveActor != null && s != Sim.ActiveActor; }

        static bool HdoWormOther(object order)
        {
            try { return HdoOther(((InteractionInstance)order).InstanceActor as Sim); }
            catch (Exception) { PatchCounters()[kHdoPlumb + 2]++; return false; }
        }

        public class HdoHideHook
        {
            public static void HideHook() { if (!HdoKeep()) HideOrig(); }
            public static void HideOrig() { } // receives PlumbBob.HidePlumbBob's original body
        }

        public class HdoShowHook
        {
            public static void ShowHook() { if (!HdoKeep()) ShowOrig(); }
            public static void ShowOrig() { } // receives PlumbBob.ShowPlumbBob's original body
        }

        public class HdoWormInHook
        {
            public void InHook(StateMachineClient smc, IEvent evt)
            {
                sHdoWormOther = HdoWormOther(this);
                try { InOrig(smc, evt); }
                finally { sHdoWormOther = false; }
            }
            public void InOrig(StateMachineClient smc, IEvent evt) { } // receives StasisChamber+WormholeSelf.EnterWormhole's original body
        }

        public class HdoWormOutHook
        {
            public void OutHook(StateMachineClient smc, IEvent evt)
            {
                sHdoWormOther = HdoWormOther(this);
                try { OutOrig(smc, evt); }
                finally { sHdoWormOther = false; }
            }
            public void OutOrig(StateMachineClient smc, IEvent evt) { } // receives StasisChamber+WormholeSelf.ExitWormhole's original body
        }

        // ---- gemcutown ---------------------------------------------------------------------------------------------------------

        // a cut was chosen at a gem cutter: the order Run creates next gets a Definition of its own
        static void HdoOwnCut()
        {
            try
            {
                object shared = Gem.CutWithMachine.Singleton;
                if (shared == null || shared.GetType() != typeof(Gem.CutWithMachine.Definition)) return;  // another mod put its own Definition there: leave it
                if (!ShortcutOn("gemcutown")) { PatchCounters()[kHdoGem]++; return; }
                sHdoCutDef.SetValue(null, new Gem.CutWithMachine.Definition());
                PatchCounters()[Gem.CutWithMachine.Singleton != shared ? kHdoGem + 1 : kHdoGem + 2]++;  // read back the way EA's code reads it
            }
            catch (Exception) { PatchCounters()[kHdoGem + 2]++; }
        }

        public class HdoCutHook
        {
            public RockGemMetalBase.CutData CutHook(Gem gem)
            {
                RockGemMetalBase.CutData cut = CutOrig(gem);
                if (cut != null) HdoOwnCut();
                return cut;
            }
            public RockGemMetalBase.CutData CutOrig(Gem gem) { return null; } // receives CutGemWithMachine.ShowGemCutSelectionDialog's original body
        }
    }
}
