using UnityEngine;

[DisallowMultipleComponent]
public class DominoTile : MonoBehaviour
{
    private DominoManager manager;

    public DominoData Data { get; private set; }
    public DominoGeometry Geometry { get; private set; }
    public int TileId => Data != null ? Data.Id : -1;
    public int OwnerPlayer { get; private set; } = -1;
    public bool IsRegistered { get; private set; }
    public DominoConnectionPoint LeftPoint { get; private set; }
    public DominoConnectionPoint RightPoint { get; private set; }

    internal bool Initialize(DominoManager owner, DominoData data, DominoGeometry geometry, int ownerPlayer, out string error)
    {
        manager = owner;
        Data = data;
        Geometry = geometry;
        OwnerPlayer = ownerPlayer;
        LeftPoint = null;
        RightPoint = null;

        foreach (DominoConnectionPoint point in GetComponentsInChildren<DominoConnectionPoint>(true))
        {
            if (point.End == DominoEnd.Left && LeftPoint == null)
            {
                LeftPoint = point;
            }
            else if (point.End == DominoEnd.Right && RightPoint == null)
            {
                RightPoint = point;
            }
        }

        if (LeftPoint == null || RightPoint == null)
        {
            error = "La ficha " + data + " no tiene sus dos DominoConnectionPoint.";
            return false;
        }

        error = null;
        return true;
    }

    internal void MarkRegistered()
    {
        IsRegistered = true;
        RefreshPointStates();
    }

    internal void Unbind()
    {
        IsRegistered = false;
        manager = null;
    }

    public DominoConnectionPoint GetPoint(DominoEnd end)
    {
        return end == DominoEnd.Left ? LeftPoint : RightPoint;
    }

    public Vector3 GetEndWorldPosition(DominoEnd end)
    {
        return transform.TransformPoint(Geometry.GetLocalPoint(end));
    }

    public Vector3 GetEndWorldOutward(DominoEnd end)
    {
        return transform.TransformDirection(Geometry.GetLocalOutward(end)).normalized;
    }

    public Vector3 WorldFaceNormal => transform.TransformDirection(Geometry.LocalFaceNormal).normalized;

    public bool IsEndAvailable(DominoEnd end)
    {
        return IsRegistered && manager != null && manager.Match != null &&
               manager.Match.IsEndFree(new DominoEndRef(TileId, end));
    }

    public DominoStructure Structure
    {
        get
        {
            if (!IsRegistered || manager == null || manager.Match == null)
            {
                return null;
            }

            manager.Match.TryGetStructureOf(TileId, out DominoStructure structure);
            return structure;
        }
    }

    internal void RefreshPointStates()
    {
        if (LeftPoint != null)
        {
            LeftPoint.SetAvailable(IsEndAvailable(DominoEnd.Left));
        }

        if (RightPoint != null)
        {
            RightPoint.SetAvailable(IsEndAvailable(DominoEnd.Right));
        }
    }

    private void OnDestroy()
    {
        if (IsRegistered && manager != null)
        {
            manager.HandleTileDestroyed(this);
        }
    }
}
