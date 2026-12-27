using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repro for docs/12540. The selected Sim and another Sim of his household each get one visible scratch memory in
    // empty lists. The other one's memory gets the dialog's calls: its text and Forget, both with the selected Sim, then Forget
    // again (the old notice). Both counters are compared with the visible memories. Set-up, calls, reading and clean-up are one
    // command without a yield. The line: "memorynoticesim force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const BindingFlags kMnfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kMnfWould = 120497;
        static readonly Type sMnfT = typeof(LifeEventManager), sMnfE = sMnfT.GetNestedType("LifeEvent", kMnfAll);
        static readonly FieldInfo sMnfLists = sMnfT.GetField("mLifeEvents", kMnfAll), sMnfCount = sMnfT.GetField("mCurrentNumberOfVisibleLifeEvents", kMnfAll);

        static void RegisterForceMemoryNotice() { Dispatcher.Register("memorynoticesim_force", MemoryNoticeForce); }

        static ILifeEvent MnfMemory(uint id, ActiveNodeBase.NodeSubject about)
        {
            object e = Activator.CreateInstance(sMnfE);  // no picture
            sMnfE.GetField("mId", kMnfAll).SetValue(e, id);
            sMnfE.GetField("mNodeSubject", kMnfAll).SetValue(e, about);
            sMnfE.GetField("mIsVisible", kMnfAll).SetValue(e, true);
            return (ILifeEvent)e;
        }

        // The Sim's only memory, counted.
        static void MnfGive(LifeEventManager m, ILifeEvent e)
        {
            IDictionary all = (IDictionary)Activator.CreateInstance(sMnfLists.FieldType);
            IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(sMnfE));
            list.Add(e);
            all[e.Id] = list;
            sMnfLists.SetValue(m, all);
            sMnfCount.SetValue(m, 1);
        }

        static string MnfText(uint id, ActiveNodeBase.NodeSubject about, SimDescription d)
        {
            return ActiveDreamNode.GetLocalizedName(d, about, string.Format("Gameplay/Memories/{0:x8}:Description", id), 0);
        }

        static object MemoryNoticeForce(Args a)
        {
            RequireLive();
            Sim s = PlumbBob.SelectedActor;
            SimDescription me = s != null ? s.SimDescription : null, other = null;
            if (me == null || me.LifeEventManager == null || me.Household != Household.ActiveHousehold) throw new McpException("memorynoticesim_force: no selected Sim with memories");
            foreach (SimDescription d in me.Household.SimDescriptions) if (d != me && d.LifeEventManager != null) { other = d; break; }
            if (other == null) throw new McpException("memorynoticesim_force: the household has one Sim (make_sim first)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMnfWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            // a memory about nobody whose text is not the same for the two
            ActiveNodeBase.NodeSubject about = ActiveNodeBase.NodeSubject.Create();
            uint id = 0u;
            foreach (DictionaryEntry kv in (IDictionary)sMnfT.GetField("sLookup", kMnfAll).GetValue(null))
                if (MnfText((uint)kv.Key, about, me) != MnfText((uint)kv.Key, about, other)) { id = (uint)kv.Key; break; }
            if (id == 0u) throw new McpException("memorynoticesim_force: no memory text with the Sim's name");
            LifeEventManager mine = me.LifeEventManager, his = other.LifeEventManager;
            object mineLists = sMnfLists.GetValue(mine), hisLists = sMnfLists.GetValue(his), mineCount = sMnfCount.GetValue(mine), hisCount = sMnfCount.GetValue(his);
            int w = c[kMnfWould], f = c[kMnfWould + 1], x = c[kMnfWould + 2], mine1, his1, mine2, his2, mineReal, hisReal;
            bool textMine, textHis;
            try
            {
                ILifeEvent e = MnfMemory(id, about);
                MnfGive(mine, MnfMemory(id, about));
                MnfGive(his, e);
                string text = e.GetLocalizedDescription(me);
                textMine = text == MnfText(id, about, me);
                textHis = text == MnfText(id, about, other);
                e.Forget(me);
                mine1 = (int)sMnfCount.GetValue(mine); his1 = (int)sMnfCount.GetValue(his);
                e.Forget(me);
                mine2 = (int)sMnfCount.GetValue(mine); his2 = (int)sMnfCount.GetValue(his);
                mineReal = mine.GetVisibleLifeEvents().Count; hisReal = his.GetVisibleLifeEvents().Count;
            }
            finally
            {
                sMnfLists.SetValue(mine, mineLists); sMnfLists.SetValue(his, hisLists);
                sMnfCount.SetValue(mine, mineCount); sMnfCount.SetValue(his, hisCount);
            }
            w = c[kMnfWould] - w; f = c[kMnfWould + 1] - f; x = c[kMnfWould + 2] - x;
            bool setUp = mineReal == 1 && hisReal == 0;
            bool bug = setUp && textMine && mine1 == 0 && his1 == 1 && mine2 == -1 && his2 == 1;
            bool right = setUp && textHis && mine1 == 1 && his1 == 0 && mine2 == 1 && his2 == 0;
            bool? on = ModOn("memorynoticesim");
            string verdict = x > 0 ? "NOBUG" : on != true && w == 3 && f == 0 && bug ? "BROKEN" : on == true && f == 3 && w == 0 && right ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "memorynoticesim force (switch " + (on == true ? "on" : "off") + "): text names " + (textHis ? "the owner" : textMine ? "the selected Sim" : "nobody known")
                + "; counted/visible after deleting the owner's memory: selected " + mine1 + "/" + mineReal + ", owner " + his1 + "/" + hisReal
                + "; after deleting it again: selected " + mine2 + "/" + mineReal + ", owner " + his2 + "/" + hisReal
                + "; would " + w + ", fixed " + f + ", errors " + x + "; verdict: " + verdict;
            r["would"] = w; r["fixed"] = f; r["errors"] = x;
            return r;
        }
    }
}
