import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.*;
import ghidra.program.model.listing.*;
import ghidra.program.model.symbol.SourceType;
import ghidra.app.cmd.disassemble.DisassembleCommand;
import java.io.*; import java.nio.file.*; import java.util.*;
// Setup.java <syms.txt>: each line "RVAHEX name". Disassembles, creates a function and names it.
public class Setup extends GhidraScript {
  public void run() throws Exception {
    String[] a=getScriptArgs(); List<String> lines=Files.readAllLines(Paths.get(a[0]));
    long base=currentProgram.getImageBase().getOffset(); int n=0, bad=0;
    for(String ln:lines){ String[] p=ln.split(" ",2); if(p.length<2)continue;
      Address ad=toAddr(base+Long.parseLong(p[0],16));
      try{
        new DisassembleCommand(ad,null,false).applyTo(currentProgram,monitor);
        Function f=getFunctionAt(ad);
        if(f==null) f=createFunction(ad,p[1]); else f.setName(p[1],SourceType.USER_DEFINED);
        if(f==null) bad++;
      }catch(Exception e){ bad++; }
      if(++n%10000==0) println("done "+n);
    }
    println("setup done "+n+" bad "+bad);
  }
}
