using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerHealth))]
public class DamageFlash : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [SerializeField] private Color flashColor = new Color(1f, 0.1f, 0.1f);
    [Tooltip("Brillo extra (emisión) del destello; 0 para solo teñir.")]
    [SerializeField, Min(0f)] private float emissionIntensity = 2f;
    [SerializeField, Min(0.01f)] private float duration = 0.2f;

    private struct Target
    {
        public Renderer Renderer;
        public int MaterialIndex;
        public Color BaseColor;
        public int ColorProperty;
        public bool HasEmission;
    }

    private readonly List<Target> targets = new List<Target>();
    private MaterialPropertyBlock block;
    private PlayerHealth health;
    private float lastHealth;
    private float flashTime = -1f;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        block = new MaterialPropertyBlock();
    }

    private void Start()
    {
        foreach (Renderer meshRenderer in GetComponentsInChildren<Renderer>(true))
        {
            if (meshRenderer is ParticleSystemRenderer || meshRenderer is TrailRenderer || meshRenderer is LineRenderer)
            {
                continue;
            }

            Material[] materials = meshRenderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material == null)
                {
                    continue;
                }

                int colorProperty = material.HasProperty(BaseColorId) ? BaseColorId : material.HasProperty(ColorId) ? ColorId : -1;
                if (colorProperty < 0)
                {
                    continue;
                }

                targets.Add(new Target
                {
                    Renderer = meshRenderer,
                    MaterialIndex = i,
                    BaseColor = material.GetColor(colorProperty),
                    ColorProperty = colorProperty,
                    HasEmission = material.HasProperty(EmissionColorId)
                });
            }
        }

        lastHealth = health.CurrentHealth;
    }

    private void OnEnable()
    {
        if (health != null)
        {
            health.HealthChanged += OnHealthChanged;
        }
    }

    private void OnDisable()
    {
        if (health != null)
        {
            health.HealthChanged -= OnHealthChanged;
        }

        flashTime = -1f;
        Apply(0f);
    }

    private void OnHealthChanged(PlayerHealth changed)
    {
        if (changed.CurrentHealth < lastHealth)
        {
            flashTime = 0f;
        }

        lastHealth = changed.CurrentHealth;
    }

    private void Update()
    {
        if (flashTime < 0f)
        {
            return;
        }

        flashTime += Time.deltaTime;
        float amount = 1f - Mathf.Clamp01(flashTime / duration);
        Apply(amount);
        if (amount <= 0f)
        {
            flashTime = -1f;
        }
    }

    private void Apply(float amount)
    {
        foreach (Target target in targets)
        {
            if (target.Renderer == null)
            {
                continue;
            }

            target.Renderer.GetPropertyBlock(block, target.MaterialIndex);
            if (amount <= 0f)
            {
                block.Clear();
            }
            else
            {
                block.SetColor(target.ColorProperty, Color.Lerp(target.BaseColor, flashColor, amount));
                if (target.HasEmission && emissionIntensity > 0f)
                {
                    block.SetColor(EmissionColorId, flashColor * (emissionIntensity * amount));
                }
            }

            target.Renderer.SetPropertyBlock(block, target.MaterialIndex);
        }
    }
}
