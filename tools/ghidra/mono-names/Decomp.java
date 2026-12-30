// Decompile every function in [lo,hi) to one local file per function (never commit the output). Args: <out dir> <lo hex> <hi hex>
import ghidra.app.script.GhidraScript; import ghidra.app.decompiler.*; import ghidra.program.model.listing.*; import java.io.*; import java.nio.file.*;
public class Decomp extends GhidraScript { public void run() throws Exception {
 String[] a=getScriptArgs(); Path d=Paths.get(a[0]); Files.createDirectories(d); int n=0,bad=0;
 DecompInterface di=new DecompInterface(); di.openProgram(currentProgram);
 for(Function f: currentProgram.getFunctionManager().getFunctions(toAddr(a[1]),true)){
  if(f.getEntryPoint().compareTo(toAddr(a[2]))>=0) break;
  DecompileResults r=di.decompileFunction(f,60,monitor); n++;
  if(r.getDecompiledFunction()==null){bad++;continue;}
  Files.writeString(d.resolve(f.getEntryPoint().toString()+".c"),r.getDecompiledFunction().getC()); }
 println("decompiled "+n+" failed "+bad); }}
