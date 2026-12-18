// PS2Surface — основной шейдер поверхностей для Built-in Render Pipeline.
//
// Задача: дать «консольный» вид (плоские грани, ступени освещения, дизеринг,
// туман) и при этом одинаково выглядеть на ПК и на Android/GLES3.
//
// Почему не Standard:
//   • Standard — PBR. Ему нужен reflection probe и metallic-gloss карты.
//     На Android `QualitySettings.realtimeReflectionProbes = false`
//     (GameBootstrap.cs:237), поэтому спек без probe выглядит иначе, чем на ПК.
//   • Standard тянет много инструкций на пиксель: на Redmi 9C (Helio G80) это
//     главная статья расхода, а визуально для бэкрумса не даёт ничего.
//
// Написано ВРУЧНУЮ (не surface-шейдер), чтобы контролировать каждый шаг
// и не тащить в сборку лишние варианты PBR.
//
// Освещение: forward base + forward add (по числу источников из
// QualitySettings.pixelLightCount) + ambient из ShadeSH9.
// Тени: собственный ShadowCaster-проход — без него поверхности не бросают тень.
// Туман: штатный Unity-туман (в проекте уже ExponentialSquared, fogDensity 0.015,
// GameBootstrap.cs:127-130). Свой туман НЕ добавляем — иначе он сложится со
// штатным и дальний план станет вдвое темнее.
//
// GLES3-ограничения, которые здесь соблюдены:
//   • нет ddx/ddy (их нет в GLES 2.0-профиле, и они медленные на мобилке);
//   • нет массивов с динамическим индексом;
//   • Bayer 4x4 посчитан формулой без ветвлений и без сравнений float через ==.

