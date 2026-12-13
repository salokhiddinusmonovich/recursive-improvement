// CCTV look for the security-post feeds: black and white, fisheye barrel, grain, scanlines, vignette, a rolling bar.
// _Static (0..1) blends to pure noise for camera switches and the stare scare.
Shader "NightBuild/CCTV"
{
    Properties
    {
        _MainTex ("Feed", 2D) = "black" {}
        _Static ("Static", Range(0,1)) = 0
        _Bright ("Brightness", Float) = 1.25
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            ZWrite On Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float _Static, _Bright;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            float hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            fixed4 frag (v2f i) : SV_Target
            {
                float2 c = i.uv - 0.5;
                float r2 = dot(c, c);
                float2 uv = 0.5 + c * (1.0 - 0.28 * r2);          // fisheye barrel
                float t = _Time.y;
                float lum = 0;
                if (uv.x > 0 && uv.x < 1 && uv.y > 0 && uv.y < 1)
                {
                    float3 col = tex2D(_MainTex, uv).rgb;
                    lum = dot(col, float3(0.3, 0.59, 0.11)) * _Bright;
                    lum = pow(saturate(lum), 0.8);
                }
                float g = hash(floor(i.uv * float2(320, 240)) + frac(t * 7.13));
                lum += (g - 0.5) * 0.12;                              // grain
                lum *= 0.88 + 0.12 * sin(i.uv.y * 240 * 3.14159);     // scanlines
                float bar = frac(i.uv.y * 0.7 - t * 0.09);
                lum += smoothstep(0.0, 0.04, bar) * (1 - smoothstep(0.04, 0.09, bar)) * 0.06;   // slow rolling bar
                lum *= saturate(1.15 - r2 * 2.2);                     // vignette
                lum = lerp(lum, g, _Static);
                return fixed4(lum * 0.92, lum, lum * 0.94, 1);
            }
            ENDCG
        }
    }
}
