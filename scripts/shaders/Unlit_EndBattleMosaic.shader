// Reconstruction of Unlit/EndBattleMosaic -- the block-dissolve wipe at the end of
// combat. AssetRipper's free edition exports only opaque stubs, but
// BattleEndOverlayView.cs pins the contract precisely:
//
//     const float MAX_DIVISION_FACTOR = 300f;
//     overlayImage.material.SetFloat("_MosaicDivisionFactor", 300f);    // on start
//     float divisionFactor = (1f - animationCurve.Evaluate(t)) * 300f;  // each frame
//
// So the property is BOTH the cell count and the progress: it runs 300 -> 0, and
// coverage is recoverable as (1 - factor/300). The graphic is a sprite-less,
// texture-less quad whose vertex colour is (0,0,0,1) -- here the colour really IS
// a colour, unlike StaticShader where it was a parameter.
//
// Cells flip opaque once their per-cell hash falls under coverage, so the screen
// dissolves to black in blocks that grow as the factor falls. The flat stand-in
// ignored the property and painted solid black: a hard cut, not a wipe.
Shader "Unlit/EndBattleMosaic"
{
	Properties
	{
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_Color ("Tint", Color) = (1,1,1,1)

		_MosaicDivisionFactor ("Mosaic Division Factor", Float) = 300

		_StencilComp ("Stencil Comparison", Float) = 8
		_Stencil ("Stencil ID", Float) = 0
		_StencilOp ("Stencil Operation", Float) = 0
		_StencilWriteMask ("Stencil Write Mask", Float) = 255
		_StencilReadMask ("Stencil Read Mask", Float) = 255

		_ColorMask ("Color Mask", Float) = 15
	}

	SubShader
	{
		Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }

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

			sampler2D _MainTex;
			float4 _MainTex_ST;
			fixed4 _Color;
			float _MosaicDivisionFactor;

			v2f vert(appdata_t v)
			{
				v2f OUT;
				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
				OUT.vertex = UnityObjectToClipPos(v.vertex);
				OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
				OUT.color = v.color * _Color;
				return OUT;
			}

			float hash(float2 p)
			{
				return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
			}

			fixed4 frag(v2f IN) : SV_Target
			{
				float factor   = clamp(_MosaicDivisionFactor, 1.0, 300.0);
				float coverage = saturate(1.0 - factor / 300.0);

				float2 cell = floor(IN.texcoord * factor);
				float r = hash(cell);

				// softened so the dissolve reads as a wipe, not a strobe
				float a = smoothstep(r - 0.06, r + 0.06, coverage);

				fixed4 c = IN.color;
				c.a *= a;
				return c;
			}
		ENDCG
		}
	}
}