Shader "Backrooms/PS2Surface"
{
    Properties
    {
        _MainTex ("Альбедо", 2D) = "white" {}
        _Color ("Цвет", Color) = (1,1,1,1)

        // Нормали оставлены для совместимости с уже существующими наборами
        // текстур (Resources/Textures/*_normal). Если карты нет — не используется.
        _BumpMap ("Нормали", 2D) = "bump" {}
        _BumpScale ("Сила нормалей", Range(0,2)) = 1

        // Объявлены, чтобы старые материалы с этими свойствами не ругались.
        // В PS2-виде блик почти не участвует: смотри _Specular.
        _Glossiness ("Гладкость (для совместимости)", Range(0,1)) = 0.1
        _Metallic ("Металл (для совместимости)", Range(0,1)) = 0

        _Specular ("Блик (доля)", Range(0,1)) = 0.05
        _EmissionColor ("Свечение", Color) = (0,0,0,1)

        // Ступени освещения: 1 = чистая плашка, 3-5 = «консольные» полосы.
        _ColorSteps ("Ступени света", Range(1,16)) = 4

        // Квантование нормали даёт фасеточность на гладких мешах. У кубов
        // (а вся геометрия здесь из кубов) грани и так плоские, поэтому по
        // умолчанию включено слабо.
        _FlatNormals ("Плоские нормали (0/1)", Range(0,1)) = 1

        // Умножение на vertex color: туда можно запечь свет (vertex bake).
        _VertexColorOn ("Vertex color (0/1)", Range(0,1)) = 0

        // Дизеринг. Здесь он ЛОКАЛЬНЫЙ — гасит полосы на ступенях света.
        // Финальный дизеринг кадра делает постобработка; включать оба сразу
        // на максимум не нужно.
        _DitherStrength ("Дизеринг", Range(0,1)) = 0.5
        _DitherScale ("Масштаб дизеринга (px)", Range(1,8)) = 1

        // Нужен BakeStatic (GameBootstrap.cs:479): по нему решается,
        // исключать ли объект из static batching как прозрачный.
        // Без этого свойства прозрачные пятна попадут в общий меш и
        // потеряют сортировку. Не удалять.
        _Mode ("Render Mode (служебное)", Float) = 0

        // Смешивание и запись глубины. По умолчанию — плотный режим.
        // Прозрачный материал выставляет их кодом (_SrcBlend=5, _DstBlend=10,
        // _ZWrite=0), поэтому существующий Props.Blob работает с этим шейдером
        // без переписывания.
        _SrcBlend ("__src", Float) = 1
        _DstBlend ("__dst", Float) = 0
        _ZWrite ("__zw", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 150

        // ------------------------------------------------------------------
        // Основной проход: главный источник света + тени + туман
        // ------------------------------------------------------------------
        Pass
        {
            Name "FORWARD_BASE"
            Tags { "LightMode"="ForwardBase" }

            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            // Вариант с картой нормалей должен существовать всегда: материалы
            // создаются в рантайме, и при сборке shader_feature вырезал бы его.
            #pragma multi_compile _NORMALMAP
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            sampler2D _BumpMap;
            float4 _BumpMap_ST;

            fixed4 _Color;
            half _BumpScale;
            half _Specular;
            fixed4 _EmissionColor;
            half _ColorSteps;
            half _FlatNormals;
            half _VertexColorOn;
            half _DitherStrength;
            half _DitherScale;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                fixed4 color : COLOR;
                // Тень и туман — служебные интерполяторы Unity.
                LIGHTING_COORDS(4, 5)
                UNITY_FOG_COORDS(6)
            };

            // Bayer 2x2 для аргументов 0..1: элементы [[0,2],[3,1]].
            // Формула 2*a + 3*b - 4*a*b подобрана точно по матрице, без таблиц.
            half Bayer2(half a, half b)
            {
                return 2.0 * a + 3.0 * b - 4.0 * a * b;
            }

            // Bayer 4x4 (значения 0..15) -> 0..1.
            //
            // Матрица строится рекурсией M4 = 4*M2 + M2 на блоках 2x2.
            // Всё на fmod от точных малых чисел: без сравнений float через ==,
            // без массивов и без ветвлений — одинаково работает на GLES3 и D3D11.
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

            // Ступенчатое («консольное») освещение. Переход между ступенями
            // мягкий: жёсткая граница на плавном спаде света от точечной лампы
            // читается как концентрические кольца. Мягкие кромки + дизеринг
            // дают зернистый градиент, как на PS1/PS2.
            half Posterize(half x)
            {
                half steps = max(1.0, _ColorSteps);
                half v = x * steps;
                half f = frac(v);
                half k = smoothstep(0.32, 0.68, f);
                return (floor(v) + k) / steps;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                // Нормаль берём по тем же UV, что и альбедо: у примитивов
                // (кубы, капсулы) второй UV-набор пустой, и карта нормалей
                // вырождалась в одну точку.
                o.uv2 = TRANSFORM_TEX(v.uv, _BumpMap);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
                TRANSFER_VERTEX_TO_FRAGMENT(o)
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // --- Альбедо ---
                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;

                if (_VertexColorOn > 0.5)
                    albedo.rgb *= i.color.rgb;

                // --- Нормаль ---
                half3 n = normalize(i.worldNormal);
                #ifdef _NORMALMAP
                    half3 tn = UnpackNormal(tex2D(_BumpMap, i.uv2));
                    tn.xy *= _BumpScale;
                    half3 t = normalize(cross(n, float3(0, 1, 0)) + 1e-5);
                    half3 bt = cross(n, t);
                    n = normalize(t * tn.x + bt * tn.y + n * tn.z);
                #endif

                // Квантование нормали: даёт фасеточность. На кубах эффект
                // почти нулевой, но на любом сглаженном меше включается сразу.
                if (_FlatNormals > 0.5)
                    n = normalize(floor(n * 6.0 + 0.5));

                // --- Основной свет ---
                half3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                half ndl = saturate(dot(n, lightDir));

                // Дизеринг ДО квантизации. Без него границы ступеней света
                // складываются в концентрические кольца вокруг лампы.
                half dstep = 1.0 / max(1.0, _ColorSteps);
                half dlow = 0.0;
                if (_DitherStrength > 0.001)
                    dlow = (Bayer4(i.pos.xy / max(1.0, _DitherScale)) - 0.5) * dstep;

                half stepped = Posterize(ndl + dlow);

                // Затенение по теневой карте: ровно один источник комнаты
                // бросает тень (GameBootstrap.cs:528), остальные не тратят карты.
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos)

                half3 diffuse = albedo.rgb * _LightColor0.rgb * (stepped * atten);

                // Простейший блик без PBR: узкий лоб, тоже ступенями.
                half3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                half3 halfDir = normalize(lightDir + viewDir);
                half spec = Posterize(pow(saturate(dot(n, halfDir)), 24.0) + dlow) * _Specular;

                // Ambient из сферических гармоник. Именно он даёт «заполняющий»
                // свет в углах, где источников нет.
                half3 ambient = ShadeSH9(half4(n, 1.0)) * albedo.rgb;

                half3 col = diffuse + ambient + _EmissionColor.rgb + spec * _LightColor0.rgb;

                // --- Дизеринг ---
                // Амплитуда в долях 1/255: при _DitherStrength = 0.5 это
                // примерно пол-уровня яркости — ровно столько, чтобы разбить
                // ступень, но не превратить картинку в песок.
                if (_DitherStrength > 0.001)
                {
                    float2 dp = i.pos.xy / max(1.0, _DitherScale);
                    half b = Bayer4(dp);
                    col += (b - 0.5) * (_DitherStrength / 128.0);
                }

                fixed4 outc = fixed4(col, albedo.a);

                // --- Штатный туман Unity (ExponentialSquared из настроек) ---
                UNITY_APPLY_FOG(i.fogCoord, outc);

                return outc;
            }
            ENDCG
        }

        // ------------------------------------------------------------------
        // Добавочные источники: угловые лампы, Fill, свет выхода.
        // Blend One One — свет складывается, как в forward-рендере.
        // ------------------------------------------------------------------
        Pass
        {
            Name "FORWARD_ADD"
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            half _ColorSteps;
            half _VertexColorOn;
            half _DitherStrength;
            half _DitherScale;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                fixed4 color : COLOR;
                LIGHTING_COORDS(3, 4)
                UNITY_FOG_COORDS(5)
            };

            half PosterizeAdd(half x)
            {
                half steps = max(1.0, _ColorSteps);
                half v = x * steps;
                half f = frac(v);
                half k = smoothstep(0.32, 0.68, f);
                return (floor(v) + k) / steps;
            }

            // Тот же ordered-дизеринг, что в основном проходе: гасит кольца
            // на границах ступеней у дополнительных источников света.
            half Bayer2Add(half a, half b)
            {
                return 2.0 * a + 3.0 * b - 4.0 * a * b;
            }

            half Bayer4Add(float2 p)
            {
                float2 f = floor(p);
                half a = fmod(f.x, 2.0);
                half b = fmod(f.y, 2.0);
                half i = fmod(floor(f.x * 0.5), 2.0);
                half j = fmod(floor(f.y * 0.5), 2.0);
                half m = 4.0 * Bayer2Add(a, b) + Bayer2Add(i, j);
                return (m + 0.5) / 16.0;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
                TRANSFER_VERTEX_TO_FRAGMENT(o)
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Точечный/прожекторный источник: направление считается от
                // позиции света к пикселю — отсюда отдельная ветка.
                #ifdef USING_DIRECTIONAL_LIGHT
                    half3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                #else
                    half3 lightDir = normalize(_WorldSpaceLightPos0.xyz - i.worldPos);
                #endif

                half3 n = normalize(i.worldNormal);

                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;
                if (_VertexColorOn > 0.5)
                    albedo.rgb *= i.color.rgb;

                half ndl = saturate(dot(n, lightDir));

                half dstep = 1.0 / max(1.0, _ColorSteps);
                half dlow = 0.0;
                if (_DitherStrength > 0.001)
                    dlow = (Bayer4Add(i.pos.xy / max(1.0, _DitherScale)) - 0.5) * dstep;

                half stepped = PosterizeAdd(ndl + dlow);

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos)

                half3 col = albedo.rgb * _LightColor0.rgb * (stepped * atten);

                fixed4 outc = fixed4(col, 0);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, outc, fixed4(0, 0, 0, 0));
                return outc;
            }
            ENDCG
        }

        // ------------------------------------------------------------------
        // Отбрасывание тени. Без этого прохода объекты не дают тени вообще,
        // хотя лампа комнаты её бросает (LightShadows.Hard).
        // ------------------------------------------------------------------
        Pass
        {
            Name "SHADOW_CASTER"
            Tags { "LightMode"="ShadowCaster" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            struct v2f
            {
                V2F_SHADOW_CASTER;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }

    // Если шейдер не собрался — не оставляем чёрный силуэт, а падаем на Diffuse.
    FallBack "Diffuse"
}
