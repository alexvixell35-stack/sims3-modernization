using System;
using System.Collections;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of ErrorTrapCloud.cs (docs/370 sec. 229). Self-check: tools/selftest/errortrapcloud.
    public static class ErrorTrapCloudCore
    {
        public const int kKnownVersion = 100;   // NRaas.VersionStamp.sVersion this was read against, only for the log

        // null = guard it; else the reason nothing is guarded
        public static string Refuse(bool found, int version, bool shape)
        {
            if (!found) return "not loaded";
            return shape ? null : "version " + version + " has other members";
        }

        // ObjectLookup.sRawList: type to list of references
        public static bool ListsOk(Type t)
        {
            if (!t.IsGenericType || t.GetGenericTypeDefinition() != typeof(Dictionary<,>)) return false;
            Type[] a = t.GetGenericArguments();
            return a[0] == typeof(Type) && a[1].IsGenericType && a[1].GetGenericTypeDefinition() == typeof(List<>);
        }

        // Why ErrorTrap may not delete now (null = it may). Its answer "no holder keeps this" is only true when every lot was in for
        // the whole scan: a holder on a lot that is out was never reported, and one that came in later can miss a cached answer.
        public static string Veto(bool on, bool outNow, bool outAtLoad, bool readSinceLoad)
        {
            if (!on) return null;
            if (outNow) return "lot-out";
            if (readSinceLoad) return "lot-paged-in-since-load";
            return outAtLoad ? "lot-out-at-load" : null;
        }

        // ErrorTrap's other repairs go on: clearing the references to an object that is already destroyed, unless our page-out
        // destroyed it (it comes back with its lot)
        public static bool Keep(string veto, bool destroyedObject, bool droppedByUs)
        {
            return veto != null && (!destroyedObject || droppedByUs);
        }

        // The line of one load; why null = every lot was in all the time, so ErrorTrap deleted as always
        public static string Summary(int kept, int sims, int listeners, string why)
        {
            return "errortrapcloud: load scan done, kept=" + kept + " objects=" + (kept - sims - listeners) + " sims=" + sims + " listeners=" + listeners + " reason=" + (why ?? "none");
        }

        // Adds what one read reported to ErrorTrap's lists (type to list). A list that grows is replaced by a longer copy, never
        // changed, so a scan that sleeps inside it goes on, and the next question sees the new holders.
        public static int Merge(IDictionary lists, IDictionary fresh)
        {
            int n = 0;
            foreach (DictionaryEntry e in fresh)
            {
                // the game's Dictionary throws KeyNotFoundException on a missing key here, desktop .NET answers null
                IList add = (IList)e.Value, was = lists.Contains(e.Key) ? lists[e.Key] as IList : null;
                n += add.Count;
                if (was == null) { lists[e.Key] = add; continue; }
                IList all = (IList)Activator.CreateInstance(was.GetType());
                foreach (object o in was) all.Add(o);
                foreach (object o in add) all.Add(o);
                lists[e.Key] = all;
            }
            return n;
        }
    }
}
// mutant: ["a missing mod is guarded","if (!found) return \"not loaded\";",""]
// mutant: ["an unknown version is refused","return shape ? null :","return shape && version == kKnownVersion ? null :"]
// mutant: ["lists by another key are taken","a[0] == typeof(Type) && ",""]
// mutant: ["values that are no lists are taken"," && a[1].IsGenericType && a[1].GetGenericTypeDefinition() == typeof(List<>)",""]
// mutant: ["other members are guarded","return shape ? null : \"version \" + version + \" has other members\";","return null;"]
// mutant: ["vetoes with clouding off","if (!on) return null;",""]
// mutant: ["deletes while a lot is out","if (outNow) return \"lot-out\";",""]
// mutant: ["deletes after a page-in during the scan","if (readSinceLoad) return \"lot-paged-in-since-load\";",""]
// mutant: ["forgets the lots that were out at load","return outAtLoad ? \"lot-out-at-load\" : null;","return null;"]
// mutant: ["never deletes again","return outAtLoad ? \"lot-out-at-load\" : null;","return \"lot-out-at-load\";"]
// mutant: ["stops the destroyed-object repair","return veto != null && (!destroyedObject || droppedByUs);","return veto != null;"]
// mutant: ["clears references to an object we took out","return veto != null && (!destroyedObject || droppedByUs);","return veto != null && !destroyedObject;"]
// mutant: ["grows a list the scan walks","IList all = (IList)Activator.CreateInstance(was.GetType());","IList all = was; was = new object[0];"]
// mutant: ["loses the known holders","foreach (object o in was) all.Add(o);",""]
// mutant: ["loses the new holders","foreach (object o in add) all.Add(o);",""]
// mutant: ["a type not known yet loses its holders","lists.Contains(e.Key) ? lists[e.Key] as IList : null","lists[e.Key] as IList"]
// mutant: ["counts Sims and listeners as objects","(kept - sims - listeners)","kept"]
