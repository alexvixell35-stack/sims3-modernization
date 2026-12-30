using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Academic;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of MarkerLeft.cs (docs/12609). Real: EA's InteractionQueue.CleanupInteraction with EA's own actions, and a real door of
    // the town. SIMULATED: the mark is set by hand and the Sim does not walk; an object the town does not have is a new one outside the world.
    public static partial class Fixes
    {
        delegate void MlCleanFn(InteractionInstance i, bool stopImmediately, bool succeeded);

        public static object MarkerLeftCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("markerleft");
            string line = "markerleft " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would " + kMrlWould + "=" + (c[kMrlWould] > 0 ? 1 : 0) + ", done " + (kMrlWould + 1) + "=" + (c[kMrlWould + 1] > 0 ? 1 : 0) + ", errors " + (kMrlWould + 2) + "=" + c[kMrlWould + 2];
                else line += MlForce(on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static T MlFirst<T>() where T : class, IGameObject
        {
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) if (!MlMarked(o)) return o;
            return null;
        }

        static void MlMark(object o, Sim s)
        {
            if (o is Door) ((Door)o).IsUpgrading = true;
            else if (o is PhotoBooth) ((PhotoBooth)o).LockDoor = true;
            else if (o is SkeeBall) sMlPlayer.SetValue(o, s);
            else if (o is PicnicBasket) ((PicnicBasket)o).BeingCleaned = true;
            else if (o is FirePit) ((FirePit)o).BeingCleaned = true;
            else if (o is SnackBowl) sMlSnack.SetValue(o, true);
            else if (o is Sprinkler) sMlSprinkler.SetValue(o, true);
            else if (o is Whiteboard) ((Whiteboard)o).PresentationInProgress = true;
        }

        static InteractionInstance MlMake(Type owner, string action, IGameObject o, Sim s)
        {
            InteractionDefinition d = (InteractionDefinition)owner.GetNestedType(action, kIuAll).GetField("Singleton", kIuAll).GetValue(null);
            return d.CreateInstance(o, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static string MlForce(bool on)
        {
            Sim a = null, b = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.SimDescription.ChildOrBelow || s.InteractionQueue == null) continue;
                if (a == null) a = s; else { b = s; break; }
            }
            if (b == null) return "no two Sims; verdict: SETUP";
            object[][] all = new object[][] {
                new object[] { typeof(Door), "ChangeDoorbellSound", MlFirst<Door>() },
                new object[] { typeof(PhotoBooth), "TakePhoto", MlFirst<PhotoBooth>() ?? new PhotoBooth() },
                new object[] { typeof(SkeeBall), "PlaySkeeBall", MlFirst<SkeeBall>() ?? new SkeeBall() },
                new object[] { typeof(PicnicBasket), "CleanUp", MlFirst<PicnicBasket>() ?? new PicnicBasket() },
                new object[] { typeof(FirePit), "PutAway", MlFirst<FirePit>() },
                new object[] { typeof(SnackBowl), "CleanUp", MlFirst<SnackBowl>() ?? new SnackBowl() },
                new object[] { typeof(Sprinkler), "UpgradeMakeAutoWater", MlFirst<Sprinkler>() ?? new Sprinkler() },
                new object[] { typeof(Whiteboard), "GivePresentation", MlFirst<Whiteboard>() ?? new Whiteboard() } };
            MethodInfo m = typeof(InteractionQueue).GetMethod("CleanupInteraction", kIuAll);
            MlCleanFn clean = (MlCleanFn)Bind(typeof(MlCleanFn), a.InteractionQueue, m);
            List<InteractionInstance> bList = (List<InteractionInstance>)typeof(InteractionQueue).GetField("mInteractionList", kIuAll).GetValue(b.InteractionQueue);
            int left = 0, free = 0, taken = 0, lost = 0; string which = "", none = "", bad = "";
            foreach (object[] k in all)
            {
                IGameObject o = k[2] as IGameObject; string n = ((Type)k[0]).Name;
                if (o == null) { none += " " + n; continue; }
                try
                {
                    MlMark(o, a);
                    clean(MlMake((Type)k[0], (string)k[1], o, a), true, false);
                    if (MlMarked(o)) { left++; which += " " + n; } else free++;
                    // control: another Sim is at it, so the mark is right
                    InteractionInstance his = MlMake((Type)k[0], (string)k[1], o, b);
                    MlMark(o, b);
                    bList.Insert(0, his);
                    try { clean(MlMake((Type)k[0], (string)k[1], o, a), true, false); if (MlMarked(o)) taken++; else lost++; }
                    finally { bList.Remove(his); }
                }
                catch (Exception ex) { bad += " " + n + " " + ex.GetType().Name; }
                finally { MlUnmark(o); }
            }
            // old marks: set on objects of the town, then the pass that runs at every world load
            int old = 0, stay = 0; string oldNames = "", stayNames = "";
            foreach (object[] k in all) { GameObject g = k[2] as GameObject; if (g != null && Sims3.SimIFace.Objects.IsValid(g.ObjectId) && !(g is Whiteboard)) { MlMark(g, null); if (g is SkeeBall) sMlPlayer.SetValue(g, a); old++; oldNames += " " + ((Type)k[0]).Name; } }
            MlWorldLoaded(null, null);
            foreach (object[] k in all) { GameObject g = k[2] as GameObject; if (g != null && Sims3.SimIFace.Objects.IsValid(g.ObjectId) && !(g is Whiteboard)) { if (MlMarked(g)) { stay++; stayNames += " " + ((Type)k[0]).Name; } MlUnmark(g); } }
            bool oldOk = old > 0 && stay == (on ? 0 : old);
            string v = bad != "" || lost > 0 || !oldOk ? "WRONG" : on && left == 0 && free >= 6 ? "FIXED" : !on && free == 0 && left >= 6 ? "BROKEN" : "WRONG";
            return "after the broken-off action still taken " + left + (which == "" ? "" : " (" + which.Trim() + ")") + ", free " + free + "; another Sim is at it: stays taken " + taken + ", lost " + lost
                + "; old marks " + old + " (" + oldNames.Trim() + "), after the world load " + stay + " (" + stayNames.Trim() + ")" + "; not in this town" + (none == "" ? " -" : none) + "; script errors" + (bad == "" ? " -" : bad) + "; verdict: " + v;
        }
    }
}
