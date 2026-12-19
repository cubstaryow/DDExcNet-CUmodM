namespace CUCharacterLib
{
    /// <summary>
    /// Local run identity, independent from the menu selection. Survives body recreation
    /// (Together rebuilds client bodies after joining a world) and is restored from CCL saves.
    /// </summary>
    internal static class CharacterSession
    {
        internal static string LocalId;

        internal static void Clear()
        {
            LocalId = null;
        }
    }
}
