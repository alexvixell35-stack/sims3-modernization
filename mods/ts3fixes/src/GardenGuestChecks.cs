using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of GardenGuest.cs (docs/12597). force: EA's own Autonomy.CheckAvailabilityOnLot answers for each of the twelve activities, with their loaded tuning,
    // on the mailbox of the first home that has one outdoors: for a greeted guest who stands outdoors there and for a Sim nobody greeted. Then a leaf pile is made and the guest is told to
    // play in it. result: what the guest did.
    public static partial class Fixes
    {
        static Sim sGgGuest;
        static InteractionInstance sGgRun;
        static GameObject sGgPile;
        static bool sGgPlayed;

        public static object GardenguestCheck(string what)
        {
            string line;
            try { line = what == "result" ? GgResult() : what == "watch" ? GgWatch() : what == "force" ? GgForce() : "gardenguest <force|watch|result>"; }
            catch (Exception ex) { line = "gardenguest " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string GgSw() { return ShortcutOn("gardenguest") ? "on" : "off"; }

        static string GgWatch()
        {
            if (sGgRun != null && sGgGuest != null && sGgGuest.CurrentInteraction == sGgRun && sGgPile != null && sGgPile.UseCount > 0) sGgPlayed = true;
            return "gardenguest watch (switch " + GgSw() + "): plays " + sGgPlayed + (sGgGuest == null ? "" : ", now " + (sGgGuest.CurrentInteraction == null ? "nothing" : sGgGuest.CurrentInteraction.GetType().Name) + ", metres " + (sGgPile == null ? -1 : (int)(sGgGuest.Position - sGgPile.Position).Length()) + ", outdoors " + sGgGuest.IsOutside);
        }

        static string GgResult()
        {
            GgWatch();
            int[] c = PatchCounters();
            string line = "gardenguest result (switch " + GgSw() + "): opened " + c[kGgSlot] + ", not found " + c[kGgSlot + 1] + ", errors " + (kGgSlot + 2) + "=" + c[kGgSlot + 2] + ", leaves: " + (sGgPile == null ? "no pile" : sGgRun == null ? "refused" : sGgPlayed ? "the guest played in them" : "ordered, not seen playing");
            if (sGgPile != null) { sGgPile.Destroy(); sGgPile = null; }
            return line;
        }

        static int GgAllowed(Sim s, GameObject outdoors, Lot lot, bool alone, ref string names)
        {
            FieldInfo tuning = typeof(InteractionObjectPair).GetField("mTuning", BindingFlags.Instance | BindingFlags.NonPublic);
            int n = 0;
            for (int i = 0; i + 1 < sGgRows.Length; i += 2)
            {
                InteractionTuning t = AutonomyTuning.GetTuning(sGgRows[i], sGgRows[i + 1]);
                if (t == null) continue;
                InteractionObjectPair pair = new InteractionObjectPair(new Sims3.Gameplay.Socializing.SocialInteractionA.Definition("Chat", new string[0], null, false), outdoors);
                tuning.SetValue(pair, t);
                if (s.Autonomy.CheckAvailabilityOnLot(pair, lot, alone)) n++;
                else names += " " + sGgRows[i].Substring(sGgRows[i].IndexOf('+') + 1).Replace("+Definition", "");
            }
            return n;
        }

        static string GgForce()
        {
            GardenGuestSync();
            string head = "gardenguest force (switch " + GgSw() + "): ";
            sGgRun = null; sGgPlayed = false;
            Lot lot = null;
            GameObject box = null;
            foreach (Lot l in LotManager.AllLots)  // the played Sims may live in a flat without a garden
            {
                if (!l.IsResidentialLot || l.Household == null) continue;
                GameObject m = l.FindMailbox() as GameObject;
                if (m != null && m.IsOutside && m.LotCurrent == l) { lot = l; box = m; break; }
            }
            if (lot == null) return head + "no home with a mailbox outdoors; verdict: UNKNOWN";
            Sim stranger = null;
            sGgGuest = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (!s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.Household == null || s.Household == lot.Household || s.Service != null || s.SimDescription.HasActiveRole || s.IsGreetedOnLot(lot)) continue;
                if (sGgGuest == null) sGgGuest = s; else if (s.Household != sGgGuest.Household) { stranger = s; break; }
            }
            if (sGgGuest == null || stranger == null) return head + "no guest; verdict: UNKNOWN";
            Sim g = sGgGuest;
            g.InteractionQueue.CancelAllInteractions();
            g.GreetSimOnLot(lot);
            g.Posture = g.Standing;
            g.SetPosition(box.Position + box.ForwardVector * 2f);
            string no = "", nobody = "";
            int order = GgAllowed(g, box, lot, false, ref no), alone = GgAllowed(g, box, lot, true, ref nobody), rude = GgAllowed(stranger, box, lot, true, ref nobody);
            string pile = "none";
            foreach (string name in new string[] { "leafPile", "LeafPile", "leafPileMedium", "leafPileLarge" })
            {
                if (sGgPile != null) break;
                Sims3.Gameplay.Interfaces.IGameObject o = GlobalFunctions.CreateObjectOutOfWorld(name, ProductVersion.EP8, "Sims3.Gameplay.Objects.Environment.LeafPile", null);
                if (o is Sims3.Gameplay.Objects.Environment.LeafPile) { sGgPile = o as GameObject; sGgPile.SetPosition(box.Position + box.ForwardVector * 5f); sGgPile.AddToWorld(); }
                else if (o != null) o.Destroy();
            }
            if (sGgPile != null)
            {
                MethodInfo big = typeof(Sims3.Gameplay.Objects.Environment.LeafPile).GetMethod("SetVisualState", BindingFlags.Instance | BindingFlags.NonPublic);
                big.Invoke(sGgPile, new object[] { Enum.ToObject(big.GetParameters()[0].ParameterType, 2), true });
                pile = "no such order";
                foreach (InteractionObjectPair p in sGgPile.Interactions)
                {
                    if (p.InteractionDefinition.GetType().FullName != "Sims3.Gameplay.Objects.Environment.LeafPile+PlayIn+Definition") continue;
                    InteractionInstance run = p.InteractionDefinition.CreateInstance(sGgPile, g, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    bool may = g.Autonomy.CheckAvailabilityOnLot(p, lot, false);
                    pile = may ? "allowed" : "not allowed";
                    if (may) { sGgRun = run; g.InteractionQueue.Add(run); }
                }
            }
            string v = order == 0 && alone == 0 && rude == 0 ? "BROKEN" : order == 12 && alone == 12 && rude == 0 ? "FIXED" : "WRONG";
            return head + "guest may, ordered " + order + " / alone " + alone + " of 12; a Sim nobody greeted " + rude + "; leaf pile order: " + pile + "; verdict: " + v + (v == "WRONG" ? " (not:" + no + ")" : "");
        }
    }
}
