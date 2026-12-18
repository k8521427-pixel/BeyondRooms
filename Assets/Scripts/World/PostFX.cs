using UnityEngine;

/// Постобработка камеры под встроенный Render Pipeline: единственный эффект —
/// пикселизация с квантованием цвета и Bayer-дитерингом.
///
/// Параметры решает GraphicsRuntime (по платформе и пресету качества). Здесь
/// только применение готового набора к материалу, чтобы «что включено» было в
/// одном месте, а не размазано по этому файлу.
[RequireComponent(typeof(Camera))]
public class PostFX : MonoBehaviour
{
    private Material _mat;

    private void OnEnable()
    {
        var shader = Resources.Load<Shader>("BeyondRoomsPost");
        if (shader != null && shader.isSupported)
            _mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
    }

    private void OnDisable()
    {
        if (_mat != null) DestroyImmediate(_mat);
    }

    /// Текущий набор параметров. Пересчитывается каждый кадр: пресет качества
    /// и выключатель в настройках могут меняться на ходу.
    private PostSettings Current()
    {
        var q = QualitySettings.GetQualityLevel();
        var n = Mathf.Max(1, QualitySettings.names.Length - 1);
        return GraphicsRuntime.Build(q / (float)n);
    }

    private void OnRenderImage(RenderTexture src, RenderTexture dst)
    {
        if (_mat == null)
        {
            Graphics.Blit(src, dst);
            return;
        }

        var s = Current();

        if (s.Strength <= 0.001f)
        {
            Graphics.Blit(src, dst);
            return;
        }

        _mat.SetFloat("_PixelSize", s.PixelSize);
        _mat.SetFloat("_ColorLevels", s.ColorLevels);
        _mat.SetFloat("_DitherStrength", s.DitherStrength);
        _mat.SetFloat("_Vignette", s.Vignette);

        Graphics.Blit(src, dst, _mat);
    }
}