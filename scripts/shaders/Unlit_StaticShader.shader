// Reconstruction of Unlit/StaticShader, which AssetRipper could not export (its
// free edition emits opaque stubs; ShaderExportMode:Decompile is premium).
//
// Evidence it was procedural noise rather than a tinted fill:
//   * six graphics use StaticMaterial, none has a sprite -- _MainTex is unbound
//   * no C# ever touches the material, so the whole effect lived in the shader
//   * their vertex colors are 4x black@a=0.697 and 2x pure red@a=1, which reads
//     as parameters fed to the shader, not colors meant to be seen. A flat
//     stand-in painted those two as solid red squares in the upgrade row.
//
// So: animated monochrome static, opacity from vertex alpha, RGB ignored.
// This is authorship, not restoration -- the original is unrecoverable. It gives
// back the "static" the name promises and keeps the game's monochrome palette.
Shader "Unlit/StaticShader"
{
	Properties
	{
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_Color ("Tint", Color) = (1,1,1,1)

		_StencilComp ("Stencil Comparison", Float) = 8
		_Stencil ("Stencil ID", Float) = 0
		_StencilOp ("Stencil Operation", Float) = 0
		_StencilWriteMask ("Stencil Write Mask", Float) = 255
		_StencilReadMask ("Stencil Read Mask", Float) = 255

		_ColorMask ("Color Mask", Float) = 15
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

		Stencil
		{
			Ref [_Stencil]
			Comp [_StencilComp]
			Pass [_StencilOp]
			ReadMask [_StencilReadMask]
			WriteMask [_StencilWriteMask]
		}

		Cull Off
		Lighting Off
		ZWrite Off
		ZTest [unity_GUIZTestMode]
		Blend SrcAlpha OneMinusSrcAlpha
		ColorMask [_ColorMask]

		Pass
		{
			Name "Default"
		CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0

			#include "UnityCG.cginc"

			struct appdata_t
			{
				float4 vertex   : POSITION;
				float4 color    : COLOR;
				float2 texcoord : TEXCOORD0;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct v2f
			{
				float4 vertex   : SV_POSITION;
				fixed4 color    : COLOR;
				float2 texcoord : TEXCOORD0;
				UNITY_VERTEX_OUTPUT_STEREO
			};

			float4 _MainTex_ST;
			fixed4 _Color;

			v2f vert(appdata_t v)
			{
				v2f OUT;
				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
				OUT.vertex = UnityObjectToClipPos(v.vertex);
				OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
				OUT.color = v.color;
				return OUT;
			}

			float hash(float2 p)
			{
				return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
			}

			fixed4 frag(v2f IN) : SV_Target
			{
				// discrete cells + discrete time steps: flickers like static
				// rather than smearing
				float2 cell = floor(IN.texcoord * 160.0);
				float t = floor(_Time.y * 24.0);
				float n = hash(cell + t);

				float scan = 0.92 + 0.08 * sin(IN.texcoord.y * 600.0);

				fixed3 rgb = fixed3(n, n, n) * scan;
				return fixed4(rgb, IN.color.a * _Color.a);
			}
		ENDCG
		}
	}
}
