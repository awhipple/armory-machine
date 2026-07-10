// Replaces AssetRipper's placeholder stub, which rendered every UI element as an
// opaque, untinted quad -- 234 of Main.unity's graphics use the FastUIMaterial
// that points here, so the stub grayed out the entire game.
//
// AssetRipper's free edition cannot decompile shaders (ShaderExportMode:
// Decompile is a premium feature), so the original source is unrecoverable. This
// is Unity's standard UI shader: alpha-blended, vertex-color tinted, stencil
// capable -- which is what "Fast-Default" was, minus the soft-mask/clip-rect
// work the stock UI/Default does.
//
// ⚠️ _TextureSampleAdd is NOT optional, and leaving it out is invisible in the
// default theme. A UI Text's texture is the font atlas, which is Alpha8: the
// glyph lives in the ALPHA channel and its RGB is zero. Unity sets
// _TextureSampleAdd to (1,1,1,0) whenever the bound texture has no colour
// channels, so `(tex + add) * color` yields `color.rgb` with the glyph's alpha.
// Without it every Text on this material rendered RGB=0 -- pure BLACK, whatever
// colour the game asked for. On this game's light-gray background that passes for
// correct, which is why it survived so long. It did not pass for correct on the
// black combat curtain (white countdown text, invisible) or in dark mode (text
// recoloured to near-white, still drawn black). One missing term, two bugs.
// Every shader here that can ever back a Text needs this.
Shader "UI/Fast-Default"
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

			sampler2D _MainTex;
			float4 _MainTex_ST;
			fixed4 _Color;
			// Set by Unity per draw, not a material property: (1,1,1,0) for an
			// alpha-only texture (a font atlas), (0,0,0,0) for a normal sprite.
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
				return (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;
			}
		ENDCG
		}
	}
}
