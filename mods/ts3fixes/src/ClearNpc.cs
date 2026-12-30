using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using CN = Ts3Fixes.ClearNpcCore;
using UD = Ts3Fixes.UnloadDesimCore;

namespace Ts3Fixes
{
    // Rodney 2026-12-22, kClearLostNpc: the game side of ClearNpcCore. The first save refused for an unreadable NPC also
    // copies the old save; the next one clears that NPC with EA's own kill, as dead, and is written.
    public static partial class Fixes
    {
        static readonly CN sCn = new CN();
        static int sCnAttempt;    // saves that came through the game-save hook
        static string sCnName { get { return SaveRun.Cur.sCnName; } set { SaveRun.Cur.sCnName = value; } }   // the name this save is written under, null = unreadable
        static bool sCnCopy { get { return SaveRun.Cur.sCnCopy; } set { SaveRun.Cur.sCnCopy = value; } }   // the last DsBeforeSave refused, and the old save may be copied

        static List<ulong> sCnLost { get { return SaveRun.Cur.sCnLost; } set { SaveRun.Cur.sCnLost = value; } }   // every id this clear is about, also after the first is gone

        static bool sCnOver { get { return SaveRun.Cur.sCnOver; } set { SaveRun.Cur.sCnOver = value; } }   // more NPCs used up their tries at the refused save than one save may clear
        static int sCnNamed { get { return SaveRun.Cur.sCnNamed; } set { SaveRun.Cur.sCnNamed = value; } }   // how many Sims the names of the refused save hold
        static bool sCnAsk { get { return SaveRun.Cur.sCnAsk; } set { SaveRun.Cur.sCnAsk = value; } }   // the refused save made its copy: the player is told that the next save clears

