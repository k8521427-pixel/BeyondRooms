using UnityEditor;
using UnityEngine;

/// Импорт моделей из Resources/Models. Тяжёлый FBX со встроенными текстурами
/// нельзя тянуть «как есть»: ограничиваем размер текстур и жмём меши, иначе
/// на телефоне кончится память.
public class BeyondRoomsModelImporter : AssetPostprocessor
{
    private void OnPreprocessModel()
    {
        var path = assetPath.Replace('\\', '/');
        if (!path.Contains("/Resources/Models/")) return;

        var imp = (ModelImporter)assetImporter;
        imp.importAnimation = false;
        imp.importCameras = false;
        imp.importLights = false;
        imp.importConstraints = false;
        imp.isReadable = false;
        imp.meshCompression = ModelImporterMeshCompression.Medium;
        imp.optimizeMeshPolygons = true;
        imp.optimizeMeshVertices = true;
        imp.weldVertices = true;

        // Гул — единственная модель с анимацией, и она нужна ему для ходьбы.
        // Legacy выбран специально: у него клипы доступны через обычный
        // компонент Animation, и в рантайме не нужен AnimatorController,
        // который собирается только в редакторе.
        if (path.EndsWith("/gul.fbx", System.StringComparison.OrdinalIgnoreCase))
        {
            imp.importAnimation = true;
            imp.animationType = ModelImporterAnimationType.Legacy;
            imp.animationCompression = ModelImporterAnimationCompression.Off;
            imp.importBlendShapes = false;
            var clips = imp.defaultClipAnimations;
            for (var i = 0; i < clips.Length; i++)
            {
                clips[i].loopTime = true;
                if (string.IsNullOrEmpty(clips[i].name)) clips[i].name = "Walk";
            }
            imp.clipAnimations = clips;
        }

        // Материалы и встроенные текстуры вытаскиваем внутрь префаба модели.
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
        imp.materialName = ModelImporterMaterialName.BasedOnMaterialName;
        imp.materialSearch = ModelImporterMaterialSearch.Everywhere;
    }

    private void OnPreprocessTexture()
    {
        var path = assetPath.Replace('\\', '/');
        // Текстуры, вынутые из модели, лежат рядом с ней в Resources/Models.
        if (!path.Contains("/Resources/Models/")) return;

        var imp = (TextureImporter)assetImporter;
        var lower = path.ToLowerInvariant();

        imp.wrapMode = TextureWrapMode.Repeat;
        imp.mipmapEnabled = true;
        imp.filterMode = FilterMode.Trilinear;
        imp.anisoLevel = 4;
        imp.textureCompression = TextureImporterCompression.Compressed;

        if (lower.EndsWith("_normal.png"))
        {
            imp.textureType = TextureImporterType.NormalMap;
            imp.maxTextureSize = 1024;
        }
        else if (lower.EndsWith("_metallic_gloss.png"))
        {
            // Карта металличности/гладкости — линейная (не sRGB).
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.maxTextureSize = 1024;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
        }
        else
        {
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.maxTextureSize = 1024;
        }
    }
}
