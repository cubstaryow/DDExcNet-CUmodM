using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

// 导出程序集的 public API 列表（每行一项），供两个版本之间做 diff 找破坏性变更。
// 用法：ApiSurfaceDump <assembly> [输出文件]
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 0) { Console.Error.WriteLine("用法：ApiSurfaceDump <assembly> [out.txt]"); return 2; }
        using var assembly = AssemblyDefinition.ReadAssembly(args[0]);
        var lines = new List<string>();
        foreach (var type in assembly.MainModule.Types.SelectMany(Flatten))
        {
            if (!IsPublic(type)) continue;
            lines.Add($"T {type.FullName}");
            foreach (var field in type.Fields.Where(f => f.IsPublic))
                lines.Add($"F {type.FullName}.{field.Name} : {field.FieldType.Name}{(field.IsStatic ? " static" : "")}");
            foreach (var property in type.Properties.Where(p => p.GetMethod?.IsPublic == true || p.SetMethod?.IsPublic == true))
                lines.Add($"P {type.FullName}.{property.Name} : {property.PropertyType.Name}");
            foreach (var method in type.Methods.Where(m => m.IsPublic && !m.IsGetter && !m.IsSetter && !m.IsAddOn && !m.IsRemoveOn))
            {
                var parameters = string.Join(",", method.Parameters.Select(p => p.ParameterType.Name + (p.IsOut ? "&" : "")));
                lines.Add($"M {type.FullName}.{method.Name}({parameters}) : {method.ReturnType.Name}{(method.IsStatic ? " static" : "")}");
            }
        }

        lines.Sort(StringComparer.Ordinal);
        if (args.Length > 1) System.IO.File.WriteAllLines(args[1], lines);
        else foreach (var line in lines) Console.WriteLine(line);
        Console.Error.WriteLine($"{assembly.Name.Name} {assembly.Name.Version} / {assembly.MainModule.Mvid}: {lines.Count} 项");
        return 0;
    }

    private static IEnumerable<TypeDefinition> Flatten(TypeDefinition type)
    {
        yield return type;
        foreach (var nested in type.NestedTypes.SelectMany(Flatten)) yield return nested;
    }

    private static bool IsPublic(TypeDefinition type) =>
        type.IsPublic || type.IsNestedPublic;
}
