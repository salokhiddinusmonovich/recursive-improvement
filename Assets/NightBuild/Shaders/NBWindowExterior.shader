// The night outside an institute window: three pre-rendered layers of a grey city in fog (far: sky, blocks and the
// TV tower; mid: blocks and sodium lamps; near: yard fence, bare trees) placed at real depths, so they shift with the
// viewer like a real view (a window to infinity, not a flat picture). Drifting fog sits between the layers, the
// tower's red aviation lights blink, and old wavy glass bends the view slightly. Unlit, opaque, one draw per window.
Shader "NightBuild/WindowExterior"
{
    Properties
    {
        _Far ("Far layer (opaque)", 2D) = "black" {}
        _Mid ("Mid layer (alpha)", 2D) = "black" {}
        _Near ("Near layer (alpha)", 2D) = "black" {}
        _DMid ("Mid depth (m)", Float) = 140
        _DNear ("Near depth (m)", Float) = 32
        _Tan ("tan(half horizontal FOV of the renders)", Float) = 1.428
        _Horizon ("Horizon v", Float) = 0.519
        _Exposure ("Exposure", Float) = 0.72
        _LitBoost ("Lit windows through the fog", Float) = 1.6
        _FogCol ("Fog colour", Color) = (0.15, 0.16, 0.18, 1)
        _FogAmt ("Drifting fog amount", Range(0, 1)) = 0.45
        _FogSpeed ("Fog drift speed", Float) = 0.012
        _Wave ("Old glass waviness", Range(0, 0.03)) = 0.006
        _Seed ("Per-window seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Exterior"
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Far); SAMPLER(sampler_Far);
            TEXTURE2D(_Mid); SAMPLER(sampler_Mid);
            TEXTURE2D(_Near); SAMPLER(sampler_Near);
            CBUFFER_START(UnityPerMaterial)
                float4 _Far_ST, _Mid_ST, _Near_ST, _FogCol;
                float _DMid, _DNear, _Tan, _Horizon, _Exposure, _LitBoost, _FogAmt, _FogSpeed, _Wave, _Seed;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            V vert (A i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS); return o;
            }

            // the bright points of a layer (lit windows, aviation lights): kept apart so the fog can't grey them out
            float3 Glow(float3 c) { return c * saturate((max(c.r, max(c.g, c.b)) - 0.12) * 4.0); }
            float hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x), lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), f.x), f.y);
            }
            float fbm(float2 p) { float a = 0.5, s = 0; for (int k = 0; k < 4; k++) { s += vnoise(p) * a; p = p * 2.03 + 17.1; a *= 0.5; } return s; }

            float2 LayerUV(float2 dir, float2 p, float D)
            {
                float2 q = dir + p / D;
                return float2(0.5 + q.x / (2 * _Tan), _Horizon + q.y / _Tan);   // renders are 2:1, so tan(half vfov) = _Tan / 2
            }

            half4 frag (V i) : SV_Target
            {
                float3 R = normalize(UNITY_MATRIX_M._m00_m10_m20);
                float3 U = normalize(UNITY_MATRIX_M._m01_m11_m21);
                float3 F = normalize(UNITY_MATRIX_M._m02_m12_m22);   // into the exterior
                float3 org = UNITY_MATRIX_M._m03_m13_m23;
                float3 v = normalize(i.positionWS - _WorldSpaceCameraPos);
                float3 d = float3(dot(v, R), dot(v, U), max(dot(v, F), 0.06));
                float2 p = float2(dot(i.positionWS - org, R), dot(i.positionWS - org, U));
                // old drawn glass: low-frequency ripples, mostly horizontal
                float2 wv = float2(sin(p.y * 21 + sin(p.x * 6 + _Seed) * 2.1), sin(p.x * 17 + p.y * 4 + _Seed * 1.7)) * _Wave;
                float2 dir = d.xy / d.z + wv;
                float t = _Time.y;

                float3 col = SAMPLE_TEXTURE2D(_Far, sampler_Far, LayerUV(dir, 0, 1e6)).rgb;
                // red aviation lights: blink at ~0.5 Hz
                float red = saturate((col.r - col.g * 2.2 - 0.04) * 6);
                col *= lerp(1, 0.15 + 0.85 * step(frac(t * 0.45 + _Seed * 0.13), 0.55), red);
                float3 glow = Glow(col) * 0.6;   // far ones are dimmer through 1 km of air

                float2 fuv = dir * 0.35 + float2(t * _FogSpeed + _Seed, 0);
                float fogFar = fbm(fuv * float2(2.0, 5.0));
                col = lerp(col, _FogCol.rgb * 0.55, saturate(fogFar - 0.35) * _FogAmt);

                half4 m = SAMPLE_TEXTURE2D(_Mid, sampler_Mid, LayerUV(dir, p, _DMid));
                col = lerp(col, m.rgb, m.a);
                glow = lerp(glow, Glow(m.rgb) * 0.85, m.a);
                float fogMid = fbm(fuv * float2(3.1, 7.0) + float2(t * _FogSpeed * 1.7, 3.3));
                col = lerp(col, _FogCol.rgb * 0.5, saturate(fogMid - 0.3) * _FogAmt * 0.9);

                half4 n = SAMPLE_TEXTURE2D(_Near, sampler_Near, LayerUV(dir, p, _DNear));
                col = lerp(col, n.rgb, n.a);
                glow = lerp(glow, Glow(n.rgb), n.a);
                // ground mist close to the viewer, thicker low
                float low = saturate(0.5 - dir.y * 2.0);
                float fogNear = fbm(fuv * float2(4.5, 9.0) + float2(t * _FogSpeed * 2.6, 7.7));
                col = lerp(col, _FogCol.rgb * 0.42, saturate(fogNear * low - 0.12) * _FogAmt);
                return half4(col * _Exposure + glow * (_LitBoost - _Exposure) * 0.5, 1);
            }
            ENDHLSL
        }
    }
}
