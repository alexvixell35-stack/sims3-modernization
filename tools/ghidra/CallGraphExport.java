// CallGraphExport.java - depth-2 call neighbourhood per function for the local-LLM RE pilot arm B (docs/871). Read-only.
// Args: <outFile.json> <addrListFile>   -> {"0xADDR": {"callees": [{addr,name,size,callees2:[{addr,name}]}], "callers": [{addr,name,size}]}}
// Own name is never written. Depth-2 callees are capped (12 per callee).
// @category Sims3
import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.*;
import java.nio.file.*;
import java.util.*;

public class CallGraphExport extends GhidraScript {
    static boolean known(String n) {
        return !(n.startsWith("FUN_") || n.startsWith("thunk_FUN_") || n.startsWith("SUB_") || n.startsWith("LAB_") || n.startsWith("DAT_"));
    }
    static String q(String s) { return s == null ? "null" : "\"" + s.replace("\\", "\\\\").replace("\"", "\\\"") + "\""; }
    String fn(Function f, boolean size) {
        return "{\"addr\":\"" + String.format("0x%06X", f.getEntryPoint().getOffset()) + "\",\"name\":" + q(known(f.getName()) ? f.getName() : null)
            + (size ? ",\"size\":" + f.getBody().getNumAddresses() : "");
    }
    List<Function> sorted(Collection<Function> c, Function self) {
        List<Function> l = new ArrayList<>(c); l.remove(self);
        l.sort(Comparator.comparingLong(x -> x.getEntryPoint().getOffset())); return l;
    }
    public void run() throws Exception {
        String[] a = getScriptArgs();
        StringBuilder j = new StringBuilder("{\n"); boolean first = true;
        for (String ln : Files.readAllLines(Path.of(a[1]))) {
            ln = ln.trim(); if (ln.isEmpty()) continue;
            long ent = Long.parseLong(ln.replaceFirst("^0[xX]", ""), 16);
            Function f = getFunctionAt(toAddr(ent)); if (f == null) continue;
            if (!first) j.append(",\n"); first = false;
            j.append("\"").append(String.format("0x%06X", ent)).append("\":{\"callees\":[");
            int i = 0;
            for (Function c : sorted(f.getCalledFunctions(monitor), f)) {
                if (i++ >= 16) break; if (i > 1) j.append(',');
                j.append(fn(c, true)).append(",\"callees2\":[");
                int k = 0;
                for (Function d : sorted(c.getCalledFunctions(monitor), c)) {
                    if (d == f) continue; if (k++ >= 12) break; if (k > 1) j.append(',');
                    j.append(fn(d, false)).append("}");
                }
                j.append("]}");
            }
            j.append("],\"callers\":[");
            i = 0;
            for (Function c : sorted(f.getCallingFunctions(monitor), f)) {
                if (i++ >= 16) break; if (i > 1) j.append(',');
                j.append(fn(c, true)).append("}");
            }
            j.append("]}");
        }
        j.append("\n}\n");
        Files.writeString(Path.of(a[0]), j.toString());
        println("> CallGraphExport done -> " + a[0]);
    }
}
