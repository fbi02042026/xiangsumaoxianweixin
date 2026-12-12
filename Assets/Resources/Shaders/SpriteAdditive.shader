// 光效用「加色混合」（Blend SrcAlpha One）：颜色叠到背景上会变亮，而不是像普通半透明那样
// 「糊一层灰」。这是参考图那种发光质感的根本（普通 Alpha 混合做不出「亮」）。
//
// 用法：SpriteRenderer.sharedMaterial 指到本材质；贴图请用「纯白 + 亮度写在 alpha」的图，
// 颜色走 SpriteRenderer.color 乘品质色。材质实例全场共用一个（可合批）。
Shader "PixelAdventure/SpriteAdditive"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        // 亮芯泛白：alpha 越高的像素越往白色靠（参考图里那根芯是白的，边缘才是品质色）
        _Whiteness ("Core Whiteness", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Fog { Mode Off }
        Blend SrcAlpha One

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
            float _Whiteness;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 贴图是白色 + alpha 亮度，这里只让 tint 与 alpha 生效；不要预乘 rgb，否则 alpha 会乘两次
                fixed4 c = tex2D(_MainTex, i.texcoord) * i.color;
                // 最亮的那部分（alpha 高）往白提三档，模拟「亮芯发白、边缘带色」
                fixed w = saturate(c.a * c.a * c.a * _Whiteness);
                c.rgb = lerp(c.rgb, fixed3(1, 1, 1), w);
                return c;
            }
            ENDCG
        }
    }

    Fallback Off
}
