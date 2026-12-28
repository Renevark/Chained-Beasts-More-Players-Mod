import ghidra.app.script.GhidraScript;
import ghidra.app.decompiler.*;
import ghidra.program.model.address.*;
import ghidra.program.model.listing.*;
import ghidra.app.cmd.disassemble.DisassembleCommand;
import ghidra.app.cmd.function.CreateFunctionCmd;
import java.io.*; import java.nio.file.*;
public class DumpRva extends GhidraScript {
  public void run() throws Exception {
    String[] a=getScriptArgs(); PrintWriter o=new PrintWriter(new FileWriter(a[0]));
    java.util.List<String> L=new java.util.ArrayList<>();
    for(int i=1;i<a.length;i++) L.add(a[i]);
    for(String s:L){ Address ad=toAddr(currentProgram.getImageBase().getOffset()+Long.parseLong(s,16));
      new DisassembleCommand(ad,null,true).applyTo(currentProgram,monitor);
      if(getFunctionAt(ad)==null) new CreateFunctionCmd(ad).applyTo(currentProgram,monitor); }
    DecompInterface d=new DecompInterface(); d.openProgram(currentProgram);
    for(String s:L){ Address ad=toAddr(currentProgram.getImageBase().getOffset()+Long.parseLong(s,16)); Function f=getFunctionAt(ad);
      o.println("// ==== "+s); if(f==null){o.println("// no function");continue;}
      DecompileResults r=d.decompileFunction(f,120,monitor);
      o.println(r.decompileCompleted()?r.getDecompiledFunction().getC():"// failed "+r.getErrorMessage()); }
    o.close();
  }
}
