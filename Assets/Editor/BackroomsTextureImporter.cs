using UnityEditor;
using UnityEngine;

/// Настройки импорта текстур Beyond Rooms. Названия файлов задают тип:
///   *_color  — обычная текстура (sRGB), тайлится.
///   *_normal — карта нормалей.
///   *_rough  — шероховатость (линейная, читаемая на CPU: из неё в рантайме
///              строится карта гладкости для шейдера Standard).
///
/// Так не нужно вручную кликать каждую текстуру в инспекторе.
public class BeyondRoomsTextureImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        // Обрабатываем только нашу папку ресурсов с текстурами бэкрумса.
        var path = assetPath.Replace('\\', '/');
        if (!path.Contains("/Resources/Textures/") && !path.Contains("/Resources/Models/")) return;

        var imp = (TextureImporter)assetImporter;
        var lower = path.ToLowerInvariant();

        if (lower.EndsWith("_normal.png"))
        {
            imp.textureType = TextureImporterType.NormalMap;
            imp.maxTextureSize = 1024;
            imp.wrapMode = TextureWrapMode.Repeat;
        }
        else if (lower.EndsWith("_rough.png") || lower.EndsWith("_roughness.png")
            || lower.EndsWith("_metallic.png") || lower.EndsWith("_metallic_gloss.png"))
        {
            // Линейная (не sRGB) и читаемая: инвертируем в гладкость в рантайме.
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false;
            imp.isReadable = true;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.maxTextureSize = 512;
            imp.textureCompression = TextureImporterCompression.Compressed;
        }
        else
        {
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.maxTextureSize = 1024;
        }

        // Мипмапы нужны: стены и пол видны под углом.
        imp.mipmapEnabled = true;
        // Билинейная фильтрация: точечная (Point) давала крупные пиксели на
        // близких поверхностях — игрок просил её убрать.
        imp.filterMode = FilterMode.Bilinear;
        // Анизотропия 8: на крупных плитках 40×40 м слабая фильтрация давала
        // полосы и «клетки» на удалённых поверхностях.
        imp.anisoLevel = 8;
    }
}
