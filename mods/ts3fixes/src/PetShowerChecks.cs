namespace Ts3Fixes
{
    // docs/12304 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PetShowerCheck run: the pure rows of PshKeep.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=, ..." (also to ts3native.log)
        public static object PetShowerCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string all = PshLine(c, "petputupitems", kPshItemWould, kPshItemFixed, kPshItemErr, ", to the family inventory " + kPshItemFamily + "=" + c[kPshItemFamily] + ", on the ground " + kPshItemGround + "=" + c[kPshItemGround]);
                all += "\n" + PshLine(c, "petputupfree", kPshFreeWould, kPshFreeFixed, kPshFreeErr, ", frozen after a load " + kPshFreeOld + "=" + c[kPshFreeOld] + ", passes after a load " + kPshFreePass + "=" + c[kPshFreePass]);
                all += "\n" + PshLine(c, "showerwoohoowait", kPshWaitWould, kPshWaitFixed, kPshWaitErr, ", order ended " + kPshWaitEnded + "=" + c[kPshWaitEnded] + ", told to stop " + kPshWaitStop + "=" + c[kPshWaitStop]);
                return all + "\n" + PshLine(c, "showerwoohoofail", kPshFailWould, kPshFailFixed, kPshFailErr, "");
            }
            if (what != "run") return "petshower <run|result>";
            bool rows = PshKeep(0) && PshKeep(1) && !PshKeep(-1) && !PshKeep(2) && !PshKeep(5);
            return "petshower check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        static string PshLine(int[] c, string sw, int would, int done, int err, string more)
        {
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done] + ", errors " + err + "=" + c[err] + more;
            DiagLine(line);
            return line;
        }
    }
}
