// Decompiles functions with all our names and comments removed, one file per function, for naming from the code alone.
// Args: <outDir> <address list file> <callers per target>   Writes targets, their direct callees and up to N callers.
// Every removed name is then searched in the output: "names left 0" is the proof, a hit is printed with its file.
// Import names (Windows, D3D) stay: they are facts of the exe.
// Headless with -readOnly only: the names are deleted in memory.
// @category Sims3
import ghidra.app.decompiler.*;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Variable;
import ghidra.program.model.symbol.*;
import java.nio.file.*;
import java.util.*;
import java.util.regex.*;

public class BlindDecompile extends GhidraScript {
    @Override
    protected void run() throws Exception {
        String[] args = getScriptArgs();
        Path dir = Files.createDirectories(Path.of(args[0]));
        int maxCallers = Integer.parseInt(args[2]);
        Set<Function> todo = new LinkedHashSet<>();
        for (String s : Files.readAllLines(Path.of(args[1]))) {
            if (s.isBlank()) continue;
            var a = toAddr(Long.decode(s.trim()));
            Function f = getFunctionAt(a);
            if (f == null) { disassemble(a); f = createFunction(a, null); }
            if (f == null) { println("no function: " + s); continue; }
            todo.add(f);
        }
        for (Function f : new ArrayList<>(todo)) {
            todo.addAll(f.getCalledFunctions(monitor));
            int n = 0;
            for (Function c : f.getCallingFunctions(monitor)) if (n++ < maxCallers) todo.add(c);
        }
        Namespace global = currentProgram.getGlobalNamespace();
        Set<String> imports = new HashSet<>(), known = new HashSet<>();
        for (Function f : currentProgram.getFunctionManager().getExternalFunctions()) imports.add(f.getName());
        int thunks = 0;
        for (Function f : currentProgram.getFunctionManager().getFunctions(true)) {
            f.setComment(null);
            f.setRepeatableComment(null);
            for (Variable v : f.getAllVariables())
                if (v.getSource() == SourceType.USER_DEFINED || v.getSource() == SourceType.IMPORTED) { known.add(v.getName()); v.setName(null, SourceType.DEFAULT); }
            if (f.getSymbol().getSource() == SourceType.DEFAULT) continue;
            // A thunk with a name of its own is renamed too; without one it shows the name of its target, which this loop also removes.
            known.add(f.getName());
            Namespace ns = f.getParentNamespace();
            if (!ns.isGlobal()) known.add(ns.getName());
            if (f.isThunk()) thunks++;
            f.setName(null, SourceType.DEFAULT);
            if (!f.isThunk() && !f.getParentNamespace().isGlobal()) f.setParentNamespace(global);
        }
        List<Symbol> labels = new ArrayList<>();
        for (Symbol s : currentProgram.getSymbolTable().getAllSymbols(false))
            if (s.getSymbolType() == SymbolType.LABEL && (s.getSource() == SourceType.USER_DEFINED || s.getSource() == SourceType.IMPORTED)
                && s.getAddress().isMemoryAddress()) labels.add(s);
        for (Symbol s : labels) { known.add(s.getName()); s.delete(); }
        known.removeAll(imports);
        DecompileOptions o = new DecompileOptions();
        o.setPRECommentIncluded(false); o.setPLATECommentIncluded(false); o.setEOLCommentIncluded(false); o.setPOSTCommentIncluded(false);
        DecompInterface ifc = new DecompInterface();
        ifc.setOptions(o);
        ifc.openProgram(currentProgram);
        Pattern word = Pattern.compile("\"(?:[^\"\\\\]|\\\\.)*\"|[A-Za-z_][A-Za-z0-9_]*");
        int ok = 0, left = 0;
        for (Function f : todo) {
            if (f.isExternal()) continue;
            var r = ifc.decompileFunction(f, 60, monitor);
            if (!r.decompileCompleted()) { println("failed: " + f.getEntryPoint()); continue; }
            String c = r.getDecompiledFunction().getC(), file = f.getEntryPoint().toString().toUpperCase() + ".c";
            Set<String> hits = new TreeSet<>();
            for (Matcher m = word.matcher(c); m.find();) if (known.contains(m.group())) hits.add(m.group());
            if (!hits.isEmpty()) { left += hits.size(); println("name left in " + file + ": " + hits); }
            Files.writeString(dir.resolve(file), c);
            ok++;
        }
        println("decompiled " + ok + " of " + todo.size());
        println("removed " + known.size() + " different names (" + thunks + " on thunks); names left " + left);
    }
}
