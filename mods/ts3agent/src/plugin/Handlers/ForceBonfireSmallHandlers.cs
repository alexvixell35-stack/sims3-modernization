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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12377 (ops run | undo; run prints "<switch> force (switch off|on): ...; control ...; would N, fixed N,
    // errors N; verdict: BROKEN|FIXED|NOBUG"). Everything is made, asked and read in one call; townies stand in for the player's Sims.
    public static partial class Handlers
    {
        const BindingFlags kFbonAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<GameObject> sFbonMade = new List<GameObject>();
        static bool sFbonBug, sFbonCtl;
        static string sFbonWhat;
        delegate void FbonPush(Sim s);
        delegate List<CollectableRelic> FbonJars(Sim s, bool setInUse);

        static void RegisterForceBonfireSmall()
        {
            Dispatcher.Register("bonfirecold_force", delegate (Args a) { return FbonRun(a, "bonfirecold", 118831, FbonFire); });
            Dispatcher.Register("firepitjoin_force", delegate (Args a) { return FbonRun(a, "firepitjoin", 118834, FbonPit); });
            Dispatcher.Register("ghoststoryend_force", delegate (Args a) { return FbonRun(a, "ghoststoryend", 118837, FbonStory); });
            Dispatcher.Register("calljarsfree_force", delegate (Args a) { return FbonRun(a, "calljarsfree", 118840, FbonJar); });
        }

        delegate void FbonBody();

        static object FbonRun(Args a, string sw, int w, FbonBody body)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { FbonUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            sFbonBug = sFbonCtl = false; sFbonWhat = null;
            try { body(); }
            catch (Exception) { FbonUndo(); throw; }
            would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err;
            string v = err > 0 || !sFbonCtl ? "NOBUG" : would > 0 && fix == 0 && sFbonBug ? "BROKEN" : fix > 0 && would == 0 && !sFbonBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFbonWhat + "; control " + (sFbonCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static void FbonUndo()
        {
            foreach (GameObject g in sFbonMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFbonMade.Clear();
            TstgBack();
        }

        static List<Sim> FbonTownies(int n, bool idle)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (l.Count == n) break;
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.Service != null || s.SimDescription.AssignedRole != null
                    || s.IsSleeping || !(s.Posture is Sim.StandingPosture) || s.LotCurrent == null || s.Household == null || s.Household.IsServiceNpcHousehold || s.Inventory == null || s.Inventory.Find<CollectableRelic>() != null
                    || (idle && !s.InteractionQueue.IsInteractionQueueEmpty())) continue;
                l.Add(s);
            }
            if (l.Count < n) throw new McpException("setup: only " + l.Count + " of " + n + " townies stand about" + (idle ? " with nothing to do" : ""));
            return l;
        }

        static T FbonMake<T>(string name) where T : GameObject
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(name) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                sFbonMade.Add(g);
                T t = g as T;
                if (t != null) return t;
            }
            throw new McpException("setup: no " + name + " in the catalog");
        }

        static void FbonBeside(GameObject o, Sim s)
        {
            // in the open: indoors a fire finds no room beside a Sim. A small or built-up lot has no room for it: then another home lot.
            List<Lot> lots = new List<Lot>();
            if (s.LotHome != null) lots.Add(s.LotHome);
            foreach (Sim x in LotManager.Actors) if (x != null && x.LotHome != null && !x.LotHome.IsWorldLot && !lots.Contains(x.LotHome)) lots.Add(x.LotHome);
            McpException none = new McpException("setup: no home lot in town");
            foreach (Lot lot in lots) try { TstgPlace(o, lot); none = null; break; } catch (McpException e) { none = e; }
            if (none != null) throw none;
            o.AddToWorld();
            if (o.LotCurrent == null) throw new McpException("setup: the object is on no lot");
        }

        static object FbonCall(object o, Type t, string m, params object[] args) { return t.GetMethod(m, kFbonAll).Invoke(o, args); }

        static ReactionBroadcaster FbonWarmth(BonFire b) { return (ReactionBroadcaster)typeof(BonFire).GetField("mCozyFireEffectBroadcast", kFbonAll).GetValue(b); }

        // Lights a bonfire and puts it out with EA's own steps of "Light" and "Put Out". The off arm leaves its warm dead bonfire for the
        // sweep step. Controls: burnt out by itself it is cold in both arms, lit again it is warm.
        static void FbonFire()
        {
            BonFire b = GlobalFunctions.CreateObjectOutOfWorld("bonFire", ProductVersion.EP9) as BonFire;  // as EA's NPC party makes it
            if (b == null) throw new McpException("setup: the game made no bonfire (University Life)");
            sFbonMade.Add(b);
            FbonBeside(b, FbonTownies(1, false)[0]);
            FbonCall(b, typeof(BonFire), "IncreaseFireLevel");
            ReactionBroadcaster r = FbonWarmth(b);
            bool lit = b.IsFireLit() && r != null && r.BroadcastingObject != null;
            FbonCall(b, typeof(BonFire), "ReduceFireLevel");
            bool own = !b.IsFireLit() && FbonWarmth(b) == null && r.BroadcastingObject == null;
            FbonCall(b, typeof(BonFire), "IncreaseFireLevel");
            FbonCall(b, typeof(BonFire), "ExtinguishFire", null, null);
            r = FbonWarmth(b);
            sFbonBug = !b.IsFireLit() && r != null && r.BroadcastingObject != null;
            bool again = true;
            if (!sFbonBug)
            {
                FbonCall(b, typeof(BonFire), "IncreaseFireLevel");
                r = FbonWarmth(b);
                again = b.IsFireLit() && r != null && r.BroadcastingObject != null;
                FbonCall(b, typeof(BonFire), "ExtinguishFire", null, null);
            }
            sFbonCtl = lit && own && again;
            sFbonWhat = "put out and still warm " + sFbonBug + ", lit warm " + lit + ", burnt out by itself cold " + own + ", lit again warm " + (sFbonBug ? "not asked" : again.ToString());
        }

        // EA's step after sitting down, 20 times at a lit pit and 5 times at an unlit one; nobody sits, nobody roasts.
        static void FbonPit()
        {
            Sim s = FbonTownies(1, true)[0];
            FirePit p = FbonMake<FirePit>("firepit");
            FbonBeside(p, s);
            TstgHold(s, false);
            TstgBeside(s, p, 5f);
            InteractionInstance ask = FirePit.AskToJoinFirePit.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            ask.InstanceActor = s;
            typeof(FirePit.AskToJoinFirePit).GetField("mFirePit", kFbonAll).SetValue(ask, p);
            FbonPush push = (FbonPush)Delegate.CreateDelegate(typeof(FbonPush), ask, typeof(FirePit.AskToJoinFirePit).GetMethod("PushSitAndWait", kFbonAll));  // bind-ok: AskToJoinFirePit.PushSitAndWait is concrete
            FbonCall(p, typeof(FirePit), "Light", null, null);
            if (!p.CanEnjoy) throw new McpException("setup: the pit did not light");
            int poke = 0, marsh = 0, empty = 0, dark = 0;
            for (int i = 0; i < 20; i++)
            {
                push(s);
                InteractionInstance h = s.InteractionQueue.GetHeadInteraction();
                string n = h == null ? "" : h.GetType().Name;
                if (n == "PokeFire") poke++; else if (n == "RoastMarshmallow") marsh++; else empty++;
                s.InteractionQueue.CancelAllInteractions();
            }
            FbonCall(p, typeof(FirePit), "PutOut", null, null);
            for (int i = 0; i < 5; i++)
            {
                push(s);
                InteractionInstance h = s.InteractionQueue.GetHeadInteraction();
                if (h != null && h.GetType().Name == "RoastMarshmallow") dark++;
                s.InteractionQueue.CancelAllInteractions();
            }
            FbonUndo();
            sFbonBug = empty > 0;
            sFbonCtl = poke > 0 && dark == 0;
            sFbonWhat = "of 20 invitations " + empty + " with nothing to do, " + marsh + " marshmallows, " + poke + " pokes; marshmallows at an unlit pit " + dark;
        }

        // A listener subscribes to a story that isn't running any more. Controls: at a running story he stays until EA's own call frees him.
        static void FbonStory()
        {
            List<Sim> l = FbonTownies(2, false);
            Sim teller = l[0], s = l[1];
            const ExitReason both = ExitReason.CanceledByScript | ExitReason.Finished;
            if (s.HasExitReason(both)) throw new McpException("setup: the listener already has an exit reason");
            InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            Sim.TellGhostStory story = (Sim.TellGhostStory)((InteractionDefinition)Sim.TellGhostStory.Singleton).CreateInstance(teller, teller, pr, false, true);
            Sim.ListenToGhostStory listen = (Sim.ListenToGhostStory)Sim.ListenToGhostStory.Singleton.CreateInstance(teller, s, pr, false, true);
            story.InstanceActor = teller; listen.InstanceActor = s;
            Sim.TellGhostStory.ExitListenToGhostStoryInteraction exit = (Sim.TellGhostStory.ExitListenToGhostStoryInteraction)Delegate.CreateDelegate(typeof(Sim.TellGhostStory.ExitListenToGhostStoryInteraction), listen, typeof(Sim.ListenToGhostStory).GetMethod("ExitInteraction", kFbonAll));  // bind-ok: ListenToGhostStory.ExitInteraction is concrete
            Stack<InteractionInstance> running = (Stack<InteractionInstance>)typeof(InteractionQueue).GetField("mRunningInteractions", kFbonAll).GetValue(teller.InteractionQueue);
            bool stays, freed, late;
            try
            {
                running.Push(story);
                try { story.AudienceDisperseEvent += exit; stays = !s.HasExitReason(both); }
                finally { running.Pop(); }
                FbonCall(story, typeof(Sim.TellGhostStory), "DisperseAudience");
                freed = s.HasExitReason(ExitReason.Finished);
                s.RemoveExitReason(both);
                story.AudienceDisperseEvent += exit;
                late = s.HasExitReason(both);
                story.AudienceDisperseEvent -= exit;
            }
            finally { s.RemoveExitReason(both); }
            sFbonBug = !late;
            sFbonCtl = stays && freed;
            sFbonWhat = "listener of a story that is over gets free " + late + ", at a running story he stays " + stays + " and EA's end frees him " + freed;
        }

        // Six jars in a townie's pocket, then EA's step of the order. Controls: five jars give five, four jars take none.
        static void FbonJar()
        {
            Sim s = FbonTownies(1, false)[0];
            // by resource key: the game does not list the tomb objects of World Adventures among its products
            Sarcophagus o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x989761UL, 0x319E4F1Du, 0x08000000u)) as Sarcophagus;
            if (o == null) throw new McpException("setup: the game made no sarcophagus (World Adventures)");
            sFbonMade.Add(o);
            FbonJars get = (FbonJars)Delegate.CreateDelegate(typeof(FbonJars), o, typeof(Sarcophagus).GetMethod("GetMummyIngredients", kFbonAll));  // bind-ok: Sarcophagus.GetMummyIngredients is concrete
            List<CollectableRelic> jars = new List<CollectableRelic>();
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    CollectableRelic j = Relic.CreateCollectableRelic(CollectableRelicType.ConopicJars, RelicCultureType.Egypt, 100);
                    if (j == null) throw new McpException("setup: the game made no jar (World Adventures)");
                    sFbonMade.Add(j);
                    if (!s.Inventory.TryToAddTemporary(j)) throw new McpException("setup: a jar did not go into the pocket");
                    jars.Add(j);
                }
                int all = get(s, false).Count;
                if (all != 6) throw new McpException("setup: " + all + " of 6 jars in the pocket");
                int six = get(s, true).Count, held = FbonHeld(s, jars);
                FbonFree(s, jars);
                s.Inventory.RemoveByForce(jars[5]);
                int five = get(s, true).Count, heldFive = FbonHeld(s, jars);
                FbonFree(s, jars);
                s.Inventory.RemoveByForce(jars[4]);
                int four = get(s, true).Count, heldFour = FbonHeld(s, jars);
                sFbonBug = six != 5 && held > 0;
                sFbonCtl = five == 5 && heldFive == 5 && four == 4 && heldFour == 0 && held == 5;
                sFbonWhat = "with 6 jars the order gets " + six + " (it wants 5) and " + held + " are taken; with 5 it gets " + five + ", " + heldFive + " taken; with 4 it gets " + four + ", " + heldFour + " taken";
            }
            finally
            {
                FbonFree(s, jars);
                foreach (CollectableRelic j in jars) if (s.Inventory.Contains(j)) s.Inventory.RemoveByForce(j);
                FbonUndo();
            }
        }

        static int FbonHeld(Sim s, List<CollectableRelic> jars)
        {
            int n = 0;
            foreach (CollectableRelic j in jars) if (s.Inventory.Contains(j) && s.Inventory.GetInUse(j)) n++;
            return n;
        }

        static void FbonFree(Sim s, List<CollectableRelic> jars) { foreach (CollectableRelic j in jars) if (s.Inventory.Contains(j)) s.Inventory.SetNotInUse(j); }
    }
}
