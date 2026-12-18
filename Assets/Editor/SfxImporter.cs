using UnityEditor;
using UnityEngine;

/// Настройка импорта игровых звуков.
///
/// Файлы лежат в Resources/Sfx и приходят из набора Kenney.nl (лицензия CC0 —
/// можно использовать свободно, в том числе в коммерческой сборке).
///
/// Важно сжимать их: по умолчанию Unity ставит Vorbis с «высоким» качеством и
/// без загрузки в память, из-за чего на телефоне звук подтормаживает. Ставим
/// умеренный битрейт и Load Type = Compressed In Memory: клипы короткие, их
/// немного, зато декодирование не происходит во время игры.
public class SfxImporter : AssetPostprocessor
{
    private const string Dir = "/Resources/Sfx/";

    private void OnPreprocessAudio()
    {
        var path = assetPath.Replace('\\', '/');
        if (!path.Contains(Dir)) return;

        var imp = (AudioImporter)assetImporter;

        // В Unity 6 настройки сжатия живут в SampleSettings (по платформам),
        // а не в полях самого AudioImporter. Типы — из UnityEngine.
        var s = imp.defaultSampleSettings;
        s.loadType = AudioClipLoadType.CompressedInMemory;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = 0.6f;                  // 0..1; ниже 0.5 уже слышны артефакты
        s.preloadAudioData = true;         // клипы короткие — грузим сразу
        imp.defaultSampleSettings = s;

        imp.loadInBackground = false;
    }
}