using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class DominoHandImages : MonoBehaviour
{
    [SerializeField] private DominoManager dominoManager;
    [SerializeField] private BuildingManager buildingManager;
    [Tooltip("Imágenes de la UI en orden: Ficha1, Ficha2, ...")]
    [SerializeField] private Image[] slots;
    [Tooltip("Ruta en Resources de la imagen recortada (Sprite Mode: Multiple), sin extensión.")]
    [SerializeField] private string spriteSheetPath = "Prefabs/DominoFotos/DominoFotos";
    [SerializeField] private Color selectedColor = Color.white;
    [SerializeField] private Color unselectedColor = new Color(1f, 1f, 1f, 0.45f);
    [SerializeField] private float selectedScale = 1.15f;

    private readonly Dictionary<int, Sprite> spritesById = new Dictionary<int, Sprite>();

    private void Awake()
    {
        foreach (Sprite sprite in Resources.LoadAll<Sprite>(spriteSheetPath))
        {
            if (DominoSetGenerator.TryParsePrefabName(sprite.name, out int a, out int b))
            {
                spritesById[DominoSetGenerator.GetCanonicalId(a, b)] = sprite;
            }
        }

        if (spritesById.Count < 28)
        {
            Debug.LogWarning(string.Format("DominoHandImages: solo se encontraron {0}/28 sprites en '{1}'.",
                spritesById.Count, spriteSheetPath), this);
        }
    }

    private void OnEnable()
    {
        if (dominoManager == null)
        {
            dominoManager = FindAnyObjectByType<DominoManager>();
        }

        if (dominoManager == null)
        {
            Debug.LogError("DominoHandImages: asigna DominoManager en el Inspector.", this);
            enabled = false;
            return;
        }

        if (buildingManager == null)
        {
            buildingManager = BuildingManager.Local;
        }

        BuildingManager.LocalReady += Bind;
        dominoManager.MatchStarted += Refresh;
        dominoManager.InventoryChanged += OnInventoryChanged;
        SubscribeBuilder();
        Refresh();
    }

    private void OnDisable()
    {
        BuildingManager.LocalReady -= Bind;
        if (dominoManager != null)
        {
            dominoManager.MatchStarted -= Refresh;
            dominoManager.InventoryChanged -= OnInventoryChanged;
        }

        UnsubscribeBuilder();
    }

    private void Bind(BuildingManager local)
    {
        if (local == buildingManager)
        {
            return;
        }

        UnsubscribeBuilder();
        buildingManager = local;
        SubscribeBuilder();
        Refresh();
    }

    private void SubscribeBuilder()
    {
        if (buildingManager != null)
        {
            buildingManager.SelectionChanged += OnSelectionChanged;
            buildingManager.LocalPlayerChanged += OnSelectionChanged;
        }
    }

    private void UnsubscribeBuilder()
    {
        if (buildingManager != null)
        {
            buildingManager.SelectionChanged -= OnSelectionChanged;
            buildingManager.LocalPlayerChanged -= OnSelectionChanged;
        }
    }

    private void OnInventoryChanged(int player)
    {
        if (buildingManager != null && player == buildingManager.LocalPlayerIndex)
        {
            Refresh();
        }
    }

    private void OnSelectionChanged(int _)
    {
        Refresh();
    }

    public void Refresh()
    {
        if (slots == null || buildingManager == null)
        {
            return;
        }

        DominoInventory hand = buildingManager.GetLocalInventory();
        for (int i = 0; i < slots.Length; i++)
        {
            Image image = slots[i];
            if (image == null)
            {
                continue;
            }

            bool hasTile = hand != null && i < hand.Count && spritesById.ContainsKey(hand.Tiles[i].Id);
            image.enabled = hasTile;
            if (!hasTile)
            {
                continue;
            }

            int id = hand.Tiles[i].Id;
            bool selected = id == buildingManager.SelectedTileId;
            image.sprite = spritesById[id];
            image.preserveAspect = true;
            image.color = selected ? selectedColor : unselectedColor;
            image.rectTransform.localScale = Vector3.one * (selected ? selectedScale : 1f);
        }
    }
}
