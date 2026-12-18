using UnityEditor;
using UnityEngine;

/// Импорт музыки в Resources/Music. Длинный трек нельзя держать
/// «в памяти целиком» — на телефоне это лишние десятки мегабайт.
/// Поэтому Load Type = Streaming, сжатие Vorbis, Preload выключен.
public class MusicImporter : AssetPostprocessor
{
    private void OnPreprocessAudio()
    {
        var path = assetPath.Replace('\\', '/');
        if (!path.Contains("/Resources/Music/")) return;

        var imp = (AudioImporter)assetImporter;
        var settings = imp.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.Streaming;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = 0.7f;
        settings.preloadAudioData = false;
        imp.defaultSampleSettings = settings;
        imp.forceToMono = false;
        imp.loadInBackground = true;
    }
}
