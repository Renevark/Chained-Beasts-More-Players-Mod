// Offline il2cpp dumper for metadata v39 (Unity 6000.3) built on the LibCpp2IL that ships with BepInEx.
// Usage: RvaDump <GameAssembly.dll> <global-metadata.dat> <out.txt>
// Output: one line per type: "TYPE <fullname> : <base>", then "  F +0xOFF <fieldtype> <name>" and
// "  M 0xRVA <signature>" lines (RVA relative to image base; 0x0 = abstract/no body).
using System;
using System.IO;
using System.Linq;
using System.Text;
using AssetRipper.Primitives;
using LibCpp2IL;

class Program
{
    static int Main(string[] args)
    {
        var ver = new UnityVersion(6000, 3, 21, UnityVersionType.Final, 1);
        LibCpp2IlMain.Settings.AllowManualMetadataAndCodeRegInput = false;
        if (!LibCpp2IlMain.LoadFromFile(args[0], args[1], ver)) { Console.Error.WriteLine("load failed"); return 1; }
        var md = LibCpp2IlMain.TheMetadata!;
        var bin = LibCpp2IlMain.Binary!;
        Console.WriteLine($"metadata v{md.MetadataVersion}, {md.typeDefs.Length} types, {md.methodDefs.Length} methods");
        ulong imageBase = 0x180000000;
        var sb = new StringBuilder();
        foreach (var t in md.typeDefs)
        {
            string name;
            try { name = FullName(t); } catch { name = "?"; }
            string baseName = "";
            try { baseName = t.BaseType?.ToString() ?? ""; } catch { }
            sb.Append("TYPE ").Append(name).Append(" : ").AppendLine(baseName);
            try
            {
                var fis = t.FieldInfos;
                if (fis != null)
                    foreach (var f in fis)
                    {
                        string ft = "";
                        try { ft = f.Field.FieldType?.ToString() ?? ""; } catch { }
                        bool st = (f.Attributes & System.Reflection.FieldAttributes.Static) != 0;
                        sb.Append("  F ").Append(st ? "static " : "").Append("+0x").Append(f.FieldOffset.ToString("X"))
                          .Append(' ').Append(ft).Append(' ').AppendLine(f.Field.Name);
                    }
            }
            catch (Exception e) { sb.AppendLine("  F <err " + e.GetType().Name + ">"); }
            try
            {
                var ms = t.Methods;
                if (ms != null)
                    foreach (var m in ms)
                    {
                        ulong p = 0;
                        try { p = m.MethodPointer; } catch { }
                        ulong rva = p >= imageBase ? p - imageBase : p;
                        string sig;
                        try { sig = m.HumanReadableSignature ?? m.Name; } catch { sig = m.Name; }
                        sb.Append("  M 0x").Append(rva.ToString("X")).Append(' ').AppendLine(sig);
                    }
            }
            catch (Exception e) { sb.AppendLine("  M <err " + e.GetType().Name + ">"); }
        }
        File.WriteAllText(args[2], sb.ToString());
        return 0;
    }

    static string FullName(LibCpp2IL.Metadata.Il2CppTypeDefinition t)
    {
        var decl = t.DeclaringType;
        if (decl != null) return FullName(decl) + "/" + t.Name;
        return string.IsNullOrEmpty(t.Namespace) ? t.Name! : t.Namespace + "." + t.Name;
    }
}
