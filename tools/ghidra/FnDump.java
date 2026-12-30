// FnDump.java - one line per instruction for every function (local analysis input for the naming scripts; never commit the output). Read-only.
// Args: <out.tsv>   F <entry> <size> <name> <callConv>  |  <addr> <text> <refs type:to,...>
// @category Sims3
import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.*;
import ghidra.program.model.symbol.*;
import java.io.*;

public class FnDump extends GhidraScript {
    public void run() throws Exception {
        int n = 0;
        try (PrintWriter w = new PrintWriter(new BufferedWriter(new FileWriter(getScriptArgs()[0])))) {
            for (Function f : currentProgram.getFunctionManager().getFunctions(true)) {
                w.printf("F\t%x\t%d\t%s\t%s%n", f.getEntryPoint().getOffset(), f.getBody().getNumAddresses(), f.getName(), f.getCallingConventionName());
                for (Instruction i : currentProgram.getListing().getInstructions(f.getBody(), true)) {
                    StringBuilder r = new StringBuilder();
                    for (Reference x : i.getReferencesFrom()) if (x.isMemoryReference())
                        r.append(r.length() > 0 ? "," : "").append(x.getReferenceType().isCall() ? 'C' : x.getReferenceType().isFlow() ? 'J' : x.getReferenceType().isWrite() ? 'W' : 'D').append(Long.toHexString(x.getToAddress().getOffset()));
                    w.append(Long.toHexString(i.getAddress().getOffset())).append('\t').append(i.toString()).append('\t').append(r).append('\n');
                }
                n++;
            }
        }
        println("> FnDump " + n + " functions");
    }
}
