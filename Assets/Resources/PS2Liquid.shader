// PS2Liquid — заражающая жидкость (компонент LiquidZone).
//
// Что даёт: анимированную рябь по нормали, дешёвое отражение окружения из
// кубмапы, полупрозрачность и дизеринг. Всё без PBR и без ddx/ddy.
//
// Отражение — НЕ настоящий рейтрейсинг: берём вектор отражения от камеры и
// читаем кубмапу. Кубмапу задаёт материал (по умолчанию чёрная, тогда лужа
// просто темнеет по краям от френеля, что для бэкрумса тоже читаемо).
//
// Совместимость: LiquidZone.cs создаёт материал сам и пишет в _Color,
// поэтому главное свойство цвета называется так же, как в Standard.

Shader "Backrooms/PS2Liquid"
{
    Properties
    {
        _MainTex ("Альбедо (шум/пятна)", 2D) = "white" {}
        _Color ("Цвет жидкости", Color) = (0.03, 0.07, 0.06, 0.9)

        _Cube ("Отражение (Cubemap)", Cube) = "black" {}
        _ReflectionStrength ("Сила отражения", Range(0,1)) = 0.55
        _FresnelPower ("Сжатие френеля", Range(1,8)) = 4

        // Рябь: две волны с разной частотой и скоростью дают непериодическую
        // поверхность — одна синусоида выглядит как «клетка».
        _WaveScale ("Частота волны", Range(0.1,8)) = 2.2
        _WaveSpeed ("Скорость волны", Range(0,3)) = 0.35
        _WaveStrength ("Сила ряби", Range(0,1)) = 0.22

        _Specular ("Блик", Range(0,1)) = 0.35
        _DitherStrength ("Дизеринг", Range(0,1)) = 0.5
        _DitherScale ("Масштаб дизеринга (px)", Range(1,8)) = 1

        // Служебное для BakeStatic: не удалять (см. PS2Surface).
        _Mode ("Render Mode (служебное)", Float) = 3
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        LOD 100

        Pass
        {
            Name "LIQUID"

            // Жидкость прозрачная и не пишет в глубину — иначе она перекрыла бы
            // всё, что ниже неё по сортировке.
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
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

            samplerCUBE _Cube;
            half _ReflectionStrength;
            half _FresnelPower;

            half _WaveScale;
            half _WaveSpeed;
            half _WaveStrength;

            half _Specular;
            half _DitherStrength;
            half _DitherScale;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            half Bayer2(half a, half b)
            {
                return 2.0 * a + 3.0 * b - 4.0 * a * b;
            }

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
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // --- Рябь ---
                // Нормаль возмущаем двумя бегущими волнами по мировым XZ.
                // Высоты не считаем: для вида важна только наклонная нормаль,
                // а это дешевле, чем настоящая волновая симуляция.
                half t = _Time.y * _WaveSpeed;
                half2 p = i.worldPos.xz * _WaveScale;
                half w1 = sin(p.x + t * 6.2831);
                half w2 = sin(p.y * 1.7 - t * 4.1);
                half2 slope = half2(w1, w2) * _WaveStrength;

                half3 n = normalize(i.worldNormal + half3(slope.x, 0.0, slope.y));

                // --- Отражение (fake) ---
                half3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                half3 refl = reflect(-viewDir, n);

                // Своя кубмапа, если задана; иначе — окружение сцены.
                // Кубмапа по умолчанию «black», поэтому отличаем её по яркости:
                // почти чёрная означает «не задана».
                half3 ownRefl = texCUBE(_Cube, refl).rgb;
                half ownLum = dot(ownRefl, half3(0.299, 0.587, 0.114));
                half3 skyRefl = UNITY_SAMPLE_TEXCUBE(unity_SpecCube0, refl).rgb;
                half3 env = lerp(skyRefl, ownRefl, smoothstep(0.002, 0.02, ownLum));

                // --- Френель ---
                half fres = pow(saturate(1.0 - saturate(dot(n, viewDir))), _FresnelPower);

                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;

                // Чем ближе к скользящему углу — тем больше отражения и тем
                // плотнее жидкость. Так лужа перестаёт быть «плёнкой» вблизи.
                half3 col = lerp(albedo.rgb, env * _ReflectionStrength, saturate(fres));
                col += _Specular * fres;

                half alpha = saturate(albedo.a * lerp(0.85, 1.0, fres));

                if (_DitherStrength > 0.001)
                {
                    float2 dp = i.pos.xy / max(1.0, _DitherScale);
                    col += (Bayer4(dp) - 0.5) * (_DitherStrength / 128.0);
                }

                fixed4 outc = fixed4(col, alpha);
                UNITY_APPLY_FOG(i.fogCoord, outc);
                return outc;
            }
            ENDCG
        }
    }

    FallBack Off
}
