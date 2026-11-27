using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class LobbyUiSetup
{
    [MenuItem("Tools/Domin8em/Lobby/Arreglar UI de la escena Start")]
    public static void Fix()
    {
        LobbyMenu menu = Object.FindAnyObjectByType<LobbyMenu>(FindObjectsInactive.Include);
        Canvas canvas = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(c => c.name == "Inicio");
        if (menu == null || canvas == null)
        {
            EditorUtility.DisplayDialog("Lobby", "Abre la escena Start: necesita el objeto LobbyMenu y el Canvas 'Inicio'.", "OK");
            return;
        }

        Transform root = canvas.transform;
        Transform listPanel = root.Find("Panel") ?? root.Find("PanelLobbys");
        Transform roomPanel = root.Find("CreateLobby") ?? root.Find("PanelSala");
        if (listPanel == null || roomPanel == null)
        {
            EditorUtility.DisplayDialog("Lobby", "No encontré los paneles 'Panel' y 'CreateLobby' dentro de 'Inicio'.", "OK");
            return;
        }

        Undo.SetCurrentGroupName("Arreglar UI de Lobby");
        int undoGroup = Undo.GetCurrentGroup();

        Rename(listPanel, "PanelLobbys");
        ScrollRect scroll = listPanel.GetComponentInChildren<ScrollRect>(true);
        if (scroll == null)
        {
            EditorUtility.DisplayDialog("Lobby", "El panel de lobbys no tiene un Scroll View.", "OK");
            return;
        }

        Reparent(scroll.transform, listPanel);
        Transform content = scroll.content;

        Button createButton = FindButtonByLabel(listPanel, "Crear");
        if (createButton != null)
        {
            Reparent(createButton.transform, listPanel);
            Rename(createButton.transform, "BotonCrear");
        }

        Button template = content.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.transform.parent == content);
        if (template != null)
        {
            Rename(template.transform, "BotonLobbyMolde");
            EnsureLabel(template, "Lobby XXXXX   ·   0/4 jugadores");
            LayoutElement layout = template.GetComponent<LayoutElement>() ?? Undo.AddComponent<LayoutElement>(template.gameObject);
            Undo.RecordObject(layout, "Layout");
            layout.minHeight = 50f;
            layout.preferredHeight = 50f;
        }

        TMP_Text emptyText = content.GetComponentsInChildren<TMP_Text>(true)
            .FirstOrDefault(t => t.transform.parent == content);
        if (emptyText != null)
        {
            Reparent(emptyText.transform, listPanel);
            Rename(emptyText.transform, "TextoSinLobbys");
        }

        Transform title = listPanel.Find("conectToPartida");
        if (title != null)
        {
            Rename(title, "Titulo");
        }

        Rename(roomPanel, "PanelSala");
        foreach (string leftover in new[] { "Text Area", "Placeholder", "Text", "InputField (TMP)" })
        {
            Transform child = roomPanel.Find(leftover);
            if (child != null)
            {
                Undo.DestroyObjectImmediate(child.gameObject);
            }
        }

        Button leaveButton = FindButtonByLabel(roomPanel, "Regresar");
        Button startButton = FindButtonByLabel(roomPanel, "Entrar");
        if (leaveButton != null)
        {
            Rename(leaveButton.transform, "BotonRegresar");
        }

        if (startButton != null)
        {
            Rename(startButton.transform, "BotonEntrar");
        }

        TMP_Text codeText = FindText(roomPanel, "TextoCodigo", "Texto");
        if (codeText != null)
        {
            Rename(codeText.transform, "TextoCodigo");
        }

        TMP_Text playersText = FindText(roomPanel, "TextoJugadores", "Texto (1)");
        if (playersText != null)
        {
            Rename(playersText.transform, "TextoJugadores");
        }

        Transform roomTitle = roomPanel.Find("CrearLobby");
        if (roomTitle != null)
        {
            Rename(roomTitle, "Titulo");
            TMP_Text titleText = roomTitle.GetComponent<TMP_Text>();
            if (titleText != null && titleText.text == "Lobbys")
            {
                Undo.RecordObject(titleText, "Titulo");
                titleText.text = "Lobby";
            }
        }

        TMP_Text status = root.Find("TextoEstado")?.GetComponent<TMP_Text>();
        if (status == null)
        {
            GameObject statusObject = new GameObject("TextoEstado", typeof(RectTransform), typeof(TextMeshProUGUI));
            Undo.RegisterCreatedObjectUndo(statusObject, "TextoEstado");
            statusObject.transform.SetParent(root, false);
            RectTransform rect = (RectTransform)statusObject.transform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 10f);
            rect.sizeDelta = new Vector2(-40f, 40f);
            status = statusObject.GetComponent<TextMeshProUGUI>();
            status.fontSize = 24f;
            status.alignment = TextAlignmentOptions.Center;
            status.text = "Conectando...";
        }

        Undo.RecordObject(listPanel.gameObject, "Paneles");
        listPanel.gameObject.SetActive(true);
        Undo.RecordObject(roomPanel.gameObject, "Paneles");
        roomPanel.gameObject.SetActive(false);

        SerializedObject so = new SerializedObject(menu);
        Set(so, "lobbyListPanel", listPanel.gameObject);
        Set(so, "roomListContent", content);
        Set(so, "roomButtonTemplate", template);
        Set(so, "emptyListText", emptyText);
        Set(so, "createButton", createButton);
        Set(so, "roomPanel", roomPanel.gameObject);
        Set(so, "roomCodeText", codeText);
        Set(so, "playersText", playersText);
        Set(so, "startGameButton", startButton);
        Set(so, "leaveRoomButton", leaveButton);
        Set(so, "statusText", status);
        so.ApplyModifiedProperties();

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        Selection.activeObject = menu;

        string missing = string.Join(", ", new (string, Object)[]
        {
            ("Scroll View/Content", content), ("botón molde", template), ("botón Crear", createButton),
            ("botón Regresar", leaveButton), ("botón Entrar", startButton),
            ("texto del código", codeText), ("texto de jugadores", playersText)
        }.Where(p => p.Item2 == null).Select(p => p.Item1));

        EditorUtility.DisplayDialog("Lobby", string.IsNullOrEmpty(missing)
            ? "UI lista y LobbyMenu configurado. Guarda la escena (Ctrl+S)."
            : "Hecho, pero falta: " + missing + ". Revisa la jerarquía.", "OK");
    }

    private static Button FindButtonByLabel(Transform root, string labelPart)
    {
        return root.GetComponentsInChildren<Button>(true).FirstOrDefault(b =>
        {
            TMP_Text label = b.GetComponentInChildren<TMP_Text>(true);
            return label != null && label.text.IndexOf(labelPart, System.StringComparison.OrdinalIgnoreCase) >= 0;
        });
    }

    private static TMP_Text FindText(Transform panel, params string[] names)
    {
        foreach (string name in names)
        {
            Transform child = panel.Find(name);
            if (child != null && child.TryGetComponent(out TMP_Text text))
            {
                return text;
            }
        }

        return null;
    }

    private static void EnsureLabel(Button button, string text)
    {
        if (button.GetComponentInChildren<TMP_Text>(true) != null)
        {
            return;
        }

        GameObject label = new GameObject("Text (TMP)", typeof(RectTransform), typeof(TextMeshProUGUI));
        Undo.RegisterCreatedObjectUndo(label, "Etiqueta");
        label.transform.SetParent(button.transform, false);
        RectTransform rect = (RectTransform)label.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(10f, 0f);
        rect.offsetMax = new Vector2(-10f, 0f);
        TextMeshProUGUI tmp = label.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = 24f;
        tmp.color = new Color(0.15f, 0.15f, 0.15f);
        tmp.alignment = TextAlignmentOptions.Center;
    }

    private static void Reparent(Transform child, Transform parent)
    {
        if (child.parent != parent)
        {
            Undo.SetTransformParent(child, parent, true, "Mover");
        }
    }

    private static void Rename(Transform target, string newName)
    {
        if (target.name != newName)
        {
            Undo.RecordObject(target.gameObject, "Renombrar");
            target.name = newName;
        }
    }

    private static void Set(SerializedObject so, string property, Object value)
    {
        so.FindProperty(property).objectReferenceValue = value;
    }
}
