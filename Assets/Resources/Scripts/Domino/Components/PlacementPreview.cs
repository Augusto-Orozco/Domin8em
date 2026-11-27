using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class PlacementPreview : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [SerializeField] private Color validColor = new Color(0.2f, 1f, 0.3f, 1f);
    [SerializeField] private Color invalidColor = new Color(1f, 0.2f, 0.2f, 1f);
    [Tooltip("Opcional: materiales (p. ej. transparentes) que reemplazan a los del fantasma. " +
             "Si están vacíos se tiñe el material original.")]
    [SerializeField] private Material validMaterial;
    [SerializeField] private Material invalidMaterial;

    private readonly Dictionary<int, Ghost> ghosts = new Dictionary<int, Ghost>();
    private MaterialPropertyBlock propertyBlock;
    private Ghost active;

    private sealed class Ghost
    {
        public GameObject Root;
        public Renderer[] Renderers;
        public int LastState = -1;
    }

    public bool IsVisible => active != null && active.Root.activeSelf;

    public void Show(DominoData data, Pose pose, Vector3 scale, bool isValid)
    {
        if (data == null || data.Prefab == null)
        {
            Hide();
            return;
        }

        Ghost ghost = GetOrCreate(data);
        if (active != null && active != ghost)
        {
            active.Root.SetActive(false);
        }

        active = ghost;
        Transform ghostTransform = ghost.Root.transform;
        ghostTransform.SetPositionAndRotation(pose.position, pose.rotation);
        ghostTransform.localScale = scale;
        if (!ghost.Root.activeSelf)
        {
            ghost.Root.SetActive(true);
        }

        ApplyState(ghost, isValid);
    }

    public void Hide()
    {
        if (active != null)
        {
            active.Root.SetActive(false);
            active = null;
        }
    }

    public void Release(int tileId)
    {
        if (!ghosts.TryGetValue(tileId, out Ghost ghost))
        {
            return;
        }

        if (active == ghost)
        {
            active = null;
        }

        Destroy(ghost.Root);
        ghosts.Remove(tileId);
    }

    private void OnDestroy()
    {
        foreach (Ghost ghost in ghosts.Values)
        {
            if (ghost.Root != null)
            {
                Destroy(ghost.Root);
            }
        }

        ghosts.Clear();
    }

    private Ghost GetOrCreate(DominoData data)
    {
        if (ghosts.TryGetValue(data.Id, out Ghost existing) && existing.Root != null)
        {
            return existing;
        }

        GameObject root = Instantiate(data.Prefab);
        root.name = "Preview_" + data.Key;
        int ignoreRaycast = LayerMask.NameToLayer("Ignore Raycast");

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = ignoreRaycast;
        }

        foreach (Collider ghostCollider in root.GetComponentsInChildren<Collider>(true))
        {
            ghostCollider.enabled = false;
        }

        foreach (Rigidbody body in root.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer ghostRenderer in renderers)
        {
            ghostRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ghostRenderer.receiveShadows = false;
            ghostRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            ghostRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        root.SetActive(false);
        Ghost ghost = new Ghost { Root = root, Renderers = renderers };
        ghosts[data.Id] = ghost;
        return ghost;
    }

    private void EnsureSimpleMaterials()
    {
        if (validMaterial != null && invalidMaterial != null)
        {
            return;
        }

        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null)
        {
            return;
        }

        if (validMaterial == null)
        {
            validMaterial = new Material(unlit) { name = "PreviewValid" };
            validMaterial.SetColor(BaseColorId, validColor);
        }

        if (invalidMaterial == null)
        {
            invalidMaterial = new Material(unlit) { name = "PreviewInvalid" };
            invalidMaterial.SetColor(BaseColorId, invalidColor);
        }
    }

    private void ApplyState(Ghost ghost, bool isValid)
    {
        int state = isValid ? 1 : 0;
        if (ghost.LastState == state)
        {
            return;
        }

        ghost.LastState = state;
        EnsureSimpleMaterials();
        Material overrideMaterial = isValid ? validMaterial : invalidMaterial;
        Color color = isValid ? validColor : invalidColor;
        if (propertyBlock == null)
        {
            propertyBlock = new MaterialPropertyBlock();
        }

        foreach (Renderer ghostRenderer in ghost.Renderers)
        {
            if (overrideMaterial != null)
            {
                Material[] materials = new Material[ghostRenderer.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = overrideMaterial;
                }

                ghostRenderer.sharedMaterials = materials;
                ghostRenderer.SetPropertyBlock(null);
            }
            else
            {
                ghostRenderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor(BaseColorId, color);
                propertyBlock.SetColor(ColorId, color);
                ghostRenderer.SetPropertyBlock(propertyBlock);
            }
        }
    }
}
