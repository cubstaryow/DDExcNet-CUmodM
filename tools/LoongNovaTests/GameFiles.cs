internal static class GameFiles
{
    private static readonly string Root = Environment.GetEnvironmentVariable("CUMOD_GAME_DIR")
        ?? @"L:\SteamLibrary\steamapps\common\Casualties Unknown";
    public static string Native => Path.Combine(Root, "CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll");
    public static string Multiplayer => Path.Combine(Root, "BepInEx/plugins/Together/CasualtiesMP.dll");
    public static string Entities => Path.Combine(Root, "BepInEx/plugins/Together/LiteEntitySystem.dll");
    public static string CoreLib
    {
        get
        {
            string direct = Path.Combine(Root, "BepInEx/plugins/CUCoreLib.dll");
            return File.Exists(direct) ? direct : Path.Combine(Root, "BepInEx/plugins/Together/CUCoreLib.dll");
        }
    }
}
