// Distant landmarks (TV tower, skyline, dome): flat dark silhouettes against the night sky, ignoring scene fog
// (the fog would erase them at that distance), with a soft haze toward the ground so they sit in the mist.
Shader "NightBuild/FarSilhouette"
{
    Properties
    {
        _Color ("Color", Color) = (0.03, 0.035, 0.04, 1)
        _Haze ("Haze color", Color) = (0.075, 0.08, 0.088, 1)
        _HazeBottom ("Haze bottom (world y)", Float) = 0
        _HazeTop ("Haze top (world y)", Float) = 60
        _HazeMin ("Haze at the top (0..1)", Range(0,1)) = 0.15
    }
    SubShader
    {
        Tags { "Queue"="Geometry+50" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color, _Haze; float _HazeBottom, _HazeTop, _HazeMin;
            struct v2f { float4 pos : SV_POSITION; float wy : TEXCOORD0; };
            v2f vert (float4 v : POSITION) { v2f o; o.pos = UnityObjectToClipPos(v); o.wy = mul(unity_ObjectToWorld, v).y; return o; }
            float4 frag (v2f i) : SV_Target
            {
                float k = saturate((i.wy - _HazeBottom) / max(1, _HazeTop - _HazeBottom));
                float haze = lerp(1, _HazeMin, k);
                return float4(lerp(_Color.rgb, _Haze.rgb, haze), 1);
            }
            ENDHLSL
        }
    }
}
