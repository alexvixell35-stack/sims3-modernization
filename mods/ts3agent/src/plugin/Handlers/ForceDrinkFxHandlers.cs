using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro of ts3fixes drinkfxkeep (repro drinkfxkeep-force, docs/933): a Late Night data drink with its own effect
    // (lightning / steam, not a flaming drink) poured on a bar tray, then picked up and sipped by an NPC through EA's own path.
    // Test set-up only.
    // drinkfxkeep_force {op: "setup"}: picks an idle young-adult-or-older human NPC (not in the active household, not the
    //   previous arm's Sim) and a data drink whose DrinkData has a VisualEffectName and is not flaming; snapshots the counters.
    // {op: "trigger"}: as BarAdvanced.CreateTray without a state machine: EA's "barTray" made out of world and added to the
    //   world 1 m in front of the Sim, the glass made with Bartending.CreateGlassOutOfWorld and parented to the tray's first
    //   containment slot, Glass.OnPoured (hooked: the fix owns the effect here when on), then Glass.PickUpAndDrink pushed
    //   (BarTray.GetDrink: CarrySystem.PickUp + Glass.PushDrinkAsContinuation -> DrinkAndReact -> Glass.TakeSip).
    // {op: "read"}: "sipped" true once the first sip ran; "line" = "drinkfxkeep force (switch off|on): <facts>; verdict:
    //   BROKEN|FIXED|NOBUG|WAIT" + counter deltas since setup (BROKEN: the effect was gone at the first sip).
    // {op: "clear"}: destroys the trays this step made (a glass still on a tray goes with it; a glass in a hand stays EA's).
    public static partial class Handlers
    {
        static void RegisterForceDrinkFx() { Dispatcher.Register("drinkfxkeep_force", ForceDrinkFx); }

        static Sim sFdxSim, sFdxPrev;
        static Glass sFdxGlass;
        static string sFdxDrink = "", sFdxPoured = "";
        static int[] sFdxC0;
        static readonly List<GameObject> sFdxTrays = new List<GameObject>();
        static readonly FieldInfo sFdxDrinks = typeof(Bartending).GetField("sDrinks", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sFdxFx = typeof(Glass).GetField("mDrinkVisualEffect", BindingFlags.Instance | BindingFlags.NonPublic);

        static int[] FdxCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 26511) throw new McpException("drinkfxkeep_force: ts3fixes counters 7660-7665 / 26510-26511 missing (ts3fixes without drinkfxkeep loaded?)");
            return c;
        }

        static bool FdxIdle(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman
                && x.SimDescription.YoungAdultOrAbove && x.Household != null && x.Household != Household.ActiveHousehold
                && x.Posture == x.Standing && x.InteractionQueue != null && x.InteractionQueue.GetHeadInteraction() == null
                && x.LotCurrent != null && !x.IsSelectable;
        }

        static object ForceDrinkFx(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FdxCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                if (sFdxDrinks == null || sFdxFx == null) throw new McpException("drinkfxkeep_force setup: Bartending.sDrinks or Glass.mDrinkVisualEffect not found");
                IEnumerable<KeyValuePair<string, Bartending.DrinkData>> all = sFdxDrinks.GetValue(null) as IEnumerable<KeyValuePair<string, Bartending.DrinkData>>;
                string key = null;
                if (all != null)
                    foreach (KeyValuePair<string, Bartending.DrinkData> kv in all)
                    {
                        if (kv.Value == null || kv.Value.IsFlaming || string.IsNullOrEmpty(kv.Value.VisualEffectName)) continue;
                        if (key == null || (kv.Value.VisualEffectName.ToLower().Contains("electric") && !key.ToLower().Contains("electric"))) key = kv.Key;
                    }
                if (key == null) throw new McpException("drinkfxkeep_force setup: no data drink with its own effect (Late Night content missing?)");
                Sim pick = null;
                foreach (Sim x in new List<Sim>(LotManager.Actors))
                    if (FdxIdle(x) && x != sFdxPrev) { pick = x; break; }
                if (pick == null) throw new McpException("drinkfxkeep_force setup: no idle young-adult-or-older human NPC on a lot");
                sFdxSim = pick; sFdxPrev = pick; sFdxGlass = null; sFdxDrink = key; sFdxPoured = "";
                sFdxC0 = (int[])c.Clone();
                r["sim"] = pick.FullName; r["drink"] = key; r["effect"] = Bartending.GetDrinkData(key).VisualEffectName;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sFdxSim;
                if (s == null || !FdxIdle(s)) throw new McpException("drinkfxkeep_force trigger: run setup first (the picked Sim is gone or busy)");
                Bartending.DrinkData data = Bartending.GetDrinkData(sFdxDrink);
                GameObject tray = GlobalFunctions.CreateObjectOutOfWorld("barTray", ProductVersion.BaseGame) as GameObject;
                if (tray == null) throw new McpException("drinkfxkeep_force trigger: EA's barTray could not be made");
                sFdxTrays.Add(tray);
                tray.SetPosition(s.Position + s.ForwardVector);
                tray.AddToWorld();
                Glass g = Bartending.CreateGlassOutOfWorld(s, data, new List<Ingredient>()) as Glass;
                if (g == null) throw new McpException("drinkfxkeep_force trigger: the " + sFdxDrink + " glass could not be made");
                g.ParentToSlot(tray, tray.GetContainmentSlots()[0]);
                g.OnPoured();
                sFdxGlass = g;
                VisualEffect v = sFdxFx.GetValue(g) as VisualEffect;
                sFdxPoured = v == null ? "no effect after the pour" : v.HasEffectStarted() ? "effect running after the pour" : "effect not running after the pour";
                if (v == null) throw new McpException("drinkfxkeep_force trigger: " + sFdxDrink + " made no effect at the pour");
                InteractionInstance ii = Glass.PickUpAndDrink.Singleton.CreateInstance(g, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!s.InteractionQueue.Add(ii)) throw new McpException("drinkfxkeep_force trigger: PickUpAndDrink was refused for " + s.FullName);
                r["facts"] = s.FullName + " given " + sFdxDrink + ", " + sFdxPoured;
                return r;
            }
            if (op == "clear")
            {
                int n = 0;
                foreach (GameObject t in sFdxTrays) if (t != null && !t.HasBeenDestroyed) { t.Destroy(); n++; }
                sFdxTrays.Clear();
                r["destroyed"] = n;
                return r;
            }
            if (sFdxC0 == null || sFdxGlass == null) throw new McpException("drinkfxkeep_force read: run setup and trigger first");
            Glass gl = sFdxGlass;
            bool sipped = gl.HasTakenFirstSip;
            bool held = sFdxSim != null && gl.Parent == sFdxSim;
            VisualEffect cur = gl.HasBeenDestroyed ? null : sFdxFx.GetValue(gl) as VisualEffect;
            bool running = cur != null && cur.HasEffectStarted();
            int dWould = c[26510] - sFdxC0[26510], dMissed = c[26511] - sFdxC0[26511], dFixed = c[7662] - sFdxC0[7662], dErr = c[7665] - sFdxC0[7665];
            int dRun = c[7660] - sFdxC0[7660], dGone = c[7661] - sFdxC0[7661], dRestart = c[7663] - sFdxC0[7663];
            bool on = ModOn("drinkfxkeep") == true;
            string verdict = !sipped ? "WAIT" : on ? (dMissed == 0 && dFixed > 0 ? "FIXED" : "BROKEN") : (dWould > 0 ? "BROKEN" : "NOBUG");
            string line = "drinkfxkeep force (switch " + (on ? "on" : "off") + "): " + (sFdxSim != null ? sFdxSim.FullName : "?") + " with " + sFdxDrink + ", " + sFdxPoured
                + ", " + (sipped ? "first sip taken" : "no sip yet") + ", " + (held ? "in hand" : "not in hand") + ", effect " + (running ? "running" : "gone") + " now"
                + ", counters would +" + dWould + " fixed +" + dFixed + " missed +" + dMissed + " restarted +" + dRestart + " pickup running +" + dRun + " pickup gone +" + dGone + " errors +" + dErr
                + "; verdict: " + verdict;
            if (sipped) DiagLine(line);
            r["line"] = line; r["sipped"] = sipped;
            r["would"] = dWould; r["fixed"] = dFixed; r["missed"] = dMissed; r["errors"] = dErr;
            return r;
        }
    }
}
