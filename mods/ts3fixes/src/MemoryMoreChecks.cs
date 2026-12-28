using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of memoryfirstmore (MemoryFirst.cs, docs/12582): force = EA's own answer for every memory of "saw a Sim", "entered a rabbit hole" and the heartbeat
    // against the short list. The seen Sim is made a deer, horse, foal, unicorn, mummy or ghost for the question only, the asking Sim gets the skills, ranks and money.
    public static partial class Fixes
    {
        sealed class MmTally { public int Asked, Yes, Missed, Left, Threw; public Dictionary<uint, bool> Rows = new Dictionary<uint, bool>(); public string Bad = ""; }

        public static object MemoryfirstmoreCheck(string what)
        {
            string line;
            try { line = what == "result" ? MmResult() : what == "force" ? MmForce() : "memoryfirstmore <force|result>"; }
            catch (Exception ex) { line = "memoryfirstmore " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string MmResult()
        {
            int[] c = PatchCounters();
            string s = "memoryfirstmore result (switch " + (ShortcutOn("memoryfirstmore") ? "on" : "off") + "): would " + c[kMmSlot] + ", fixed " + c[kMmSlot + 1] + ", errors " + c[kMmSlot + 2] + ", compared " + c[kMmSlot + 3]
                + ", differed " + c[kMmSlot + 4] + ", rows " + c[kMmSlot + 5] + " left out " + c[kMmSlot + 6] + ", no row left " + c[kMmSlot + 7] + ", no rule " + c[kMmSlot + 9] + "; events/us";
            foreach (EventTypeId id in new EventTypeId[] { EventTypeId.kSimHeartbeat, EventTypeId.kSawSim, EventTypeId.kEnteredRabbithole })
            {
                MfTime t;
                if (sMfTimes.TryGetValue((int)id, out t)) s += " " + id + " " + t.N + "/" + t.Us;
            }
            sMfTiming = false;
            return s;
        }

        static void MmAsk(MfTable t, Sim s, Event e, Sim target, MmTally y)
        {
            ulong m = MfMask(t, e);
            y.Left += t.Rows.Length - MfBits(m);
            for (int i = 0; i < t.Rows.Length; i++)
            {
                y.Asked++;
                bool ea;
                try { ea = MfEa(s, t.Rows[i], e, t.Rows[i].Data, target); } catch (Exception) { y.Threw++; continue; }
                if (!ea) continue;
                y.Yes++;
                y.Rows[t.Rows[i].Id] = true;
                if ((m & (1UL << i)) == 0UL) { y.Missed++; if (y.Bad.Length < 90) y.Bad += " " + t.Rows[i].Id; }
            }
        }

        static void MmTop(Sim s, SkillNames n, string rank)
        {
            Skill k = s.SkillManager.GetElement(n) ?? s.SkillManager.AddElement(n);
            if (k == null) return;
            if (k.SkillLevel < k.MaxSkillLevel) k.ForceSkillLevelUp(k.MaxSkillLevel);
            if (rank == null) return;
            string table = n == SkillNames.Logic ? "kTournamentGamesWinsToImproveRank" : "kTournamentWinsToImproveSparringRank";
            int top = ((Array)k.GetType().GetField(table, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null)).Length;
            k.GetType().GetField(rank, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(k, top);
        }

        static string MmForce()
        {
            bool on = ShortcutOn("memoryfirstmore");
            string head = "memoryfirstmore force (switch " + (on ? "on" : "off") + "): ";
            if (!sLeReady || !LeIdsNow()) return head + "no memory table; verdict: BROKEN";
            MfTable saw = MfTableOf(EventTypeId.kSawSim), hole = MfTableOf(EventTypeId.kEnteredRabbithole), beat = MfTableOf(EventTypeId.kSimHeartbeat);
            if (saw == null || hole == null || beat == null) return head + "no rows; verdict: BROKEN";
            List<Sim> sims = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
                if (sims.Count < 3 && s != null && s.IsHuman && s.SimDescription != null && s.SimDescription.CreatedSim == s && s.SimDescription.YoungAdultOrAbove && s.LifeEventManager != null && s.LotCurrent != null) sims.Add(s);
            if (sims.Count < 2) return head + "only " + sims.Count + " Sims; verdict: BROKEN";
            Sim a = sims[0], b = sims[1];
            BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;

            // seen Sims: as they are, then as each kind, put back in the same step
            MmTally y = new MmTally();
            FieldInfo flags = typeof(SimDescription).GetField("mSimFlags", f), occ = typeof(OccultManager).GetField("mCurrentOccultTypes", f);
            SimDescription d = b.SimDescription;
            object oldFlags = flags.GetValue(d), oldOcc = occ.GetValue(d.OccultManager);
            bool oldGhost = d.IsGhost;
            CASAgeGenderFlags bare = (CASAgeGenderFlags)oldFlags & ~(CASAgeGenderFlags.SpeciesMask | CASAgeGenderFlags.AgeMask);
            for (int k = 0; k < 8; k++)
            {
                try
                {
                    if (k == 1) flags.SetValue(d, bare | CASAgeGenderFlags.Deer | CASAgeGenderFlags.Adult);
                    if (k == 2 || k == 4) flags.SetValue(d, bare | CASAgeGenderFlags.Horse | CASAgeGenderFlags.Adult);
                    if (k == 3) flags.SetValue(d, bare | CASAgeGenderFlags.Horse | CASAgeGenderFlags.Child);
                    if (k == 4) occ.SetValue(d.OccultManager, OccultTypes.Unicorn);
                    if (k == 5) occ.SetValue(d.OccultManager, OccultTypes.Mummy);
                    if (k == 6 || k == 7) d.IsGhost = true;
                    if (k == 7) flags.SetValue(d, bare | CASAgeGenderFlags.Dog | CASAgeGenderFlags.Adult);
                    MmAsk(saw, a, new Event(EventTypeId.kSawSim, a, b), b, y);
                }
                finally { flags.SetValue(d, oldFlags); occ.SetValue(d.OccultManager, oldOcc); d.IsGhost = oldGhost; }
            }
            MmTally sawY = y; y = new MmTally();

            // the heartbeat: as the Sims are, then with every skill, rank and the money, on every lot in town
            foreach (Sim s in sims) MmAsk(beat, s, new Event(EventTypeId.kSimHeartbeat, s, null), null, y);
            MmTop(a, SkillNames.Logic, "mChessRank"); MmTop(a, SkillNames.MartialArts, "mTournamentRank"); MmTop(a, SkillNames.Bartending, null);
            float need = 0f;
            foreach (MfRow r in beat.Rows) if (r.Kind == MfKind.Rich && r.Number > need) need = r.Number;
            int more = Math.Max(0, (int)need - a.FamilyFunds);
            FieldInfo here = typeof(GameObject).GetField("mLotCurrent", f);
            object old = here.GetValue(a);
            int lots = 0;
            a.ModifyFunds(more);
            try
            {
                foreach (Lot l in LotManager.AllLots)
                {
                    here.SetValue(a, l);
                    if (!ReferenceEquals(a.LotCurrent, l)) continue;
                    lots++;
                    MmAsk(beat, a, new Event(EventTypeId.kSimHeartbeat, a, null), null, y);
                }
            }
            finally { here.SetValue(a, old); a.ModifyFunds(-more); }
            MmTally beatY = y; y = new MmTally();

            int holes = 0;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) { holes++; MmAsk(hole, b, new Event(EventTypeId.kEnteredRabbithole, b, h), null, y); }

            string us = "";
            sMfTiming = false;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            Event[] es = { new Event(EventTypeId.kSimHeartbeat, b, null), new Event(EventTypeId.kSawSim, a, b), new Event(EventTypeId.kEnteredRabbithole, b, b.LotCurrent) };
            foreach (Event e in es)
            {
                w.Restart();
                for (int i = 0; i < 20; i++) LeIdHook.ProcHook_v037(e);
                float ea = w.GetElapsedTimeFloat(); w.Restart();
                for (int i = 0; i < 20; i++) LeIdHook.ProcHook(e);
                us += "; us " + e.Id + ": EA " + (ea / 20f).ToString("F0") + ", here " + (w.GetElapsedTimeFloat() / 20f).ToString("F0");
            }
            w.Stop(); w.Dispose();
            sMfTimes.Clear();
            if (sMfWatch == null) { sMfWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds); sMfWatch.Start(); }
            sMfTiming = true;
            bool ok = on && sawY.Missed + beatY.Missed + y.Missed == 0 && sawY.Rows.Count >= 5 && beatY.Rows.Count >= 3 && sawY.Left > 0 && beatY.Left > 0 && y.Left > 0;
            return head + MmText("saw", saw, sawY) + MmText("; heartbeat, " + lots + " lots", beat, beatY) + MmText("; rabbit holes " + holes, hole, y) + us + "; verdict: " + (ok ? "FIXED" : "BROKEN");
        }

        static string MmText(string n, MfTable t, MmTally y)
        {
            return n + ": asked " + y.Asked + ", EA yes " + y.Yes + " (" + y.Rows.Count + " of " + t.Rows.Length + " memories), missed " + y.Missed + y.Bad + ", left out " + y.Left + ", threw " + y.Threw;
        }
    }
}
