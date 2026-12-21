using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // loyaldoghuman_force {op: setup|trigger|read} (repro loyaldoghuman-force, docs/2563). Test set-up only.
    // setup: the active household's grown dog (Loyal trait given if missing), a grown cat of the household and the active
    //   (human) Sim put together beside an indoor object of the home lot (the "fire" object: TryLoyalDogSaving reads only its
    //   IsOutside, LotCurrent and RoomId). trigger: a ReactToFire made for the dog runs EA's TryLoyalDogSaving (hooked by
    //   loyaldoghuman when on at load) up to 8 times; after each the dog's queued DogBark target is noted and the dog's
    //   queue is cancelled, so nothing runs. read: "loyaldoghuman force (switch off|on): ...; verdict: BROKEN (a pet was
    //   picked) | FIXED (the human every time)".
    public static partial class Handlers
    {
        delegate bool LdfSaveFn(GameObject nearestObjectOnFire);

        static void RegisterForceLoyalDogHuman() { Dispatcher.Register("loyaldoghuman_force", ForceLoyalDogHuman); }

        static Sim sLdfDog, sLdfCat, sLdfHuman;
        static GameObject sLdfAnchor;
        static int[] sLdfC0;
        static int sLdfTries, sLdfPet, sLdfHum, sLdfNone;

        static object ForceLoyalDogHuman(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            if (op == "setup") return LdfSetup();
            if (sLdfDog == null) throw new McpException("loyaldoghuman_force: run op setup first");
            if (op == "trigger") return LdfTrigger();
            if (op != "read") throw new McpException("op: setup, trigger or read");
            if (sLdfTries == 0) throw new McpException("loyaldoghuman_force: run op trigger first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool on = ModOn("loyaldoghuman") == true;
            string verdict = sLdfPet > 0 ? "BROKEN" : sLdfHum == sLdfTries ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "loyaldoghuman force (switch " + (on ? "on" : "off") + "): dog " + sLdfDog.FullName + ", " + sLdfTries + " tries: bark at a pet "
                + sLdfPet + ", at the human " + sLdfHum + ", none " + sLdfNone + "; verdict: " + verdict;
            r["would"] = LdfDelta(c, 14390); r["fixed"] = LdfDelta(c, 13530); r["nohuman"] = LdfDelta(c, 13531); r["errors"] = LdfDelta(c, 13532);
            return r;
        }

        static int LdfDelta(int[] c, int i) { return c == null || sLdfC0 == null || c.Length <= i ? -1 : c[i] - sLdfC0[i]; }

        static object LdfSetup()
        {
            sLdfDog = null; sLdfTries = sLdfPet = sLdfHum = sLdfNone = 0;
            Household h = Household.ActiveHousehold;
            Sim human = Util.ActiveSim();
            if (h == null || h.LotHome == null || human == null || !human.IsHuman) throw new McpException("needs an active human Sim with a home lot");
            Sim dog = null, cat = null;
            foreach (Sim m in h.AllActors)
            {
                if (m == null || m.SimDescription == null || m.SimDescription.ChildOrBelow) continue;
                if (dog == null && m.SimDescription.IsADogSpecies) dog = m;
                else if (cat == null && m.SimDescription.IsCat) cat = m;
            }
            if (dog == null || cat == null) throw new McpException("the active household needs a grown dog and a grown cat in the world (pet_adopt active first)");
            GameObject anchor = null;
            foreach (GameObject o in h.LotHome.GetObjects<GameObject>())
                if (o != null && !(o is Sim) && o.RoomId > 0 && !o.IsOutside && o.Level == 0 && o.Parent == null) { anchor = o; break; }
            if (anchor == null) throw new McpException("no indoor ground-floor object on " + h.LotHome.Name);
            if (!dog.TraitManager.HasElement(TraitNames.LoyalPet)) dog.TraitManager.AddElement(TraitNames.LoyalPet);
            foreach (Sim s in new Sim[] { human, dog, cat }) s.InteractionQueue.CancelAllInteractions();
            Vector3 p = anchor.Position;
            human.SetPosition(p + new Vector3(0.6f, 0f, 0f));
            dog.SetPosition(p + new Vector3(0f, 0f, 0.6f));
            cat.SetPosition(p + new Vector3(-0.6f, 0f, 0f));
            sLdfDog = dog; sLdfCat = cat; sLdfHuman = human; sLdfAnchor = anchor;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            sLdfC0 = c == null ? null : (int[])c.Clone();
            return "dog " + dog.FullName + " (Loyal), cat " + cat.FullName + ", human " + human.FullName + " beside " + anchor.GetType().Name + " in room " + anchor.RoomId;
        }

        static object LdfTrigger()
        {
            int room = sLdfAnchor.RoomId;
            foreach (Sim s in new Sim[] { sLdfHuman, sLdfDog, sLdfCat })
                if (s.RoomId != room) throw new McpException(s.FullName + " is in room " + s.RoomId + ", not " + room + ": setup failed");
            MethodInfo mi = typeof(FireSource.ReactToFire).GetMethod("TryLoyalDogSaving", BindingFlags.Instance | BindingFlags.NonPublic);
            if (mi == null) throw new McpException("FireSource.ReactToFire.TryLoyalDogSaving not found");
            bool on = ModOn("loyaldoghuman") == true;
            for (int i = 0; i < 8; i++)
            {
                FireSource.ReactToFire rtf = FireSource.ReactToFire.Singleton.CreateInstance(sLdfAnchor, sLdfDog, new InteractionPriority(InteractionPriorityLevel.High), true, false) as FireSource.ReactToFire;
                if (rtf == null) throw new McpException("no ReactToFire instance for the dog");
                ((LdfSaveFn)Delegate.CreateDelegate(typeof(LdfSaveFn), rtf, mi))(sLdfAnchor);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                GameObject barkAt = null;
                foreach (InteractionInstance ii in sLdfDog.InteractionQueue.InteractionList)
                    if (ii is Sim.DogBark) { barkAt = ii.Target as GameObject; break; }
                sLdfDog.InteractionQueue.CancelAllInteractions();
                sLdfTries++;
                Sim t = barkAt as Sim;
                if (t == null) sLdfNone++;
                else if (t.IsHuman) sLdfHum++;
                else sLdfPet++;
                if (!on && sLdfPet > 0) break;
            }
            return sLdfTries + " tries: pet " + sLdfPet + ", human " + sLdfHum + ", none " + sLdfNone;
        }
    }
}
