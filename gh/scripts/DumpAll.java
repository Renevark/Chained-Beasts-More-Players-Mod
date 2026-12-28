import ghidra.app.script.GhidraScript;
import ghidra.app.decompiler.*;
import ghidra.app.decompiler.parallel.*;
import ghidra.program.model.address.*;
import ghidra.program.model.listing.*;
import ghidra.app.cmd.disassemble.DisassembleCommand;
import ghidra.app.cmd.function.CreateFunctionCmd;
import ghidra.util.task.TaskMonitor;
import java.io.*; import java.nio.file.*; import java.util.*;
// args: <list file: rva TAB file TAB label> <out dir> <index file>. One .c per file name, plus "rva file:line label" index.
public class DumpAll extends GhidraScript {
  public void run() throws Exception {
    String[] a=getScriptArgs();
    List<String[]> rows=new ArrayList<>();
    for(String l:Files.readAllLines(Paths.get(a[0]))){ String[] p=l.split("\t",3); if(p.length==3) rows.add(p); }
    long base=currentProgram.getImageBase().getOffset();
    Map<Address,String[]> byAddr=new LinkedHashMap<>(); List<Function> fs=new ArrayList<>();
    for(String[] r:rows){ Address ad=toAddr(base+Long.parseLong(r[0],16));
      if(getFunctionAt(ad)==null){ new DisassembleCommand(ad,null,true).applyTo(currentProgram,monitor); new CreateFunctionCmd(ad).applyTo(currentProgram,monitor); }
      Function f=getFunctionAt(ad); byAddr.put(ad,r); if(f!=null) fs.add(f); }
    println("decompiling "+fs.size()+" of "+rows.size());
    DecompilerCallback<Object[]> cb=new DecompilerCallback<Object[]>(currentProgram,new DecompileConfigurer(){
      public void configure(DecompInterface d){ d.toggleCCode(true); d.toggleSyntaxTree(false); d.setSimplificationStyle("decompile"); }}){
      public Object[] process(DecompileResults r,TaskMonitor m){ Function f=r.getFunction();
        return new Object[]{f.getEntryPoint(), r.decompileCompleted()?r.getDecompiledFunction().getC():"// failed "+r.getErrorMessage()+"\n"}; } };
    cb.setTimeout(90);
    List<Object[]> res=ParallelDecompiler.decompileFunctions(cb,fs,monitor); cb.dispose();
    Map<Address,String> code=new HashMap<>(); for(Object[] o:res) if(o!=null) code.put((Address)o[0],(String)o[1]);
    Path dir=Paths.get(a[1]); Files.createDirectories(dir);
    Map<String,StringBuilder> files=new LinkedHashMap<>(); Map<String,Integer> lineNo=new HashMap<>();
    PrintWriter idx=new PrintWriter(new FileWriter(a[2]));
    for(Map.Entry<Address,String[]> e:byAddr.entrySet()){ String[] r=e.getValue(); String c=code.get(e.getKey()); if(c==null) c="// no function\n";
      StringBuilder sb=files.computeIfAbsent(r[1],k->new StringBuilder()); int ln=lineNo.getOrDefault(r[1],1);
      String block="// ==== "+r[0]+" "+r[2]+"\n"+c.replace("\r","")+"\n"; sb.append(block);
      idx.println(r[0]+"\t"+r[1]+".c:"+ln+"\t"+r[2]);
      int n=0; for(int i=0;i<block.length();i++) if(block.charAt(i)=='\n') n++; lineNo.put(r[1],ln+n); }
    idx.close();
    for(Map.Entry<String,StringBuilder> e:files.entrySet()) Files.writeString(dir.resolve(e.getKey()+".c"),e.getValue().toString());
    println("wrote "+files.size()+" files");
  }
}
