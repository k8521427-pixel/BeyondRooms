Shader "Backrooms/PS2Lit"
{
    Properties
    {
        _MainTex ("Текстура", 2D) = "white" {}
        _Color ("Цвет", Color) = (1,1,1,1)
        _BumpMap ("Нормали", 2D) = "bump" {}
        _BumpScale ("Сила нормалей", Range(0,1)) = 0.35
        _Glossiness ("Гладкость", Range(0,1)) = 0.12
        _Metallic ("Металл", Range(0,1)) = 0
        _EmissionColor ("Свечение", Color) = (0,0,0,0)
        _FogStrength ("Сила тумана", Range(0,1)) = 1
        _ColorSteps ("Ступени света", Range(2,8)) = 4
        _DitherStrength ("Дизеринг", Range(0,1)) = 0.12
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        CGPROGRAM
        #pragma surface surf PS2 fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BumpMap;
        fixed4 _Color;
        half _BumpScale;
        half _Glossiness;
        half _Metallic;
        fixed4 _EmissionColor;
        half _FogStrength;
        half _ColorSteps;
        half _DitherStrength;

        struct Input
        {
            float2 uv_MainTex;
            float2 uv_BumpMap;
            float3 worldPos;
            float4 screenPos;
        };

        float Dither4(float2 position)
        {
            // 4x4 Bayer, совместим с CG/ShaderLab (без статических массивов)
            float2 p = floor(abs(position)) % 4.0;
            float v = 0.0;
            if (p.y == 0.0) { v = (p.x == 0.0 ? 0.0 : (p.x == 1.0 ? 8.0 : (p.x == 2.0 ? 2.0 : 10.0))); }
            else if (p.y == 1.0) { v = (p.x == 0.0 ? 12.0 : (p.x == 1.0 ? 4.0 : (p.x == 2.0 ? 14.0 : 6.0))); }
            else if (p.y == 2.0) { v = (p.x == 0.0 ? 3.0 : (p.x == 1.0 ? 11.0 : (p.x == 2.0 ? 1.0 : 9.0))); }
            else { v = (p.x == 0.0 ? 15.0 : (p.x == 1.0 ? 7.0 : (p.x == 2.0 ? 13.0 : 5.0))); }
            return (v + 0.5) / 16.0;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 albedo = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = albedo.rgb;
            o.Alpha = albedo.a;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_BumpMap), _BumpScale);
            o.Emission = _EmissionColor.rgb;
        }

        half4 LightingPS2(SurfaceOutput s, half3 lightDir, half atten)
        {
            half ndl = saturate(dot(s.Normal, lightDir));
            half steps = max(2.0, _ColorSteps);
            half stepped = floor(ndl * steps + 0.5) / steps;
            half3 diffuse = s.Albedo * _LightColor0.rgb * (stepped * atten);
            half3 ambient = s.Albedo * UNITY_LIGHTMODEL_AMBIENT.rgb;
            return half4(diffuse + ambient + s.Emission, s.Alpha);
        }
        ENDCG

        Pass
        {
            Name "DITHER_FOG"
            Tags { "LightMode"="Always" }
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _CameraDepthTexture;
            half _FogStrength;
            half _DitherStrength;
            fixed4 _Color;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return fixed4(0, 0, 0, 0);
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
