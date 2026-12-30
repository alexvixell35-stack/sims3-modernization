// FnFacts.java - one tab-separated line per function for the subsystem map (docs/1047; facts only, no code). Read-only.
// Args: <outFile.tsv>
// Columns: entry, size, instructions, calls (targets, "*n" when repeated), indirect calls, data refs outside .text, strings (first 6, 80 chars), thunk
// @category Sims3
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.*;
import ghidra.program.model.data.*;
import ghidra.program.model.listing.*;
import ghidra.program.model.mem.*;
import ghidra.program.model.symbol.*;
import java.io.*;
import java.util.*;

public class FnFacts extends GhidraScript {
    public void run() throws Exception {
        try (PrintWriter w = new PrintWriter(getScriptArgs()[0], "UTF-8")) {
            for (MemoryBlock b : currentProgram.getMemory().getBlocks())
                w.println("#block\t" + b.getName() + "\t" + b.getStart() + "\t" + b.getEnd() + "\t" + (b.isExecute() ? "x" : "-"));
            Listing l = currentProgram.getListing();
            FunctionManager fm = currentProgram.getFunctionManager();
            for (Function f : fm.getFunctions(true)) {
                if (f.isExternal()) continue;
                TreeMap<String, Integer> calls = new TreeMap<>(); TreeSet<String> data = new TreeSet<>(); LinkedHashSet<String> strs = new LinkedHashSet<>();
                int n = 0, ind = 0;
                InstructionIterator it = l.getInstructions(f.getBody(), true);
                while (it.hasNext()) {
                    Instruction i = it.next(); n++;
                    boolean direct = false;
                    for (Reference r : i.getReferencesFrom()) {
                        Address t = r.getToAddress();
                        if (t.isExternalAddress()) {
                            if (r.getReferenceType().isCall()) { Symbol s = getSymbolAt(t); calls.merge("ext:" + (s == null ? "?" : s.getName()), 1, Integer::sum); direct = true; }
                            continue;
                        }
                        if (!t.isMemoryAddress()) continue;
                        Function g = fm.getFunctionAt(t);
                        if (r.getReferenceType().isCall() || (r.getReferenceType().isJump() && g != null && g != f)) {
                            if (g != null) { direct = true; calls.merge(t.toString(), 1, Integer::sum); }
                            continue;
                        }
                        MemoryBlock b = getMemoryBlock(t);
                        if (b == null) continue;
                        if (b.isExecute()) { if (g != null) calls.merge("p" + t, 1, Integer::sum); continue; }
                        data.add(t.toString());
                        if (strs.size() < 6) { Data d = l.getDataAt(t);
                            if (d != null && d.hasStringValue() && d.getLength() > 4) { String s = String.valueOf(d.getValue()).replaceAll("[\\t\\r\\n]", " "); strs.add(s.length() > 80 ? s.substring(0, 80) : s); } }
                    }
                    if (i.getFlowType().isCall() && !direct) ind++;
                }
                StringBuilder c = new StringBuilder();
                for (var e : calls.entrySet()) c.append(c.length() > 0 ? " " : "").append(e.getKey().replace(' ', '_')).append(e.getValue() > 1 ? "*" + e.getValue() : "");
                w.println(f.getEntryPoint() + "\t" + f.getBody().getNumAddresses() + "\t" + n + "\t" + c + "\t" + ind + "\t" + String.join(" ", data) + "\t" + String.join("|", strs) + "\t" + (f.isThunk() ? "thunk" : ""));
            }
        }
        println("FnFacts done");
    }
}
