import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.*;
import ghidra.program.model.listing.*;
import ghidra.app.cmd.disassemble.DisassembleCommand;
import java.io.*;
public class Listing extends GhidraScript {
  public void run() throws Exception {
    String[] a=getScriptArgs(); PrintWriter o=new PrintWriter(new FileWriter(a[0]));
    for(int i=1;i+1<a.length;i+=2){ Address s=toAddr(Long.parseLong(a[i],16)); int n=Integer.parseInt(a[i+1]);
      new DisassembleCommand(s,null,true).applyTo(currentProgram,monitor);
      o.println("==== "+a[i]); Address p=s;
      for(int k=0;k<n;k++){ Instruction ins=getInstructionAt(p); if(ins==null){o.println(p+" ??"); p=p.add(4); continue;}
        o.println(p+"  "+ins.toString()); p=p.add(ins.getLength()); } }
    o.close(); } }
