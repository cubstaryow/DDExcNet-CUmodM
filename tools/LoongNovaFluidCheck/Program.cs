using System;
using System.IO;
using System.Linq;
using System.Reflection;

// 离线核对：Harmony 靠「参数名」绑定前缀/后缀，编译通过不等于挂得上。
// 这里用真实程序集比对每个补丁的目标方法存在性、参数名与参数类型。
internal static class Program
{
    private static readonly string Game = Environment.GetEnvironmentVariable("CUMOD_GAME_DIR") ?? @"L:\SteamLibrary\steamapps\common\Casualties Unknown";
    private static readonly string Managed = Path.Combine(Game, @"CasualtiesUnknown_Data\Managed");
    private static readonly string Core = Path.Combine(Game, @"BepInEx\core");
    private static readonly string Plugins = Path.Combine(Game, @"BepInEx\plugins");
    private static readonly string Bin = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../src/DDEN.LoongNova/bin/Release"));

    private static int _fails;
    private static int _checks;

    private static int Main(string[] args)
    {
        string bin = args != null && args.Length > 0 ? args[0] : Bin;
        AppDomain.CurrentDomain.AssemblyResolve += (_, resolveArgs) =>
        {
            string name = new AssemblyName(resolveArgs.Name).Name + ".dll";
            foreach (string dir in new[] { bin, Managed, Core, Plugins, Path.Combine(Plugins, "Together") })
            {
                string path = Path.Combine(dir, name);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };

        Assembly game = Assembly.LoadFrom(Path.Combine(Managed, "Assembly-CSharp.dll"));
        Assembly ours = Assembly.LoadFrom(Path.Combine(bin, "DDEN.LoongNova.dll"));

        Check(game, ours, "Body", "CombineLiquids", "DDEN.LoongNova.FluidTransferPatches+Pour", "Prefix", "wat1", "wat2", "amt");
        Check(game, ours, "WaterContainerItem", "Drink", "DDEN.LoongNova.FluidTransferPatches+Drink", "Prefix", "body", "amount", "sound");
        Check(game, ours, "WaterContainerItem", "ApplyToLimb", "DDEN.LoongNova.FluidTransferPatches+ApplyToLimb", "Prefix", "limb", "amount");
        Check(game, ours, "WaterContainerItem", "Inject", "DDEN.LoongNova.FluidTransferPatches+Inject", "Prefix", "limb", "amount");
        Check(game, ours, "WaterContainerItem", "CalculateDrain", "DDEN.LoongNova.FluidTransferPatches+DrainSelectedSlot", "Postfix", "amount");
        Check(game, ours, "Item", "get_totalWeight", "DDEN.LoongNova.FluidTransferPatches+Weight", "Postfix");
        Check(game, ours, "ItemInfo", "ActuallyUsableOnLimb", "DDEN.LoongNova.FluidTransferPatches+WoundUsable", "Prefix", "item");
        Check(game, ours, "PlayerCamera", "HandleWhileDragging", "DDEN.LoongNova.FluidSlotScroll", "Postfix", "uiCasts");
        Check(game, ours, "PlayerCamera", "HandleWhileDragging", "DDEN.LoongNova.FluidDrainSync+DragScope", "Prefix", "uiCasts");
        Check(game, ours, "WaterContainerItem", "Drain", "DDEN.LoongNova.FluidDrainSync+TrackDrain", "Prefix", "toRemove");
        Check(game, ours, "WaterContainerItem", "Drain", "DDEN.LoongNova.FluidDrainSync+TrackDrain", "Postfix", "toRemove");
        CheckNativeDrain(ours);
        Check(game, ours, "LiquidTransfer", "Update", "DDEN.LoongNova.FluidVisualPatches+TransferBarColor", "Postfix");
        Check(game, ours, "PlayerCamera", "ItemHoverDescription", "DDEN.LoongNova.FluidVisualPatches+SlotLine", "Postfix", "item");

        Console.WriteLine(_fails == 0 ? $"PASS {_checks}/{_checks}" : $"FAIL {_fails}/{_checks}");
        return _fails == 0 ? 0 : 1;
    }

    private static void Check(Assembly game, Assembly ours, string gameType, string gameMethod,
        string patchType, string patchMethod, params string[] expected)
    {
        _checks++;
        Type target = game.GetType(gameType, false);
        if (target == null) { Fail($"{gameType} 不存在"); return; }
        MethodInfo method = target.GetMethod(gameMethod, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
        if (method == null) { Fail($"{gameType}.{gameMethod} 不存在"); return; }

        string[] names = method.GetParameters().Select(p => p.Name).ToArray();
        if (names.Length != expected.Length || !names.SequenceEqual(expected))
        {
            Fail($"{gameType}.{gameMethod} 参数名 [{string.Join(",", names)}] ≠ 期望 [{string.Join(",", expected)}]");
            return;
        }

        Type patcher = ours.GetType(patchType, false);
        if (patcher == null) { Fail($"{patchType} 不存在"); return; }
        bool annotated = patcher.GetCustomAttributesData().Any(a => a.AttributeType.Name == "HarmonyPatch");
        if (!annotated) Fail($"{patchType} 缺少 [HarmonyPatch]");

        MethodInfo patch = patcher.GetMethod(patchMethod, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
        if (patch == null) { Fail($"{patchType}.{patchMethod} 不存在"); return; }
        if (!patch.GetCustomAttributesData().Any(a => a.AttributeType.Name.EndsWith("Prefix") || a.AttributeType.Name.EndsWith("Postfix")))
            Fail($"{patchType}.{patchMethod} 缺少 [HarmonyPrefix]/[HarmonyPostfix]");

        foreach (ParameterInfo parameter in patch.GetParameters())
        {
            if (parameter.Name == null) { Fail($"{patchType}.{patchMethod} 有匿名参数"); continue; }
            if (parameter.Name.StartsWith("__") || parameter.Name.StartsWith("___")) continue;
            ParameterInfo targetParameter = method.GetParameters().FirstOrDefault(p => p.Name == parameter.Name);
            if (targetParameter == null)
            {
                Fail($"{patchType}.{patchMethod} 的参数 '{parameter.Name}' 在 {gameType}.{gameMethod} 上不存在");
                continue;
            }
            if (targetParameter.ParameterType != parameter.ParameterType)
                Fail($"{patchType}.{patchMethod}.{parameter.Name} 类型 {parameter.ParameterType.Name} ≠ 目标 {targetParameter.ParameterType.Name}");
        }
    }

    /// <summary>
    /// 储罐倒空靠反射去挂 Together 的原生累计结算接收器；类型名/方法名写错时编译仍然通过，
    /// 运行时只会静默退化成「不能倒空」。这里用真实 CasualtiesMP 反查同名的接收器。
    /// </summary>
    private static void CheckNativeDrain(Assembly ours)
    {
        _checks++;
        string path = Path.Combine(Plugins, "Together", "CasualtiesMP.dll");
        if (!File.Exists(path)) { Console.WriteLine("SKIP 未找到 CasualtiesMP.dll，跳过原生倒空接收器核对"); _checks--; return; }
        Type drainSync = ours.GetType("DDEN.LoongNova.FluidDrainSync", false);
        if (drainSync == null) { Fail("DDEN.LoongNova.FluidDrainSync 不存在"); return; }
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        string typeName = drainSync.GetField("ReceiverType", flags)?.GetRawConstantValue() as string;
        string methodName = drainSync.GetField("ReceiverMethod", flags)?.GetRawConstantValue() as string;
        if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(methodName)) { Fail("FluidDrainSync 缺少接收器常量"); return; }

        Assembly together = Assembly.LoadFrom(path);
        Type receiverType = together.GetType(typeName, false);
        if (receiverType == null) { Fail($"{typeName} 在 CasualtiesMP 中不存在"); return; }
        MethodInfo receiver = receiverType.GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static);
        if (receiver == null) { Fail($"{typeName}.{methodName} 不存在"); return; }
        if (receiver.GetParameters().Length != 2)
            Fail($"{typeName}.{methodName} 参数数量 {receiver.GetParameters().Length} ≠ 2");

        foreach (string hook in new[] { "BeginNative", "EndNative" })
        {
            MethodInfo method = drainSync.GetMethod(hook, BindingFlags.NonPublic | flags);
            if (method == null) { Fail($"FluidDrainSync.{hook} 不存在"); continue; }
            if (method.GetParameters().Length != 0 || method.ReturnType != typeof(void))
                Fail($"FluidDrainSync.{hook} 必须是无形参的 void 方法");
        }
    }

    private static void Fail(string message)
    {
        _fails++;
        Console.WriteLine("FAIL " + message);
    }
}
