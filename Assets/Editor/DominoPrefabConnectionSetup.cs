using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

internal static class DominoPrefabConnectionSetup
{
    private const string PrefabFolder = "Assets/Resources/Prefabs/Domino";
    private const string SetAssetFolder = "Assets/Resources/Data";
    private const string SetAssetPath = SetAssetFolder + "/DominoSetDoubleSix.asset";
    private const string MenuRoot = "Tools/Domin8em/Dominó/";

    [MenuItem(MenuRoot + "1. Validar prefabs (solo lectura)", priority = 1)]
    private static void ValidatePrefabs()
    {
        StringBuilder report = new StringBuilder("Validación de prefabs de dominó\n");
        int valid = 0;
        int problems = 0;
        HashSet<string> seen = new HashSet<string>();

        foreach (string path in FindDominoPrefabs())
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            DominoSetGenerator.TryParsePrefabName(prefab.name, out int left, out int right);
            seen.Add(Mathf.Min(left, right) + "_" + Mathf.Max(left, right));
            List<string> issues = new List<string>();

            Collider collider = prefab.GetComponentInChildren<Collider>(true);
            Rigidbody body = prefab.GetComponentInChildren<Rigidbody>(true);
            if (collider == null)
            {
                issues.Add("sin Collider");
            }

            if (body != null && !body.isKinematic)
            {
                issues.Add("Rigidbody no cinemático (caerá por gravedad; DominoManager lo fuerza si 'Force Kinematic' está activo)");
            }

            DominoData data = new DominoData(DominoSetGenerator.GetCanonicalId(left, right), left, right, prefab);
            if (DominoGeometry.TryCreateFromPrefab(prefab, data, out DominoGeometry geometry, out string error))
            {
                if (!string.IsNullOrEmpty(geometry.Warning))
                {
                    issues.Add("puntos fuera del eje largo");
                }
            }
            else
            {
                issues.Add(error);
            }

            string bounds = geometry != null
                ? string.Format("caja {0} | eje largo {1} | cara {2}", geometry.BoundsSize, geometry.LocalLongAxis, geometry.LocalFaceNormal)
                : "sin geometría";
            report.AppendFormat("{0} {1}: collider={2}, rigidbody={3}, escala={4}, {5}{6}\n",
                issues.Count == 0 ? "OK " : "!! ",
                prefab.name,
                collider != null ? collider.GetType().Name : "no",
                body != null ? (body.isKinematic ? "cinemático" : "dinámico") : "no",
                prefab.transform.localScale,
                bounds,
                issues.Count > 0 ? " -> " + string.Join("; ", issues) : string.Empty);

            if (issues.Count == 0)
            {
                valid++;
            }
            else
            {
                problems++;
            }
        }

        foreach (Vector2Int pair in DominoSetGenerator.GetCanonicalPairs())
        {
            if (!seen.Contains(pair.x + "_" + pair.y))
            {
                report.AppendFormat("!! Falta el prefab de la ficha {0}|{1}\n", pair.x, pair.y);
                problems++;
            }
        }

