namespace Ts3Fixes
{
    // Game-independent rule of juicepongslave (JuicePongSlave.cs, docs/2144). Self-check: tools/selftest/juicepongslave.
    public static class JuicePongSlaveCore
    {
        // After the master's PlayJuicePong.Cleanup: true = take the partner (Slave) off the table's use list. Only the master
        // adds the partner; only the partner's own interaction removes it. With no partner interaction on this table left in
        // the partner's queue, nothing else ever will.
        // mutant: ["off acts","if (!on || !isMaster) return false;","if (!isMaster) return false;"]
        // mutant: ["partner live","return slaveInUseList && !slaveHasTableInteraction;","return slaveInUseList;"]
        public static bool Remove(bool on, bool isMaster, bool slaveInUseList, bool slaveHasTableInteraction)
        {
            if (!on || !isMaster) return false;
            return slaveInUseList && !slaveHasTableInteraction;
        }
    }
}
