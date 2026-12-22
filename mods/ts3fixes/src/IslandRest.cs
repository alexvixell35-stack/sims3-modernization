using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The way to Refuge Island and resort reviews (docs/8305). Two switches, all ON by default.
    // No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   refugechain       [70150-70152] asking about adventure goes on with the step that is missing
    //   resortnopool      [70153-70155] guests of a resort without a pool say so in their reviews
    public static partial class Fixes
    {
        const int kIrsChain = 70150, kIrsPool = 70153;
        const BindingFlags kIrsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). IrsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool IrsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void IrsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool IrsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sIrsScore = typeof(ResortManager).GetField("mAmenityScoreData", kIrsAll), sIrsNoPool = typeof(ResortManager).GetField("kNoPoolString", kIrsAll), sIrsNoPoolCount = typeof(ResortManager).GetField("kNoPoolCount", kIrsAll),
            sIrsGreen = typeof(ResortManager).GetField("kLandscapingString", kIrsAll), sIrsLush = typeof(ResortManager).GetField("kLuxuriantLandscapingString", kIrsAll), sIrsBare = typeof(ResortManager).GetField("kNotEnoughLandscapingString", kIrsAll);
        static readonly OpportunityNames[] sIrsSteps = { OpportunityNames.EP10_HiddenIsland_Op1, OpportunityNames.EP10_HiddenIsland_Op2, OpportunityNames.EP10_HiddenIsland_Op3, OpportunityNames.EP10_HiddenIsland_Op4, OpportunityNames.EP10_HiddenIsland_Op5 };

        static void ApplyIslandRest()
        {
            if (ShortcutOn("refugechain"))
                Patch(typeof(ResortFrontDesk.AskAboutAdventure), "OnPostAnimate", Type.EmptyTypes, typeof(IrsChainHook), "PostHook", "PostOrig");
            if (ShortcutOn("resortnopool") && IrsHave("resortnopool", sIrsScore, "ResortManager.mAmenityScoreData") && IrsHave("resortnopool", sIrsNoPool, "ResortManager.kNoPoolString") && IrsHave("resortnopool", sIrsNoPoolCount, "ResortManager.kNoPoolCount")
                && IrsHave("resortnopool", sIrsGreen, "ResortManager.kLandscapingString") && IrsHave("resortnopool", sIrsLush, "ResortManager.kLuxuriantLandscapingString") && IrsHave("resortnopool", sIrsBare, "ResortManager.kNotEnoughLandscapingString"))
                Patch(typeof(ResortManager), "AddBulletPoint", new Type[] { typeof(string), typeof(uint), typeof(Dictionary<string, List<uint>>) }, typeof(IrsPoolHook), "AddHook", "AddOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The first step of the chain that is not done, or -1.
        internal static int IrsNext(bool[] done)
        {
            for (int i = 0; i < done.Length; i++) if (!done[i]) return i;
            return -1;
        }

        // ---- refugechain --------------------------------------------------------------------------------------------------

        public class IrsChainHook
        {
            public void PostHook()
            {
                bool done = false;
                try
                {
                    ResortFrontDesk.AskAboutAdventure i = (ResortFrontDesk.AskAboutAdventure)(object)this;
                    Sim a = i.Actor;
                    if (a.IsSelectable && !i.Autonomous)
                    {
                        bool[] had = new bool[sIrsSteps.Length];
                        for (int n = 0; n < had.Length; n++) had[n] = a.OpportunityManager.HasCompletedOpportunity(sIrsSteps[n]);
                        int next = IrsNext(had);
                        if (next > 0 && IrsTry("refugechain", kIrsChain))
                        {
                            done = true;
                            a.OpportunityManager.ClearLastOpportunity(OpportunityCategory.Special);  // as EA's body, with the missing step
                            a.OpportunityManager.AddOpportunityNow(sIrsSteps[next], true, false);
                            IrsDone(true, kIrsChain);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIrsChain + 2]++; }
                if (!done) PostOrig();
            }
            public void PostOrig() { }
        }

        // ---- resortnopool -------------------------------------------------------------------------------------------------

        public class IrsPoolHook
        {
            // EA asks about the pool only inside "has a pool", so the line can never come up. The rating adds exactly one line
            // about the garden just before that question.
            public void AddHook(string baseString, uint indexCount, Dictionary<string, List<uint>> bullets)
            {
                AddOrig(baseString, indexCount, bullets);
                try
                {
                    if (!object.Equals(baseString, sIrsGreen.GetValue(null)) && !object.Equals(baseString, sIrsLush.GetValue(null)) && !object.Equals(baseString, sIrsBare.GetValue(null))) return;
                    if (((ResortManager.AmenityScoreData)sIrsScore.GetValue(this)).NumPoolLanes != 0 || !IrsTry("resortnopool", kIrsPool)) return;
                    string no = (string)sIrsNoPool.GetValue(null);
                    AddOrig(no, (uint)sIrsNoPoolCount.GetValue(null), bullets);
                    IrsDone(bullets.ContainsKey(no), kIrsPool);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIrsPool + 2]++; }
            }
            public void AddOrig(string baseString, uint indexCount, Dictionary<string, List<uint>> bullets) { }
        }
    }
}
