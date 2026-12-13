// A window that reflects: samples a mirror camera's image in screen space (x flipped, which makes it a reflection),
// brighter parts reflect more, so the dark street still shows through the glass.
Shader "NightBuild/WindowReflection"
{
    Properties
    {
        _ReflTex ("Reflection", 2D) = "black" {}
        _Strength ("Strength", Range(0, 1)) = 0.55
        _Tint ("Tint", Color) = (0.85, 0.92, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _ReflTex; float _Strength; float4 _Tint;
            struct v2f { float4 pos : SV_POSITION; float4 sp : TEXCOORD0; float2 uv : TEXCOORD1; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.sp = ComputeScreenPos(o.pos); o.uv = v.texcoord.xy; return o; }
            float4 frag (v2f i) : SV_Target
            {
                float2 s = i.sp.xy / i.sp.w;
                float3 c = tex2D(_ReflTex, float2(1 - s.x, s.y)).rgb * _Tint.rgb;
                float lum = dot(c, float3(0.3, 0.59, 0.11));
                // fade at the window's edges (frames, rubber)
                float2 e = min(i.uv, 1 - i.uv);
                float edge = saturate(min(e.x, e.y) * 25);
                float a = _Strength * saturate(0.3 + lum * 2.2) * edge;
                return float4(c * 1.15, a);
            }
            ENDHLSL
        }
    }
}
