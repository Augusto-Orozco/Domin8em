using UnityEngine;

public sealed class DominoGeometry
{
    public const string LeftPointName = "ConnectionPointLeft";
    public const string RightPointName = "ConnectionPointRight";

    public Vector3 LocalLeft { get; private set; }
    public Vector3 LocalRight { get; private set; }
    public Vector3 LocalCenter => (LocalLeft + LocalRight) * 0.5f;
    public Vector3 LocalLongAxis { get; private set; }
    public Vector3 LocalFaceNormal { get; private set; }
    public Vector3 LocalWidthAxis { get; private set; }
    public Vector3 BoundsCenter { get; private set; }
    public Vector3 BoundsSize { get; private set; }
    public string Warning { get; private set; }

    public float Length => Vector3.Distance(LocalLeft, LocalRight);

    private DominoGeometry()
    {
    }

    public Vector3 GetLocalPoint(DominoEnd end)
    {
        return end == DominoEnd.Left ? LocalLeft : LocalRight;
    }

    public Vector3 GetLocalOutward(DominoEnd end)
    {
        return end == DominoEnd.Left ? -LocalLongAxis : LocalLongAxis;
    }

    public float GetHalfExtent(Vector3 localAxis, Vector3 scale)
    {
        Vector3 axis = localAxis.normalized;
        return 0.5f * (Mathf.Abs(axis.x) * BoundsSize.x * Mathf.Abs(scale.x) +
                       Mathf.Abs(axis.y) * BoundsSize.y * Mathf.Abs(scale.y) +
                       Mathf.Abs(axis.z) * BoundsSize.z * Mathf.Abs(scale.z));
    }

    public static DominoGeometry Create(Vector3 localLeft, Vector3 localRight, Vector3 boundsCenter, Vector3 boundsSize)
    {
        Vector3 longAxis = localRight - localLeft;
        if (longAxis.sqrMagnitude < 1e-6f)
        {
            throw new System.ArgumentException("Los puntos de conexión no pueden coincidir.");
        }

        longAxis.Normalize();

        Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
        float[] sizes = { boundsSize.x, boundsSize.y, boundsSize.z };
        int faceIndex = -1;
        int longestIndex = 0;
        for (int i = 0; i < 3; i++)
        {
            if (sizes[i] > sizes[longestIndex])
            {
                longestIndex = i;
            }

            if (Mathf.Abs(Vector3.Dot(axes[i], longAxis)) < 0.5f && (faceIndex < 0 || sizes[i] < sizes[faceIndex]))
            {
                faceIndex = i;
            }
        }

        Vector3 face = faceIndex >= 0 ? axes[faceIndex] : Vector3.forward;
        face = Vector3.ProjectOnPlane(face, longAxis).normalized;

        DominoGeometry geometry = new DominoGeometry
        {
            LocalLeft = localLeft,
            LocalRight = localRight,
            LocalLongAxis = longAxis,
            LocalFaceNormal = face,
            LocalWidthAxis = Vector3.Cross(face, longAxis).normalized,
            BoundsCenter = boundsCenter,
            BoundsSize = boundsSize
        };

        if (Mathf.Abs(Vector3.Dot(axes[longestIndex], longAxis)) < 0.9f)
        {
            geometry.Warning = "Los puntos de conexión no están sobre el eje más largo de la ficha " +
                               "(usa Tools > Domin8em > Dominó > Colocar puntos de conexión en el eje largo).";
        }

        return geometry;
    }

