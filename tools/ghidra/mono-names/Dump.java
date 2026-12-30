// Dump every function: entry, size, body ranges, name, thunk target.
import ghidra.app.script.GhidraScript; import ghidra.program.model.listing.*; import ghidra.program.model.address.*; import java.io.*;
public class Dump extends GhidraScript { public void run() throws Exception {
 try(PrintWriter w=new PrintWriter(getScriptArgs()[0])){
 for(Function f: currentProgram.getFunctionManager().getFunctions(true)){ StringBuilder b=new StringBuilder();
  for(AddressRange r: f.getBody()) b.append(r.getMinAddress()).append('-').append(r.getMaxAddress()).append(';');
  Function t=f.getThunkedFunction(true);
  w.println(f.getEntryPoint()+"\t"+f.getBody().getNumAddresses()+"\t"+b+"\t"+f.getName()+"\t"+(t==null?"":t.getEntryPoint())+"\t"+f.getParameterCount()+"\t"+f.getCallingConventionName()); }}}}
