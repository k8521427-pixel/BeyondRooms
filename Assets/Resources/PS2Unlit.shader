// PS2Unlit — поверхности без освещения: светящиеся панели ламп, указатели
// выхода, элементы интерфейса в мире, «Гул» и служебная геометрия.
//
// Отличия от PS2Surface: нет источников света вообще, поэтому шейдер дешёвый
// (альбедо * цвет * vertex color + туман + дизеринг). На мобилке это самый
// выгодный вариант для всего, что и так светится само.
//
// Туман штатный (Unity), свой не добавляем — иначе двойное затемнение.
//
// Прозрачность сделана так же, как в Standard: ОДИН проход, а режим смешивания
// задаётся свойствами _SrcBlend/_DstBlend/_ZWrite. Это позволяет существующему
// коду (Props.cs, метод Blob) выставлять материал прозрачным, не переписывая
// его под новый шейдер. Два отдельных прохода (плотный + прозрачный) делать
// нельзя: внутри одного SubShader они отрисовались бы оба сразу.

Shader "Backrooms/PS2Unlit"
{
    Properties
    {
        _MainTex ("Альбедо", 2D) = "white" {}
        _Color ("Цвет", Color) = (1,1,1,1)
        _EmissionColor ("Подсветка (не зависит от света)", Color) = (0,0,0,1)

        // 0 = обычный цвет, 1 = умножаем на vertex color (запечённый свет).
        _VertexColorOn ("Vertex color (0/1)", Range(0,1)) = 0

        _DitherStrength ("Дизеринг", Range(0,1)) = 0.5
        _DitherScale ("Масштаб дизеринга (px)", Range(1,8)) = 1

        // Отсечение альфы. 0 — выключено.
        _AlphaCutoff ("Отсечение альфы", Range(0,1)) = 0

        // Смешивание и запись глубины. Значения по умолчанию — плотный
        // (непрозрачный) режим. Прозрачный материал выставляет их кодом:
        // _SrcBlend = 5 (SrcAlpha), _DstBlend = 10 (OneMinusSrcAlpha), _ZWrite = 0.
        _SrcBlend ("__src", Float) = 1
        _DstBlend ("__dst", Float) = 0
        _ZWrite ("__zw", Float) = 1

        // Служебное: по нему BakeStatic (GameBootstrap.cs:479) решает,
        // исключать ли объект из static batching как прозрачный. Не удалять.
        _Mode ("Render Mode (служебное)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Name "UNLIT"

            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull Back

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            fixed4 _EmissionColor;
            half _VertexColorOn;
            half _DitherStrength;
            half _DitherScale;
            half _AlphaCutoff;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_FOG_COORDS(1)
            };

            // Bayer 2x2 для аргументов 0..1: элементы [[0,2],[3,1]].
            // Формула точная, без таблиц и без сравнений float через ==.
            half Bayer2(half a, half b)
            {
                return 2.0 * a + 3.0 * b - 4.0 * a * b;
            }

            // Bayer 4x4 -> 0..1. Рекурсия M4 = 4*M2 + M2 на блоках 2x2.
            // Только fmod и floor: GLES3-совместимо.
            half Bayer4(float2 p)
            {
                float2 f = floor(p);
                half a = fmod(f.x, 2.0);
                half b = fmod(f.y, 2.0);
                half i = fmod(floor(f.x * 0.5), 2.0);
                half j = fmod(floor(f.y * 0.5), 2.0);
                half m = 4.0 * Bayer2(a, b) + Bayer2(i, j);
                return (m + 0.5) / 16.0;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                half3 albedo = tex.rgb * _Color.rgb;

                if (_VertexColorOn > 0.5)
                    albedo *= i.color.rgb;

                // Подсветка складывается поверх — панель лампы «горит» даже
                // без источников света в комнате.
                half3 col = albedo + _EmissionColor.rgb;

                if (_DitherStrength > 0.001)
                {
                    float2 dp = i.pos.xy / max(1.0, _DitherScale);
                    col += (Bayer4(dp) - 0.5) * (_DitherStrength / 128.0);
                }

                fixed4 outc = fixed4(col, tex.a * _Color.a);

                UNITY_APPLY_FOG(i.fogCoord, outc);

                // Отсечение нужно только если материал реально использует
                // альфу; при нуле ветка всегда проходит.
                if (_AlphaCutoff > 0.001)
                    clip(outc.a - _AlphaCutoff);

                return outc;
            }
            ENDCG
        }
    }

    FallBack Off
}
