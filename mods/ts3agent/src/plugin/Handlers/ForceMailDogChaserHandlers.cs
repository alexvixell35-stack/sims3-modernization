using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // maildogchaser_force (docs/582 sec. 6.1, repro maildogchaser-force): a mail delivery that exits while its carrier is in
    // DogBark leaves MailCarrier.DogChaser set (EA clears it nowhere; ts3fixes clears it at DogChase.Finished and, this part,
    // at the delivery's ServiceSituation.CleanUp). EA's next RouteToLot.OnDelivery / OnDeliveryFailed read DogChaser and go to
    // DogBark whenever it is not null, so a stale value means every later delivery growls and runs.
    //   setup: the active household's home lot (must have a mailbox), an instantiated dog outside the active household (the
    //     repro adopts one into a townie home first). Throws when either is missing or another mail delivery is running.
    //   trigger: one delivery as Service.CheckForAssignment makes it (FindSimForAssignment, CreateSim, CreateSituation,
    //     AddAssignment; the NeedsAssignment time/mail gate skipped), DogChaser = the dog as PutMail's broadcaster sets it,
    //     the carrier put in DogBark (EA's own state, "Growl At" forced), then the situation Exit()s, as a worker reset does.
    //     The dog is at its own home, so EA may refuse the growl at once and DogBark.OnFinished goes on to DogChase in the same
    //     step. Both states come before DogChase.Finished, so an exit in either one is the case.
    //   read: DogChaser after the exit: still the dog = BROKEN (next delivery barks), null = FIXED; counter deltas.
    //   cleanup: DogChaser = null.
    public static partial class Handlers
    {
        delegate ServiceSituation MdfCreateFn(Lot lot, Sim worker, int cost, ObjectGuid requester);
        delegate void MdfAddFn(Sim worker, Lot lot, ServiceSituation s);
        static void RegisterForceMailDogChaser() { Dispatcher.Register("maildogchaser_force", ForceMailDogChaser); }

        static Lot sMdfLot;
        static Sim sMdfDog;
        static string sMdfState = "", sMdfAfter = "";
        static int[] sMdfBase = new int[6];
        static readonly int[] kMdfSlots = { 13371, 13370, 13372, 2822, 2821, 2823 };
        static readonly string[] kMdfNames = { "would 13371", "fixed 13370", "errors 13372", "chase-end would 2822", "chase-end fixed 2821", "chase-end errors 2823" };
        const BindingFlags kMdfInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] MdfCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[] ?? new int[0]; }

        static bool MdfMailRunning()
        {
            foreach (Situation s in Situation.sAllSituations) if (s is MailCarrierSituation) return true;
            return false;
        }

        static object ForceMailDogChaser(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            // MailCarrier is internal: reach it as the fix does, through IMailCarrier on the service list
            Sims3.Gameplay.Interfaces.IMailCarrier mc = null;
            Service msvc = null;
            foreach (Service sv in Services.AllServices) { mc = sv as Sims3.Gameplay.Interfaces.IMailCarrier; if (mc != null) { msvc = sv; break; } }
            if (mc == null) throw new McpException("maildogchaser_force: no MailCarrier service in this world");
            Dictionary<string, object> r = Util.Obj();
            bool? on = ModOn("maildogchaser");
            string sw = on == true ? "on" : "off";
            if (op == "setup")
            {
                Household hh = Household.ActiveHousehold;
                sMdfLot = hh != null ? hh.LotHome : null;
                if (sMdfLot == null || sMdfLot.FindMailbox() == null) throw new McpException("maildogchaser_force: the active household has no home lot with a mailbox");
                if (MdfMailRunning()) throw new McpException("maildogchaser_force: a mail delivery is already running (the fix keeps a dog another delivery may own); run again later");
                sMdfDog = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsADogSpecies || s.IsPuppy) continue;
                    if (s.Household == hh || s.IsSelectable) continue;
                    if (sMdfDog == null || s.LotCurrent == sMdfLot || s.LotHome == sMdfLot) sMdfDog = s;
                }
                if (sMdfDog == null) throw new McpException("maildogchaser_force: no instantiated grown dog outside the active household (pet_adopt dog first)");
                mc.DogChaser = null;
                int[] c = MdfCounters();
                if (c.Length <= 13372) throw new McpException("maildogchaser_force: ts3fixes counters missing or too short (" + c.Length + ")");
                for (int i = 0; i < kMdfSlots.Length; i++) sMdfBase[i] = c[kMdfSlots[i]];
                sMdfState = sMdfAfter = "";
                r["lot"] = sMdfLot.Name; r["dog"] = "found"; r["switch"] = sw;
                return r;
            }
            if (op == "trigger")
            {
                if (sMdfLot == null || sMdfDog == null || sMdfDog.HasBeenDestroyed) throw new McpException("maildogchaser_force: run op setup first");
                Type svc = typeof(Service);
                MethodInfo find = svc.GetMethod("FindSimForAssignment", kMdfInst), create = svc.GetMethod("CreateSituation", kMdfInst), add = svc.GetMethod("AddAssignment", kMdfInst);
                if (find == null || create == null || add == null) throw new McpException("maildogchaser_force: Service.FindSimForAssignment / CreateSituation / AddAssignment not found");
                SimDescription sd = find.Invoke(msvc, new object[] { sMdfLot }) as SimDescription;
                if (sd == null) throw new McpException("maildogchaser_force: the mail service gave no carrier");
                Sim worker = msvc.CreateSim(sMdfLot, sd);
                if (worker == null) throw new McpException("maildogchaser_force: the carrier was not instantiated");
                MailCarrierSituation sit = ((MdfCreateFn)Delegate.CreateDelegate(typeof(MdfCreateFn), msvc, create))(sMdfLot, worker, msvc.Cost(), ObjectGuid.InvalidObjectGuid) as MailCarrierSituation;  // bind-ok: concrete; hooked, so Invoke would throw
                if (sit == null) { worker.Destroy(); throw new McpException("maildogchaser_force: CreateSituation made no MailCarrierSituation"); }
                ((MdfAddFn)Delegate.CreateDelegate(typeof(MdfAddFn), msvc, add))(worker, sMdfLot, sit);  // bind-ok: concrete; hooked, so Invoke would throw
                mc.DogChaser = sMdfDog;                                   // what Mailbox.PutMail's dog broadcaster stores
                sit.SetState(new MailCarrierSituation.DogBark(sMdfDog, sit));
                Situation leaf = sit.GetLeaf();
                sMdfState = leaf != null ? leaf.GetType().Name : "none";
                sit.Exit();                                               // the exit before DogChase.Finished
                Sim left = mc.DogChaser;
                sMdfAfter = left == null ? "null" : left == sMdfDog ? "the dog" : "another Sim";
                r["state_at_exit"] = sMdfState; r["dog_chaser_after"] = sMdfAfter; r["switch"] = sw;
                return r;
            }
            if (op == "cleanup")
            {
                mc.DogChaser = null;
                r["cleared"] = true;
                return r;
            }
            if (op != "read") throw new McpException("maildogchaser_force: op setup | trigger | read | cleanup");
            if (sMdfAfter.Length == 0) throw new McpException("maildogchaser_force: run op trigger first");
            int[] cr = MdfCounters();
            System.Text.StringBuilder d = new System.Text.StringBuilder();
            for (int i = 0; i < kMdfSlots.Length; i++)
            {
                int delta = cr.Length > kMdfSlots[i] ? cr[kMdfSlots[i]] - sMdfBase[i] : 0;
                r[kMdfNames[i]] = delta;
                d.Append(i == 0 ? "" : ", ").Append(kMdfNames[i]).Append(" +").Append(delta);
            }
            bool before = sMdfState == "DogBark" || sMdfState == "DogChase";   // not yet past DogChase.Finished
            string verdict = !before ? "NOBUG" : sMdfAfter == "the dog" ? "BROKEN" : sMdfAfter == "null" ? "FIXED" : "NOBUG";
            r["line"] = "maildogchaser force (switch " + sw + "): delivery exited in " + sMdfState + ", DogChaser after the exit " + sMdfAfter
                + " (EA's next OnDelivery goes to DogBark while it is set); verdict: " + verdict + "; " + d;
            return r;
        }
    }
}
