using UnityEngine;

public interface IDominoNetworkBridge
{
    bool HasAuthority { get; }

    void RequestPlacement(DominoPlacementRequest request);
    void RequestDraw(int player);
    void ReportTileDestroyed(int tileId);
    void ReportKill(int killer, int victim);
    void ReportTimeUp();
}

public interface IDominoAvatar
{
    bool IsLocalAvatar { get; }
}

public static class DominoNetwork
{
    public static IDominoNetworkBridge Bridge { get; set; }

    public static bool IsOnline => Bridge != null;

    public static bool HasAuthority => Bridge == null || Bridge.HasAuthority;

    public static bool IsRemoteAvatar(Component component)
    {
        IDominoAvatar avatar = component.GetComponentInParent<IDominoAvatar>();
        return avatar != null && !avatar.IsLocalAvatar;
    }
}
