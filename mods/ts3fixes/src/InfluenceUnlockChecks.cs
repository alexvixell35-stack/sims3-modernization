using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // influenceunlock harness check (docs/5301). run and result are read-only; console, again and clean work with a Sim and a console of their own.
    public static partial class Fixes
    {
        // InfluenceUnlockCheck run: the pure rules, then the playable Sims with an influence skill past an unlock level.
        //   result  one line "influenceunlock result (switch on|off): would 45413=, items 45410=, skins 45411=, pickers 45412=,
        //           errors 45414=" (also to ts3native.log)
        //   console again puts a game console in the house (own step: the game's search finds it a moment later)
        //   again   a new Sim with Rebel 6 and Nerd 2 moves in (gets bag and megaphone; no console, one stands in the house), sells
        //           them, moves out, and moves in again as after a new load of the save: he must get nothing
        //   clean   takes the console away
        public static object InfluenceUnlockCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("influenceunlock");
            if (what == "result")
            {
                string line = "influenceunlock result (switch " + (on ? "on" : "off") + "): would 45413=" + c[kIucWould] + ", items 45410=" + c[kIucItems]
                    + ", skins 45411=" + c[kIucSkin] + ", pickers 45412=" + c[kIucPicker] + ", errors 45414=" + c[kIucErrors];
                DiagLine(line);
                return line;
            }
            if (what == "console" || what == "again" || what == "clean")
            {
                string line = "influenceunlock " + what + " (switch " + (on ? "on" : "off") + "): ";
                try { line += what == "console" ? IucPutConsole() : what == "again" ? IucAgain(on) : "console taken away " + IucTakeConsole(); }
                catch (ResetException) { throw; }
                catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
                DiagLine(line);
                return line;
            }
            if (what != "run") return "influenceunlock <run|result|console|again|clean>";
            bool rows = IucOwed(0, 0) == 0 && IucOwed(1, 0) == 1 && IucOwed(0, 1) == 2 && IucOwed(0, 3) == 6 && IucOwed(2, 5) == 7
                && IucItemsAllowed(true, true, false, true) && !IucItemsAllowed(false, true, false, true) && !IucItemsAllowed(true, false, false, true) && !IucItemsAllowed(true, true, true, true)
                && !IucItemsAllowed(true, true, false, false) && IucNeverPlayed(false, false, 0f) && IucNeverPlayed(true, true, 0f) && !IucNeverPlayed(true, false, 0f) && !IucNeverPlayed(true, true, 1f) && !IucNeverPlayed(false, false, 1f);
            int sims = 0, owners = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.IsSelectable || s.SimDescription == null || s.SimDescription.SkillManager == null) continue;
                sims++;
                foreach (Skill k in s.SimDescription.SkillManager.List) { InfluenceSkill i = k as InfluenceSkill; if (i != null && i.CurrentUnlockLevel > 0) { owners++; break; } }
            }
            return "influenceunlock check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " playable Sims, " + owners
                + " past an influence unlock level; world loaded=" + sIucLive + ", known=" + sIucKnown.Count + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        static IGameObject sIucConsole;

        static bool IucTakeConsole()
        {
            bool had = sIucConsole != null && !sIucConsole.HasBeenDestroyed;
            if (had) sIucConsole.Destroy();
            sIucConsole = null;
            return had;
        }

        static string IucPutConsole()
        {
            IucTakeConsole();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) return "ready False: no active family with a home";
            foreach (Sim m in h.Sims)
            {
                if (m.LotCurrent != h.LotHome || m.SimInRabbitHolePosture) continue;
                sIucConsole = IucMake("VideoGameSystem", ProductVersion.BaseGame);
                if (sIucConsole == null) return "ready False: no console made";
                sIucConsole.SetPosition(m.Position);
                sIucConsole.AddToWorld();
                return "ready True";
            }
            return "ready False: nobody of the family is at home";
        }

        // What the Sim and his family inventory hold now ("bag True, megaphone True, packed consoles 0"); take also removes the Sim's two, as a sale does.
        static string IucHolds(Sim s, Household h, bool take, out int n, out int consoles)
        {
            IGameObject bag = s.Inventory.Find<ITagBag>(), mega = s.Inventory.Find<IMegaphone>();
            consoles = h.SharedFamilyInventory.Inventory.FindAll<IVideoGameSystem>(false).Count;
            n = (bag != null ? 1 : 0) + (mega != null ? 1 : 0);
            string r = "bag " + (bag != null) + ", megaphone " + (mega != null) + ", packed consoles " + consoles;
            if (take)
                foreach (IGameObject o in new IGameObject[] { bag, mega })
                    if (o != null) { s.Inventory.TryToRemove(o); o.Destroy(); }
            return r;
        }

        static string IucAgain(bool on)
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || h.SharedFamilyInventory == null) return "no active family with a home; verdict: UNKNOWN";
            int house = h.LotHome.GetObjects<IVideoGameSystem>().Length, n, con1, con2;
            List<IVideoGameSystem> packed = h.SharedFamilyInventory.Inventory.FindAll<IVideoGameSystem>(false);   // the family's own: judged by the difference
            bool things = IucFamilyHas<ITagBag>(h, false) || IucFamilyHas<IMegaphone>(h, false);
            if (house == 0 || things) return "consoles in the house " + house + ", packed " + packed.Count + ", a bag or megaphone of the family lies about " + things + "; verdict: UNKNOWN";
            int[] c = PatchCounters();
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Turn"; d.LastName = "About";
            Household.NpcHousehold.Add(d);
            Sim s = null;
            try
            {
                s = d.Instantiate(h.LotHome);
                if (s == null) return "no Sim made; verdict: UNKNOWN";
                Skill rebel = d.SkillManager.AddElement(SkillNames.InfluenceRebel), nerd = d.SkillManager.AddElement(SkillNames.InfluenceNerd);
                if (rebel == null || nerd == null) return "no influence skills (University Life missing?); verdict: UNKNOWN";
                rebel.ForceSkillLevelUp(6);
                nerd.ForceSkillLevelUp(2);
                IucHolds(s, h, true, out n, out con1);  // as if he had learned it while not in town
                uint r = ((InfluenceSkill)rebel).CurrentUnlockLevel, e = ((InfluenceSkill)nerd).CurrentUnlockLevel;
                bool never = IucNeverPlayed(s);
                int i0 = c[kIucItems], e0 = c[kIucErrors], n1, n2;
                h.AddSim(s);
                bool in1 = s.IsSelectable;
                int i1 = c[kIucItems];
                string first = IucHolds(s, h, true, out n1, out con1);
                Household.NpcHousehold.AddSim(s);
                bool gone = !s.IsSelectable;
                sIucKnown.Remove(d.SimDescriptionId);  // a new load of the save with another family knows only that family
                bool known = sIucKnown.ContainsKey(d.SimDescriptionId), stillNever = IucNeverPlayed(s);
                h.AddSim(s);
                bool in2 = s.IsSelectable;
                int i2 = c[kIucItems];
                string second = IucHolds(s, h, true, out n2, out con2);
                bool ok = r >= 1 && e >= 1 && never && in1 && gone && !known && in2 && c[kIucErrors] == e0 && (!on || n1 == 2);
                string v = !ok ? "UNKNOWN" : !on ? "OFF" : i2 > i1 || n2 > 0 || con1 > packed.Count || con2 > packed.Count ? "BROKEN" : "FIXED";
                return "consoles in the house " + house + ", packed " + packed.Count + ", unlock levels Rebel " + r + " Nerd " + e + "; never played " + never + ", moved in " + in1 + ": " + first + ", given " + (i1 - i0)
                    + "; sold them, moved out " + gone + ", never played " + stillNever + ", known " + known + ", moved in again " + in2 + ": " + second + ", given " + (i2 - i1) + "; errors " + (c[kIucErrors] - e0) + "; verdict: " + v;
            }
            finally
            {
                if (s != null && s.Household == h) Household.NpcHousehold.AddSim(s);
                foreach (IVideoGameSystem o in h.SharedFamilyInventory.Inventory.FindAll<IVideoGameSystem>(false))
                    if (!packed.Contains(o) && h.SharedFamilyInventory.Inventory.TryToRemove(o)) o.Destroy();
                if (d.CreatedSim != null) d.CreatedSim.Destroy();
                d.Dispose(true, false, false);
            }
        }
    }
}
