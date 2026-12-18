// BeautySurface — «красивый» шейдер поверхностей вместо Standard/PS2.
//
// Задача: убрать «серый пластик» и ступенчатый свет, но остаться дешёвым
// для мобильного GLES3.
//
// Что даёт по сравнению с PS2Surface:
//   • гладкое освещение вместо ступеней (никакой постеризации);
//   • мягкий блик Блинна-Фонга с настраиваемой силой и шириной;
//   • подсветку краёв (френель) — силуэты предметов перестают сливаться
//     с фоном, это самый заметный «дорогой» эффект за копейки;
//   • карту нормалей и карту гладкости (альфа metallic-gloss), если они есть;
//   • тот же штатный туман Unity и тени.
//
// Почему не Standard: Standard тянет PBR-ветки и требует reflection probe.
// На Android `realtimeReflectionProbes = false`, поэтому PBR-спек без probe
// выглядит иначе, чем на ПК. Здесь освещение целиком предсказуемое.
//
// Написано вручную, без surface-шейдера: контроль над каждым шагом и меньше
// вариантов компиляции.
//
// GLES3: без ddx/ddy, без массивов с динамическим индексом.

Shader "Backrooms/BeautySurface"
{
    Properties
    {
        _MainTex ("Альбедо", 2D) = "white" {}
        _Color ("Цвет", Color) = (1,1,1,1)

        _BumpMap ("Нормали", 2D) = "bump" {}
        _BumpScale ("Сила нормалей", Range(0,2)) = 1

        // Гладкость 0..1: используется как показатель степени блика.
        _Glossiness ("Гладкость", Range(0,1)) = 0.35
        // Карта гладкости в альфе (как в Standard) — если материал её задаёт.
        _MetallicGlossMap ("Карта гладкости (альфа)", 2D) = "white" {}
        _Metallic ("Металл (влияет на цвет блика)", Range(0,1)) = 0

        _SpecularStrength ("Сила блика", Range(0,2)) = 0.35
        _SpecularTint ("Цвет блика", Color) = (1,1,1,1)

        // Подсветка краёв. Основа «дорогого» вида: тонкий светлый контур.
        _RimColor ("Цвет подсветки краёв", Color) = (1.0, 0.97, 0.88, 1)
        _RimPower ("Сжатие подсветки", Range(0.5,8)) = 3.5
        _RimStrength ("Сила подсветки краёв", Range(0,2)) = 0.35

        _EmissionColor ("Свечение", Color) = (0,0,0,1)

        // Смешивание: по умолчанию плотный режим. Прозрачные материалы
        // (пятна, лужи) выставляют эти свойства кодом.
        _SrcBlend ("__src", Float) = 1
        _DstBlend ("__dst", Float) = 0
        _ZWrite ("__zw", Float) = 1

        // Служебное для BakeStatic: по нему решается, исключать ли объект из
        // static batching как прозрачный. Не удалять.
        _Mode ("Render Mode (служебное)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        // ------------------------------------------------------------------
        // Основной источник света + тени + туман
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
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            sampler2D _BumpMap;
            float4 _BumpMap_ST;
            sampler2D _MetallicGlossMap;

            fixed4 _Color;
            half _BumpScale;
            half _Glossiness;
            half _Metallic;
            half _SpecularStrength;
            fixed4 _SpecularTint;
            fixed4 _RimColor;
            half _RimPower;
            half _RimStrength;
            fixed4 _EmissionColor;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                LIGHTING_COORDS(4, 5)
                UNITY_FOG_COORDS(6)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.uv2 = TRANSFORM_TEX(v.uv2, _BumpMap);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_VERTEX_TO_FRAGMENT(o)
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;

                half3 n = normalize(i.worldNormal);

                // Карта нормалей: тангенты примитивов куба не заданы, поэтому
                // строим базис от нормали и мировой «вверх». Для кубов этого
                // достаточно, а лишняя зависимость от TANGENT не нужна.
                #ifdef _NORMALMAP
                    half3 tn = UnpackNormal(tex2D(_BumpMap, i.uv2));
                    tn.xy *= _BumpScale;
                    half3 up = abs(n.y) > 0.95 ? half3(1, 0, 0) : half3(0, 1, 0);
                    half3 t = normalize(cross(up, n));
                    half3 bt = cross(n, t);
                    n = normalize(t * tn.x + bt * tn.y + n * tn.z);
                #endif

                half3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                half3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                half ndl = saturate(dot(n, lightDir));

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos)

                // Диффуз.
                half3 diffuse = albedo.rgb * _LightColor0.rgb * (ndl * atten);

                // Гладкость: из карты (альфа) или скаляром.
                half smooth = _Glossiness;
                #ifdef _METALLICGLOSSMAP
                    smooth = tex2D(_MetallicGlossMap, i.uv).a;
                #endif

                // Блик Блинна-Фонга. Степень растёт с гладкостью: 4 (матовая
                // краска) … 132 (почти зеркало). Дешевле PBR и предсказуем.
                half3 halfDir = normalize(lightDir + viewDir);
                half specPower = lerp(4.0, 132.0, smooth);
                half spec = pow(saturate(dot(n, halfDir)), specPower);
                // Металл красит блик в цвет альбедо, диэлектрик — в свой цвет.
                half3 specTint = lerp(_SpecularTint.rgb, albedo.rgb, _Metallic);
                half3 specular = specTint * _LightColor0.rgb * (spec * _SpecularStrength * atten);

                // Ambient из сферических гармоник — заполняет тени без источников.
                half3 ambient = ShadeSH9(half4(n, 1.0)) * albedo.rgb;

                // Френель: чем ближе к силуэту, тем ярче. Даёт «дорогой» контур.
                half fres = pow(saturate(1.0 - saturate(dot(n, viewDir))), _RimPower);
                half3 rim = _RimColor.rgb * (fres * _RimStrength) * albedo.rgb;

                half3 col = diffuse + ambient + specular + rim + _EmissionColor.rgb;

                fixed4 outc = fixed4(col, albedo.a);
                UNITY_APPLY_FOG(i.fogCoord, outc);
                return outc;
            }
            ENDCG
        }

        // ------------------------------------------------------------------
        // Дополнительные источники (угловые лампы, Fill, свет выхода)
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
            half _SpecularStrength;
            fixed4 _SpecularTint;
            half _Glossiness;
            half _Metallic;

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
                LIGHTING_COORDS(3, 4)
                UNITY_FOG_COORDS(5)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_VERTEX_TO_FRAGMENT(o)
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                #ifdef USING_DIRECTIONAL_LIGHT
                    half3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                #else
                    half3 lightDir = normalize(_WorldSpaceLightPos0.xyz - i.worldPos);
                #endif

                half3 n = normalize(i.worldNormal);
                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;
                half ndl = saturate(dot(n, lightDir));

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos)

                half3 diffuse = albedo.rgb * _LightColor0.rgb * (ndl * atten);

                half3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                half3 halfDir = normalize(lightDir + viewDir);
                half spec = pow(saturate(dot(n, halfDir)), lerp(4.0, 132.0, _Glossiness));
                half3 specTint = lerp(_SpecularTint.rgb, albedo.rgb, _Metallic);
                half3 specular = specTint * _LightColor0.rgb * (spec * _SpecularStrength * atten);

                fixed4 outc = fixed4(diffuse + specular, 0);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, outc, fixed4(0, 0, 0, 0));
                return outc;
            }
            ENDCG
        }

        // ------------------------------------------------------------------
        // Отбрасывание тени: без этого прохода объекты не дают тень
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

            struct v2f { V2F_SHADOW_CASTER; };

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

    FallBack "Diffuse"
}
