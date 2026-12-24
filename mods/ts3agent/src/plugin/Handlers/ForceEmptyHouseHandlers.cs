using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12193 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test guest is removed again, the mailbox gets its own mail back.
    public static partial class Handlers
    {
        static void RegisterForceEmptyHouse()
        {
            Dispatcher.Register("stayoveralone_force", delegate (Args a) { return FehRun(a, 0); });
            Dispatcher.Register("mailwaitletter_force", delegate (Args a) { return FehRun(a, 1); });
        }

        static readonly string[] kFehSwitch = { "stayoveralone", "mailwaitletter" };
        static readonly int[] kFehWould = { 113130, 113133 };
        const BindingFlags kFehAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFehBase;
        static bool sFehSet;
        delegate void FehVoid();
        delegate bool FehNeeds(Lot lot);
        static Sim sFehGuest;
        static Household sFehHome, sFehEmpty;
        static Lot sFehLot;
        static VisitSituation sFehVisit;
        static bool sFehBug;
        static string sFehWhat;

        static bool FehAlone() { return sFehVisit.Child != null && sFehVisit.Child.GetType().Name == "GuestLeftAlone"; }

        static Vector3 FehSpot(Vector3 near)
        {
            Vector3 pos, fwd;
            return GlobalFunctions.FindGoodLocation(Sim.ActiveActor, new World.FindGoodLocationParams(near), out pos, out fwd) ? pos : near;
        }

        // A test guest at the front door of this house; undo removes him.
        static Sim FehMake(Lot lot)
        {
            SimDescription d = Sims3.Gameplay.CAS.Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim was made");
            d.FirstName = "Test"; d.LastName = "Guest";
            sFehHome = Household.Create();
            sFehHome.Add(d);
            Sim s = d.Instantiate(FehSpot(lot.EntryPoint()));
            if (s == null) throw new McpException("the test guest did not come into the world");
            return s;
        }

        // A visit whose hosts are all out, and EA's own check "have hosts arrived or left", all in one command: for that long the house
        // belongs to a test family without Sims (EA's Create gives no visit to a guest whom nobody receives, so its constructor is called).
        static void FehVisit()
        {
            FieldInfo family = typeof(Lot).GetField("mHousehold", kFehAll);
            ConstructorInfo make = typeof(VisitSituation).GetConstructor(kFehAll, null, new Type[] { typeof(Sim), typeof(Lot), typeof(Sim) }, null);
            if (family == null || make == null) throw new McpException("setup: members of EA not found");
            VisitSituation before = VisitSituation.FindVisitSituationInvolvingGuest(sFehGuest);
            if (before != null) before.Exit();
            sFehEmpty = Household.Create();
            object real = family.GetValue(sFehLot);
            try
            {
                family.SetValue(sFehLot, sFehEmpty);
                sFehVisit = (VisitSituation)make.Invoke(new object[] { sFehGuest, sFehLot, null });
                sFehVisit.AllowedToStayOver = true;
                FehVoid check = (FehVoid)Delegate.CreateDelegate(typeof(FehVoid), sFehVisit, typeof(VisitSituation).GetMethod("CheckForArrivingAndLeaving", kFehAll));  // bind-ok: EA's concrete method
                if (FehAlone()) throw new McpException("setup: the new visit sends the guest home already");
                check();
                if (sFehVisit.SituationExited) throw new McpException("setup: the visit has ended");
                sFehBug = FehAlone();
                sFehVisit.AllowedToStayOver = false;
                check();
                if (!FehAlone()) throw new McpException("without the permission the guest is not sent home");
            }
            finally
            {
                if (sFehVisit != null && !sFehVisit.SituationExited) sFehVisit.Exit();
                family.SetValue(sFehLot, real);
                sFehGuest.InteractionQueue.CancelAllInteractions();
            }
            sFehWhat = "a guest with permission for the night, nobody of the house at home (SIMULATED, EA's check called directly): sent home " + sFehBug + "; permission over: sent home True";
        }

        static object FehRun(Args a, int part)
        {
            RequireLive();
            string sw = kFehSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FehUndo(); sFehSet = true; FehSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFehSet; FehUndo(); return r; }
            if (!sFehSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113135) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFehBase = (int[])c.Clone(); FehTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFehBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFehWould[part];
            int would = c[ws] - sFehBase[ws], fixd = c[ws + 1] - sFehBase[ws + 1], err = c[ws + 2] - sFehBase[ws + 2];
            bool bug;
            string detail = FehRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FehSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFehSwitch[part];
            switch (sw)
            {
                case "stayoveralone":
                {
                    Sim me = Sim.ActiveActor;
                    if (me == null || me.LotCurrent == null) throw new McpException("no active Sim on a lot");
                    Lot home = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (l.Household != null && !l.IsActive && l != me.LotCurrent && l.Household != me.Household && !l.IsCommunityLot && !l.IsApartmentLot && !l.IsDormitoryLot) { home = l; break; }
                    if (home == null) throw new McpException("no neighbour's house");
                    sFehLot = home;
                    sFehGuest = FehMake(home);
                    sFehGuest.GreetSimOnLot(home);
                    break;
                }
            }
        }

        static void FehTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFehSwitch[part];
            switch (sw)
            {
                case "stayoveralone":
                {
                    if (sFehGuest.LotCurrent != sFehLot) throw new McpException("the test guest is not on the lot of his hosts");
                    FehVisit();
                    break;
                }
                case "mailwaitletter":
                {
                    Sim me = Sim.ActiveActor;
                    Type type = typeof(MailCarrierSituation).Assembly.GetType("Sims3.Gameplay.Services.MailCarrier");
                    Service carrier = (Service)type.GetProperty("Instance", kFehAll).GetValue(null, null);
                    if (me == null || me.LotHome == null || carrier == null) throw new McpException("no active Sim with a home, or no mail carrier in this world");
                    Lot lot = me.LotHome;
                    Sims3.Gameplay.Core.Mailbox box = lot.FindMailbox();
                    if (box == null) throw new McpException("no mailbox at home");
                    if (carrier.IsAnySimAssignedToLot(lot) || !carrier.IsServiceRequested(lot)) throw new McpException("the mail carrier is here now, or is called off");
                    Dictionary<ulong, int> days = (Dictionary<ulong, int>)typeof(Service).GetField("mWhenLastAssignedToLot", kFehAll).GetValue(carrier);
                    int was; bool had = days.TryGetValue(lot.LotId, out was);
                    List<IGameObject> mail = box.InvisibleObjectList;
                    List<LoveLetter> before = box.Inventory.FindAll<LoveLetter>(false);
                    FehNeeds needs = (FehNeeds)Delegate.CreateDelegate(typeof(FehNeeds), carrier, type.GetMethod("NeedsAssignment", kFehAll));  // bind-ok: EA's concrete method
                    LoveLetter letter = null;
                    // He comes from 7 to 12 only, and the test may run at any hour: his hours are the whole day for this step.
                    FieldInfo from = type.GetField("kStartTime", kFehAll), to = type.GetField("kEndTime", kFehAll);
                    object fromWas = from.GetValue(null), toWas = to.GetValue(null);
                    try
                    {
                        from.SetValue(null, 0);
                        to.SetValue(null, 24);
                        box.InvisibleObjectList = new List<IGameObject>();
                        LoveLetter.CreateLetterAndPlaceInMailbox(me, me.SimDescription.SimDescriptionId, true);
                        letter = box.InvisibleObjectList.Count == 1 ? box.InvisibleObjectList[0] as LoveLetter : null;
                        if (letter == null) throw new McpException("no love letter was made (Seasons not installed?)");
                        if (letter.CanTransferToVisibleList()) throw new McpException("the new reply may be delivered at once");
                        days.Remove(lot.LotId);
                        bool comes = needs(lot), again = needs(lot);
                        bool counted = days.ContainsKey(lot.LotId);
                        bool waits = box.InvisibleObjectList.Contains(letter);
                        letter.TimeToDelivery = 0;
                        days.Remove(lot.LotId);
                        bool due = needs(lot);
                        if (!due) throw new McpException("setup: he does not come for a reply that is due (hour " + SimClock.Hours24 + ", hidden mail " + box.HasInvisibleMail + ", asked for " + carrier.IsServiceRequested(lot) + ", here " + carrier.IsAnySimAssignedToLot(lot) + ")");
                        sFehBug = comes;
                        if (!comes && (again || !counted || !waits)) throw new McpException("he stays away, but asked again " + again + ", day counted " + counted + ", letter kept " + waits);
                        sFehWhat = "only a reply that may not be delivered yet: the mail carrier comes " + comes + "; reply due: he comes " + due;
                    }
                    finally
                    {
                        from.SetValue(null, fromWas);
                        to.SetValue(null, toWas);
                        if (letter != null) { box.InvisibleObjectList.Remove(letter); letter.Destroy(); }
                        box.InvisibleObjectList = mail;
                        if (had) days[lot.LotId] = was; else days.Remove(lot.LotId);
                        foreach (LoveLetter l in box.Inventory.FindAll<LoveLetter>(false))
                            if (!before.Contains(l)) { box.Inventory.TryToRemove(l); l.Destroy(); }
                    }
                    break;
                }
            }
        }

        static string FehRead(int part, out bool bug)
        {
            if (sFehWhat == null) throw new McpException("nothing was checked");
            bug = sFehBug;
            return sFehWhat;
        }

        static void FehUndo()
        {
            if (sFehVisit != null && !sFehVisit.SituationExited) sFehVisit.Exit();
            if (sFehGuest != null)
            {
                SimDescription d = sFehGuest.SimDescription;
                if (!sFehGuest.HasBeenDestroyed) sFehGuest.Destroy();
                if (d != null) { if (d.Household != null) d.Household.Remove(d); d.Dispose(); }
            }
            if (sFehHome != null) sFehHome.Destroy();
            if (sFehEmpty != null) sFehEmpty.Destroy();
            sFehGuest = null; sFehHome = null; sFehEmpty = null; sFehLot = null; sFehVisit = null; sFehWhat = null; sFehBug = false;
            sFehSet = false; sFehBase = null;
        }
    }
}
