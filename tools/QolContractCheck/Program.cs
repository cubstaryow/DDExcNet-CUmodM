using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

// 用 Cecil 静态核对「专服 Support 反射用到的 QoL 成员」在目标 QoL 程序集里是否还在。
// 用法：QolContractCheck <QoLUnknown.dll 路径>
internal static class Program
{
    private sealed record Requirement(string Type, string Member, bool IsMethod);

    private static readonly Requirement[] Required =
    {
        new("QoL_Unknown.SaveSaveMenuPatcher", "RefreshSlots", true),
        new("QoL_Unknown.SaveSaveMenuPatcher", "DoSaveCore", true),
        new("QoL_Unknown.SaveSaveMenuPatcher", "DoLoadCore", true),
        new("QoL_Unknown.MultiplayerSaveBundle", "StageSingleplayerSlotAsHostBundle", true),
        new("QoL_Unknown.MultiplayerCompat", "TryGetExpectedHostPersistentPlayerId", true),
        new("QoL_Unknown.MultiplayerCompat", "TeleportClientsToHostAfterDelay", true),
        new("QoL_Unknown.MultiplayerCompat", "TryTeleportClientsToHost", true),
        new("QoL_Unknown.MultiplayerCompat", "TryCaptureHostWorldgenState", true),
        new("QoL_Unknown.TimerMenuPatcher", "GetIGT", true),
        new("QoL_Unknown.TimerMenuPatcher", "GetRTA", true),
        new("QoL_Unknown.ModManagementSettings", "CaptureLoadedMods", true),
        new("QoL_Unknown.SeedManager", "InputString", false),
        new("QoL_Unknown.SeedManager", "CurrentSeed", false),
        new("QoL_Unknown.SeedManager", "SeedFormatVersion", false),
        new("QoL_Unknown.SaveSystemPatcher", "LoadedFromMenu", false),
    };

    private static int Main(string[] args)
    {
        if (args.Length == 0) { Console.Error.WriteLine("用法：QolContractCheck <QoLUnknown.dll> [已核对的 MVID ...]"); return 2; }
        string path = args[0];
        using var assembly = AssemblyDefinition.ReadAssembly(path);
        var version = assembly.Name.Version;
        string informational = assembly.CustomAttributes
            .FirstOrDefault(a => a.AttributeType.Name == "AssemblyInformationalVersionAttribute")?
            .ConstructorArguments.FirstOrDefault().Value as string;
        string mvid = assembly.MainModule.Mvid.ToString("D");

        Console.WriteLine($"目标程序集：{assembly.Name.Name} {version}" + (informational is null ? "" : $"（{informational}）"));
        Console.WriteLine($"MVID：{mvid}");
        if (args.Length > 1)
        {
            bool known = args.Skip(1).Any(a => string.Equals(a, mvid, StringComparison.OrdinalIgnoreCase));
            Console.WriteLine(known ? "构建身份：已核对（MVID 在名单内，专服适配会启用）"
                                    : "构建身份：未核对（反射契约可能齐全，但运行时会被构建身份闸门拦下）");
        }

        var types = assembly.MainModule.Types.ToDictionary(t => t.FullName, StringComparer.Ordinal);
        int failures = 0;
        foreach (var requirement in Required)
        {
            if (!types.TryGetValue(requirement.Type, out var type))
            {
                Console.WriteLine($"  MISSING 类型 {requirement.Type}");
                failures++;
                continue;
            }

            bool found = requirement.IsMethod
                ? type.Methods.Any(m => m.Name == requirement.Member)
                : type.Fields.Any(f => f.Name == requirement.Member) || type.Properties.Any(p => p.Name == requirement.Member);
            if (!found) failures++;
            Console.WriteLine($"  {(found ? "OK     " : "MISSING")} {requirement.Type}.{requirement.Member}" +
                              (requirement.IsMethod ? "()" : ""));
        }

        Console.WriteLine(failures == 0
            ? $"PASS {Required.Length} 项 QoL 反射契约齐全"
            : $"FAIL {failures} 项缺失（共 {Required.Length} 项）");
        return failures == 0 ? 0 : 1;
    }
}
