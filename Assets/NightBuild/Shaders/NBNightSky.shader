// Overcast night sky for the street: near-black zenith, horizon matching the fog, a faint warm city glow low down.
Shader "NightBuild/NightSky"
{
    Properties
    {
        _Top ("Zenith", Color) = (0.012, 0.014, 0.018, 1)
        _Horizon ("Horizon (= fog)", Color) = (0.075, 0.08, 0.088, 1)
        _Glow ("City glow", Color) = (0.16, 0.1, 0.06, 1)
        _GlowHeight ("Glow height", Range(0.01, 0.5)) = 0.12
        _GlowDir ("Glow direction (xz)", Vector) = (0.3, 0, 1, 0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Top, _Horizon, _Glow, _GlowDir; float _GlowHeight;
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert (float4 v : POSITION) { v2f o; o.pos = UnityObjectToClipPos(v); o.dir = v.xyz; return o; }
            float4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = saturate(d.y);
                float3 c = lerp(_Horizon.rgb, _Top.rgb, pow(h, 0.45));
                float side = 0.55 + 0.45 * saturate(dot(normalize(float2(d.x, d.z) + 1e-4), normalize(_GlowDir.xz)));
                c += _Glow.rgb * exp(-h / _GlowHeight) * side * step(-0.05, d.y);
                if (d.y < 0) c = _Horizon.rgb;
                // faint cloud mottling
                float n = frac(sin(dot(floor(d.xz / max(0.15, h + 0.15) * 6.0), float2(12.9898, 78.233))) * 43758.5453);
                c *= 1.0 + (n - 0.5) * 0.04 * h;
                return float4(c, 1);
            }
            ENDHLSL
        }
    }
}
