namespace DDEN.SteamBridge
{
    public enum LobbyVisibility { FriendsOnly, InviteOnly, Public }
    internal static class LobbyPolicy
    {
        internal static string Label(LobbyVisibility mode) => mode == LobbyVisibility.InviteOnly ? DDEN.ExAPP.ExText.Get("仅限邀请") : mode == LobbyVisibility.Public ? DDEN.ExAPP.ExText.Get("公开") : DDEN.ExAPP.ExText.Get("仅限好友");
        internal static bool Allows(LobbyVisibility mode, bool member, bool friend, bool self)
            => member && !self && (mode == LobbyVisibility.FriendsOnly ? friend : mode == LobbyVisibility.InviteOnly || mode == LobbyVisibility.Public);
    }
}
