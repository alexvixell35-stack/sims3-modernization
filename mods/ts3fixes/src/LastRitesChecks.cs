using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of LastRites.cs (docs/12731). force: everything in one step with own Sims, a second call answers the same until "clean". result: the counters.
    // Real: EA's Funeral, its wish test, Sim.MoveInventoryItemsToSim, the host's lists and his judge, the last order of a SimFest. Forced: the promise, the
    // dead Sims, the lists. The phone's own HaveParty runs for a stranger, who is hung up on. Not run: the party window, a stage, a SimFest. Test game only.
    public static partial class Fixes
    {
        delegate string LriForce(Sim me);
        delegate bool LriRunFn();
        delegate Phone.Call.ConversationBehavior LriPartyFn(Lot lot, bool exclusive);

        static readonly List<Sim> sLriSims = new List<Sim>();
        static readonly List<SimDescription> sLriDead = new List<SimDescription>();
        static readonly List<GameObject> sLriMade = new List<GameObject>();
        static readonly Dictionary<string, string> sLriSaid = new Dictionary<string, string>();

        static Sim LriGrown()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null || a.LotHome == null) return null;
            if (a.IsHuman && a.SimDescription.YoungAdultOrAbove) return a;
            foreach (Sim s in a.Household.Sims) if (s != null && !s.HasBeenDestroyed && s.SimDescription.YoungAdultOrAbove) return s;
            return null;
        }

        static object LriCheck(string sw, string what, int slot, LriForce force)
        {
            string key = sw + (ShortcutOn(sw) ? " on" : " off"), line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") { line += LriClean(); sLriSaid.Clear(); }
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else if (sLriSaid.ContainsKey(key)) line += sLriSaid[key];
                else if ((me = LriGrown()) == null) line += "no grown Sim of a family with a home; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    LriClean();
                    string said = force(me);
                    sLriSaid[key] = said;
                    line += said;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string LriClean()
        {
            int n = 0, bad = 0;
            foreach (GameObject o in sLriMade) if (o != null && !o.HasBeenDestroyed) { o.Destroy(); n++; }
            sLriMade.Clear();
            foreach (Sim s in sLriSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); if (d != null) d.Dispose(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sLriSims.Clear();
            LriForget();
            return "taken away " + n + ", failed " + bad;
        }

        // The dead without a grave: gone in the step that made them.
        static void LriForget()
        {
            foreach (SimDescription d in sLriDead)
                try { if (d.Household != null) d.Household.Remove(d); d.Dispose(); } catch (ResetException) { throw; } catch (Exception e) { DiagLine("funeralwish check: " + e.GetType().Name + " " + e.Message); }
            sLriDead.Clear();
        }

        static Sim LriNpc(Sim near)
        {
            if (PizzaDelivery.Instance == null) return null;
            SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            Sim s = d == null ? null : PizzaDelivery.Instance.CreateNpcSim(d, near.Position);
            if (s != null) sLriSims.Add(s);
            return s;
        }

        // ---- funeralwish ------------------------------------------------------------------------------------------------------------------

        static SimDescription LriMakeDead(string name)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Elder, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = name; d.LastName = "Rest";
            Household.NpcHousehold.Add(d);
            sLriDead.Add(d);
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            return d;
        }

        static ActiveDreamNode LriPromise(Sim me, SimDescription who)
        {
            ActiveDreamNode n = me.DreamsAndPromisesManager.DebugCreateOneOffDream((uint)DreamNames.have_a_funeral_for_var_sim, 0, 1f,
                ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, who), default(SocialNodeInstance.SocialAction));
            if (n == null) return null;
            ActiveDreamNode[] p = me.DreamsAndPromisesManager.GetPromisedNodes();
            if (p.Length == 0) return null;
            int at = 0;  // all taken: the first one steps aside, the caller puts the list back
            for (int i = 0; i < p.Length; i++) if (p[i] == null) { at = i; break; }
            p[at] = n;
            return n;
        }

        // What Phone's HaveParty does with the field: its test for the menu, then the funeral itself. A wish counts as EA's event asks it: its listener must
        // listen to the Sim who throws the party, and EA's test of the wish must say yes.
        static string LriFuneral(Sim me, List<Funeral> held, ActiveDreamNode[] wishes, out bool offered, out bool[] counts)
        {
            Lot lot = me.LotHome;
            SimDescription was, lent;
            counts = new bool[wishes.Length];
            bool given = LriLend(lot, me, out was, out lent);
            Funeral f = null;
            try
            {
                offered = lot.LastDiedSim != null;
                if (offered) f = new Funeral(lot, me, new List<SimDescription>(), OutfitCategories.Everyday, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 24f));
            }
            finally { if (given) LriGiveBack(lot, was, lent); }
            if (f == null) return "nobody";
            held.Add(f);
            PartyEvent e = new PartyEvent(EventTypeId.kInvitedSimToParty, me, me.SimDescription, f);  // not kThrewParty: that one counts for a skill when it is made
            for (int i = 0; i < wishes.Length; i++) counts[i] = LriHears(wishes[i], e) && DreamsAndPromisesManager.RunFeedbackFunction(wishes[i], e, true);
            string who = f.WhoDied == null ? "nobody" : f.WhoDied.FirstName;
            held.Remove(f);
            f.Exit();
            return who;
        }

        // EA's own listener of the wish, put up and taken down again: does it listen to parties of the Sim of this event?
        static bool LriHears(ActiveDreamNode n, Event e)
        {
            FieldInfo field = typeof(ActiveDreamNode).GetField("mEventListener", kLriAll);
            if (field == null) throw new InvalidOperationException("no field ActiveDreamNode.mEventListener");
            n.ActivateListener();
            try
            {
                EventListener l = (EventListener)field.GetValue(n);
                return l != null && l.EventId == EventTypeId.kThrewParty && (l.Key == e.Key || l.Key == 0);
            }
            finally { n.RemoveListenerFromTracker(); }
        }

        // The phone's own HaveParty, called for a Sim nobody plays: EA hangs up before any window. True: our hook ran in it and counted.
        static bool LriPhone(Sim stranger, Lot lot)
        {
            MethodInfo m = typeof(Phone.CallThrowParty).GetMethod("HaveParty", kLriAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Lot), typeof(bool) }, null);
            if (m == null) return false;
            int[] c = PatchCounters();
            int before = c[kLriFuneral] + c[kLriFuneral + 1];
            InteractionInstance call = Phone.CallThrowParty.Singleton.CreateInstance(stranger.Inventory.Find<Phone>(), stranger, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            ((LriPartyFn)Bind(typeof(LriPartyFn), call, m))(lot, false);
            return c[kLriFuneral] + c[kLriFuneral + 1] == before + 1;
        }

        static string LriFuneralForce(Sim me)
        {
            if (me.DreamsAndPromisesManager == null) return "the Sim has no wishes; verdict: SETUP";
            FieldInfo latest = typeof(Party).GetField("sLatestPartyTime", kLriAll);
            if (latest == null) return "no field Party.sLatestPartyTime; verdict: SETUP";
            List<SimDescription> own = new List<SimDescription>();
            Sim other = null;
            foreach (Sim s in me.Household.Sims)
            {
                LriWished(s, own);
                if (other == null && s != me && s.IsHuman && s.DreamsAndPromisesManager != null && !s.SimDescription.IsDead && !s.SimDescription.IsGhost) other = s;
            }
            if (own.Count > 0) return "the family has such a wish already; verdict: SETUP";
            if (other == null) return "no second living member with wishes; verdict: SETUP";
            Sim stranger = LriNpc(me);
            if (stranger == null || stranger.IsSelectable) return "no Sim could be made for the phone; verdict: SETUP";
            Lot lot = me.LotHome;
            SimDescription before = lot.LastDiedSim, od = other.SimDescription;
            object time = latest.GetValue(null);
            ActiveDreamNode[] p = me.DreamsAndPromisesManager.GetPromisedNodes(), keep = (ActiveDreamNode[])p.Clone();
            ActiveDreamNode[] q = other.DreamsAndPromisesManager.GetPromisedNodes(), keepQ = (ActiveDreamNode[])q.Clone();
            List<Funeral> held = new List<Funeral>();
            bool ghost = false, ages = od.AgingEnabled;  // SetDeathStyle changes that one too
            try
            {
                SimDescription ada = LriMakeDead("Ada"), bob = LriMakeDead("Bob"), cyd = LriMakeDead("Cyd");
                cyd.SetDeathStyle(SimDescription.DeathType.None, false);
                if (!ada.IsDead || !bob.IsDead || cyd.IsDead) return "dead: Ada " + ada.IsDead + ", Bob " + bob.IsDead + ", Cyd " + cyd.IsDead + "; verdict: SETUP";
                bool[] w0, w1, w2, w3, w4, w5, w6;
                bool o;
                lot.LastDiedSim = bob;
                string who0 = LriFuneral(me, held, new ActiveDreamNode[0], out o, out w0);  // no wish: EA's Sim on both arms

                // only the other member wishes: EA's Sim on both arms, for the wish would not count
                ActiveDreamNode b = LriPromise(other, ada);
                if (b == null) return "the other member's wish could not be made; verdict: SETUP";
                string who4 = LriFuneral(me, held, new ActiveDreamNode[] { b }, out o, out w4);
                Array.Copy(keepQ, q, q.Length);

                ActiveDreamNode a = LriPromise(me, ada);
                if (a == null) return "the wish could not be made; verdict: SETUP";
                string who1 = LriFuneral(me, held, new ActiveDreamNode[] { a }, out o, out w1);

                // the caller wishes for Ada, the other one for Bob, who died last
                b = LriPromise(other, bob);
                if (b == null) return "the other member's second wish could not be made; verdict: SETUP";
                string who5 = LriFuneral(me, held, new ActiveDreamNode[] { a, b }, out o, out w5);
                Array.Copy(keepQ, q, q.Length);

                lot.LastDiedSim = null;  // she died elsewhere
                bool o2;
                string who2 = LriFuneral(me, held, new ActiveDreamNode[] { a }, out o2, out w2);
                Array.Copy(keep, p, p.Length);

                // a wish for a ghost who lives in the family: the other member is one for these few lines
                lot.LastDiedSim = bob;
                if (LriPromise(me, od) == null) return "the wish for the ghost could not be made; verdict: SETUP";
                ghost = true;
                od.SetDeathStyle(SimDescription.DeathType.OldAge, true);
                od.IsGhost = true;
                bool lives = od.IsDead && od.IsPlayableGhost;
                string who6 = LriFuneral(me, held, new ActiveDreamNode[0], out o, out w6);
                od.IsGhost = false;
                od.SetDeathStyle(SimDescription.DeathType.None, true);
                od.AgingEnabled = ages;
                ghost = false;
                Array.Copy(keep, p, p.Length);
                if (!lives) return "the other member did not count as a ghost of the family; verdict: SETUP";

                lot.LastDiedSim = cyd;   // she lives again
                bool o3;
                LriFuneral(me, held, new ActiveDreamNode[0], out o3, out w3);
                bool phone = LriPhone(stranger, lot);
                string line = "no wish, Bob died here last: funeral for " + who0 + "; another member wishes for Ada: for " + who4 + ", that wish comes true " + w4[0]
                    + "; wish for Ada: for " + who1 + ", wish comes true " + w1[0] + "; the other one wishes for Bob as well: for " + who5 + ", wish comes true " + w5[0] + ", the other's " + w5[1]
                    + "; nobody died here: for " + who2 + ", wish comes true " + w2[0] + "; wish for a ghost who lives here: for " + (who6 == od.FirstName ? "the ghost" : who6)
                    + "; Cyd died here and lives again: offered " + o3 + "; field given back " + (lot.LastDiedSim == cyd) + "; hook ran in the phone's HaveParty " + phone;
                bool well = who0 == "Bob" && who4 == "Bob" && !w4[0] && !w5[1] && who6 == "Bob" && lot.LastDiedSim == cyd;
                bool bad = who1 == "Bob" && !w1[0] && who5 == "Bob" && !w5[0] && !o2 && o3;
                bool good = who1 == "Ada" && w1[0] && who5 == "Ada" && w5[0] && who2 == "Ada" && w2[0] && !o3 && phone;
                return line + "; verdict: " + (!well ? "WRONG" : bad ? "BROKEN" : good ? "FIXED" : "WRONG");
            }
            finally
            {
                if (ghost) { od.IsGhost = false; od.SetDeathStyle(SimDescription.DeathType.None, true); od.AgingEnabled = ages; }
                Array.Copy(keep, p, p.Length);
                Array.Copy(keepQ, q, q.Length);
                lot.LastDiedSim = before;
                foreach (Funeral f in held) f.Exit();
                latest.SetValue(null, time);
                LriForget();
            }
        }

        // ---- boothheir --------------------------------------------------------------------------------------------------------------------

        // A copy of the booth the set-up step bought on the home lot, in the pocket of a Sim made for it.
        static DJTurntable LriPocket(Sim me, out Sim giver, out string why)
        {
            giver = null; why = null;
            DJTurntable like = null, b = null;
            foreach (DJTurntable t in me.LotHome.GetObjects<DJTurntable>()) if (!sLriMade.Contains(t)) { like = t; break; }
            if (like == null) { why = "no DJ booth on the home lot"; return null; }
            b = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as DJTurntable;
            if (b == null) { why = "no copy of the booth could be made"; return null; }
            sLriMade.Add(b);
            giver = LriNpc(me);
            if (giver == null) { why = "no Sim could be made"; return null; }
            foreach (IGameObject o in giver.Inventory.FindAll<IGameObject>(false)) { giver.Inventory.RemoveByForce(o); o.Destroy(); }
            if (!giver.Inventory.TryToAddTemporary(b) || !giver.Inventory.Contains(b)) { why = "the booth does not go into her pocket"; return null; }
            if (b.SimOwner != null) { why = "the booth has an owner already"; return null; }
            return b;
        }

        static string LriBoothForce(Sim me)
        {
            Sim a, b, c, child = null;
            string why;
            DJTurntable one = LriPocket(me, out a, out why);
            if (one == null) return why + "; verdict: SETUP";
            DJTurntable two = LriPocket(me, out b, out why);
            if (two == null) return why + "; verdict: SETUP";
            DJTurntable three = LriPocket(me, out c, out why);
            if (three == null) return why + "; verdict: SETUP";
            foreach (Sim s in me.Household.Sims) if (s != null && s.SimDescription.Child) { child = s; break; }
            Sims3.Gameplay.Inventory family = me.Household.SharedFamilyInventory == null ? null : me.Household.SharedFamilyInventory.Inventory;
            if (child == null || family == null) return "no child in the family or no family inventory; verdict: SETUP";
            if (!me.Inventory.CanAdd(one)) return "no room in the heir's pocket; verdict: SETUP";
            bool body = a.SimDescription.CreatedSim == a && b.SimDescription.CreatedSim == b && c.SimDescription.CreatedSim == c;
            a.MoveInventoryItemsToSim(me);
            b.MoveInventoryItemsToSim(child);
            bool heir = me.Inventory.Contains(one), fam = family.Contains(two), childHas = child.Inventory.Contains(two), nobodys = one.SimOwner == null;
            if (heir) { me.Inventory.RemoveByForce(one); one.Destroy(); }
            if (fam) { family.RemoveByForce(two); two.Destroy(); }
            // no heir (heirfamilyinv): straight into the family inventory. Out of it, a living Sim must be able to take it while the giver's body exists
            c.Inventory.MoveObjectsTo(family);
            bool direct = family.Contains(three);
            if (direct) family.RemoveByForce(three);
            bool may = direct && me.Inventory.CanAdd(three);
            three.Destroy();
            string line = "the givers have their bodies still " + body + "; grown heir has the booth " + heir + ", it is nobody's " + nobodys + "; child heir has it " + childHas + ", family inventory has it " + fam
                + "; moved to the family inventory: there " + direct + ", a grown Sim may take it " + may;
            bool bad = !heir && !fam && !childHas && !may, good = heir && nobodys && fam && !childHas && may;
            return line + "; verdict: " + (!body || !direct ? "SETUP" : bad ? "BROKEN" : good ? "FIXED" : "WRONG");
        }

        // ---- duelonce ---------------------------------------------------------------------------------------------------------------------

        static string LriDuelForce(Sim me)
        {
            FieldInfo data = typeof(Proprietor).GetField("mSimFestData", kLriAll), role = typeof(Role).GetField("mSim", kLriAll);
            FieldInfo players = data == null ? null : data.FieldType.GetField("mUpcomingPlayerContestants", kLriAll);
            FieldInfo start = sLriWrapUp == null ? null : sLriWrapUp.GetField("Singleton", kLriAll);
            MethodInfo run = sLriWrapUp == null ? null : sLriWrapUp.GetMethod("Run", kLriAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (role == null || players == null || start == null || run == null) return "a field or method of the SimFest was not found; verdict: SETUP";
            Sim a = LriNpc(me), b = LriNpc(me), c = LriNpc(me), h = LriNpc(me);
            if (a == null || b == null || c == null || h == null) return "no Sims could be made; verdict: SETUP";

            // a asked to join, b is a performer who was there; then a challenges b, and c as well
            Proprietor host = new Proprietor();
            role.SetValue(host, h.SimDescription);
            ((List<Sim>)players.GetValue(data.GetValue(host))).Add(a);
            if (!host.AddUpcomingContestant(b)) return "b was not put on the list; verdict: SETUP";
            host.AddPerformanceDuelToSimFest(a, b);
            int first = host.GetPerformanceDuels().Count;
            host.AddPerformanceDuelToSimFest(a, c);
            int duels = host.GetPerformanceDuels().Count, called = 0, again = 0;
            for (Sim s = host.GetNextContestantAndRemoveFromList(); s != null && called < 20; s = host.GetNextContestantAndRemoveFromList())
            {
                called++;
                if (host.DidSimAlreadyCompete(s)) again++;
                else host.AddFinishedContestant(s, s == b ? PerformanceMeter.PerformanceResult.Legendary : s == a ? PerformanceMeter.PerformanceResult.Great : PerformanceMeter.PerformanceResult.Poor);
            }
            bool right = host.DeterminePerformanceDuelWinner(a) == b;

            // the end: one duel in which nobody performed, one in which one did; EA's last order without a stage ends at its first line
            Proprietor end = new Proprietor();
            role.SetValue(end, h.SimDescription);
            end.AddPerformanceDuelToSimFest(a, b);
            end.AddPerformanceDuelToSimFest(c, h);
            end.AddFinishedContestant(c, PerformanceMeter.PerformanceResult.Great);
            int both = end.GetPerformanceDuels().Count, none = 0;
            Role had = h.SimDescription.AssignedRole;
            bool went;
            h.SimDescription.AssignedRole = end;
            try
            {
                InteractionInstance i = ((InteractionDefinition)start.GetValue(null)).CreateInstance(null, h, new InteractionPriority(InteractionPriorityLevel.RequiredNPCBehavior), true, false);
                went = ((LriRunFn)Bind(typeof(LriRunFn), i, run))();
            }
            finally { h.SimDescription.AssignedRole = had; }
            foreach (Proprietor.SimFestPerformanceDuel d in end.GetPerformanceDuels()) if (end.DeterminePerformanceDuelWinner(d.mChallenger) == null) none++;
            int left = end.GetPerformanceDuels().Count;
            string line = "duels after the second challenge " + duels + "; called on stage " + called + ", again after their show " + again + "; the first duel goes to its winner " + right
                + "; at the end duels " + left + ", without a winner " + none;
            bool well = first == 1 && both == 2 && !went;
            if (!well) return line + "; premise: first duel " + first + ", duels for the end " + both + ", the order ran on " + went + "; verdict: SETUP";
            bool bad = duels == 2 && again > 0 && !right && none == 1 && left == 2, good = duels == 1 && again == 0 && called == 2 && right && none == 0 && left == 1;
            return line + "; verdict: " + (bad ? "BROKEN" : good ? "FIXED" : "WRONG");
        }

        public static object FuneralWishCheck(string what) { return LriCheck("funeralwish", what, kLriFuneral, LriFuneralForce); }
        public static object BoothHeirCheck(string what) { return LriCheck("boothheir", what, kLriBooth, LriBoothForce); }
        public static object DuelOnceCheck(string what) { return LriCheck("duelonce", what, kLriDuel, LriDuelForce); }
    }
}
