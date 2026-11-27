using System;
using UnityEngine;

[Serializable]
public struct DominoPlacementRequest
{
    public int PlayerIndex;
    public int TileId;
    public DominoPlacementMode Mode;

    public DominoEndRef Target;
    public DominoEnd AttachEnd;
    public float BendAngle;
    public float TiltAngle;
    public float TwistAngle;

    public Vector3 GroundPoint;
    public Vector3 Facing;
    public DominoStartOrientation StartOrientation;
    public float StartYaw;

    public Vector3 BuilderPosition;

    public static DominoPlacementRequest Connect(
        int player, int tileId, DominoEndRef target, DominoEnd attachEnd, float bendAngle, float tiltAngle, float twistAngle, Vector3 builderPosition)
    {
        return new DominoPlacementRequest
        {
            PlayerIndex = player,
            TileId = tileId,
            Mode = DominoPlacementMode.Connect,
            Target = target,
            AttachEnd = attachEnd,
            BendAngle = bendAngle,
            TiltAngle = tiltAngle,
            TwistAngle = twistAngle,
            BuilderPosition = builderPosition
        };
    }

    public static DominoPlacementRequest NewStructure(
        int player, int tileId, Vector3 groundPoint, Vector3 facing, DominoStartOrientation orientation, float yaw, Vector3 builderPosition)
    {
        return new DominoPlacementRequest
        {
            PlayerIndex = player,
            TileId = tileId,
            Mode = DominoPlacementMode.NewStructure,
            GroundPoint = groundPoint,
            Facing = facing,
            StartOrientation = orientation,
            StartYaw = yaw,
            BuilderPosition = builderPosition
        };
    }
}

public struct DominoPlacementResolution
{
    public DominoError Error;
    public bool HasPose;
    public Pose Pose;
    public Vector3 Scale;

    public bool IsValid => Error == DominoError.None && HasPose;
}