        // EA's internal class StoryProgression.KillSim, by reflection. A delegate, not Invoke: EA's body may sleep
        delegate void CnKillFn(SimDescription d, SimDescription.DeathType t);
        static CnKillFn sCnKill;
        static bool sCnKillAsked;
        static CnKillFn CnKill()
        {
            if (sCnKillAsked) return sCnKill;
            sCnKillAsked = true;
            try
            {
                Type t = typeof(Sims3.Gameplay.StoryProgression.StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.KillSim");
                sCnKill = (CnKillFn)Delegate.CreateDelegate(typeof(CnKillFn), t.GetMethod("KillSimExecute", new Type[] { typeof(SimDescription), typeof(SimDescription.DeathType) }));
            }
            catch (Exception x) { ShortcutLog("clearnpc: EA's kill not found (" + x.GetType().Name + "), no clear: such a save stays refused"); }
            return sCnKill;
        }

        static bool CnOn() { return ShortcutOn("clearnpc"); }

        // from SaveGameHook, before the barrier: only notes what this request was asked to write. SbRun takes it at once and
        // applies it when the save is its turn, so a save that waits never changes the running one's name
        static string sCnAsked;   // "" = unreadable
        static void CnSave(LoadSaveFileInfo info)
        {
            try { sCnAsked = info.ID ?? ""; } catch (Exception) { sCnAsked = ""; }
        }
        static void CnApply(string name, bool gone)
        {
            sCnName = string.IsNullOrEmpty(name) ? null : name;
            SgTarget(sCnName, !gone);
        }

        // as EA's LiveModeState.SaveFileNameExists
        static bool CnExists(string name)
        {
            // EA's save name (info.ID) carries ".sims3" (CloudedSaveGuardCore.TripSave): bare on both sides, or no save is ever found
            string want = name.ToLower();
            if (want.IndexOf(':') >= 0) want = want.Substring(0, want.IndexOf(':'));
            if (want.EndsWith(".sims3")) want = want.Substring(0, want.Length - 6);
            return CnAny(f => f == want);
        }
        // the listed saves, lower case and bare
        static bool CnAny(Predicate<string> match)
        {
            foreach (string f in new WorldFileSearch(1u))
            {
                string s = f.ToLower();
                if (s.EndsWith(".sims3")) s = s.Substring(0, s.Length - 6);
                if (match(s)) return true;
            }
            return false;
        }

        static bool sCnSureAsked { get { return SaveRun.Cur.sCnSureAsked; } set { SaveRun.Cur.sCnSureAsked = value; } }   // ClearNpcCore.Sure is asked once per save
        static bool sCnSure { get { return SaveRun.Cur.sCnSure; } set { SaveRun.Cur.sCnSure = value; } }
        static bool CnSureNow()
        {
            if (sCnSureAsked) return sCnSure;
            sCnSureAsked = true;
            sCnSure = false;
            try { sCnSure = !string.IsNullOrEmpty(sCnName) && sCn.Sure(sCnName, CnExists(sCnName)); }
            catch (Exception x) { ShortcutLog("clearnpc: save list threw " + x.GetType().Name); }
            return sCnSure;
        }
        // the file under this save name is there now, so a refusal leaves it as it was
        static bool CnFileThere() { return CnThere(sCnName); }
        // mutant: ["an unreadable save list reads as no file", "catch (Exception) { return true; }", "catch (Exception) { return false; }"]
        static bool CnThere(string name)
        {
            try { return !string.IsNullOrEmpty(name) && CnExists(name); }
            // unreadable list: the file may be there, never write over it unprotected
            catch (Exception) { return true; }
        }

        // household, selected and unknown scope. DsScope alone answers "NPC" with no active household, PlayerDescRead does not
        static int CnScope(SimDescription d)
        {
            Sim sel = PlumbBob.SelectedActor;
            return DsScope(d) || PlayerDescRead(d) || (sel != null && sel.SimDescription == d) ? CN.kPlayer : CN.kNpc;
        }

        // mutant: ["edit town is cleared","if (GameStates.IsEditTownState) return \"edit town\";",""]
        // mutant: ["a relationship without the other Sim is cleared","return \"relationship without a Sim\";","continue;"]
        // null = EA's kill can run to its end for this NPC. A throw is a refusal too (ClearNpcCore.Blocked)
        static string CnBlock(SimDescription d)
        {
            // EA's Urnstone.Dispose keeps the description in edit town: CnGone would fail and leave every later save refused
            if (GameStates.IsEditTownState) return "edit town";
            if (d.CreatedSim != null) return "has a body";
            if (!d.IsValidDescription) return "not valid";
            Household h = d.Household;
            if (h == null) return "no household";
            if (d.IsDead || d.IsGhost || Urnstone.FindGhostsGrave(d) != null) return "dead already";
            if (d.IsPregnant) return "pregnant";
            if (d.AssignedRole is Bouncer || d.AssignedRole is Pianist || d.AssignedRole is KissingBoothAttendant) return "role";
            if (d.Occupation is Medical && !ShortcutOn("medalarmnull")) return "medical job";
            if (d.Genealogy == null || d.SkillManager == null || d.TraitManager == null || d.CareerManager == null) return "part missing";
            // EA's FinalizeSimDeathRelationships reads the other Sim unchecked, halfway through the kill
            foreach (Relationship rel in Relationship.GetRelationships(d))
                if (rel != null && rel.GetOtherSimDescription(d) == null) return "relationship without a Sim";
            string past = CnPast(d);
            if (past != null) return past;
            string no = CnHomeIn(d) ?? CN.Needed(sHeldScanned, sHeldNeeded.ContainsKey(d.SimDescriptionId));
            if (no != null) return no;
            List<CN.Member> rest = new List<CN.Member>();
            foreach (SimDescription m in h.AllSimDescriptions)
                if (m != d) rest.Add(new CN.Member(m.IsPet, m.TeenOrAbove, !m.IsDead || m.IsPlayableGhost, sCnLost.Contains(m.SimDescriptionId)));
            return CN.Abandons(h.LotHome == null, h.IsPetHousehold, rest);
        }

        // null = this NPC's household was never played
        static string CnPast(SimDescription d)
        {
            Household h = d.Household;
            if (h == null) return "no household";
            bool trace = false;
            foreach (SimDescription m in h.AllSimDescriptions) trace |= CnTrace(m);
            return CN.History(sPlayedKnown, sPlayedComplete, HouseholdPlayed(h), trace || CnTrace(d));
        }

        // EA adds both only to a Sim the player could select (IncrementLifetimeHappiness, ProcessLifeEvent). A throw refuses (Blocked)
        static bool CnTrace(SimDescription m) { return m.LifetimeHappiness > 0 || m.LifeEventManager.GetVisibleLifeEvents().Count > 0; }

        // where a rebuild puts it: the home, for a homeless NPC the lot at its last spot (the world lot on a street). null = no spot is known
        static Lot CnLot(SimDescription d)
        {
            DsRec r;
            return DsHome(d) ?? (sDs.TryGetValue(d.SimDescriptionId, out r) && r.HasAt ? LotManager.GetLotAtPoint(r.At) : null);
        }

        // never pages in: a lot that comes in after the tries proves nothing, and EA's move-out of a last member must not work on a lot that is out
        static string CnHomeIn(SimDescription d)
        {
            Lot l = CnLot(d);
            return l == null ? "no home and no last spot" : CbOut(l) ? "home or last spot is out" : null;
        }

        // DsMake, right before EA's Instantiate: does a failure count as a real try?
        static bool CnReal(SimDescription d, Vector3 at)
        {
            try { return CN.RealMake(d.CreatedSim != null, sFi.Building(d.SimDescriptionId), CnHomeIn(d), CbOut(LotManager.GetLotAtPoint(at))); }
            catch (Exception) { return false; }
        }

        // does a read that threw count as a real try?
        static bool CnRealRead(SimDescription d)
        {
            try { return d.CreatedSim == null && !sFi.Building(d.SimDescriptionId) && CnHomeIn(d) == null; }
            catch (Exception) { return false; }
        }

        // after a failed try: true = its lot was out and is in now, so the try is worth another go
        static bool CnPageIn(SimDescription d)
        {
            if (!CnOn()) return false;
            sNoYield++;
            try
            {
                Lot l = CnLot(d);
                if (!CbOut(l)) return false;
                CbFirst(l, "save lost rebuild");
                return !CbOut(l);
            }
            catch (Exception x) { ShortcutLog("clearnpc: page-in threw " + x.GetType().Name); return false; }
            finally { sNoYield--; }
        }

        // an NPC whose data threw: its lot comes in first, then every read must throw again
        static void CnReadAgain(ulong id, SimDescription d)
        {
            CnPageIn(d);
            for (int t = 0; t < CN.kTries; t++)
            {
                int w;
                if (DsDecide(d, out w) != UD.kRsUnsure || w != CN.kReadThrew) return;
                sCn.Tried(id, w, CnRealRead(d));
            }
        }

        // our own claims end first, so nothing makes the Sim again; then EA's kill
        static void CnKillOne(ulong id, SimDescription d)
        {
            Lot home = DsHome(d);
            Sims3.Gameplay.Objects.Vehicles.Vehicle a, b;
            sUdCar.TryGetValue(id, out a); sFt4Car.TryGetValue(id, out b);
            sUdCar.Remove(id); sFt4Car.Remove(id);
            foreach (Sims3.Gameplay.Objects.Vehicles.Vehicle car in new Sims3.Gameplay.Objects.Vehicles.Vehicle[] { a, b })
                if (car != null && !car.HasBeenDestroyed && (home == null || car.LotCurrent != home)) car.Destroy();   // a car at home stays with the home
            sFt4.Drop(id, sFt4Ops);
            if (sFt4Desc.ContainsKey(id)) sFt4Ops.Forget(id);   // a take without a record
            sDs.Remove(id); sDsResume.Remove(id); sHeldBack.Remove(id); sDvHold.Remove(d);
            CnKill()(d, d.IsEP11Bot ? SimDescription.DeathType.Robot : d.IsPet ? SimDescription.DeathType.PetOldAgeGood : SimDescription.DeathType.OldAge);
        }

        // EA keeps a Sim the player knows: in an urn, or with no mausoleum in no place at all. The damaged description must leave the save
        static void CnFinish(SimDescription d)
        {
            Urnstone u = Urnstone.FindGhostsGrave(d);
            if (u == null) { d.Dispose(true, false, true); return; }
            u.Destroy();   // its Dispose, which ends the description, may only run in the next tick
            for (int k = 0; k < 3 && d.IsValidDescription; k++) SaveSleep(0);
        }

        static bool CnGone(ulong id, SimDescription d)
        {
            MiniSimDescription m = MiniSimDescription.Find(id);
            return !d.IsValidDescription && d.CreatedSim == null && SimDescription.Find(id) == null && Urnstone.FindGhostsGrave(id) == null && (m == null || m.IsDead);
        }

        // the cleared ids leave lost; scope and block list are read again for each one right before its kill
        static void CnClear(List<ulong> lost, Dictionary<ulong, SimDescription> desc)
        {
            string no = CN.ClearAll(lost, delegate(ulong i) { return CnScope(desc[i]); }, delegate(ulong i) { return CnBlock(desc[i]); }, delegate(ulong id)
            {
                SimDescription d = desc[id];
                string name = DsName(d), r;
                sNoYield++;
                try
                {
                    r = sCn.Clear(id, delegate { return CnScope(d); }, delegate { return CnBlock(d); }, CnKill() == null ? (CN.Step)null : delegate { CnKillOne(id, d); },
                        delegate { return d.IsValidDescription; }, delegate { CnFinish(d); }, delegate { return CnGone(id, d); });
                }
                finally { sNoYield--; }
                if (r == null) lost.Remove(id);
                string l = "clearnpc: " + (r == null ? "cleared" : sCn.Broken != null ? "BROKEN, no more saves" : "not cleared") + " sim=" + name + " id=0x" + id.ToString("X16") + (r == null ? "" : " why=" + r);
                ShortcutLog(l); DiagLine(l);
                return r == null;
            });
            if (no != null) { no = "clearnpc: clear not finished, left=" + lost.Count + " why=" + no; ShortcutLog(no); DiagLine(no); }
        }

        // once per DsBeforeSave of a player's own save. hh = the household pass also lost a Sim. True = copy the old save. A cleared id leaves lost
        static bool CnPlan(bool hh, List<ulong> lost, Dictionary<ulong, int> why, Dictionary<ulong, SimDescription> desc)
        {
            sCnLost = new List<ulong>(lost);
            foreach (ulong id in lost) { int w; if (why.TryGetValue(id, out w) && w == CN.kReadThrew) CnReadAgain(id, desc[id]); }
            sCn.Note(sCnAttempt, lost, why);
            sCnOver = sCn.Over && !ShortcutOn("repairlostsim");   // its text speaks of removing
            if (!hh && lost.Count == 0) return false;
            bool sure = CnSureNow();
            List<string> blocked = new List<string>();
            if (hh) blocked.Add("household");
            foreach (ulong id in lost)
            {
                int w; if (!why.TryGetValue(id, out w)) w = CN.kScopeUnreadable;
                blocked.Add(sCn.Blocked(id, w, delegate(ulong i) { return CnScope(desc[i]); }, delegate(ulong i) { return CnBlock(desc[i]); }));
            }
            // Rodney 2026-12-22: with repairlostsim a broken Sim is never removed; a failed repair keeps the save refused
            int plan = sCn.Recheck(sCn.Plan(CnKill() != null && !ShortcutOn("repairlostsim"), true, sure ? sCnName : null, blocked), CloudedIc.Carry);
            string l = "clearnpc: " + (plan == CN.kCopy ? "copy" : plan == CN.kClear ? "clear" : "refuse") + " lost=" + lost.Count + " sure=" + (sure ? 1 : 0) + " save=" + (sCnName ?? "?")
                + " blocked=" + string.Join(",", blocked.ConvertAll(delegate(string b) { return b ?? "no"; }).ToArray());
            ShortcutLog(l); DiagLine(l);
            if (plan == CN.kClear) CnClear(lost, desc);
            return plan == CN.kCopy;
        }

        // the write step of a refused save: the old save is copied, nothing is written
        static uint CnCopy(SaveBarrierCore.Write ea)
        {
            bool done;
            uint r = sCn.CopyRun(sCnName, CnCarry(), delegate { return ea(); }, out done);
            sCnAsk = done;
            string l = "clearnpc: copy " + (done ? "ok" : "FAILED") + " r=" + r + (r == 0 ? " (the game WROTE the save without the Sim)" : "");
            ShortcutLog(l); DiagLine(l);
            return r;
        }
    }
}
