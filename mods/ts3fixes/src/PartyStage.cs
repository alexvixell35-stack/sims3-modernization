using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Costume guests and SimFests without a performer (docs/12218). Both ON by default. No tuning value changes. [verified,
    // decompiled]. Counters are would / fixed / errors.
    //
    //   costumeguest    [114030-114032] a costume is never the wrong dress at a costume party
    //   simfestnostars  [114033-114035] a waiting SimFest asks again for a performer, and ends when it is too late for one
    public static partial class Fixes
    {
        const int kPsgCostume = 114030, kPsgStars = 114033;
        const BindingFlags kPsgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PsgDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PsgTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PsgDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PsgHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void PsgVoid();
        static readonly MethodInfo sPsgEnd = typeof(ShowStage).GetMethod("CleanupSimFest", kPsgAll, null, Type.EmptyTypes, null);

        static void ApplyPartyStage()
        {
            // simler90's core already lets a costume pass, by the type of the party: then there is nothing to do
            if (ShortcutOn("costumeguest") && !PsgOtherRule())
                Patch(typeof(Party), "IsClothingStyleInappropriate", new Type[] { typeof(Sim), typeof(OutfitCategories) }, typeof(PsgDressHook), "DressHook", "DressOrig");
            if (ShortcutOn("simfestnostars") && PsgHave("simfestnostars", sPsgEnd, "ShowStage.CleanupSimFest"))
                Patch(typeof(ShowStage), "SimFestWaitForPerformers", Type.EmptyTypes, typeof(PsgWaitHook), "WaitHook", "WaitOrig");
        }

        static bool PsgOtherRule()
        {
            foreach (Type t in typeof(Party).Assembly.GetTypes()) if (t.Name == "Other" && t.GetMethod("PartyOutfitIsInappropriate", kPsgAll) != null) return true;
            return false;
        }

        public class PsgDressHook
        {
            public bool DressHook(Sim sim, OutfitCategories clothingStyle)
            {
                bool wrong = DressOrig(sim, clothingStyle);
                return wrong && !((object)this is CostumeParty && clothingStyle == OutfitCategories.Special && PsgCount("costumeguest", kPsgCostume));
            }
            public bool DressOrig(Sim sim, OutfitCategories clothingStyle) { return false; }
        }
        static bool PsgCount(string sw, int would) { if (!PsgTry(sw, would)) return false; PsgDone(true, would); return true; }


        // Pure rule (also used by the check). 0 = leave it to EA, 1 = ask for a performer, 2 = the show can never start any more.
        // coming: somebody has signed up, is signing up, performs, or is on the way. open: performers are still accepted.
        // restart: EA would still announce a new SimFest today when this one ended now.
        internal static int PsgNext(bool coming, bool open, bool restart) { return coming ? 0 : open ? 1 : restart ? 0 : 2; }

        static bool PsgHeads(Sim s, object to)
        {
            if (s != null && s.InteractionQueue != null) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == to) return true;
            return false;
        }

        static bool PsgComing(ShowStage st, Sim host, Proprietor p)
        {
            if (st.ShowInProgress || p.DoWeHaveUpcomingContestants() || p.GetCurrentContestant() != null) return true;
            if (host.InteractionQueue == null || host.InteractionQueue.HasInteractionOfType(typeof(ShowStage.ISimFestEmceeBusy))) return true;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == host || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is ShowStage.ISimFestEmceeBusy && i.Target == host) return true;  // asks to join
                // On the lot EA's own test has just passed him over.
                if (s.LotCurrent != st.LotCurrent && (PsgHeads(s, st) || PsgHeads(s, st.LotCurrent)) && st.BasicNPCPerformerTest(s)) return true;
            }
            return false;
        }

        static void PsgWait(ShowStage st)
        {
            Sim host = st.OwnerProprietor;
            if (!st.InSimFest || st.mSimFestStartAlarm == AlarmHandle.kInvalidHandle || host == null) return;  // EA has started or ended it
            Proprietor p = host.SimDescription.AssignedRole as Proprietor;
            if (p == null || !p.IsInSimFest()) return;
            int next = PsgNext(PsgComing(st, host, p), p.IsThereTimeToStillAcceptNewContestants(), p.IsThereEnoughTimeForASimFest(p.GetSimFestEndTime().Hour));
            if (next == 0 || !PsgTry("simfestnostars", kPsgStars)) return;
            if (next == 1)
            {
                Sim s = st.CreateAnNPCPerformer();
                if (s == null) return;  // no townie in town: asked again next time
                st.PushWatchTheShowOntoSim(s);
                PsgDone(PsgHeads(s, st), kPsgStars);
                return;
            }
            ((PsgVoid)Bind(typeof(PsgVoid), st, sPsgEnd))();
            PsgDone(!st.InSimFest && st.mSimFestStartAlarm == AlarmHandle.kInvalidHandle, kPsgStars);
        }

        public class PsgWaitHook
        {
            // EA's alarm, every ten minutes while a SimFest waits for its first performer.
            public void WaitHook()
            {
                WaitOrig();
                try { PsgWait((ShowStage)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPsgStars + 2]++; }
            }
            public void WaitOrig() { }
        }
    }
}
