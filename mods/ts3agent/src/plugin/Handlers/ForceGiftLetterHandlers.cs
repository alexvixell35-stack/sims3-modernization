using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12539, ops force|undo (letterdeadreply: grave first, the game sees a new grave only a moment later). "force" sets up, calls EA's own methods and reads in one step; its line is
    // "<switch> force (switch off|on): ...; would N, fixed N, errors N; verdict: BROKEN|FIXED|NOBUG". All that is made for the
    // test is taken away again. No Sim of the town dies: the dead writer is a person made for the test, with a test grave.
    public static partial class Handlers
    {
        static void RegisterForceGiftLetter()
        {
            Dispatcher.Register("giftpileorder_force", delegate (Args a) { return FglRun(a, "giftpileorder", 120491); });
            Dispatcher.Register("letterdeadreply_force", delegate (Args a) { return FglRun(a, "letterdeadreply", 120494); });
        }

        const BindingFlags kFglAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FglSim(Sim s);
        delegate void FglVoid();
        static readonly List<GameObject> sFglMade = new List<GameObject>();
        static readonly List<Sim> sFglGuests = new List<Sim>();

        static object FglRun(Args a, string sw, int would)
        {
            RequireLive();
            string op = a.Str("op", "force");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FglUndo(); r["undone"] = true; return r; }
            if (op == "grave" && sw == "letterdeadreply") { FglUndo(); FglGrave(); r["grave"] = true; return r; }
            if (op != "force") throw new McpException(sw + "_force: op force|undo");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120496) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (sw == "giftpileorder") FglUndo();
            int w = c[would], f = c[would + 1], e = c[would + 2];
            bool bug, good;
            string detail;
            try { detail = sw == "giftpileorder" ? FglPile(out bug, out good) : FglLetter(out bug, out good); }
            finally { FglUndo(); }
            w = c[would] - w; f = c[would + 1] - f; e = c[would + 2] - e;
            string verdict = e > 0 ? "NOBUG" : w > 0 && f == 0 && bug ? "BROKEN" : f > 0 && w == 0 && good ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        static FieldInfo FglField(string name)
        {
            FieldInfo f = typeof(GiftPile).GetField(name, kFglAll);
            if (f == null) throw new McpException("GiftPile." + name + " not found");
            return f;
        }

        // Four guests are ready, the third one has his turn and cancels: EA's two calls of GetGift.Cleanup, RemoveSim and
        // OpenNextGift. The fourth must be next.
        static string FglPile(out bool bug, out bool good)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (sFglGuests.Count < 4 && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove
                    && s.Service == null && s.SimDescription.AssignedRole == null && s.Household != null && !s.IsSleeping && s.Parent == null && s.InteractionQueue != null)
                    sFglGuests.Add(s);
            if (sFglGuests.Count < 4) throw new McpException("setup: only " + sFglGuests.Count + " of 4 guests found");
            GiftPile pile = GlobalFunctions.CreateObjectOutOfWorld("giftPartyPileLarge", ProductVersion.EP8) as GiftPile;
            if (pile == null) throw new McpException("setup: no gift pile (Seasons is not installed)");
            sFglMade.Add(pile);
            Lot lot = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            TstgPlace(pile, lot);
            pile.AddToWorld();
            List<Sim> ready = (List<Sim>)FglField("mSimsReady").GetValue(pile), invited = (List<Sim>)FglField("mSimsInvited").GetValue(pile);
            FieldInfo current = FglField("mCurrentSim");
            ready.Clear();
            ready.AddRange(sFglGuests);
            invited.AddRange(sFglGuests);
            foreach (Sim s in lot.GetSims()) if (!invited.Contains(s)) invited.Add(s);  // nobody at home is called over to watch
            FglField("mSimsBeenSorted").SetValue(pile, true);  // the list keeps this order
            current.SetValue(pile, sFglGuests[2]);
            FglSim remove = (FglSim)Delegate.CreateDelegate(typeof(FglSim), pile, typeof(GiftPile).GetMethod("RemoveSim", kFglAll));  // bind-ok: EA's concrete method
            FglVoid next = (FglVoid)Delegate.CreateDelegate(typeof(FglVoid), pile, typeof(GiftPile).GetMethod("OpenNextGift", kFglAll));  // bind-ok: EA's concrete method
            remove(sFglGuests[2]);
            next();
            int turn = sFglGuests.IndexOf(current.GetValue(pile) as Sim) + 1;
            bool left = ready.Count == 3 && !ready.Contains(sFglGuests[2]);
            bug = left && turn == 1;
            good = left && turn == 4;
            return "4 guests, the 3rd cancels on his turn: ready " + ready.Count + ", next is guest " + turn;
        }

        static SimDescription sFglDead;

        // a person made for the test, dead, with a grave on the home lot: the game finds the dead only through a grave in the world
        static void FglGrave()
        {
            sFglDead = FfkSim(CASAgeGenderFlags.Adult, "Test", "Writer", null);
            sFglDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            Urnstone grave = Urnstone.CreateGrave(sFglDead, false, true);
            if (grave == null) throw new McpException("setup: the game made no grave");
            sFglMade.Add(grave);
            TstgPlace(grave, Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome);
            grave.AddToWorld();
        }

        // The active Sim takes a reply whose writer is dead by now, with EA's own two calls of the mailbox.
        static string FglLetter(out bool bug, out bool good)
        {
            Sim actor = Sim.ActiveActor;
            if (actor == null) throw new McpException("setup: no active Sim");
            SimDescription dead = sFglDead;
            if (dead == null) throw new McpException("setup: op grave first");
            if (SimDescription.Find(dead.SimDescriptionId) != dead || !dead.IsDead || dead.IsPlayableGhost) throw new McpException("setup: the game does not know the test writer as dead (found " + (SimDescription.Find(dead.SimDescriptionId) == dead) + ", dead " + dead.IsDead + ", playable ghost " + dead.IsPlayableGhost + ")");
            Relationship rel = Relationship.Get(actor.SimDescription, dead, true);
            LoveLetter l = GlobalFunctions.CreateObjectOutOfWorld("LoveLetter", ProductVersion.EP8) as LoveLetter;
            if (l == null) throw new McpException("setup: no love letter (Seasons is not installed)");
            sFglMade.Add(l);
            l.ActorSimID = actor.SimDescription.SimDescriptionId;
            l.TargetSimID = dead.SimDescriptionId;
            l.IsResponse = true;
            float before = rel.LTR.Liking;
            l.OnRemovalFromMailbox(actor);
            float moved = rel.LTR.Liking - before;
            bug = moved != 0f;
            good = !bug;
            return "a reply whose writer is dead is taken from the mailbox: liking changed by " + moved.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        static void FglUndo()
        {
            foreach (GameObject g in sFglMade)
            {
                GiftPile pile = g as GiftPile;
                if (pile == null) continue;
                ((List<Sim>)FglField("mSimsReady").GetValue(pile)).Clear();  // nobody goes on opening
                FglField("mCurrentSim").SetValue(pile, null);
            }
            foreach (Sim s in sFglGuests) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            sFglGuests.Clear();
            foreach (GameObject g in sFglMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFglMade.Clear();
            sFglDead = null;
            FfkUndo();
        }
    }
}