    public static bool TryCreateFromPrefab(GameObject prefab, DominoData data, out DominoGeometry geometry, out string error)
    {
        geometry = null;
        if (prefab == null)
        {
            error = "La ficha " + data + " no tiene prefab.";
            return false;
        }

        Transform root = prefab.transform;
        Transform left = FindDeep(root, LeftPointName);
        Transform right = FindDeep(root, RightPointName);
        if (left == null || right == null)
        {
            error = string.Format("El prefab '{0}' necesita hijos '{1}' y '{2}'.", prefab.name, LeftPointName, RightPointName);
            return false;
        }

        DominoConnectionPoint leftPoint = left.GetComponent<DominoConnectionPoint>();
        DominoConnectionPoint rightPoint = right.GetComponent<DominoConnectionPoint>();
        if (leftPoint == null || rightPoint == null)
        {
            error = string.Format("Los puntos de conexión de '{0}' necesitan el componente DominoConnectionPoint.", prefab.name);
            return false;
        }

        if (leftPoint.End != DominoEnd.Left || rightPoint.End != DominoEnd.Right)
        {
            error = string.Format("En '{0}' el campo End de los puntos está invertido o mal configurado.", prefab.name);
            return false;
        }

        if (DominoSetGenerator.GetCanonicalId(leftPoint.Value, rightPoint.Value) != data.Id)
        {
            error = string.Format("Los puntos de '{0}' valen {1}|{2}, que no es la ficha {3} (ni al revés).",
                prefab.name, leftPoint.Value, rightPoint.Value, data);
            return false;
        }

        if (!TryGetLocalBounds(root, out Bounds bounds))
        {
            error = string.Format("El prefab '{0}' no tiene BoxCollider ni MeshFilter para calcular su tamaño.", prefab.name);
            return false;
        }

        Vector3 localLeft = root.InverseTransformPoint(left.position);
        Vector3 localRight = root.InverseTransformPoint(right.position);
        if ((localRight - localLeft).sqrMagnitude < 1e-6f)
        {
            error = string.Format("En '{0}' los dos puntos de conexión están en la misma posición.", prefab.name);
            return false;
        }

        geometry = Create(localLeft, localRight, bounds.center, bounds.size);
        error = null;
        return true;
    }

    public static bool TryReadPointValues(GameObject prefab, out int leftValue, out int rightValue)
    {
        leftValue = -1;
        rightValue = -1;
        if (prefab == null)
        {
            return false;
        }

        Transform left = FindDeep(prefab.transform, LeftPointName);
        Transform right = FindDeep(prefab.transform, RightPointName);
        DominoConnectionPoint leftPoint = left != null ? left.GetComponent<DominoConnectionPoint>() : null;
        DominoConnectionPoint rightPoint = right != null ? right.GetComponent<DominoConnectionPoint>() : null;
        if (leftPoint == null || rightPoint == null)
        {
            return false;
        }

        leftValue = leftPoint.Value;
        rightValue = rightPoint.Value;
        return true;
    }

    private static Transform FindDeep(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName)
            {
                return child;
            }

            Transform found = FindDeep(child, childName);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private static bool TryGetLocalBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool hasBounds = false;

        BoxCollider[] boxes = root.GetComponentsInChildren<BoxCollider>(true);
        if (boxes.Length > 0)
        {
            foreach (BoxCollider box in boxes)
            {
                EncapsulateBox(root, box.transform, box.center, box.size, ref bounds, ref hasBounds);
            }

            return hasBounds;
        }

        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh != null)
            {
                Bounds meshBounds = filter.sharedMesh.bounds;
                EncapsulateBox(root, filter.transform, meshBounds.center, meshBounds.size, ref bounds, ref hasBounds);
            }
        }

        return hasBounds;
    }

    private static void EncapsulateBox(Transform root, Transform owner, Vector3 center, Vector3 size, ref Bounds bounds, ref bool hasBounds)
    {
        Vector3 half = size * 0.5f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 local = center + new Vector3(
                (corner & 1) == 0 ? -half.x : half.x,
                (corner & 2) == 0 ? -half.y : half.y,
                (corner & 4) == 0 ? -half.z : half.z);
            Vector3 rootLocal = root.InverseTransformPoint(owner.TransformPoint(local));
            if (!hasBounds)
            {
                bounds = new Bounds(rootLocal, Vector3.zero);
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(rootLocal);
            }
        }
    }
}

