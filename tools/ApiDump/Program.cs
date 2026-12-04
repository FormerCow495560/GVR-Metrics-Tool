using Mono.Cecil;
using System.Text.RegularExpressions;

if (args.Length < 1)
{
    Console.WriteLine("usage: ApiDump <assembly> [regex] [--members] [--names] [--find memberRegex] [--type exactType]");
    return;
}

string path = args[0];
string filter = ".";
bool showMembers = args.Contains("--members");
bool namesOnly = args.Contains("--names");
string find = GetOpt("--find");
string exactType = GetOpt("--type");
if (args.Length > 1 && !args[1].StartsWith("--")) filter = args[1];
var re = new Regex(filter, RegexOptions.IgnoreCase | RegexOptions.Compiled);
Regex findRe = find != null ? new Regex(find, RegexOptions.IgnoreCase | RegexOptions.Compiled) : null;

var asm = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { ReadSymbols = false });
Console.WriteLine($"ASSEMBLY {asm.Name.FullName}");
foreach (var type in asm.MainModule.Types.SelectMany(Flatten).OrderBy(t => t.FullName))
{
    if (exactType != null && type.FullName != exactType) continue;
    if (findRe != null)
    {
        bool any = false;
        foreach (var f in type.Fields)
            if (findRe.IsMatch(f.Name)) { PrintHeader(type); Console.WriteLine($"  FIELD {(f.IsStatic ? "static " : "")}{f.FieldType.FullName} {f.Name}"); any = true; }
        foreach (var p in type.Properties)
            if (findRe.IsMatch(p.Name)) { PrintHeader(type); Console.WriteLine($"  PROP {p.PropertyType.FullName} {p.Name}"); any = true; }
        foreach (var m in type.Methods)
            if (findRe.IsMatch(m.Name)) { PrintHeader(type); Console.WriteLine($"  METHOD {(m.IsStatic ? "static " : "")}{m.ReturnType.FullName} {m.Name}({string.Join(", ", m.Parameters.Select(p => p.ParameterType.FullName + " " + p.Name))})"); any = true; }
        continue;
    }

    bool typeMatch = re.IsMatch(type.FullName);
    if (!typeMatch && exactType == null) continue;
    PrintHeader(type);
    if (namesOnly) continue;
    if (type.IsEnum)
    {
        foreach (var f in type.Fields.Where(f => f.IsStatic))
            Console.WriteLine($"  ENUM {f.Name} = {f.Constant}");
    }
    if (showMembers || typeMatch)
    {
        foreach (var f in type.Fields)
            Console.WriteLine($"  FIELD {(f.IsStatic ? "static " : "")}{f.FieldType.FullName} {f.Name}");
        foreach (var p in type.Properties)
            Console.WriteLine($"  PROP {p.PropertyType.FullName} {p.Name}");
        foreach (var m in type.Methods)
        {
            if (m.IsGetter || m.IsSetter || m.IsAddOn || m.IsRemoveOn) continue;
            string ps = string.Join(", ", m.Parameters.Select(p => $"{p.ParameterType.FullName} {p.Name}"));
            Console.WriteLine($"  METHOD {(m.IsStatic ? "static " : "")}{m.ReturnType.FullName} {m.Name}({ps})");
        }
    }
}

string GetOpt(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

void PrintHeader(TypeDefinition type) => Console.WriteLine($"\nTYPE {type.FullName} : {type.BaseType?.FullName}");

static IEnumerable<TypeDefinition> Flatten(TypeDefinition t)
{
    yield return t;
    foreach (var n in t.NestedTypes.SelectMany(Flatten)) yield return n;
}
