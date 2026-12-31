// Harness only (queue clouded-other-r-1228): a role Sim for the other-Sims role repros. Refuses household and selectable Sims.
using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    public static partial class Handlers
    {
        static void RegisterOsRole() { Dispatcher.Register("os_role", OsRole); }

        // os_role {do: "place", lot: hex, role: offhours (default) | staff | paparazzi | tourist | deer | raccoon, skip: "hex,hex" (refused candidates), strip: true (things EA does not give again are taken away)} | {do: "state" | "give", id: hex}
        static object OsRole(Args a)
        {
            RequireLive();
            string what = a.Str("do");
            SimDescription d = what == "place" ? OsRolePlace(Convert.ToUInt64(a.Str("lot"), 16), a.Str("role", "offhours"), a.Str("skip", "")) : OsRoleById(Convert.ToUInt64(a.Str("id"), 16));
            Sim s = d.CreatedSim;
            if (OsRoleProtected(d)) throw new McpException("os_role: household or selectable Sim");
            // in a played town most role Sims carry a book, a camera or an umbrella, and the product keeps such a Sim
            if (what == "place" && a.Bool("strip", false) && s != null && s.Inventory != null)
                foreach (IGameObject o in s.Inventory.FindAll<IGameObject>(false)) if (!(o is IPhone) && !(o is Sims3.Gameplay.Rewards.Diploma) && s.Inventory.TryToRemove(o)) o.Destroy();
            if (what == "give")
            {
                if (s == null || s.Inventory == null) throw new McpException("os_role: no body");
                // two phones = one more than EA gives, so the rule must say "carries items"
                for (int n = OsRolePhones(s); n < 2; n++)
                    if (!s.Inventory.TryToAdd(GlobalFunctions.CreateObjectOutOfWorld("PhoneCell") as Sims3.Gameplay.Abstracts.GameObject)) throw new McpException("os_role: phone refused");
            }
            Dictionary<string, object> r = Util.Obj();
            r["id"] = d.SimDescriptionId.ToString("X");
            r["name"] = d.FullName;
            r["age"] = d.Age.ToString();
            r["role"] = d.AssignedRole == null ? "none" : d.AssignedRole.Type.ToString();
            r["body"] = s != null && !s.HasBeenDestroyed;
            r["lot"] = s != null && s.LotCurrent != null ? s.LotCurrent.LotId.ToString("X") : "none";
            List<string> items = new List<string>();
            bool birthday = false;
            if (s != null && !s.HasBeenDestroyed)
            {
                if (s.Inventory != null)
                    foreach (IGameObject o in s.Inventory.FindAll<IGameObject>(false)) items.Add(o is IPhone ? "Phone" : o.GetType().Name);   // EA picks the phone type anew
                if (s.InteractionQueue != null)
                    foreach (InteractionInstance q in s.InteractionQueue.InteractionList) birthday |= q is Sims3.Gameplay.ActorSystems.AgeUp;
            }
            items.Sort(StringComparer.Ordinal);
            r["items"] = items.Count == 0 ? "no-items" : string.Join(",", items.ToArray());
            r["birthday"] = birthday;
            return r;
        }

        static bool OsRoleProtected(SimDescription d)
        {
            return d.Household == null || d.Household == Household.ActiveHousehold || (d.CreatedSim != null && d.CreatedSim.IsSelectable);
        }

        static int OsRolePhones(Sim s)
        {
            int n = 0;
            foreach (IGameObject o in s.Inventory.FindAll<IGameObject>(false)) if (o is IPhone) n++;
            return n;
        }

        static SimDescription OsRoleById(ulong id)
        {
            foreach (Household h in Household.sHouseholdList)
                if (h != null)
                    foreach (SimDescription d in h.AllSimDescriptions)
                        if (d != null && d.SimDescriptionId == id) return d;
            throw new McpException("os_role: no Sim " + id.ToString("X"));
        }

        // offhours: a young adult or adult with a role whose hours are not now; staff: the same without paparazzi; paparazzi: the same, only those;
        // tourist: any hour; deer, raccoon: an inactive wild animal. A type on ts3fixes' hold list is never picked. Gets a body on the lot
        static SimDescription OsRolePlace(ulong lotId, string kind, string skip)
        {
            if (Array.IndexOf(new string[] { "offhours", "staff", "paparazzi", "tourist", "deer", "raccoon" }, kind) < 0) throw new McpException("os_role: unknown role " + kind);
            Lot lot = LotManager.GetLot(lotId);
            if (lot == null || lot.IsWorldLot) throw new McpException("hollow: os_role: no lot " + lotId.ToString("X"));
            Type ins = FindType("Ts3Fixes.Instantiator");
            System.Reflection.FieldInfo f = ins == null ? null : ins.GetField("kCloudedOtherSimsHold");
            string hold = "," + (f == null ? "" : ((string)f.GetValue(null) ?? "").Replace(" ", "")).ToLowerInvariant() + ",";
            bool held = false, animal = kind == "deer" || kind == "raccoon";
            string skipped = "," + skip.ToUpperInvariant() + ",";
            int roles = 0, age = 0, duty = 0, fit = 0, refused = 0, onHold = 0, noBody = 0;
            foreach (Household h in Household.sHouseholdList)
                if (h != null)
                    foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        if (d == null || OsRoleProtected(d)) continue;
                        Role role = d.AssignedRole;
                        if (role == null || role.Data == null) continue;
                        roles++;
                        if (animal ? !(kind == "deer" ? role is Deer : role is Raccoon) || role.IsActive
                                   : role is NPCAnimal || !d.IsHuman) continue;
                        if (!animal && !d.YoungAdult && !d.Adult) { age++; continue; }
                        bool tourist = role.Type == Role.RoleType.Tourist, pap = role.Type == Role.RoleType.Paparazzi;
                        if (kind == "tourist") { if (!tourist) continue; }
                        else if (!animal)
                        {
                            if (tourist || role.Type == Role.RoleType.Explorer || role.Type == Role.RoleType.Pianist || role.Type == Role.RoleType.TimeTraveler) continue;
                            if (role.IsActive || role.Data.IsValidTimeForRole()) { duty++; continue; }
                            if ((kind == "staff" && pap) || (kind == "paparazzi" && !pap)) continue;
                        }
                        string type = animal || tourist || pap ? role.Type.ToString() : "staff";
                        if (hold.Contains("," + type.ToLowerInvariant() + ",") || (type == "staff" && hold.Contains(",staff." + role.Type.ToString().ToLowerInvariant() + ","))) { held = true; onHold++; continue; }
                        fit++;
                        if (skipped.Contains("," + d.SimDescriptionId.ToString("X") + ",")) { refused++; continue; }
                        Vector3 p = lot.GetRandomPosition(true, true, TerrainType.LotTerrain | TerrainType.LotFloor);
                        if (d.CreatedSim == null) d.Instantiate(p);
                        else { d.CreatedSim.InteractionQueue.CancelAllInteractions(); d.CreatedSim.SetPosition(p); }
                        if (d.CreatedSim != null) return d;
                        noBody++;
                    }
            throw new McpException("hollow: os_role: " + (held ? "only held role types for " : "no Sim for ") + kind +
                " (hour " + SimClock.HoursPassedOfDay.ToString("F1") + ", role Sims " + roles + ", other age " + age + ", on duty " + duty + ", of this kind " + (fit + onHold) + ", held " + onHold + ", refused before " + refused + ", no body " + noBody + ")");
        }
    }
}
