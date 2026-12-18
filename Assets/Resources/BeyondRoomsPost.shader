Shader "Hidden/BeyondRoomsPost"
{
    // Единственный эффект постобработки: пикселизация + квантование цвета с
    // матрицей Байера. Порт шейдера из Godot (canvas_item), поэтому имена
    // параметров и сама формула оставлены как в оригинале.
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _PixelSize ("Pixel Size", Float) = 4
        _ColorLevels ("Color Levels", Float) = 14
        _DitherStrength ("Dither Strength", Float) = 0.35
        _Vignette ("Vignette", Range(0,1)) = 0.5
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            float _PixelSize;
            float _ColorLevels;
            float _DitherStrength;
            float _Vignette;

            static const float bayer[16] =
            {
                0.0 / 16.0,  8.0 / 16.0,  2.0 / 16.0, 10.0 / 16.0,
               12.0 / 16.0,  4.0 / 16.0, 14.0 / 16.0,  6.0 / 16.0,
                3.0 / 16.0, 11.0 / 16.0,  1.0 / 16.0,  9.0 / 16.0,
               15.0 / 16.0,  7.0 / 16.0, 13.0 / 16.0,  5.0 / 16.0
            };

            fixed4 frag(v2f_img i) : SV_Target
            {
                // SCREEN_PIXEL_SIZE из Godot — это 1/размер экрана; в Unity
                // размер берётся напрямую из _ScreenParams.
                float2 screen = _ScreenParams.xy;
                float ps = max(_PixelSize, 1.0);

                float2 cell = floor(i.uv * screen / ps);
                float2 uv = (cell * ps + 0.5) / screen;

                float3 col = tex2D(_MainTex, uv).rgb;

                // Виньетка: углы кадра уходят в темноту. Считаем по uv клетки,
                // чтобы затемнение шло такими же пиксельными ступенями, как и
                // вся картинка; до квантования — дизеринг разбивает переход.
                float2 vc = uv - 0.5;
                float vig = saturate(1.0 - dot(vc, vc) * 1.9);
                vig *= vig;
                col *= lerp(1.0 - _Vignette, 1.0, vig);

                int bx = (int)fmod(cell.x, 4.0);
                int by = (int)fmod(cell.y, 4.0);
                float d = (bayer[by * 4 + bx] - 0.5) * (_DitherStrength / max(_ColorLevels, 1.0));
                col = floor((col + d) * _ColorLevels + 0.5) / _ColorLevels;

                return fixed4(saturate(col), 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
