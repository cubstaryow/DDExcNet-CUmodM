using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

// 用 Cecil 静态核对「专服 Support 反射用到的 QoL 成员」在目标 QoL 程序集里是否还在。
// 用法：QolContractCheck <QoLUnknown.dll 路径>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 0) { Console.Error.WriteLine("用法：QolContractCheck <QoLUnknown.dll> [已核对的 MVID ...]"); return 2; }
        string path = args[0];
        using var assembly = AssemblyDefinition.ReadAssembly(path);
        var version = assembly.Name.Version;
        string? informational = assembly.CustomAttributes
            .FirstOrDefault(a => a.AttributeType.Name == "AssemblyInformationalVersionAttribute")?
            .ConstructorArguments.FirstOrDefault().Value as string;
        string mvid = assembly.MainModule.Mvid.ToString("D");

        Console.WriteLine($"目标程序集：{assembly.Name.Name} {version}" + (informational is null ? "" : $"（{informational}）"));
        Console.WriteLine($"MVID：{mvid}");
        if (args.Length > 1)
        {
            bool known = args.Skip(1).Any(a => string.Equals(a, mvid, StringComparison.OrdinalIgnoreCase));
            Console.WriteLine(known ? "构建身份：MVID 在指定名单内"
                                    : "构建身份：MVID 不在指定名单内，继续检查兼容性");
        }

        var checks = QolContracts.Inspect(assembly.MainModule).ToArray();
        foreach (var check in checks)
            Console.WriteLine($"  {(check.Found ? "OK" : "MISSING")} {check.Name}");
        int failures = checks.Count(c => !c.Found);
        Console.WriteLine(failures == 0
            ? $"PASS {checks.Length} 项 QoL 反射契约齐全"
            : $"FAIL {failures} 项缺失（共 {checks.Length} 项）");
        return failures == 0 ? 0 : 1;
    }
}
