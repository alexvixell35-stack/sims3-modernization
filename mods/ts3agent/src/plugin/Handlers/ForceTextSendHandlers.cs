using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.UI.CAS;
using Sims3.SimIFace.Enums;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12275 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    public static partial class Handlers
    {
        static void RegisterForceTextSend()
        {
            Dispatcher.Register("admirertext_force", delegate (Args a) { return FtxsRun(a, 0); });
            Dispatcher.Register("woohootysent_force", delegate (Args a) { return FtxsRun(a, 1); });
            Dispatcher.Register("woohootyout_force", delegate (Args a) { return FtxsRun(a, 2); });
            Dispatcher.Register("drawerfootprint_force", delegate (Args a) { return FtxsRun(a, 3); });
            Dispatcher.Register("hopscotchfootprint_force", delegate (Args a) { return FtxsRun(a, 4); });
        }

        static readonly string[] kFtxsSwitch = { "admirertext", "woohootysent", "woohootyout", "drawerfootprint", "hopscotchfootprint" };
        const int kFtxsFirstSlot = 115883;
        const string kFtxsPicture = "ep9_balloon_text_secretadmirer", kFtxsCourtPrint = "rugHopscotch_ftp_pathingShape";
        const BindingFlags kFtxsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FtxsVoidFn();
        delegate void FtxsArriveFn(Sim s, float f);
        static int[] sFtxsBase;
        static bool sFtxsSet, sFtxsBug, sFtxsRan;
        static string sFtxsLine, sFtxsThrew;
        static int sFtxsHeard;
        static Sim sFtxsOne, sFtxsTwo;
        static Dresser sFtxsDresser;
        static HopscotchCourt sFtxsCourt;
        static EventListener sFtxsEar;
        static readonly List<GameObject> sFtxsMade = new List<GameObject>();
        static readonly List<InteractionInstance> sFtxsOrders = new List<InteractionInstance>();

        // An idle grown human NPC on a lot, not the given one, not of his household and not on his lot. away: he has a home and is not there.
        static Sim FtxsPick(Sim not, bool away)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s == not || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.IsSleeping || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsPregnant || s.SimDescription.IsGhost) continue;
                if (s.Service != null || s.SimDescription.AssignedRole != null || s.Household == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Parent != null || not != null && (s.Household == not.Household || s.LotCurrent == not.LotCurrent)) continue;
                if (away && (s.LotHome == null || s.LotCurrent == s.LotHome)) continue;
                s.InteractionQueue.CancelAllInteractions();
                return s;
            }
            throw new McpException(away ? "no idle grown NPC away from his home lot" : "no idle grown NPC on a lot");
        }

        static Phone FtxsPhone(Sim s)
        {
            Phone p = s.Inventory.Find<PhoneSmart>();
            if (p != null) return p;
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9, "Sims3.Gameplay.Objects.Electronics.PhoneSmart", null) as GameObject;
            p = o as PhoneSmart;
            if (p == null) { if (o != null) o.Destroy(); throw new McpException("no smartphone (pack missing?)"); }
            sFtxsMade.Add(p);
            return p;
        }

        static InteractionInstance FtxsOrder(InteractionDefinition d, IGameObject target, Sim actor)
        {
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Phone.SendWooHootyText FtxsText()
        {
            Phone.SendWooHootyText t = (Phone.SendWooHootyText)FtxsOrder(Phone.SendWooHootyText.Singleton, FtxsPhone(sFtxsOne), sFtxsOne);
            t.mOtherSimDesc = sFtxsTwo.SimDescription;
            return t;
        }

        // A real dresser or hopscotch court from the catalogue (it needs its footprints), near the test Sim.
        static GameObject FtxsBuy(string word)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if (((p.ObjectInstanceName ?? "") + " " + (p.CatalogName ?? "")).ToLowerInvariant().IndexOf(word) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!(word == "dresser" ? o is Dresser1x1 || o is Dresser2x1 : o is HopscotchCourt)) { o.Destroy(); continue; }
                sFtxsMade.Add(o);
                World.FindGoodLocationParams at = new World.FindGoodLocationParams(sFtxsOne.Position);
                if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("no room for a " + word + " near the test Sim");
                return o;
            }
            throw new McpException("no " + word + " in the catalogue");
        }

        static void FtxsSetup(int part)
        {
            sFtxsOne = FtxsPick(null, part == 2);
            if (part < 3) sFtxsTwo = FtxsPick(sFtxsOne, false);
            else if (part == 3) sFtxsDresser = (Dresser)FtxsBuy("dresser");
            else sFtxsCourt = (HopscotchCourt)FtxsBuy("hopscotch");
            if (part != 2) return;
            Relationship.Get(sFtxsOne, sFtxsTwo, true);
            foreach (Lot l in LotManager.AllLots)
            {
                if (sFtxsOrders.Count == 3) break;  // three real trips: one that ends early still leaves two
                if (!l.IsCommunityLot || l.IsWorldLot || l == sFtxsOne.LotCurrent) continue;
                InteractionInstance i = FtxsOrder(VisitCommunityLot.Singleton, l, sFtxsOne);
                if (sFtxsOne.InteractionQueue.Add(i)) sFtxsOrders.Add(i);
            }
            if (sFtxsOrders.Count < 2) throw new McpException("the texter does not take two orders (three are asked for)");
        }

        static int FtxsWaiting()
        {
            int n = 0;
            foreach (InteractionInstance i in sFtxsOrders) if (sFtxsOne.InteractionQueue.HasInteraction(i) && !i.Cancelled) n++;
            return n;
        }

        static void FtxsTrigger(int part)
        {
            switch (part)
            {
                case 0:
                {
                    Phone.ViewText v = (Phone.ViewText)FtxsOrder(Phone.ViewText.Singleton, FtxsPhone(sFtxsTwo), sFtxsTwo);
                    v.Init(sFtxsOne.SimDescription, PhoneTextingAnimStates.ReceiveJoy, "balloon_heart", kFtxsPicture, null, BuffNames.SecretlyAdmired);
                    bool picture = (string)typeof(Phone.ViewText).GetField("mOtherIcon", kFtxsAll).GetValue(v) == kFtxsPicture;
                    bool named = v.GetInteractionName() != Phone.TextingBase.LocalizeTextingString("ReceiveText");
                    if (picture == named) throw new McpException("picture and name do not agree: secret admirer picture " + picture + ", sender named " + named);
                    sFtxsBug = named;
                    sFtxsLine = "the sender is shown " + named;
                    break;
                }
                case 1:
                {
                    sFtxsHeard = 0;
                    sFtxsEar = EventTracker.AddListener(EventTypeId.kSentText, delegate (Event e) { sFtxsHeard++; return ListenerAction.Keep; }, sFtxsOne);
                    Phone.SendWooHootyText t = FtxsText();
                    ((FtxsVoidFn)Delegate.CreateDelegate(typeof(FtxsVoidFn), t, typeof(Phone.SendWooHootyText).GetMethod("OnCallFinished", kFtxsAll)))();  // bind-ok: EA's concrete method
                    break;
                }
                case 2:
                {
                    if (sFtxsOne.LotCurrent == sFtxsOne.LotHome || sFtxsOne.LotCurrent == sFtxsTwo.LotCurrent || FtxsWaiting() < 2) throw new McpException("the texter is at home, is on the guest's lot or has lost his orders before the test");
                    FtxsArriveFn arrive = (FtxsArriveFn)Delegate.CreateDelegate(typeof(FtxsArriveFn), FtxsText(), typeof(Phone.SendWooHootyText).GetMethod("GoToLotSuccess", kFtxsAll));  // bind-ok: EA's concrete method
                    Sim guest = sFtxsTwo;
                    sFtxsRan = false; sFtxsThrew = null;
                    Simulator.AddObject(new OneShotFunctionTask(delegate  // it can sleep
                    {
                        sFtxsRan = true;
                        try { arrive(guest, 0f); } catch (ResetException) { throw; } catch (Exception e) { sFtxsThrew = e.GetType().Name; }
                    }));
                    break;
                }
                case 3:
                {
                    sFtxsDresser.EnableFootprint(Dresser.k1x1FootprintOpen);
                    sFtxsDresser.EnableFootprint(Dresser.k2x1FootprintOpen);
                    if (!FtxsOpen()) throw new McpException("the dresser has no footprint for an open drawer");
                    FtxsEnd(FtxsOrder(Dresser.CreateAnOutfit.Singleton, sFtxsDresser, sFtxsOne));
                    sFtxsBug = FtxsOpen();
                    sFtxsLine = "the footprint of the open drawer stays on " + sFtxsBug;
                    break;
                }
                case 4:
                {
                    uint print = ResourceUtils.HashString32(kFtxsCourtPrint);
                    Type turn = typeof(HopscotchCourt).GetNestedType("TakeTurn", kFtxsAll);
                    sFtxsCourt.EnableFootprint(print);
                    if (!sFtxsCourt.IsFootprintEnabled(print)) throw new McpException("the hopscotch court has no footprint");
                    FtxsEnd(FtxsOrder((InteractionDefinition)turn.GetField("Singleton", kFtxsAll).GetValue(null), sFtxsCourt, sFtxsOne));
                    sFtxsBug = sFtxsCourt.IsFootprintEnabled(print);
                    sFtxsLine = "the footprint of the hopscotch court stays on " + sFtxsBug;
                    break;
                }
            }
        }

        // EA's way out of an order that has begun and is cancelled: entry, exit, then what the queue runs at its end.
        static void FtxsEnd(InteractionInstance i) { i.StandardEntry(); i.StandardExit(); i.Cleanup(); }

        static bool FtxsOpen()
        {
            return sFtxsDresser.IsFootprintEnabled(ResourceUtils.HashString32(Dresser.k1x1FootprintOpen)) || sFtxsDresser.IsFootprintEnabled(ResourceUtils.HashString32(Dresser.k2x1FootprintOpen));
        }

        static object FtxsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtxsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtxsUndo(); sFtxsSet = true; FtxsSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFtxsSet; FtxsUndo(); return r; }
            if (!sFtxsSet) throw new McpException(sw + "_force: run op setup first");
            int ws = kFtxsFirstSlot + 3 * part;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= ws + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtxsBase = (int[])c.Clone(); sFtxsLine = null; sFtxsBug = false; FtxsTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtxsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 1) { sFtxsBug = sFtxsHeard == 0; sFtxsLine = "the text was not counted " + sFtxsBug; }
            if (part == 2)
            {
                if (!sFtxsRan || sFtxsThrew != null) throw new McpException("the arrival did not run through (setup failure, no verdict): started " + sFtxsRan + ", threw " + (sFtxsThrew ?? "nothing"));
                int left = FtxsWaiting();
                // EA wipes the whole queue; the fix leaves it. An order that ended by itself in between cannot make the wipe look like "left".
                sFtxsBug = left == 0; sFtxsLine = "the texter's orders are gone " + sFtxsBug;
            }
            int would = c[ws] - sFtxsBase[ws], fixd = c[ws + 1] - sFtxsBase[ws + 1], err = c[ws + 2] - sFtxsBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFtxsBug ? "BROKEN" : fixd > 0 && would == 0 && !sFtxsBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFtxsLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtxsUndo()
        {
            if (sFtxsEar != null) EventTracker.RemoveListener(sFtxsEar);
            sFtxsEar = null;
            if (sFtxsOrders.Count > 0)
                foreach (Sim s in new Sim[] { sFtxsOne, sFtxsTwo }) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            sFtxsOrders.Clear();
            foreach (GameObject o in sFtxsMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFtxsMade.Clear();
            sFtxsOne = sFtxsTwo = null; sFtxsDresser = null; sFtxsCourt = null;
            sFtxsSet = false; sFtxsBase = null; sFtxsLine = null;
        }
    }
}
