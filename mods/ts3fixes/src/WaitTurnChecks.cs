using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of WaitTurn.cs (docs/12170). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object EvictwaitCheck(string what) { return WtuCheck("evictwait", what, kWtuEvict); }
        public static object CookwaitCheck(string what) { return WtuCheck("cookwait", what, kWtuCook); }
        public static object CookotherstoveCheck(string what) { return WtuCheck("cookotherstove", what, kWtuOther); }

        // twinmake: two more showers like the one at home stand on the lot. twins (a step later): another Sim has an order for the first of them. The list of free
        // ones is compared with the question asked for each shower alone; it has the second and not the first. twinclean takes them away.
        static readonly List<GameObject> sWtuMade = new List<GameObject>();
        static string WtuTwins(string what)
        {
            foreach (GameObject o in what == "twins" ? new List<GameObject>() : sWtuMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            if (what != "twins") sWtuMade.Clear();
            if (what == "twinclean") return "taken away";
            Sim me = Sim.ActiveActor, other = null;
            Lot lot = me == null ? null : me.LotHome;
            if (lot == null) return "no family at home; verdict: SETUP";
            Sims3.Gameplay.Objects.Plumbing.Shower[] all = lot.GetObjects<Sims3.Gameplay.Objects.Plumbing.Shower>();
            if (what == "twinmake")
            {
                if (all.Length == 0) return "no shower at home; verdict: SETUP";
                for (int i = 0; i < 2; i++)
                {
                    GameObject n = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(all[0].GetResourceKey()) as GameObject;
                    if (n == null) return "no copy of the shower; verdict: SETUP";
                    sWtuMade.Add(n);
                    World.FindGoodLocationParams p = new World.FindGoodLocationParams(lot.EntryPoint());
                    Vector3 at, fwd;
                    if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(n, p, out at, out fwd)) return "no room for a shower; verdict: SETUP";
                    n.SetPosition(at);
                    n.AddToWorld();
                }
                return "two showers made, ready True";
            }
            if (sWtuMade.Count < 2) return "nothing was made; verdict: SETUP";
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != me && s.IsHuman && s.InteractionQueue != null) { other = s; break; }
            if (other == null) return "no other Sim; verdict: SETUP";
            InteractionInstance order = Sims3.Gameplay.Objects.Plumbing.Shower.TakeShower.Singleton.CreateInstance(sWtuMade[0], other, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            List<InteractionInstance> queue = (List<InteractionInstance>)typeof(Sims3.Gameplay.ActorSystems.InteractionQueue).GetField("mInteractionList", kWtuAll).GetValue(other.InteractionQueue);
            bool open = WtuTwinFree(me, sWtuMade[0]) && WtuTwinFree(me, sWtuMade[1]);
            queue.Add(order);
            try
            {
                List<GameObject> free = WtuFreeTwins(me, null, all);
                int alone = 0, same = 0;
                foreach (GameObject o in all)
                {
                    bool yes = WtuTwinFree(me, o) && !LswClaimed(o, me);
                    if (yes) alone++;
                    if (yes == free.Contains(o)) same++;
                }
                bool right = free.Contains(sWtuMade[1]) && !free.Contains(sWtuMade[0]);
                return "both new ones free before the order " + open + "; " + all.Length + " showers, free " + free.Count + ", asked one by one " + alone + ", same answer for " + same
                    + "; the ordered one left out, the other kept " + right + "; verdict: " + (!open ? "SETUP" : right && same == all.Length && alone == free.Count ? "FIXED" : "BROKEN");
            }
            finally { queue.Remove(order); }
        }

        // would / fixed / errors are three slots in a row
        static object WtuCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what.StartsWith("twin")) { string tw = sw + " " + what + ": " + WtuTwins(what); DiagLine(tw); return tw; }
            if (what != "run") return sw + " <run|result|twinmake|twins|twinclean>";
            bool rows = WtuAsks(true, true, true, true) && !WtuAsks(false, true, true, true) && !WtuAsks(true, false, true, true) && !WtuAsks(true, true, false, true) && !WtuAsks(true, true, true, false) && WtuNext(true, true, true, false, false, true, true) == kWtuClicked && WtuNext(true, false, true, true, false, true, true) == kWtuFree && WtuNext(true, false, true, true, false, true, false) == kWtuWait && WtuNext(true, false, false, true, false, true, true) == kWtuWait && WtuNext(true, false, false, true, true, true, true) == kWtuEa && WtuNext(true, false, false, true, false, false, true) == kWtuEa && WtuNext(false, false, true, true, false, true, false) == kWtuFree && WtuNext(false, false, false, false, false, true, true) == kWtuEa;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
