using System.Collections.Generic;
using UnityEditor;using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Строит все комнаты ПРЯМО В СЦЕНЕ, чтобы их было видно и можно было
/// править руками в редакторе.
///
/// Раньше комнаты создавались только в рантайме (RoomBuilder.Build из
/// GameBootstrap), поэтому в иерархии редактора их не было вовсе — и
/// «доделывать комнату» было негде. Теперь они лежат объектами сцены под
/// одним корнем `Rooms`, а игра при старте берёт уже готовые объекты
/// вместо повторной сборки.
///
/// ВАЖНО: корневой объект `Rooms` нельзя двигать. Логика уровня считает
/// мировые координаты (выход, отметка прохождения, цель для блока), и
/// она рассчитана на то, что комнаты стоят в начале координат.
public static class RoomSceneBuilder
{
    public const string RootName = "Rooms";
    private const string GameScene = "Assets/Scenes/Game.unity";
    private const string MatFolder = "Assets/Rooms/Materials";

    [MenuItem("Beyond Rooms/Комнаты/Достроить недостающие комнаты")]
    public static void BuildMissing() { Build(false); }

    [MenuItem("Beyond Rooms/Комнаты/Перестроить все комнаты с нуля")]
    public static void RebuildAll() { Build(true); }

    /// wipe = true — снести и построить заново; false — достроить только те
    /// комнаты, которых ещё нет (правки существующих сохраняются).
    private static void Build(bool wipe)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.Log("ROOMS: сборка отменена пользователем.");
            return;
        }

        var scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("ROOMS: не удалось открыть сцену " + GameScene);
            return;
        }

        var holderObj = GameObject.Find(RootName);
        if (wipe)
        {
            if (holderObj != null) Object.DestroyImmediate(holderObj);
            if (AssetDatabase.IsValidFolder("Assets/Rooms")) AssetDatabase.DeleteAsset("Assets/Rooms");
            holderObj = null;
        }

        if (holderObj == null)
        {
            holderObj = new GameObject(RootName);
            holderObj.transform.position = Vector3.zero;
            holderObj.transform.rotation = Quaternion.identity;
        }
        var holder = holderObj.transform;

        var made = 0;
        var skipped = 0;

        for (var i = 0; i < RoomBuilder.StageCount; i++)
        {
            var bottom = RoomBuilder.StageExitBottoms[i];
            var top = bottom + RoomBuilder.ExitOpeningHeight;
            var lay = RoomBuilder.LayoutFor(i);
            var count = RoomBuilder.StageBlockCounts[i];

            var haveBack = holder.Find("Back_" + i);
            var haveReal = holder.Find("Real_" + i);

            if (!wipe && haveBack != null && haveReal != null)
            {
                skipped++;
                continue;                       // комната уже есть — не трогаем
            }
            if (haveBack != null) Object.DestroyImmediate(haveBack.gameObject);
            if (haveReal != null) Object.DestroyImmediate(haveReal.gameObject);

            var back = RoomBuilder.Build(true, bottom, top, i, lay);
            var real = RoomBuilder.Build(false, bottom, top, i, lay);
            back.SetParent(holder, false);
            real.SetParent(holder, false);

            // Блоки — как в GameBootstrap.
            for (var b = 0; b < count; b++)
            {
                var pos = lay.Corridor
                    ? new Vector3(0.6f, Cabinet.Height * 0.5f, 6f - b * 1.2f)
                    : new Vector3(2.5f + b * 1.3f, Cabinet.Height * 0.5f, 3f - b * 1.1f);
                Cabinet.Create(real, pos);
            }

            // Препятствие с уроном — только в коридорной третьей комнате.
            if (lay.Corridor)
                HazardBlock.Create(real, new Vector3(0f, 1.1f, -1.5f), new Vector3(1.2f, 2.2f, 1.2f));

            back.name = "Back_" + i;
            real.name = "Real_" + i;

            // Все комнаты выключены: активную стадию включает игра.
            back.gameObject.SetActive(false);
            real.gameObject.SetActive(false);
            made++;
        }

        var saved = SaveMaterials(holderObj);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log(string.Format("ROOMS: построено {0}, пропущено {1}. Материалов сохранено: {2} (всего комнат {3})",
            made, skipped, saved, RoomBuilder.StageCount));
    }

    /// Сохраняет сгенерированные материалы как ассеты, иначе они «утонули»
    /// прямо в сцене и не редактируются. Общие материалы сохраняются один раз.
    /// Уже существующие файлы не трогаем — иначе правки пользователя пропадут.
    private static int SaveMaterials(GameObject holder)
    {
        AssetDatabase.CreateFolder("Assets", "Rooms");
        AssetDatabase.CreateFolder("Assets/Rooms", "Materials");

        var unique = new List<Material>();
        var renderers = holder.GetComponentsInChildren<Renderer>(true);
        for (var i = 0; i < renderers.Length; i++)
        {
            var mats = renderers[i].sharedMaterials;
            for (var m = 0; m < mats.Length; m++)
            {
                var mat = mats[m];
                if (mat == null) continue;

                // Уже сохранённые материалы пропускаем: объект-ассет может
                // лежать только по одному пути, и повторный CreateAsset падает
                // с «Material is already an asset».
                if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(mat))) continue;

                var dup = false;
                for (var u = 0; u < unique.Count; u++)
                    if (unique[u] == mat) { dup = true; break; }
                if (!dup) unique.Add(mat);
            }
        }

        var saved = 0;
        for (var i = 0; i < unique.Count; i++)
        {
            var path = FreeMatPath();
            AssetDatabase.CreateAsset(unique[i], path);
            saved++;
        }
        return saved;
    }

    /// Следующее свободное имя mat_N.mat. Проверяем НАЛИЧИЕ ФАЙЛА на диске,
    /// а не AssetDatabase: в batch-режиме база не видит материалы, созданные
    /// прошлым запуском, и путь «оживал» повторно — CreateAsset падал.
    private static string FreeMatPath()
    {
        for (var i = 0; i < 10000; i++)
        {
            var path = MatFolder + "/mat_" + i + ".mat";
            var full = System.IO.Path.Combine(
                System.IO.Directory.GetCurrentDirectory(),
                path.Replace('/', System.IO.Path.DirectorySeparatorChar));
            if (!System.IO.File.Exists(full)) return path;
        }
        return MatFolder + "/mat_" + System.DateTime.Now.Ticks + ".mat";
    }
}
