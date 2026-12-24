using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12283 (one agent step per switch; ops setup|trigger|act|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    // petbathaway: EA's own test of the order, for a cat and an NPC of its family on a visit. SIMULATED: made and asked in one command, for which
    // both count as on the host's lot; nobody walks and nobody is bathed.
    // npcmoveinbusy: an NPC really asks the active Sim; "a move is under way" is set while the question is open, then "yes" is clicked.
    // couponorphan: EA's order runs for a newspaper that is not in the inventory it says it is in, so the start fails.
    // harplasers: EA's clean-up of a serenade that had its place and its lasers but no listener. Nobody plays.
    public static partial class Handlers
    {
        static void RegisterForceSmallLeads()
        {
            Dispatcher.Register("petbathaway_force", delegate (Args a) { return FsmlRun(a, 0); });
            Dispatcher.Register("npcmoveinbusy_force", delegate (Args a) { return FsmlRun(a, 1); });
            Dispatcher.Register("couponorphan_force", delegate (Args a) { return FsmlRun(a, 2); });
            Dispatcher.Register("harplasers_force", delegate (Args a) { return FsmlRun(a, 3); });
        }

        static readonly string[] kFsmlSwitch = { "petbathaway", "npcmoveinbusy", "couponorphan", "harplasers" };
        static readonly int[] kFsmlWould = { 116123, 116126, 116129, 116132 };
        const BindingFlags kFsmlAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sFsmlMoving = typeof(MovingSituation).GetField("sbMovingInProgress", kFsmlAll);
        static int[] sFsmlBase;
        static bool sFsmlSet, sFsmlBad, sFsmlMoveSet, sFsmlLikingSaved;
        static string sFsmlLine;
        static Sim sFsmlSim, sFsmlCat;
        static Lot sFsmlHost;
        static InteractionInstance sFsmlAsk;
        static ulong sFsmlAbove, sFsmlControl;  // object ids: the newspaper and the control coupon
        static float sFsmlLiking, sFsmlOldLiking;
        static readonly List<GameObject> sFsmlMade = new List<GameObject>();

        static object FsmlRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsmlSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsmlUndo(); sFsmlSet = true; if (part != 0) FsmlSetup(part); return r; }  // petbathaway: all in trigger
            if (op == "undo") { r["undone"] = sFsmlSet; FsmlUndo(); return r; }
            if (!sFsmlSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116134) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFsmlBase = (int[])c.Clone(); sFsmlLine = null; sFsmlBad = false;
                if (part == 0) { FsmlSetup(0); FsmlBath(); } else if (part == 1) FsmlAsk(); else if (part == 2) FsmlClip(); else FsmlHarp();
                return r;
            }
            if (op == "asked" && part == 1) { r["ready"] = FsmlAsked(); return r; }
            if (op == "over" && part == 1) { r["ready"] = !(sFsmlSim.CurrentInteraction is NPCAskToMoveIn); return r; }
            if (op == "act" && part == 1) { r["clicked"] = FsmlYes(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (part == 1 ? "|asked|act|over" : ""));
            if (part == 1) FsmlLiking();
            if (part == 2) FsmlLeft();
            if (sFsmlBase == null || sFsmlLine == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsmlWould[part];
            int would = c[ws] - sFsmlBase[ws], fixd = c[ws + 1] - sFsmlBase[ws + 1], err = c[ws + 2] - sFsmlBase[ws + 2];
            if (part == 2) sFsmlLine += ", " + (sFsmlBad ? "left where nobody has it" : "deleted") + " (found by looking for it, hook counted " + would + "/" + fixd + ")";
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : part == 2 ? (sFsmlBad ? "BROKEN" : "FIXED") : would > 0 && fixd == 0 && sFsmlBad ? "BROKEN" : fixd > 0 && would == 0 && !sFsmlBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFsmlLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static int FsmlTubs(Lot l) { return l.GetObjects<IBathtub>().Length; }

        // An adult human NPC on a lot; away: on another lot than his own, with no bathtub there.
        static Sim FsmlPick(bool away)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && !s.SimDescription.HasActiveRole
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Household != null && !s.Household.IsSpecialHousehold && s.LotHome != null && s.Parent == null && s.GetObjectInRightHand() == null
                    && (!away || s.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat))) return s;
            throw new McpException("setup: no adult NPC on a lot");
        }

        static GameObject FsmlReal(Type t, string hint)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sFsmlMade.Add(o);
                return o;
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue (pack missing?)");
        }

        static void FsmlSetup(int part)
        {
            if (part != 1) sFsmlSim = FsmlPick(part == 0);
            if (part == 0)
            {
                // a visit: EA offers the order only where the cat's family is welcome, that is on somebody's lot and not in the park
                Lot host = null;
                foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsResidentialLot && l != sFsmlSim.LotHome && l.Household != null && FsmlTubs(l) == 0) { host = l; break; }
                if (host == null) foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsResidentialLot && l != sFsmlSim.LotHome && FsmlTubs(l) == 0) { host = l; break; }
                if (host == null) throw new McpException("setup: every other home in this town has a bathtub");
                sFsmlHost = host;
                if (FsmlTubs(sFsmlSim.LotHome) == 0)
                {
                    FrspPlace(FsmlReal(typeof(Bathtub), "bathtub"), sFsmlSim.LotHome.EntryPoint(), false);
                    if (FsmlTubs(sFsmlSim.LotHome) == 0) throw new McpException("setup: the bathtub does not stand on the test Sim's home lot");
                }
                SimDescription sd = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                if (sd == null) throw new McpException("setup: the game made no cat (Pets not installed?)");
                GeneticsPet.AssignRandomTraits(sd);
                sFsmlSim.Household.Add(sd);
                SpawnedSims().Add(sd.SimDescriptionId);  // remove_sims gets it even when undo is not reached
                sFsmlCat = sd.Instantiate(sFsmlSim.Position);
                if (sFsmlCat == null) throw new McpException("setup: the cat was not instantiated");
                foreach (Sim s in new Sim[] { sFsmlSim, sFsmlCat })
                    if (!s.IsGreetedOnLot(host)) { sFrspGreeted.Add(new KeyValuePair<Sim, Lot>(s, host)); s.GreetSimOnLot(host); }
            }
            if (part == 1)
            {
                if (sFsmlMoving == null) throw new McpException("setup: MovingSituation.sbMovingInProgress not found");
                if (MovingSituation.MovingInProgress) throw new McpException("setup: a real move is under way");
            }
            if (part == 3) FrspPlace(FsmlReal(typeof(LaserHarp), "harp"), sFsmlSim.Position, false);
        }

        // ---- petbathaway --------------------------------------------------------------------------------------------------------

        static void FsmlBath()
        {
            if (!sFsmlCat.IsGreetedOnLot(sFsmlHost)) throw new McpException("setup: the cat is not welcome on this lot, EA does not offer the order");
            InteractionInstance i = Sim.PushBathOnSmallPet.Singleton.CreateInstance(sFsmlCat, sFsmlSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FieldInfo where = typeof(GameObject).GetField("mLotCurrent", kFsmlAll);
            object simWas = where.GetValue(sFsmlSim), catWas = where.GetValue(sFsmlCat);
            try
            {
                where.SetValue(sFsmlSim, sFsmlHost);
                where.SetValue(sFsmlCat, sFsmlHost);
                sFsmlBad = i.Test();
            }
            finally
            {
                where.SetValue(sFsmlSim, simWas);
                where.SetValue(sFsmlCat, catWas);
            }
            i.Cleanup();
            sFsmlLine = "cat away from home, bathtub only at home: Bathe is offered " + sFsmlBad;
        }

        // ---- npcmoveinbusy ------------------------------------------------------------------------------------------------------

        static void FsmlAsk()
        {
            Sim me = Util.ActiveSim();
            if (me == null || !me.SimDescription.YoungAdultOrAbove) throw new McpException("setup: the active Sim is not a young adult or older");
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Household != null && s.LotHome != null && !s.Household.IsSpecialHousehold
                    && s.Service == null && !s.SimDescription.HasActiveRole && s.Parent == null) { sFsmlSim = s; break; }
            if (sFsmlSim == null) throw new McpException("setup: no NPC adult with a home lot");
            if (me.SimInRabbitHolePosture || me.IsSleeping || me.LotHome == null) throw new McpException("setup: the active Sim sleeps or is inside a building without rooms");
            if (me.LotCurrent != me.LotHome) FrspStand(me, me.LotHome.EntryPoint());
            else me.InteractionQueue.CancelAllInteractions();
            FrspStand(sFsmlSim, me.Position);
            Relationship rel = Relationship.Get(sFsmlSim, me, true);
            sFsmlOldLiking = rel.LTR.Liking;
            sFsmlLikingSaved = true;
            rel.LTR.SetLiking(90f);
            sFsmlLiking = rel.LTR.Liking;
            InteractionInstance i = NPCAskToMoveIn.Singleton.CreateInstance(me, sFsmlSim, new InteractionPriority(InteractionPriorityLevel.High), true, false);
            if (!i.Test()) throw new McpException("setup: EA does not let the NPC ask now");
            if (!sFsmlSim.InteractionQueue.Add(i)) throw new McpException("setup: the order was not taken" + FrspWhy(i, sFsmlSim));
            sFsmlAsk = i;
            // The agent's autopilot answers every question by itself. It leaves this one alone for 90 s at most; after that, or after undo, it
            // closes whatever is open again, so no question stays.
            DialogExpect(new Args(new Dictionary<string, object> { { "seconds", 90L } }));
        }

        // The question is on the screen. An order that ended before is a setup error at once.
        static bool FsmlAsked()
        {
            if (sFsmlSim == null || sFsmlAsk == null) throw new McpException("setup: run op trigger first");
            if (!sFsmlSim.InteractionQueue.HasInteraction(sFsmlAsk))
            {
                Sim me = Util.ActiveSim();
                throw new McpException("setup: the order to ask ended without a question; the NPC does " + (sFsmlSim.CurrentInteraction == null ? "nothing" : sFsmlSim.CurrentInteraction.GetType().Name) + ", the active Sim " + (me == null || me.CurrentInteraction == null ? "nothing" : me.CurrentInteraction.GetType().Name));
            }
            return sFsmlSim.CurrentInteraction == sFsmlAsk && UIManager.GetModalWindow() != null;
        }

        // The question is open: a move begins, then the player says yes.
        static object FsmlYes()
        {
            if (sFsmlSim == null || !(sFsmlSim.CurrentInteraction is NPCAskToMoveIn)) throw new McpException("setup: the NPC is not asking");
            WindowBase modal = UIManager.GetModalWindow();
            if (modal == null) throw new McpException("setup: the question is not open");
            sFsmlMoving.SetValue(null, true);
            sFsmlMoveSet = true;
            object r = RespondDialog(new Args(new Dictionary<string, object> { { "button", "#2" } }));  // 2 = AcceptCancelDialog's OK button
            DialogExpect(new Args(new Dictionary<string, object> { { "seconds", 0L } }));
            return r;
        }

        static void FsmlLiking()
        {
            Sim me = Util.ActiveSim();
            if (!sFsmlMoveSet || me == null || sFsmlSim == null) return;
            if (sFsmlSim.CurrentInteraction is NPCAskToMoveIn) throw new McpException("setup: the order is still running");
            float d = Relationship.Get(sFsmlSim, me, true).LTR.Liking - sFsmlLiking;
            sFsmlBad = d <= -5f;
            sFsmlLine = "asked to move in during another move, the player says yes: counts as a no " + sFsmlBad + " (liking " + (int)d + ")";
        }

        // ---- couponorphan -------------------------------------------------------------------------------------------------------

        delegate bool FsmlBoolFn();

        // Coupons that exist and are in nobody's inventory, with an object id just above the given one.
        static List<Coupon> FsmlLooseCoupons(ulong above)
        {
            List<Coupon> r = new List<Coupon>();
            for (ulong id = above + 1; id <= above + 64; id++)
            {
                Coupon c = GameObject.GetObject(new ObjectGuid(id)) as Coupon;
                if (c != null && !c.HasBeenDestroyed && !c.InInventory) r.Add(c);
            }
            return r;
        }

        static void FsmlClip()
        {
            if (!Coupon.CanCreateCoupon()) throw new McpException("setup: no shop in this town that gives coupons");
            Newspaper paper = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as Newspaper;
            if (paper == null) throw new McpException("setup: no newspaper");
            sFsmlMade.Add(paper);
            // What the player would see: a coupon that exists and is in nobody's inventory. The made one has an object id just above the newspaper's;
            // a control coupon made here shows that this look finds one.
            ulong lo = paper.ObjectId.Value;
            Coupon ctl = Coupon.Create();
            if (ctl == null) throw new McpException("setup: the game made no control coupon");
            if (FsmlLooseCoupons(lo).Count != 1) { ctl.Destroy(); throw new McpException("control: the look for a loose coupon does not find a coupon made on purpose"); }
            sFsmlAbove = lo;
            sFsmlControl = ctl.ObjectId.Value;
            ctl.Destroy();  // the game takes objects away only at the end of the tick: FsmlLeft looks one step later
            InteractionInstance i = ClipCoupon.Singleton.CreateInstance(paper, sFsmlSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            // RunFromInventory is EA's way in and is not hooked; it calls the hooked Run itself
            FsmlBoolFn run = (FsmlBoolFn)Delegate.CreateDelegate(typeof(FsmlBoolFn), i, typeof(ClipCoupon).GetMethod("RunFromInventory", kFsmlAll)); // bind-ok
            bool ok = run();
            i.Cleanup();
            sFsmlSim.RemoveExitReason(ExitReason.FailedToRemoveFromInventory);
            if (ok || !paper.HasCoupon) throw new McpException("setup: the order did not fail");
            sFsmlLine = "clipping a coupon fails at the start, the newspaper still has its coupon: the made one is";
        }

        static void FsmlLeft()
        {
            List<Coupon> loose = FsmlLooseCoupons(sFsmlAbove);
            foreach (Coupon c in loose) if (!sFsmlMade.Contains(c)) sFsmlMade.Add(c);  // undo deletes what the off arm leaves
            foreach (Coupon c in loose) if (c.ObjectId.Value == sFsmlControl) throw new McpException("control: a destroyed control coupon is still found one step later");
            sFsmlBad = loose.Count > 0;
        }

        // ---- harplasers ---------------------------------------------------------------------------------------------------------

        static bool FsmlLasers(LaserHarp h)
        {
            VisualEffect[] fx = (VisualEffect[])typeof(LaserHarp).GetField("mLaserVFX", kFsmlAll).GetValue(h);
            foreach (VisualEffect f in fx) if (f != null) return true;
            return false;
        }

        static void FsmlSerenade(LaserHarp h, bool withPlace)
        {
            Type t = typeof(BandInstrument).GetNestedType("Serenade", kFsmlAll);
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsmlAll).GetValue(null);
            InteractionInstance i = d.CreateInstance(sFsmlSim, sFsmlSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            t.GetField("InstrumentToUse", kFsmlAll).SetValue(i, h);
            if (withPlace)
            {
                Jig jig = GlobalFunctions.CreateObjectOutOfWorld("harpLaser_jig", ProductVersion.EP11) as Jig;
                if (jig == null) throw new McpException("setup: no harp jig");
                t.GetField("mJig", kFsmlAll).SetValue(i, jig);
            }
            i.Cleanup();
        }

        static void FsmlHarp()
        {
            LaserHarp h = null;
            foreach (GameObject o in sFsmlMade) if (o is LaserHarp) h = (LaserHarp)o;
            if (h == null || h.InUse) throw new McpException("setup: the harp is gone or in use");
            typeof(LaserHarp).GetMethod("StartLasers", kFsmlAll).Invoke(h, null);
            if (!FsmlLasers(h)) throw new McpException("setup: the lasers did not go on");
            FsmlSerenade(h, false);
            if (!FsmlLasers(h)) throw new McpException("control: a serenade that never started put the lasers out");
            FsmlSerenade(h, true);
            sFsmlBad = FsmlLasers(h);
            sFsmlLine = "serenade without a listener is over: lasers still on " + sFsmlBad;
        }

        // Undo of the question: close it with its Cancel button when it is ours and still open, then drop both Sims' orders.
        static void FsmlCloseAsk(Sim me)
        {
            try
            {
                if (sFsmlSim != null && sFsmlSim.CurrentInteraction is NPCAskToMoveIn && UIManager.GetModalWindow() != null)
                    RespondDialog(new Args(new Dictionary<string, object> { { "button", "#3" } }));  // 3 = AcceptCancelDialog's Cancel button
            }
            catch (Exception) { }
            if (sFsmlSim != null && !sFsmlSim.HasBeenDestroyed && sFsmlSim.InteractionQueue != null) sFsmlSim.InteractionQueue.CancelAllInteractions();
            if (sFsmlLikingSaved && me != null && me.InteractionQueue != null) me.InteractionQueue.CancelAllInteractions();
        }

        static void FsmlUndo()
        {
            if (sFsmlMoveSet) { sFsmlMoving.SetValue(null, false); sFsmlMoveSet = false; }
            Sim me = Util.ActiveSim();
            FsmlCloseAsk(me);
            if (sFsmlAsk != null) DialogExpect(new Args(new Dictionary<string, object> { { "seconds", 0L } }));
            sFsmlAsk = null;
            FrspBack();
            if (sFsmlLikingSaved && sFsmlSim != null && me != null) Relationship.Get(sFsmlSim, me, true).LTR.SetLiking(sFsmlOldLiking);
            sFsmlLikingSaved = false; sFsmlOldLiking = 0f;
            foreach (GameObject o in sFsmlMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsmlMade.Clear();
            if (sFsmlCat != null)
            {
                SimDescription sd = sFsmlCat.SimDescription;
                if (sd != null && SpawnedSims().Remove(sd.SimDescriptionId))
                {
                    if (sd.Household != null) sd.Household.Remove(sd);
                    sd.Dispose(true, false, true);
                }
            }
            sFsmlSim = sFsmlCat = null; sFsmlHost = null;
            sFsmlSet = false; sFsmlBase = null; sFsmlLine = null;
        }
    }
}
