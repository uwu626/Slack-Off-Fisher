// 會動的天空（Built-in Render Pipeline，支援 VR 單通道雙眼）
// 跟 Unity 內建的 Skybox/6 Sided 幾乎一樣（同樣 6 張圖、同樣的 _Tint / _Exposure / _Rotation），差別只有：
//   內建的只能「整片天空一起轉」，貼圖裡畫死的太陽會跟著雲一起跑，但場景的影子不會動，看久了很假。
//   這支把貼圖裡的太陽蓋成藍天，再在固定的方向重新畫一顆 → 雲會飄、太陽不動。
// 使用者：WeatherController（晴天天空），不用自己建材質。放在 Resources 資料夾，打包到 Quest 才會被包含
Shader "Hidden/SOF/DriftingSky"
{
    Properties
    {
        _Tint ("Tint Color", Color) = (.5, .5, .5, .5)
        [Gamma] _Exposure ("Exposure", Range(0, 8)) = 1.0
        _Rotation ("Rotation", Range(0, 360)) = 0
        [NoScaleOffset] _FrontTex ("Front [+Z]   (HDR)", 2D) = "grey" {}
        [NoScaleOffset] _BackTex ("Back [-Z]   (HDR)", 2D) = "grey" {}
        [NoScaleOffset] _LeftTex ("Left [+X]   (HDR)", 2D) = "grey" {}
        [NoScaleOffset] _RightTex ("Right [-X]   (HDR)", 2D) = "grey" {}
        [NoScaleOffset] _UpTex ("Up [+Y]   (HDR)", 2D) = "grey" {}
        [NoScaleOffset] _DownTex ("Down [-Y]   (HDR)", 2D) = "grey" {}

        // 貼圖裡太陽的方向（貼圖自己的座標，還沒轉）、重新畫的太陽方向（世界座標）
        _SunInTexture ("Sun In Texture", Vector) = (0.8095, 0.5842, 0.0577, 0)
        _SunDirection ("Sun Direction", Vector) = (0.8095, 0.5842, 0.0577, 0)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        CGINCLUDE
        #include "UnityCG.cginc"

        half4 _Tint;
        half _Exposure;
        float _Rotation;
        float4 _SunInTexture;
        float4 _SunDirection;

        struct appdata_t
        {
            float4 vertex : POSITION;
            float2 texcoord : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct v2f
        {
            float4 vertex : SV_POSITION;
            float2 texcoord : TEXCOORD0;
            float3 texDir : TEXCOORD1;     // 貼圖座標的方向
            float3 worldDir : TEXCOORD2;   // 轉過之後的方向
            UNITY_VERTEX_OUTPUT_STEREO
        };

        float3 RotateY (float3 v, float degrees)
        {
            float a = degrees * UNITY_PI / 180.0;
            float s, c;
            sincos(a, s, c);
            return float3(c * v.x - s * v.z, v.y, s * v.x + c * v.z);
        }

        v2f vert (appdata_t v)
        {
            v2f o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(v2f, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 rotated = RotateY(v.vertex.xyz, _Rotation);
            o.vertex = UnityObjectToClipPos(rotated);
            o.texcoord = v.texcoord;
            o.texDir = v.vertex.xyz;
            o.worldDir = rotated;
            return o;
        }

        half4 sky_frag (v2f i, sampler2D smp, half4 smpDecode)
        {
            half3 c = DecodeHDR(tex2D(smp, i.texcoord), smpDecode);

            // 1. 貼圖裡的太陽和它旁邊的光暈 → 蓋成同高度的藍天；被太陽照到過曝的雲壓回一般白雲的亮度
            float3 t = normalize(i.texDir);
            float dTex = acos(clamp(dot(t, _SunInTexture.xyz), -1.0, 1.0)) * 57.29578;
            half3 blue = half3(0.100, 0.220, 0.400) * exp((0.584 - t.y) * 1.5);
            c = lerp(blue, min(c, 1.3), smoothstep(11.0, 17.0, dTex));

            // 2. 在固定的方向重新畫太陽：核心 + 兩層光暈（亮度照原圖量的）
            float3 w = normalize(i.worldDir);
            float d = acos(clamp(dot(w, _SunDirection.xyz), -1.0, 1.0)) * 57.29578;
            half disc = 1.0 - smoothstep(1.6, 2.1, d);
            half3 glow = half3(1.0, 1.0, 1.0) * exp(-max(d - 1.8, 0.0) * 0.85) + half3(0.16, 0.17, 0.18) * exp(-d * 0.18);
            c = lerp(c + glow, half3(244.0, 232.0, 207.0), disc);

            c = c * _Tint.rgb * unity_ColorSpaceDouble.rgb;
            c *= _Exposure;
            return half4(c, 1);
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            sampler2D _FrontTex;
            half4 _FrontTex_HDR;
            half4 frag (v2f i) : SV_Target { return sky_frag(i, _FrontTex, _FrontTex_HDR); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            sampler2D _BackTex;
            half4 _BackTex_HDR;
            half4 frag (v2f i) : SV_Target { return sky_frag(i, _BackTex, _BackTex_HDR); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            sampler2D _LeftTex;
            half4 _LeftTex_HDR;
            half4 frag (v2f i) : SV_Target { return sky_frag(i, _LeftTex, _LeftTex_HDR); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            sampler2D _RightTex;
            half4 _RightTex_HDR;
            half4 frag (v2f i) : SV_Target { return sky_frag(i, _RightTex, _RightTex_HDR); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            sampler2D _UpTex;
            half4 _UpTex_HDR;
            half4 frag (v2f i) : SV_Target { return sky_frag(i, _UpTex, _UpTex_HDR); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            sampler2D _DownTex;
            half4 _DownTex_HDR;
            half4 frag (v2f i) : SV_Target { return sky_frag(i, _DownTex, _DownTex_HDR); }
            ENDCG
        }
    }
}
