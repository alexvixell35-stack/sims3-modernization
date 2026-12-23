using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repro for ts3fixes consignreturnhh (docs/2099, repro consignreturnhh-forced). EA's consignment registers
    // (ConsignmentRegister here) disable a consigned item's interactions (OnConsignedItem) and their trip-home handler
    // OnPreReturnHome moves the still-consigned items back to an inventory without EnableInteractions.
    // repro_consignreturnhh {op: "setup"}: makes one catalogue object out of world and consigns it for the selected Sim with
    //   EA's private ConsignmentRegister.OnConsignedItem (EA's DisableInteractions). Answer: {object, disabled}.
    // {op: "trigger"}: runs EA's ConsignmentRegister.OnPreReturnHome (the GameStates.PreReturnHome handler of the trip home;
    //   the ts3fixes hook runs with it, as on the real trip), then gives the register an empty consignment list again (EA's
    //   handler leaves it null, which a real trip home replaces with the home world's fresh one). Answer: {object, disabled,
    //   in_inventory}: disabled true with the switch off (EA's bug), false with it on.
    // {op: "cleanup"}: destroys the objects setup made. The switch is flipped by the repro's patches steps, not here.
    public static partial class Handlers
    {
        static void RegisterReproConsignReturn() { Dispatcher.Register("repro_consignreturnhh", ReproConsignReturn); }

        static readonly List<GameObject> sCnrMade = new List<GameObject>();
        static GameObject sCnrObj;

        static FieldInfo CnrListField()
        {
            FieldInfo f = typeof(ConsignmentRegister).GetField("sConsignedObjects", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("repro_consignreturnhh: ConsignmentRegister.sConsignedObjects not found");
            return f;
        }

        static void CnrEnsureList()
        {
            FieldInfo f = CnrListField();
            if (f.GetValue(null) == null) f.SetValue(null, Activator.CreateInstance(f.FieldType));
        }

        static object ReproConsignReturn(Args a)
        {
            RequireLive();
            string op = a.Str("op", "setup");
            Dictionary<string, object> r = Util.Obj();
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            if (op == "setup")
            {
                Sim s = PlumbBob.SelectedActor;
                if (s == null || s.SimDescription == null || s.Household == null) throw new McpException("repro_consignreturnhh setup: no selected Sim with a household");
                GameObject g = null;
                foreach (BuildBuyProduct p in Catalog())
                {
                    try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { g = null; }
                    if (g != null) break;
                }
                if (g == null) throw new McpException("repro_consignreturnhh setup: no catalogue object could be made");
                sCnrMade.Add(g);
                sCnrObj = g;
                CnrEnsureList();
                MethodInfo m = typeof(ConsignmentRegister).GetMethod("OnConsignedItem", st);
                if (m == null) throw new McpException("repro_consignreturnhh setup: ConsignmentRegister.OnConsignedItem not found");
                m.Invoke(null, new object[] { s, g });
                r["object"] = g.GetType().Name + " " + g.ObjectId.Value;
                r["disabled"] = g.InteractionsAreDisabled(InteractionsDisabledType.All);
                return r;
            }
            if (op == "trigger")
            {
                if (sCnrObj == null) throw new McpException("repro_consignreturnhh trigger: run op setup first");
                MethodInfo m = typeof(ConsignmentRegister).GetMethod("OnPreReturnHome", st);
                if (m == null) throw new McpException("repro_consignreturnhh trigger: ConsignmentRegister.OnPreReturnHome not found");
                try { m.Invoke(null, new object[0]); }
                catch (TargetInvocationException tie) { throw tie.InnerException ?? tie; }
                finally { CnrEnsureList(); }
                GameObject g = sCnrObj;
                sCnrObj = null;
                r["object"] = g.GetType().Name + " " + g.ObjectId.Value;
                r["destroyed"] = g.HasBeenDestroyed;
                r["disabled"] = !g.HasBeenDestroyed && g.InteractionsAreDisabled(InteractionsDisabledType.All);
                r["in_inventory"] = !g.HasBeenDestroyed && g.InInventory;
                return r;
            }
            if (op == "cleanup")
            {
                int n = 0;
                foreach (GameObject g in sCnrMade)
                {
                    try { if (g != null && !g.HasBeenDestroyed) { g.Destroy(); n++; } } catch (Exception) { }
                }
                sCnrMade.Clear();
                sCnrObj = null;
                r["destroyed"] = n;
                return r;
            }
            throw new McpException("repro_consignreturnhh: op must be setup, trigger or cleanup");
        }
    }
}
