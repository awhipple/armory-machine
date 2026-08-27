// Reconstruction of a shader AssetRipper could not export (its free edition emits
// opaque stubs; ShaderExportMode:Decompile is a premium feature). The original
// FlipTextShader's motion (the digit-flip animation) is unrecoverable -- it lived
// in UV math, vertex data and _Time, none of which survive.
//
// But its *legibility* behaviour IS recoverable from the scene contract, and this
// restores it. The "5/15" bar readouts (ProgressBarView.quantity) are stored as
// DARK gray (~0.257), right-aligned, drawn on top of an equally dark track (0.192).
// Under a plain UI shader that renders dark-on-dark -- invisible. The original was
// clearly legible (light glyphs over the dark track), and the code NEVER sets the
// number's colour at runtime, so the whiteness lived entirely here, in "Flip".
//
// The bar's fill sweeps in from the left, so a near-full bar puts the number over
// the LIGHT fill, not the dark track. A fixed light colour would wash out there.
// So "Flip" flips the *background*: each glyph draws as the photographic negative
// of whatever pixel is behind it -- light over dark, dark over light, always
// legible. The stored tint colour is deliberately ignored; contrast comes from the
// framebuffer, which is exactly why a meaningless-looking dark grey was ever saved.
//
//   Blend OneMinusDstColor OneMinusSrcAlpha, with fragment rgb == alpha == coverage
//   => out = coverage*(1-dst) + dst*(1-coverage) = lerp(dst, 1-dst, coverage)
//
// This is authorship, not pixel-perfect restoration; the maintainer chose the invert.
Shader "Unlit/FlipTextShader"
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
		// Invert-the-background blend: draw each glyph as the negative of whatever
		// is behind it, weighted by the glyph's alpha coverage. Legible on both the
		// dark track and the light fill.
		Blend OneMinusDstColor OneMinusSrcAlpha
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
			// Unity sets this to (1,1,1,0) for an alpha-only texture (a font atlas),
			// whose glyphs live in ALPHA with RGB=0. We only read the alpha channel
			// here, but the add keeps the term consistent with the other UI shaders.
			fixed4 _TextureSampleAdd;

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

			fixed4 frag(v2f IN) : SV_Target
			{
				// Coverage = glyph/sprite alpha modulated by the vertex+material
				// alpha, so a text set to alpha 0 (hidden) still draws nothing.
				// The RGB tint is intentionally discarded -- contrast comes from
				// inverting the background, not from the stored colour.
				fixed a = ((tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color).a;
				return fixed4(a, a, a, a);
			}
		ENDCG
		}
	}
}