public static class DominoPlacementSolver
{
    public const float GroundClearance = 0.01f;

    public static Vector3 TransformPoint(Pose pose, Vector3 scale, Vector3 localPoint)
    {
        return pose.position + pose.rotation * Vector3.Scale(scale, localPoint);
    }

    public const float MaxBendAngle = 90f;

    public static Pose SolveConnected(
        Vector3 targetPoint,
        Vector3 targetOutward,
        Vector3 targetFaceNormal,
        DominoGeometry geometry,
        DominoEnd attachEnd,
        Vector3 scale,
        float bendAngle,
        float tiltAngle,
        float twistAngle)
    {
        Vector3 outward = targetOutward.normalized;
        Vector3 normal = Vector3.ProjectOnPlane(targetFaceNormal, outward);
        normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.Cross(outward, Vector3.right).normalized;

        Quaternion bend = Quaternion.AngleAxis(Mathf.Clamp(bendAngle, -MaxBendAngle, MaxBendAngle), normal);
        Vector3 side = bend * Vector3.Cross(normal, outward).normalized;
        Quaternion tilt = Quaternion.AngleAxis(Mathf.Clamp(tiltAngle, -MaxBendAngle, MaxBendAngle), side);
        Vector3 growth = tilt * bend * outward;
        Vector3 newNormal = Quaternion.AngleAxis(twistAngle, growth) * (tilt * normal);

        Quaternion localFrame = Quaternion.LookRotation(geometry.GetLocalOutward(attachEnd), geometry.LocalFaceNormal);
        Quaternion worldFrame = Quaternion.LookRotation(-growth, newNormal);
        Quaternion rotation = worldFrame * Quaternion.Inverse(localFrame);
        Vector3 position = targetPoint - rotation * Vector3.Scale(scale, geometry.GetLocalPoint(attachEnd));

        float deepest = 0f;
        Vector3 half = geometry.BoundsSize * 0.5f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 local = geometry.BoundsCenter + new Vector3(
                (corner & 1) == 0 ? -half.x : half.x,
                (corner & 2) == 0 ? -half.y : half.y,
                (corner & 4) == 0 ? -half.z : half.z);
            Vector3 world = position + rotation * Vector3.Scale(scale, local);
            deepest = Mathf.Min(deepest, Vector3.Dot(world - targetPoint, outward));
        }

        position -= outward * deepest;
        return new Pose(position, rotation);
    }

    public static Pose SolveStart(
        Vector3 groundPoint,
        Vector3 facing,
        DominoGeometry geometry,
        Vector3 scale,
        DominoStartOrientation orientation,
        float yawDegrees)
    {
        Vector3 up = Vector3.up;
        Vector3 forward = Vector3.ProjectOnPlane(facing, up);
        forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
        forward = Quaternion.AngleAxis(yawDegrees, up) * forward;

        Vector3 localUp = orientation == DominoStartOrientation.Vertical ? geometry.LocalLongAxis : geometry.LocalWidthAxis;
        Quaternion rotation = Quaternion.LookRotation(forward, up) *
                              Quaternion.Inverse(Quaternion.LookRotation(geometry.LocalFaceNormal, localUp));

        Vector3 centerOffset = rotation * Vector3.Scale(scale, geometry.BoundsCenter);
        float halfHeight = geometry.GetHalfExtent(Quaternion.Inverse(rotation) * up, scale);
        Vector3 position = groundPoint - centerOffset + up * (halfHeight + GroundClearance);
        return new Pose(position, rotation);
    }

    public static void GetWorldBox(Pose pose, DominoGeometry geometry, Vector3 scale, out Vector3 center, out Vector3 halfExtents)
    {
        center = TransformPoint(pose, scale, geometry.BoundsCenter);
        Vector3 size = Vector3.Scale(geometry.BoundsSize, scale);
        halfExtents = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f;
    }
}
