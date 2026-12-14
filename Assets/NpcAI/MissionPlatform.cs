using UnityEngine;

/// <summary>
/// Representa uma plataforma de missao cujo marcador visual muda de cor
/// via MaterialPropertyBlock sem alterar o material compartilhado.
/// </summary>
public sealed class MissionPlatform : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [SerializeField] private int platformIndex;
    [SerializeField] private Renderer markerRenderer;

    private MaterialPropertyBlock propertyBlock;

    public int PlatformIndex => platformIndex;

    public void Initialize(int index, Renderer targetRenderer)
    {
        platformIndex = index;
        markerRenderer = targetRenderer;
    }

    public void SetColor(Color color)
    {
        if (markerRenderer == null)
            markerRenderer = GetComponentInChildren<Renderer>();

        if (markerRenderer == null)
            return;

        if (propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();

        markerRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(BaseColorId, color);
        propertyBlock.SetColor(ColorId, color);
        markerRenderer.SetPropertyBlock(propertyBlock);
    }
}
