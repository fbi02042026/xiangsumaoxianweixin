Shader "PixelTown/UI/BlurBackdrop"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Radius ("Blur Radius (texels)", Float) = 3
        _Desat ("Desaturation (0=color, 1=gray)", Float) = 0.45
        _Darken ("Darken (0=none, 1=black)", Float) = 0.55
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
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            // _MainTex 为 [PerRendererData]（由 Image 渲染时注入），Unity 不会自动生成 TexelSize 声明，需显式声明
            float4 _MainTex_TexelSize;
            float _Radius;
            float _Desat;
            float _Darken;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                // 9-tap blur：中心 + 上下左右 + 四角，权重中心最高
                float2 texel = float2(_Radius / _MainTex_TexelSize.z, _Radius / _MainTex_TexelSize.w);
                float2 uv = IN.texcoord;

                fixed4 c = tex2D(_MainTex, uv) * 0.3183;          // center ~ 1/π
                c += tex2D(_MainTex, uv + float2(texel.x, 0)) * 0.1592;  // right
                c += tex2D(_MainTex, uv - float2(texel.x, 0)) * 0.1592;  // left
                c += tex2D(_MainTex, uv + float2(0, texel.y)) * 0.1592;  // up
                c += tex2D(_MainTex, uv - float2(0, texel.y)) * 0.1592;  // down
                c += tex2D(_MainTex, uv + texel) * 0.0796;               // top-right
                c += tex2D(_MainTex, uv - texel) * 0.0796;               // bottom-left
                c += tex2D(_MainTex, uv + float2(texel.x, -texel.y)) * 0.0796;  // bottom-right
                c += tex2D(_MainTex, uv + float2(-texel.x, texel.y)) * 0.0796;  // top-left

                // 去饱和
                float gray = dot(c.rgb, float3(0.299, 0.587, 0.114));
                c.rgb = lerp(c.rgb, float3(gray, gray, gray), _Desat);

                // 压暗
                c.rgb *= (1.0 - _Darken);

                c *= IN.color;
                return c;
            }
            ENDCG
        }
    }
}
