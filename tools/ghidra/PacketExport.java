// PacketExport.java - one JSON packet per function for the local-LLM RE pilot (docs/871). Read-only, deterministic.
// Args: <outDir> <addrListFile (0xADDR per line)>
// The function's OWN name is never written (blind packet); neighbours keep their non-default names.
// Packets stay on the contributor's machine (probe-out/, ignored): they hold decompiled EA code.
// @category Sims3
import ghidra.app.script.GhidraScript;
import ghidra.app.decompiler.*;
import ghidra.program.model.listing.*;
import ghidra.program.model.address.*;
import ghidra.program.model.symbol.*;
import ghidra.program.model.data.StringDataInstance;
import java.io.*;
import java.nio.file.*;
import java.util.*;
import java.util.regex.*;

public class PacketExport extends GhidraScript {
    static final int MAX_C = 11000, MAX_ASM = 6000, MAX_LIST = 24;
    static String esc(String s) {
        StringBuilder b = new StringBuilder("\"");
        for (char c : s.toCharArray()) {
            if (c == '"') b.append("\\\""); else if (c == '\\') b.append("\\\\");
            else if (c == '\n') b.append("\\n"); else if (c == '\r') {} else if (c == '\t') b.append("\\t");
            else if (c < 32) b.append(' '); else b.append(c);
        }
        return b.append('"').toString();
    }
    static boolean known(String n) {
        return !(n.startsWith("FUN_") || n.startsWith("thunk_FUN_") || n.startsWith("SUB_") || n.startsWith("LAB_") || n.startsWith("DAT_"));
    }
    String hex(long a) { return String.format("0x%06X", a); }
    String fname(Function f) { return known(f.getName()) ? f.getName() : null; }

    String fnList(Collection<Function> fs, Function self) {
        List<Function> l = new ArrayList<>(fs); l.remove(self);
        l.sort(Comparator.comparingLong(x -> x.getEntryPoint().getOffset()));
        StringBuilder b = new StringBuilder("[");
        int n = 0;
        for (Function x : l) {
            if (n++ >= MAX_LIST) break;
            if (n > 1) b.append(',');
            String nm = fname(x);
            b.append("{\"addr\":\"").append(hex(x.getEntryPoint().getOffset())).append("\",\"name\":").append(nm == null ? "null" : esc(nm)).append('}');
        }
        return b.append(']').toString();
    }

    public void run() throws Exception {
        String[] a = getScriptArgs();
        File out = new File(a[0]); out.mkdirs();
        List<Long> want = new ArrayList<>();
        for (String ln : Files.readAllLines(Path.of(a[1]))) {
            ln = ln.trim(); if (ln.isEmpty()) continue;
            if (ln.startsWith("0x") || ln.startsWith("0X")) ln = ln.substring(2);
            want.add(Long.parseLong(ln, 16));
        }
        DecompInterface d = new DecompInterface(); d.openProgram(currentProgram);
        Listing lst = currentProgram.getListing();
        Pattern off = Pattern.compile("\\[\\w+\\s*\\+\\s*(0x[0-9a-fA-F]+)\\]");
        int n = 0, skipped = 0;
        for (long ent : want) {
            Function f = getFunctionAt(toAddr(ent));
            if (f == null) { skipped++; continue; }
            DecompileResults r = d.decompileFunction(f, 60, monitor);
            if (r == null || !r.decompileCompleted() || r.getDecompiledFunction() == null) { skipped++; continue; }
            String self = f.getName();
            String selfRe = "\\b" + Pattern.quote(self) + "\\b";
            String blind = "FUN_" + String.format("%08x", ent);
            String c = r.getDecompiledFunction().getC().replaceAll(selfRe, blind);
            boolean cTrunc = c.length() > MAX_C; if (cTrunc) c = c.substring(0, MAX_C);
            StringBuilder asm = new StringBuilder(); boolean aTrunc = false;
            TreeSet<String> offs = new TreeSet<>(); LinkedHashSet<String> strs = new LinkedHashSet<>();
            int icount = 0;
            for (Instruction in : lst.getInstructions(f.getBody(), true)) {
                icount++;
                String t = in.toString().replaceAll(selfRe, blind);
                if (asm.length() < MAX_ASM) asm.append(in.getAddress()).append(' ').append(t).append('\n'); else aTrunc = true;
                Matcher m = off.matcher(t); while (m.find()) offs.add(m.group(1).toLowerCase());
                for (Reference ref : in.getReferencesFrom()) {
                    if (!ref.getReferenceType().isData()) continue;
                    Data dt = lst.getDataAt(ref.getToAddress());
                    if (dt != null && dt.hasStringValue() && strs.size() < 20) {
                        StringDataInstance si = StringDataInstance.getStringDataInstance(dt);
                        String s = si.getStringValue();
                        if (s != null && s.length() > 1) strs.add(s.length() > 120 ? s.substring(0, 120) : s);
                    }
                }
            }
            Set<Function> callers = f.getCallingFunctions(monitor), callees = f.getCalledFunctions(monitor);
            StringBuilder j = new StringBuilder("{\n");
            j.append("\"addr\":\"").append(hex(ent)).append("\",\"size\":").append(f.getBody().getNumAddresses())
             .append(",\"insn_count\":").append(icount).append(",\"truncated\":").append(cTrunc || aTrunc).append(",\n");
            j.append("\"decompiled\":").append(esc(c)).append(",\n\"disassembly\":").append(esc(asm.toString())).append(",\n");
            j.append("\"callers\":").append(fnList(callers, f)).append(",\"callees\":").append(fnList(callees, f)).append(",\n");
            j.append("\"strings\":[");
            int k = 0; for (String s : strs) { if (k++ > 0) j.append(','); j.append(esc(s)); }
            j.append("],\"struct_offsets\":[");
            k = 0; for (String s : offs) { if (k++ > 0) j.append(','); j.append(esc(s)); }
            j.append("]}\n");
            Files.writeString(Path.of(out.getPath(), hex(ent) + ".json"), j.toString());
            if ((++n % 50) == 0) println("exported " + n);
        }
        println("> PacketExport done: " + n + " packets, " + skipped + " skipped -> " + out);
    }
}