        report.AppendFormat("Resultado: {0} correctos, {1} con problemas.", valid, problems);
        if (problems > 0)
        {
            Debug.LogWarning(report.ToString());
        }
        else
        {
            Debug.Log(report.ToString());
        }
    }

    [MenuItem(MenuRoot + "2. Colocar puntos de conexión en el eje largo", priority = 2)]
    private static void PlacePointsOnLongAxis()
    {
        if (!EditorUtility.DisplayDialog(
                "Colocar puntos de conexión",
                "Se moverán ConnectionPointLeft y ConnectionPointRight de cada prefab a los extremos del EJE MÁS LARGO " +
                "de su BoxCollider (Left en el extremo positivo, Right en el negativo) y se fijarán sus valores según el nombre " +
                "del prefab (\"Empty\" = 0|0).\n\nNo se toca la malla, el material, el collider ni el Rigidbody.\n\n" +
                "Después revisa en la vista Scene que el número de cada etiqueta coincida con los puntos dibujados; " +
                "si están al revés usa la opción 3.",
                "Aplicar", "Cancelar"))
        {
            return;
        }

        int updated = 0;
        foreach (string path in FindDominoPrefabs())
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                DominoSetGenerator.TryParsePrefabName(root.name, out int left, out int right);

                if (DominoGeometry.TryReadPointValues(root, out int currentLeft, out int currentRight) &&
                    currentLeft == right && currentRight == left)
                {
                    left = currentLeft;
                    right = currentRight;
                }

                if (!TryGetLocalBounds(root.transform, out Bounds bounds))
                {
                    Debug.LogError("Sin BoxCollider ni malla para calcular los extremos: " + path);
                    continue;
                }

                Vector3 size = bounds.size;
                Vector3 axis = size.y >= size.x && size.y >= size.z ? Vector3.up : (size.x >= size.z ? Vector3.right : Vector3.forward);
                float extent = Vector3.Dot(bounds.extents, axis);
                bool changed = ConfigurePoint(root.transform, DominoGeometry.LeftPointName, DominoEnd.Left, left, bounds.center + axis * extent);
                changed |= ConfigurePoint(root.transform, DominoGeometry.RightPointName, DominoEnd.Right, right, bounds.center - axis * extent);
                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    updated++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        Debug.Log("Puntos de conexión actualizados en " + updated + " prefabs de dominó.");
    }

    [MenuItem(MenuRoot + "3. Intercambiar posición de extremos Left/Right", priority = 3)]
    private static void SwapEnds()
    {
        if (!EditorUtility.DisplayDialog(
                "Intercambiar extremos",
                "Intercambia la POSICIÓN de ConnectionPointLeft y ConnectionPointRight en todos los prefabs de dominó " +
                "(los valores se conservan). Úsalo si las etiquetas aparecen sobre la mitad equivocada de las fichas.",
                "Intercambiar", "Cancelar"))
        {
            return;
        }

        int updated = 0;
        foreach (string path in FindDominoPrefabs())
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform left = root.transform.Find(DominoGeometry.LeftPointName);
                Transform right = root.transform.Find(DominoGeometry.RightPointName);
                if (left == null || right == null)
                {
                    Debug.LogWarning("Sin puntos de conexión, se omite: " + path);
                    continue;
                }

                Vector3 temporary = left.localPosition;
                left.localPosition = right.localPosition;
                right.localPosition = temporary;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                updated++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        Debug.Log("Extremos intercambiados en " + updated + " prefabs de dominó.");
    }

    [MenuItem(MenuRoot + "4. Crear o actualizar DominoSetData", priority = 4)]
    private static void CreateSetAsset()
    {
        List<DominoSetEntry> entries = new List<DominoSetEntry>();
        foreach (string path in FindDominoPrefabs())
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            DominoSetGenerator.TryParsePrefabName(prefab.name, out int left, out int right);
            entries.Add(new DominoSetEntry(left, right, prefab));
        }

        entries.Sort((a, b) => DominoSetGenerator.GetCanonicalId(a.leftValue, a.rightValue)
            .CompareTo(DominoSetGenerator.GetCanonicalId(b.leftValue, b.rightValue)));

        if (!DominoSetGenerator.TryCreate(entries, true, out _, out string error))
        {
            Debug.LogError(error);
            return;
        }

        if (!AssetDatabase.IsValidFolder(SetAssetFolder))
        {
            AssetDatabase.CreateFolder("Assets/Resources", "Data");
        }

        DominoSetData asset = AssetDatabase.LoadAssetAtPath<DominoSetData>(SetAssetPath);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<DominoSetData>();
            asset.SetTiles(entries);
            AssetDatabase.CreateAsset(asset, SetAssetPath);
        }
        else
        {
            asset.SetTiles(entries);
            EditorUtility.SetDirty(asset);
        }

        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(asset);
        Debug.Log("DominoSetData con 28 fichas guardado en " + SetAssetPath + ". Asígnalo en DominoManager > Domino Set.", asset);
    }

    private static List<string> FindDominoPrefabs()
    {
        List<string> paths = new List<string>();
        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            Debug.LogError("No existe la carpeta " + PrefabFolder);
            return paths;
        }

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (DominoSetGenerator.TryParsePrefabName(Path.GetFileNameWithoutExtension(path), out _, out _))
            {
                paths.Add(path);
            }
        }

        return paths;
    }

    private static bool ConfigurePoint(Transform root, string pointName, DominoEnd end, int value, Vector3 localPosition)
    {
        Transform point = root.Find(pointName);
        bool changed = false;
        if (point == null)
        {
            point = new GameObject(pointName).transform;
            point.SetParent(root, false);
            changed = true;
        }

        if ((point.localPosition - localPosition).sqrMagnitude > 1e-8f)
        {
            point.localPosition = localPosition;
            changed = true;
        }

        if (point.localRotation != Quaternion.identity || point.localScale != Vector3.one)
        {
            point.localRotation = Quaternion.identity;
            point.localScale = Vector3.one;
            changed = true;
        }

        DominoConnectionPoint connection = point.GetComponent<DominoConnectionPoint>();
        if (connection == null)
        {
            connection = point.gameObject.AddComponent<DominoConnectionPoint>();
            changed = true;
        }

        if (connection.End != end || connection.Value != value)
        {
            connection.Configure(end, value);
            changed = true;
        }

        return changed;
    }

    private static bool TryGetLocalBounds(Transform root, out Bounds bounds)
    {
        BoxCollider box = root.GetComponent<BoxCollider>();
        if (box != null)
        {
            bounds = new Bounds(box.center, box.size);
            return true;
        }

        MeshFilter filter = root.GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null)
        {
            bounds = filter.sharedMesh.bounds;
            return true;
        }

        bounds = default;
        return false;
    }
}
