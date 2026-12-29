using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of ServiceReset.cs (docs/12610). Real: bartenders, bouncers and merchants of the town on their shift,
    // EA's RecreateMotives and the resetSim command through EA's command system. SIMULATED: the maid is a townsperson put straight into the cleaning state of a maid's job.
    public static partial class Fixes
    {
        static readonly List<ulong> sSrUsed = new List<ulong>();
        static ulong sSrId; static string sSrWas = "";

        public static object ResetJobDriveCheck(string what) { return SrCheck("resetjobdrive", kSrDrive, what); }
        public static object ResetWorkerCheck(string what) { return SrCheck("resetworker", kSrWorker, what); }

        static object SrCheck(string sw, int slot, string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would " + slot + "=" + (c[slot] > 0 ? 1 : 0) + ", done " + (slot + 1) + "=" + (c[slot + 1] > 0 ? 1 : 0) + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (sw == "resetjobdrive") line += SrDriveForce(on);
                else line += what == "order" ? SrWorkerOrder(on) : SrWorkerRead(on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        // a bartender or bouncer if the town has one on shift, else any role Sim with role motives
        static Sim SrPick(bool anyRole)
        {
            for (int pass = 0; pass < (anyRole ? 2 : 1); pass++)
                foreach (Sim s in LotManager.Actors)
                {
                    Role r = SrRole(s);
                    if (r == null || !SrAtWork(s) || r.RoleGivingObject == null || !s.IsHuman || sSrUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    if (pass == 0 && r.Type != Role.RoleType.Bartender && r.Type != Role.RoleType.Bouncer) continue;
                    if (SrHas(s, r) == 0) continue;
                    return s;
                }
            return null;
        }

        static int SrHas(Sim s, Role r)
        {
            int n = 0;
            if (r != null && r.Data != null) foreach (CommodityKind k in r.Data.Motives) if (s.Autonomy.Motives.HasMotive(k)) n++;
            return n;
        }

        // an ordinary townsperson gets a real maid's job at the player's home
        static MaidSituation SrMakeMaid()
        {
            Lot lot = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (lot == null || Maid.Instance == null) return null;
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && !SrAtWork(s))
                    return new MaidSituation(Maid.Instance, lot, s, 0);
            return null;
        }

        static string SrDriveForce(bool on)
        {
            Sim role = SrPick(true);
            MaidSituation m = SrMakeMaid();
            Sim maid = m == null ? null : m.Worker;
            string t = ""; int lost = 0, kept = 0;
            if (role != null)
            {
                Role r = SrRole(role);
                int had = SrHas(role, r);
                bool frozen = !role.Autonomy.Motives.GetMotive(CommodityKind.Hunger).HasDecay;
                role.Autonomy.Motives.RecreateMotives(role);
                int has = SrHas(role, r);
                bool still = !role.Autonomy.Motives.GetMotive(CommodityKind.Hunger).HasDecay;
                if (has < had) lost++; else kept++;
                t += r.Type + ": " + had + " work motives, after it " + has + ", hunger frozen " + frozen + ", after it " + still + "; ";
                foreach (CommodityKind k in r.Data.Motives) role.Autonomy.Motives.CreateMotive(k);
            }
            else t += "no role Sim at work; ";
            if (maid != null)
            {
                m.SetState(new MaidSituation.Cleaning(m));
                bool had = maid.Autonomy.Motives.HasMotive(CommodityKind.BeMaid);
                maid.Autonomy.Motives.RecreateMotives(maid);
                bool has = maid.Autonomy.Motives.HasMotive(CommodityKind.BeMaid);
                if (had && !has) lost++; else if (had) kept++;
                t += "maid: wants to clean " + had + ", after it " + has;
                m.Exit();
            }
            else t += "no maid";
            return t + "; verdict: " + (lost + kept < 2 ? "SETUP" : on && lost == 0 ? "FIXED" : !on && kept == 0 ? "BROKEN" : "WRONG");
        }

        static string SrWorkerOrder(bool on)
        {
            Sim s = SrPick(true);
            sSrId = 0UL;
            if (s == null) return "no role Sim at work";
            Role r = SrRole(s);
            Lot at = r.RoleGivingObject.LotCurrent;
            if (s.LotCurrent != at) s.SetPosition(r.RoleGivingObject.Position);
            sSrId = s.SimDescription.SimDescriptionId;
            sSrUsed.Add(sSrId);
            sSrWas = r.Type + (s.LotHome == null ? " without a home" : " with a home");
            bool ran = CommandSystem.ExecuteCommandString("resetSim " + s.Name);
            return sSrWas + " is reset by the command, ran " + ran;
        }

        static string SrWorkerRead(bool on)
        {
            if (sSrId == 0UL) return "no role Sim at work; verdict: SETUP";
            SimDescription d = SimDescription.Find(sSrId);
            Sim s = d == null ? null : d.CreatedSim;
            bool there = s != null && !s.HasBeenDestroyed;
            Role r = there ? SrRole(s) : null;
            bool at = r != null && r.RoleGivingObject != null && s.LotCurrent == r.RoleGivingObject.LotCurrent;
            bool busy = false;
            if (r != null && s.InteractionQueue != null)
                foreach (Sims3.Gameplay.Interactions.InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == r.RoleGivingObject) busy = true;
            int has = there && r != null ? SrHas(s, r) : 0;
            string doing = there && s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "nothing";
            return sSrWas + ": still in the world " + there + ", at the place of work " + at + ", work motives " + (has > 0) + ", back at work " + busy + " (" + doing + ")"
                + "; verdict: " + (there && at && has > 0 && busy ? "FIXED" : "BROKEN");
        }
    }
}
