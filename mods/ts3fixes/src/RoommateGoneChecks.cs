using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of RoommateGone.cs (docs/12600). force: a real roommate with a body is dismissed (must work in both arms); then a roommate without a body is disposed, as EA does with
    // Sims who leave town, and all roommates are dismissed. Switch off: EA's loop is not run, it would hang the game; the check reads its loop condition instead.
    public static partial class Fixes
    {
        public static object RoommateGoneCheck(string what)
        {
            string line;
            int[] c = PatchCounters();
            try { line = what == "result" ? "roommategone result (switch " + RgSw() + "): would " + kRgSlot + "=" + c[kRgSlot] + ", dropped " + (kRgSlot + 1) + "=" + c[kRgSlot + 1] + ", errors " + (kRgSlot + 2) + "=" + c[kRgSlot + 2] : what == "force" ? RgForce() : "roommategone <force|result>"; }
            catch (Exception ex) { line = "roommategone " + what + " failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string RgSw() { return ShortcutOn("roommategone") ? "on" : "off"; }

        static SimDescription RgMake()
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Room";
            d.LastName = "Mate";
            Household.NpcHousehold.Add(d);
            return d;
        }

        static string RgForce()
        {
            string head = "roommategone force (switch " + RgSw() + "): ";
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) return head + "no household with a home; verdict: UNKNOWN";
            RoommateManager m = Household.RoommateManager;
            List<ulong> ids = (List<ulong>)sRgList.GetValue(m);
            ids.Clear();
            int max = m.MaxNumRoommates;
            m.SetMaxRoommateNumber(2);
            bool on = ShortcutOn("roommategone");
            try
            {
                SimDescription real = RgMake();
                real.Instantiate(h.LotHome);
                bool added = m.AddRoommate(real, h) && ids.Count == 1 && real.Household == h;
                m.StopAcceptingRoommates(true);
                bool dismissed = added && ids.Count == 0 && real.Household != h;

                SimDescription lost = RgMake();
                ulong id = lost.SimDescriptionId;
                lost.Household.Remove(lost);
                h.Add(lost);
                ids.Add(id);
                typeof(RoommateManager).GetMethod("SetupCallbacks", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(m, new object[] { h });
                bool joined = lost.Household == h && lost.CreatedSim == null;
                lost.Dispose();
                bool stale = joined && ids.Contains(id) && SimDescription.Find(id) == null;
                sRgHold = true;
                m.StopAcceptingRoommates(true);
                sRgHold = false;
                int left = ids.Count;
                bool endless = left > 0 && SimDescription.Find(ids[0]) == null;
                string v = !dismissed || !stale ? "WRONG" : !on && endless ? "BROKEN" : on && left == 0 ? "FIXED" : "WRONG";
                return head + "real roommate dismissed " + dismissed + "; roommate disposed without a body, id still listed " + stale + "; after dismissing all: ids left " + left + ", loop would never end " + endless + "; verdict: " + v;
            }
            finally
            {
                sRgHold = false;
                ids.Clear();
                m.SetMaxRoommateNumber(max);
            }
        }
    }
}
