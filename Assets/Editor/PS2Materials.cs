using System.IO;
using UnityEditor;
using UnityEngine;

/// Создаёт материалы PS2 в Resources.
///
/// Это не косметика и не «на будущее»: материал в папке Resources попадает в
/// сборку всегда, а вместе с ним компилируются и варианты шейдера под целевую
/// платформу. Без материалов шейдер, на который никто не ссылается, в билд не
/// попадает — и ошибка компиляции под GLES3 всплыла бы только на телефоне.
///
/// Запуск: меню «Backrooms/Создать материалы PS2».
public static class PS2Materials
{
    private const string Dir = "Assets/Resources";

    [MenuItem("Backrooms/Создать материалы PS2")]
    public static void Create()
    {
        MakeSurface();
        MakeUnlit();
        MakeLiquid();
        MakeGlass();
        MakeBeauty();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("PS2 MATERIALS: готово");
    }

    /// Материал «красивого» шейдера. Держим его в Resources по той же причине:
    /// шейдер без ссылающегося материала в сборку не попадает.
    private static Material MakeBeauty()
    {
        var m = New("BeautySurface");
        if (m == null) return null;

        m.SetColor("_Color", Color.white);
        m.SetFloat("_Glossiness", 0.35f);
        m.SetFloat("_SpecularStrength", 0.35f);
        m.SetColor("_SpecularTint", Color.white);
        m.SetFloat("_Metallic", 0f);
        m.SetColor("_RimColor", new Color(1f, 0.97f, 0.88f, 1f));
        m.SetFloat("_RimPower", 3.5f);
        m.SetFloat("_RimStrength", 0.35f);
        m.SetFloat("_BumpScale", 1f);
        // Ключ карты нормалей включаем здесь, чтобы вариант гарантированно
        // компилировался под GLES3, а не всплыл ошибкой только на телефоне.
        m.EnableKeyword("_NORMALMAP");
        m.SetFloat("_Mode", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        m.SetFloat("_ZWrite", 1f);
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
        return Save(m, "BeautySurface");
    }

    private static Material MakeSurface()
    {
        var m = New("PS2Surface");
        if (m == null) return null;

        m.SetColor("_Color", Color.white);
        m.SetFloat("_ColorSteps", 8f);
        m.SetFloat("_Specular", 0.05f);
        m.SetFloat("_FlatNormals", 1f);
        m.SetFloat("_VertexColorOn", 0f);
        m.SetFloat("_DitherStrength", 0.5f);
        m.SetFloat("_DitherScale", 1f);
        // Ветка карты нормалей в шейдере под #ifdef _NORMALMAP. Ключ включаем
        // здесь, чтобы вариант гарантированно компилировался под GLES3, а не
        // всплыл ошибкой только на телефоне. Текстура по умолчанию — «bump»,
        // она даёт нейтральную нормаль (0,0,1), то есть визуально ничего.
        m.SetFloat("_BumpScale", 0.7f);
        m.EnableKeyword("_NORMALMAP");
        // Плотный режим. Прозрачность включается кодом по образцу Props.Blob.
        m.SetFloat("_Mode", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        m.SetFloat("_ZWrite", 1f);
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
        return Save(m, "PS2Surface");
    }

    private static Material MakeUnlit()
    {
        var m = New("PS2Unlit");
        if (m == null) return null;

        m.SetColor("_Color", Color.white);
        m.SetColor("_EmissionColor", Color.black);
        m.SetFloat("_VertexColorOn", 0f);
        m.SetFloat("_DitherStrength", 0.5f);
        m.SetFloat("_AlphaCutoff", 0f);
        m.SetFloat("_Mode", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        m.SetFloat("_ZWrite", 1f);
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
        return Save(m, "PS2Unlit");
    }

    private static Material MakeLiquid()
    {
        var m = New("PS2Liquid");
        if (m == null) return null;

        // Значения совпадают с LiquidZone.LiquidColor по умолчанию.
        m.SetColor("_Color", new Color(0.03f, 0.07f, 0.06f, 0.9f));
        m.SetFloat("_ReflectionStrength", 0.55f);
        m.SetFloat("_FresnelPower", 4f);
        m.SetFloat("_WaveScale", 2.2f);
        m.SetFloat("_WaveSpeed", 0.35f);
        m.SetFloat("_WaveStrength", 0.22f);
        m.SetFloat("_Specular", 0.35f);
        m.SetFloat("_DitherStrength", 0.5f);
        m.SetFloat("_Mode", 3f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return Save(m, "PS2Liquid");
    }

    private static Material MakeGlass()
    {
        var m = New("PS2Glass");
        if (m == null) return null;

        m.SetColor("_Color", new Color(0.55f, 0.62f, 0.62f, 0.22f));
        m.SetFloat("_ReflectionStrength", 0.6f);
        m.SetFloat("_FresnelPower", 3f);
        m.SetFloat("_Tint", 0.35f);
        m.SetFloat("_ScratchStrength", 0.15f);
        m.SetFloat("_DitherStrength", 0.5f);
        m.SetFloat("_Mode", 3f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return Save(m, "PS2Glass");
    }

    private static Material New(string shaderName)
    {
        var shader = Shader.Find("Backrooms/" + shaderName);
        if (shader == null)
        {
            Debug.LogError("PS2 MATERIALS: не найден шейдер Backrooms/" + shaderName);
            return null;
        }
        return new Material(shader) { name = shaderName };
    }

    private static Material Save(Material m, string fileName)
    {
        var path = Dir + "/" + fileName + ".mat";
        // Перезаписываем осознанно: иначе повторный запуск создаст второй ассет
        // и в Resources окажутся два материала с одинаковым назначением.
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
