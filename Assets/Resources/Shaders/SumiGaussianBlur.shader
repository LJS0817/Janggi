Shader "Hidden/Janggi/SumiGaussianBlur"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.9686, 0.9490, 0.9098, 1)
        _BgOpacity ("Background Opacity", Float) = 0.62
        _BlurDir ("Blur Direction", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        // Pass 0: 4-tap anti-aliased downsample + alpha-safe composite onto solid screen background
        Pass
        {
            Name "CompositeDownsample"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            half4 _BaseColor;
            half _BgOpacity;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            inline half3 CompositeSample(float2 uv)
            {
                half4 src = tex2D(_MainTex, uv);
                half alpha = saturate(src.a * _BgOpacity);
                return lerp(_BaseColor.rgb, src.rgb, alpha);
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 d = _MainTex_TexelSize.xy * 0.5;
                half3 c = CompositeSample(i.uv + float2(-d.x, -d.y));
                c += CompositeSample(i.uv + float2( d.x, -d.y));
                c += CompositeSample(i.uv + float2(-d.x,  d.y));
                c += CompositeSample(i.uv + float2( d.x,  d.y));
                return half4(c * 0.25, 1.0);
            }
            ENDCG
        }

        // Pass 1: 13-tap true Gaussian (sigma = 2.0) via 7 bilinear hardware taps along _BlurDir
        Pass
        {
            Name "SeparableGaussian"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _BlurDir;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 dir = _BlurDir.xy;

                half3 sum = tex2D(_MainTex, i.uv).rgb * 0.199678h;

                float2 o1 = dir * 1.407333;
                sum += (tex2D(_MainTex, i.uv + o1).rgb + tex2D(_MainTex, i.uv - o1).rgb) * 0.297322h;

                float2 o2 = dir * 3.294214;
                sum += (tex2D(_MainTex, i.uv + o2).rgb + tex2D(_MainTex, i.uv - o2).rgb) * 0.091848h;

                float2 o3 = dir * 5.201801;
                sum += (tex2D(_MainTex, i.uv + o3).rgb + tex2D(_MainTex, i.uv - o3).rgb) * 0.010991h;

                return half4(sum, 1.0h);
            }
            ENDCG
        }
    }

    Fallback Off
}
