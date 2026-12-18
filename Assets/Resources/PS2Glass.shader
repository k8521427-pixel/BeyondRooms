// PS2Glass — стёкла и зеркала.
//
// Отличия от PS2Liquid: поверхность неподвижна, поэтому ряби нет, а отражение
// занимает большую долю — как у стекла/зеркала. Прозрачность даёт видеть, что
// за плоскостью; отражение — кубмапа (fake, не настоящий рейтрейсинг).
//
// Для НАСТОЯЩЕГО зеркала (плоское отражение сцены) нужен рендер сцены в
// текстуру — это отдельный скрипт (FakeReflection), шейдер принимает его
// результат через _ReflectionTex. Если он не задан, работает кубмапа.

Shader "Backrooms/PS2Glass"
{
    Properties
    {
        _MainTex ("Тонировка/грязь", 2D) = "white" {}
        _Color ("Цвет стекла", Color) = (0.55, 0.62, 0.62, 0.22)

        _Cube ("Отражение (Cubemap)", Cube) = "black" {}
        // Плоское отражение от скрипта. Если не передано — остаётся белым,
        // и вклад берётся только из кубмапы.
        _ReflectionTex ("Плоское отражение (RT)", 2D) = "white" {}

        _ReflectionStrength ("Сила отражения", Range(0,1)) = 0.6
        // Скрипт плоского отражения (FakeReflection) выставляет это в 1,
        // когда действительно подготовил _ReflectionTex. Пока 0 — берётся
        // кубмапа, иначе белая текстура засветила бы стекло.
        _PlanarStrength ("Вклад плоского отражения (служебное)", Range(0,1)) = 0
        _FresnelPower ("Сжатие френеля", Range(1,8)) = 3
        _Tint ("Плотность стекла", Range(0,1)) = 0.35

        _ScratchStrength ("Царапины/грязь", Range(0,1)) = 0.15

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
            Name "GLASS"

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
            sampler2D _ReflectionTex;
            samplerCUBE _Cube;

            fixed4 _Color;
            half _ReflectionStrength;
            half _PlanarStrength;
            half _FresnelPower;
            half _Tint;
            half _ScratchStrength;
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
                float4 screenPos : TEXCOORD3;
                UNITY_FOG_COORDS(4)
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
                o.screenPos = ComputeScreenPos(o.pos);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half3 n = normalize(i.worldNormal);
                half3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                half fres = pow(saturate(1.0 - saturate(dot(n, viewDir))), _FresnelPower);

                fixed4 tint = tex2D(_MainTex, i.uv) * _Color;

                // Плоское отражение, если скрипт его подготовил.
                half2 suv = i.screenPos.xy / max(1e-4, i.screenPos.w);
                half3 planar = tex2D(_ReflectionTex, suv).rgb;

                // Кубмапа как запасной вариант.
                half3 refl = reflect(-viewDir, n);
                half3 sky = UNITY_SAMPLE_TEXCUBE(unity_SpecCube0, refl).rgb;
                half3 own = texCUBE(_Cube, refl).rgb;
                half ownLum = dot(own, half3(0.299, 0.587, 0.114));
                half3 env = lerp(sky, own, smoothstep(0.002, 0.02, ownLum));

                // Плоское отражение перекрывает кубмапу только когда скрипт
                // реально его подготовил (_PlanarStrength = 1).
                half3 reflection = lerp(env, planar, saturate(_PlanarStrength));

                // Грязь и царапины: та же текстура, но в высоких значениях
                // яркости — она гасит отражение полосами.
                half scratch = saturate(1.0 - (1.0 - tint.r) * _ScratchStrength);

                half3 col = lerp(tint.rgb, reflection * _ReflectionStrength, saturate(fres)) * scratch;

                half alpha = saturate(tint.a + fres * _Tint);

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
