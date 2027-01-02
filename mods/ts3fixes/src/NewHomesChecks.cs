using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using CheckResult = Sims3.Gameplay.DreamsAndPromises.ActiveNodeBase.CheckResult;

namespace Ts3Fixes
{
    // Harness check of NewHomes.cs (docs/12753). "make": a family of two (Ada, Ben), a neighbour (Nils) and a Sim without a home (Hugo). "force" has their records made by
    // the game's own two ways and asks the game's home test and its wishes. "clean" takes Sims and records away. Only these four Sims are touched.
    // SIMULATED: the two homes are empty houses of the town that only the test households know of; the houses themselves stay unsold.
    public static partial class Fixes
    {
        const uint kNhmMoveIn = 3657264342u, kNhmVisit = 2500784724u, kNhmSleep = 3461761463u;
        static readonly List<SimDescription> sNhmMade = new List<SimDescription>();
        static Lot sNhmHome, sNhmNext;
        static string sNhmSaid = "", sNhmAsked = "";
        static bool sNhmBusy;

        // Each step runs in a task of its own, because making a Sim may wait. Ask the same step again until the answer is there.
        public static object LiteHomeCheck(string what)
        {
            bool on = ShortcutOn("litehome");
            string head = "litehome " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sNhmBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + kNhmLite + "=" + c[kNhmLite] + ", done " + (kNhmLite + 1) + "=" + c[kNhmLite + 1] + ", errors " + (kNhmLite + 2) + "=" + c[kNhmLite + 2];
                DiagLine(line);
                return line;
            }
            if (sNhmSaid.Length > 0 && sNhmAsked == key) return head + sNhmSaid;  // asked again: the same answer
            sNhmBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { NhmRun(head, key, what); }
                finally { sNhmBusy = false; }
            }));
            return head + "running";
        }

        static void NhmRun(string head, string key, string what)
        {
            string r;
            try { r = what == "make" ? NhmMake() : what == "force" ? NhmForce() : what == "clean" ? NhmClean() : "unknown step"; }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            sNhmSaid = r;
            sNhmAsked = key;
            DiagLine(head + r);
        }

        static SimDescription NhmPerson(Household h, CASAgeGenderFlags sex, string first)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, sex, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Nhmtest";
            h.Add(d);
            sNhmMade.Add(d);
            return d;
        }

        static Household NhmFamily()
        {
            Household h = Household.Create();
            h.Name = "Nhmtest";
            return h;
        }

        static string NhmMake()
        {
            NhmClean();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.Household != null) continue;
                if (sNhmHome == null) sNhmHome = l;
                else { sNhmNext = l; break; }
            }
            if (sNhmNext == null) return "the town has no two empty houses; verdict: SETUP";
            Household own = NhmFamily(), next = NhmFamily(), none = NhmFamily();
            SimDescription ada = NhmPerson(own, CASAgeGenderFlags.Female, "Ada");
            NhmPerson(own, CASAgeGenderFlags.Male, "Ben");
            NhmPerson(next, CASAgeGenderFlags.Male, "Nils");
            NhmPerson(none, CASAgeGenderFlags.Male, "Hugo");
            own.SetLot(sNhmHome);
            next.SetLot(sNhmNext);
            Vector3 at = sNhmNext.GetRandomPosition(false, true);  // she spends the night at the neighbour's
            for (int i = 0; i < 40 && LotManager.GetLotAtPoint(at) != sNhmNext; i++) at = sNhmNext.GetRandomPosition(false, true);
            if (LotManager.GetLotAtPoint(at) != sNhmNext) return "no spot on the neighbour's lot; verdict: SETUP";
            Sim s = ada.Instantiate(at);
            if (s == null) return "no body for Ada; verdict: SETUP";
            s.Autonomy.IncrementAutonomyDisabled();
            return "ready " + (sNhmMade.Count == 4);
        }

        static string NhmClean()
        {
            string bad = "";
            int n = sNhmMade.Count;
            foreach (SimDescription d in sNhmMade)
                try
                {
                    ulong id = d.SimDescriptionId;
                    Sim s = d.CreatedSim;
                    if (d.Household != null)
                    {
                        d.Household.SetLot(null);
                        d.Household.Remove(d);
                    }
                    if (s != null && !s.HasBeenDestroyed) s.Destroy();
                    MiniSimDescription.RemoveMSD(id);
                    d.Dispose();
                    if (MiniSimDescription.IsIdUsed(id)) bad += " " + d.FirstName + " record left";
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sNhmMade.Clear();
            sNhmHome = null; sNhmNext = null;
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static ActiveDreamNode NhmWish(Sim s, uint id, SimDescription about)
        {
            ActiveNodeBase.NodeSubject who = ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, about);
            SocialNodeInstance i = DreamsAndPromisesManager.CreateOneOffDreamInstance(id, 1, 0f, SocialNodeInstance.SocialAction.kActor);
            if (i == null) throw new InvalidOperationException("no wish " + id);
            ActiveDreamNode n = new ActiveDreamNode(s, i, null, false, who);
            n.IsOneOffNode = true;
            n.SetSubject(who);
            return n;
        }

        // The game's whole test of a wish, as at every offer and at the retest every two hours.
        static string NhmAsk(Sim s, uint id, SimDescription about)
        {
            CheckResult r = NhmWish(s, id, about).RunCheckFunction();
            return r == CheckResult.kBecomeActive ? "offered" : r == CheckResult.kThrowAway ? "dropped" : r.ToString();
        }

        static bool NhmSlept(Sim s, SimDescription about) { return NhmWish(s, kNhmSleep, about).RunStandaloneFeedbackFunction(new Event(EventTypeId.kSimWokeUp, s)); }

        static string NhmWishes(Sim s, SimDescription about)
        {
            return "move in " + NhmAsk(s, kNhmMoveIn, about) + ", visit " + NhmAsk(s, kNhmVisit, about) + ", night there counts " + NhmSlept(s, about);
        }

        static void NhmForget() { foreach (SimDescription d in sNhmMade) MiniSimDescription.RemoveMSD(d.SimDescriptionId); }

        static string NhmForce()
        {
            if (sNhmMade.Count != 4) return "test Sims missing; verdict: SETUP";
            SimDescription ada = sNhmMade[0], ben = sNhmMade[1], nils = sNhmMade[2], hugo = sNhmMade[3];
            Sim a = ada.CreatedSim;
            if (a == null || a.HasBeenDestroyed) return "Ada has no body; verdict: SETUP";
            if (ada.LotHome != sNhmHome || ben.LotHome != sNhmHome || nils.LotHome != sNhmNext || hugo.LotHome != null) return "the test homes are not as made; verdict: SETUP";
            for (int i = 0; i < 30 && a.LotCurrent != sNhmNext; i++) Simulator.Sleep(30u);
            if (a.LotCurrent != sNhmNext) return "Ada is not on the neighbour's lot; verdict: SETUP";
            if (GameStates.IsTravelling) return "the town is changing; verdict: SETUP";
            WorldName here = GameUtils.GetCurrentWorld();
            if (ada.HomeWorld != here || ben.HomeWorld != here || nils.HomeWorld != here || hugo.HomeWorld != here) return "a test Sim is not of this town; verdict: SETUP";

            // From here on nothing waits. First the answers without any record: the right ones.
            int[] c = PatchCounters();
            for (int i = 0; i < 3; i++) c[kNhmLite + i] = 0;
            NhmForget();
            foreach (SimDescription d in sNhmMade) if (MiniSimDescription.IsIdUsed(d.SimDescriptionId)) return d.FirstName + " still has a record; verdict: SETUP";
            const string wanted = "move in offered, visit offered, night there counts True";
            string plain = NhmWishes(a, nils);
            if (!ada.HasSameHomeLot(ben) || ada.HasSameHomeLot(nils) || ada.HasSameHomeLot(hugo) || plain != wanted) return "without records already wrong: " + plain + "; verdict: SETUP";

            MiniSimDescription am = ada.GetMiniSimForProtection();
            bool mixed = ada.HasSameHomeLot(ben), homeless = ada.HasSameHomeLot(hugo);
            ben.GetMiniSimForProtection();
            nils.GetMiniSimForProtection();
            bool mates = ada.HasSameHomeLot(ben), next = ada.HasSameHomeLot(nils);
            string wishes = NhmWishes(a, nils);
            bool asked = ada.LotHomeId == sNhmHome.LotId && ben.LotHomeId == sNhmHome.LotId && nils.LotHomeId == sNhmNext.LotId;

            am.LotHomeId = 0;  // a record of before the switch was on
            ada.GetMiniSimForProtection();
            bool healed = ada.LotHomeId == sNhmHome.LotId;

            MiniSimDescription.RemoveMSD(nils.SimDescriptionId);  // now the other way: her relationship with him is copied
            am.AddMiniRelationship(ada, Relationship.Get(ada, nils, true), true);
            if (!MiniSimDescription.IsIdUsed(nils.SimDescriptionId)) return "the copied relationship made no record; verdict: SETUP";
            bool copied = nils.LotHomeId == sNhmNext.LotId;

            // The neighbour's household loses the house and Hugo's gets it. The record names the house first, as the game's full one does.
            MiniSimDescription nm = MiniSimDescription.Find(nils.SimDescriptionId);
            nm.LotHomeId = sNhmNext.LotId;
            bool emptied, later, heir;
            try
            {
                nils.Household.SetLot(null);
                emptied = nils.LotHomeId == 0;
                hugo.Household.SetLot(sNhmNext);
                if (nils.LotHome != null || hugo.LotHomeId != sNhmNext.LotId) return "the house did not change hands; verdict: SETUP";
                heir = nils.HasSameHomeLot(hugo);
                nm.LotHomeId = sNhmNext.LotId;  // the same in a record of before the switch was on
                nils.GetMiniSimForProtection();
                later = nils.LotHomeId == 0;
            }
            finally
            {
                hugo.Household.SetLot(null);
                nils.Household.SetLot(sNhmNext);
            }

            // Left alone in both arms: a Sim without a home, and a Sim of another world.
            MiniSimDescription.RemoveMSD(ben.SimDescriptionId);
            ulong foreign;
            try
            {
                ben.HomeWorld = here == WorldName.Egypt ? WorldName.China : WorldName.Egypt;
                foreign = ben.GetMiniSimForProtection().LotHomeId;
            }
            finally { ben.HomeWorld = here; }
            bool alone = hugo.GetMiniSimForProtection().LotHomeId == 0 && foreign == 0;
            NhmForget();

            bool right = mixed && mates && !homeless && !next && asked && healed && copied && emptied && later && !heir && wishes == wanted;
            bool wrong = !mixed && mates && homeless && next && !asked && !healed && !copied && !emptied && !later && heir && wishes == "move in dropped, visit dropped, night there counts False";
            return "same home: housemates " + mates + ", housemate without a record " + mixed + ", neighbour " + next + ", Sim without a home " + homeless + "; the neighbour: " + wishes
                + "; old record healed " + healed + ", copied relationship " + copied + "; house lost: record emptied " + emptied + ", old record emptied " + later + ", same home as the next family " + heir + "; others left alone " + alone
                + "; verdict: " + (!alone ? "WRONG" : right ? (ShortcutOn("litehome") ? "FIXED" : "NOBUG") : wrong ? "BROKEN" : "WRONG");
        }
    }
}
