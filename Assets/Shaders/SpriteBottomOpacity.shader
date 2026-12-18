Shader "Custom/SpriteBottomOpacity"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _BottomZone ("Bottom Wall Height (UV V)", Range(0.0, 0.5)) = 0.27
        _TopZone ("Top Wall Start (UV V, 1=Off)", Range(0.5, 1.0)) = 1.0
        _BottomAlpha ("Boosted Wall Opacity", Range(0.0, 1.0)) = 0.92
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float _BottomZone;
            float _TopZone;
            float _BottomAlpha;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, IN.texcoord) * IN.color;

                if (c.a > 0.02)
                {
                    float edgeFade = smoothstep(0.02, 0.14, c.a);
                    float boosted = max(c.a, _BottomAlpha * edgeFade);
                    float blendFactor = 0.0;

                    if (_BottomZone > 0.001 && IN.texcoord.y < _BottomZone)
                        blendFactor = max(blendFactor, smoothstep(_BottomZone, _BottomZone - 0.04, IN.texcoord.y));

                    if (_TopZone < 0.999 && IN.texcoord.y > _TopZone)
                        blendFactor = max(blendFactor, smoothstep(_TopZone, _TopZone + 0.04, IN.texcoord.y));

                    c.a = lerp(c.a, boosted, blendFactor);
                }

                return c;
            }
            ENDCG
        }
    }
}
