namespace DDEN.UnitListMgr
{
    /// <summary>Reserved extension point. No player-state writes are implemented by this module.</summary>
    public interface IPlayerStateEditor
    {
        string Id { get; }
        string DisplayName { get; }
        bool CanEdit(Body player);
        void Draw(UnityEngine.Rect area, Body player);
    }
}
