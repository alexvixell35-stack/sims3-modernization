using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12263 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two NPCs get into a real hot tub placed near one of them. For the splash tests every reaction is a good one and is
    // followed by a splash back. The reactions are counted while they run: 2 = the reaction and the first splasher's answer, and then it
    // ends. In the splashreact test the first splasher is given one more splash, as the menu gives it, while he reacts to the splash back: it
    // must not be lost, so there it is 4. Liking only has to rise: the two also chat in the tub (EA's Relax), and attraction raises every gain.
    public static partial class Handlers
    {
        static void RegisterForceTubSplash()
        {
            Dispatcher.Register("splashreact_force", delegate (Args a) { return FhtsRun(a, 0); });
            Dispatcher.Register("splashreactauto_force", delegate (Args a) { return FhtsRun(a, 1); });
            Dispatcher.Register("tubteenlot_force", delegate (Args a) { return FhtsRun(a, 2); });
            Dispatcher.Register("tubaskfull_force", delegate (Args a) { return FhtsRun(a, 3); });
        }

        static readonly string[] kFhtsSwitch = { "splashreact", "splashreactauto", "tubteenlot", "tubaskfull" };
        static readonly int[] kFhtsWould = { 115538, 115541, 115544, 115547 };
        const BindingFlags kFhtsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhtsBase;
        static bool sFhtsSet, sFhtsBad, sFhtsGood, sFhtsOwn, sFhtsAsked;  // own = this test gives the order from the menu; asked = it was given
        static string sFhtsLine;
        static float sFhtsLiking;
        static readonly List<InteractionInstance> sFhtsSeen = new List<InteractionInstance>();  // the reactions that ran
        static readonly Sim[] sFhtsSims = new Sim[2];
        static HotTubBase sFhtsTub;
        static readonly List<GameObject> sFhtsMade = new List<GameObject>();
        static readonly List<KeyValuePair<FieldInfo, object>> sFhtsOld = new List<KeyValuePair<FieldInfo, object>>();
        delegate void FhtsLotFn(Sim s, Lot oldLot, Lot newLot);

        // An idle adult human NPC on a lot, not in the list, without a trait that decides the reaction or keeps him out of the water.
        static Sim FhtsPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsVampire
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsFrankenstein && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && !s.HasTrait(TraitNames.Hydrophobic) && !s.HasTrait(TraitNames.NoSenseOfHumor) && !s.HasTrait(TraitNames.Snob) && !s.HasTrait(TraitNames.Diva) && !s.HasTrait(TraitNames.Shy)
                    && (not.Length == 0 || not[0] == null || Math.Abs(Relationship.Get(s, not[0], true).LTR.Liking) < 60f))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // A real one from the catalogue (it needs its routing slots), placed near the first Sim.
        static GameObject FhtsReal(Type t, string hint)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if (((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant().Replace(" ", "").IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sFhtsMade.Add(o);
                FrspPlace(o, sFhtsSims[0].Position, true);  // outside, on another lot when his has no room
                o.AddToWorld();
                return o;
            }
            throw new McpException("no " + t.Name + " in the catalogue (pack missing?)");
        }

        static void FhtsTune(Type t, string f, object v)
        {
            FieldInfo i = t.GetField(f, kFhtsAll);
            if (i == null) throw new McpException(t.Name + "." + f + " not found");
            sFhtsOld.Add(new KeyValuePair<FieldInfo, object>(i, i.GetValue(null)));
            i.SetValue(null, v);
        }

        static InteractionInstance FhtsOrder(InteractionDefinition d, IGameObject target, Sim actor, InteractionPriorityLevel level, bool auto)
        {
            return d.CreateInstance(target, actor, new InteractionPriority(level), auto, true);
        }

        static object FhtsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhtsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhtsUndo(); sFhtsSet = true; FhtsSetup(); return r; }
            if (op == "undo") { r["undone"] = sFhtsSet; FhtsUndo(); return r; }
            if (!sFhtsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115549) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { FhtsSeated(); sFhtsBase = (int[])c.Clone(); sFhtsLine = null; sFhtsBad = sFhtsGood = false; FhtsTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhtsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhtsWould[part];
            int would = c[ws] - sFhtsBase[ws], fixd = c[ws + 1] - sFhtsBase[ws + 1], err = c[ws + 2] - sFhtsBase[ws + 2];
            if (part < 2) FhtsCount(fixd);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFhtsBad ? "BROKEN" : fixd > 0 && would == 0 && sFhtsGood ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFhtsLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhtsSetup()
        {
            sFhtsSims[0] = FhtsPick();
            sFhtsSims[1] = FhtsPick(sFhtsSims);
            sFhtsTub = (HotTubBase)FhtsReal(typeof(HotTubBase), "hottub");
            foreach (Sim s in sFhtsSims) FrspStand(s, sFhtsTub.Position);  // both beside the tub and welcome there: nobody has to cross the town
            foreach (Sim s in sFhtsSims)
                if (!s.InteractionQueue.Add(FhtsOrder(HotTubBase.GetIn.Singleton, sFhtsTub, s, InteractionPriorityLevel.UserDirected, false))) throw new McpException("the order to get in was not taken");
        }

        static void FhtsSeated()
        {
            // whoever stands about without an order gets it again
            foreach (Sim s in sFhtsSims)
                if (s.CurrentInteraction == null && !(s.Posture is HotTubPosture) && s.InteractionQueue.Count == 0)
                    s.InteractionQueue.Add(FhtsOrder(HotTubBase.GetIn.Singleton, sFhtsTub, s, InteractionPriorityLevel.UserDirected, false));
            foreach (Sim s in sFhtsSims)
                if (!(s.Posture is HotTubPosture) || s.Posture.Container != sFhtsTub || !(s.CurrentInteraction is HotTubBase.Relax))
                    throw new McpException("not both sit in the tub yet (setup failure, no verdict): one does " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().FullName));
        }

        static float FhtsLikes() { return Relationship.Get(sFhtsSims[0], sFhtsSims[1], true).LTR.Liking; }

        // Runs every half minute: notes each reaction, and gives the player's own splash while the first splasher reacts to the splash back.
        static void FhtsWatch()
        {
            foreach (Sim s in sFhtsSims)
                if (s != null && !s.HasBeenDestroyed && s.CurrentInteraction != null && s.CurrentInteraction.GetType().Name == "SplashReact" && !sFhtsSeen.Contains(s.CurrentInteraction)) sFhtsSeen.Add(s.CurrentInteraction);
            Sim one = sFhtsSims[0];
            if (!sFhtsOwn || sFhtsAsked || sFhtsTub == null || one == null || one.HasBeenDestroyed || one.CurrentInteraction == null || one.CurrentInteraction.GetType().Name != "SplashReact") return;
            foreach (Sims3.Gameplay.Autonomy.InteractionObjectPair p in sFhtsTub.Interactions)
            {
                if (p.InteractionDefinition.GetType().DeclaringType != typeof(HotTubBase).GetNestedType("Splash", kFhtsAll)) continue;
                InteractionInstanceParameters q = new InteractionInstanceParameters(p, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sFhtsAsked = one.InteractionQueue.Add(p.InteractionDefinition.CreateInstanceFromParameters(ref q));
                return;
            }
        }

        static void FhtsCount(int pushed)
        {
            float d = FhtsLikes() - sFhtsLiking;
            int want = sFhtsOwn ? 4 : 2;
            sFhtsBad = sFhtsSeen.Count == 0;
            // the look every half minute may miss one short reaction, the fix's own counter misses none
            sFhtsGood = pushed == want && sFhtsSeen.Count >= want - 1 && sFhtsSeen.Count <= want && d > 0f && (!sFhtsOwn || sFhtsAsked);
            sFhtsLine = "reactions seen after one splash " + sFhtsSeen.Count + " (all: " + want + "), liking changed by " + Math.Round(d, 1) + " (7 for each reaction, chats and attraction add to it)" + (sFhtsOwn ? ", a second splash ordered during the last reaction " + sFhtsAsked : "");
        }

        static void FhtsTrigger(int part)
        {
            Sim one = sFhtsSims[0], two = sFhtsSims[1];
            if (part < 2)
            {
                bool auto = part == 1;
                Type t = typeof(HotTubBase);
                FhtsTune(t, "kChanceOfSplashReactPositive", 1f);
                FhtsTune(t, "kChanceOfSplashBack", 1f);
                FhtsTune(t, "kLtrSplashPositive", 7f);
                sFhtsLiking = FhtsLikes();
                InteractionDefinition d = (InteractionDefinition)t.GetNestedType("Splash", kFhtsAll).GetField("Singleton", kFhtsAll).GetValue(null);
                if (!one.InteractionQueue.AddNext(FhtsOrder(d, sFhtsTub, one, auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected, auto))) throw new McpException("the splash was not taken");
                one.AddExitReason(ExitReason.Finished);  // his Relax makes room for it
                sFhtsOwn = !auto; sFhtsAsked = false; sFhtsSeen.Clear();
                sFhtsTub.AddAlarmRepeating(0.5f, TimeUnit.Minutes, FhtsWatch, "ts3agent tub watch", AlarmType.DeleteOnReset);  // goes with the tub
                return;
            }
            if (part == 2)
            {
                Sim teen = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.Teen) { teen = s; break; }
                if (teen == null) throw new McpException("no teen in this town");
                one.SwitchToOutfitWithoutSpin(OutfitCategories.Naked, 0);
                if (!one.IsSkinnyDipping()) throw new McpException("the test Sim does not count as a skinny dipper");
                FhtsLotFn came = (FhtsLotFn)Delegate.CreateDelegate(typeof(FhtsLotFn), sFhtsTub, typeof(HotTubBase).GetMethod("OnChildLotChanged", kFhtsAll));  // bind-ok: EA's concrete method
                came(teen, null, sFhtsTub.LotCurrent);
                sFhtsGood = one.Posture.HasBeenCanceled;
                sFhtsBad = !sFhtsGood;
                sFhtsLine = "a teen comes to the lot: the skinny dipper leaves the tub " + sFhtsGood;
                return;
            }
            // tubaskfull: other Sims are booked into the free seats for the length of this one question
            List<Sim> booked = new List<Sim>();
            Sim guest = null;
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s == one || s == two || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsVisuallyPregnant || s.SimDescription.HasActiveRole) continue;
                    if (guest == null) { if (FhtsAsk(one, s)) guest = s; continue; }
                    if (sFhtsTub.UseCount >= sFhtsTub.SeatingGroup.Count) break;
                    sFhtsTub.ActorsUsingMe.Add(s);
                    booked.Add(s);
                }
                if (guest == null) throw new McpException("nobody can be asked into the tub");
                if (sFhtsTub.UseCount != sFhtsTub.SeatingGroup.Count) throw new McpException("not enough Sims to fill the tub");
                bool full = FhtsAsk(one, guest);
                sFhtsBad = full;
                sFhtsGood = !full;
                sFhtsLine = "every seat is taken: Ask to Join is offered " + full;
            }
            finally { foreach (Sim s in booked) sFhtsTub.ActorsUsingMe.Remove(s); }
        }

        static bool FhtsAsk(Sim one, Sim guest) { return FhtsOrder(HotTubBase.AskToJoinHotTub.Singleton, guest, one, InteractionPriorityLevel.UserDirected, false).Test(); }

        static void FhtsUndo()
        {
            for (int k = sFhtsOld.Count - 1; k >= 0; k--) sFhtsOld[k].Key.SetValue(null, sFhtsOld[k].Value);
            sFhtsOld.Clear();
            foreach (Sim s in sFhtsSims) if (s != null && !s.HasBeenDestroyed && sFhtsMade.Count > 0) s.SetObjectToReset();  // out of the tub before it goes
            foreach (GameObject o in sFhtsMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFhtsMade.Clear();
            FrspBack();
            sFhtsSims[0] = sFhtsSims[1] = null;
            sFhtsSeen.Clear();
            sFhtsTub = null;
            sFhtsSet = false; sFhtsBase = null; sFhtsLine = null;
        }
    }
}
