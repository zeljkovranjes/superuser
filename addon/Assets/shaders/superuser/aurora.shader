// HEADER: Description = "Superuser · seeded Home lights";
// Original compute fields for the Home header, inspired by the React Bits background previews.
// The compute pass writes display-encoded colour for the UI; no scene colour or depth is read.
import sbox.compute.v1;

[Attribute( "RibbonOut" )] RWTexture2D<float4> RibbonOut;
[Attribute( "RibbonView" )] float4 RibbonView; // width, height, phase, detail
[Attribute( "RibbonPointer" )] float4 RibbonPointer; // normalized x, y, strength, seeded pattern
[Attribute( "RibbonLeft" )] float4 RibbonLeft;
[Attribute( "RibbonMiddle" )] float4 RibbonMiddle;
[Attribute( "RibbonRight" )] float4 RibbonRight;

float RibbonNoise( float2 p )
{
	float2 cell = floor( p );
	float2 f = frac( p );
	f = f * f * ( 3.0 - 2.0 * f );
	float4 v = frac( ( dot( cell, float2( 1.0, 57.0 ) ) + float4( 0, 1, 57, 58 ) ) * 0.1031 );
	v *= v + 33.33;
	v = frac( v * ( v + v ) );
	return lerp( lerp( v.x, v.y, f.x ), lerp( v.z, v.w, f.x ), f.y ) - 0.5;
}

float3 Spectrum( float x )
{
	float3 a = lerp( RibbonLeft.rgb, RibbonMiddle.rgb, smoothstep( 0.05, 0.56, x ) );
	return lerp( a, RibbonRight.rgb, smoothstep( 0.56, 1.0, x ) );
}

float3 Aurora( float2 uv, float t, float local )
{
	float warp = RibbonNoise( float2( 3.2 * uv.x, 4.5 + t ) );
	float wave = sin( uv.x * 7.6 + warp * 1.5 - t );
	float hem = 0.48 + wave * 0.17 - warp * 0.3 - local * 0.09;
	float d = uv.y - hem;
	float intensity = 0.50 * exp2( -6.0 * abs( d ) ) + 0.24 * exp2( -16.0 * d * d );
	float3 tint = lerp( RibbonLeft.rgb, RibbonMiddle.rgb, smoothstep( 0.22, 0.58, uv.x + d * 0.25 ) );
	tint = lerp( tint, RibbonRight.rgb, smoothstep( 0.60, 1.00, uv.x - d * 0.32 ) );
	float3 light = tint * ( intensity + 0.16 * local );
	if ( RibbonView.w > 0.5 )
	{
		// Fine contour lines spread like a fan away from the hem. Fold them out on small surfaces.
		float bend = RibbonNoise( float2( uv.x * 6.0 + t, uv.y + warp ) );
		float field = d * ( 0.79 + bend * 0.5 ) + bend * 0.07;
		float contour = abs( frac( field * 13.0 + 0.5 ) - 0.5 );
		light += ( 0.14 + tint ) * ( 1.0 - smoothstep( 0.01, 0.16, contour ) ) * exp2( -4.5 * abs( field ) ) * 0.38;
	}
	return light;
}

float3 GrainWave( float2 p, float t )
{
	float x = p.x - 0.62 - 0.09 * sin( t );
	float pinch = exp2( -114.0 * x * x );
	float width = 0.215 - 0.17 * pinch + 0.025 * cos( x * 30.0 + t );
	float d = ( p.y - 0.51 + 0.28 * pinch - 0.07 * sin( 11.0 * x - t ) ) / width;
	float band = 1.0 - smoothstep( 0.70, 1.24, abs( d ) );
	float rim = exp2( -27.0 * pow( abs( d + 0.81 ), 2.0 ) );
	float grain = RibbonNoise( p * RibbonView.xy * 0.89 );
	return Spectrum( saturate( 0.46 + d * 0.39 ) ) * ( band * ( 0.69 + grain * 0.48 ) + 0.2 * rim ) + 0.38 * rim;
}

float3 GlowingRidges( float2 p, float t )
{
	float x = p.x * 1.72 - 0.64 * p.y + 0.33 * p.y * p.y;
	float ridge = exp2( 2.55 * x ) - t * 0.74;
	float d = abs( frac( ridge ) - 0.5 );
	float3 tint = Spectrum( frac( 0.15 * ridge + p.y * 0.55 + t * 0.18 ) );
	float highlight = exp2( -40.0 * abs( p.y - 0.42 - 0.18 * sin( x * 16.0 + t ) ) );
	float core = exp2( -30.0 * d ) * ( 0.85 + highlight );
	return ( tint * ( core + 0.44 * exp2( -6.0 * d ) ) + 0.31 * core ) * ( 1.0 - 0.8 * p.y );
}

float3 ChromaWaves( float2 p, float t )
{
	float y = p.y + 0.16 * sin( 6.4 * p.x + t ) + 0.08 * sin( p.x * 10.0 + p.y * 5.1 - t );
	float f = cos( y * 9.0 - t * 0.8 + 1.35 * sin( p.x * 5.1 + 3.3 * y ) );
	float wave = smoothstep( -0.35, 1.0, f );
	return Spectrum( p.x + 0.18 * f ) * ( 0.08 + 0.64 * wave ) + 0.36 * wave * wave;
}

float3 ColorLoops( float2 p, float t )
{
	float2 v = ( p - float2( 0.62 + 0.09 * sin( t ), 0.84 + 0.12 * cos( t ) ) ) * float2( 3.55, 1.0 );
	float r = length( v );
	float ring = 0.5 + 0.5 * cos( 22.0 * r - t * 2.7 );
	return Spectrum( p.x + 0.14 * sin( r + t ) ) * ( 0.11 + ring * ring * 0.58 + 0.36 * exp2( -17.0 * r * r ) );
}

float3 SilkWaves( float2 p, float t )
{
	float curve = p.x * 2.4 - 0.86 * p.y * p.y + 0.27 * sin( p.y * 4.0 + p.x * 2.1 + t );
	float drape = sin( curve * 5.1 - t ) + 0.24 * sin( curve * 12.0 + t );
	float folds = exp2( -3.8 * abs( drape ) ) + 0.16 * ( 1.0 + cos( curve * 4.0 ) );
	float shine = 0.62 + 0.28 * sin( p.y * 5.5 + curve + t );
	return Spectrum( 0.6 + 0.32 * drape ) * folds * shine;
}

[numthreads( 8, 8, 1 )]
[shader( "compute" )] void MainCs( uint2 id : SV_DispatchThreadID )
{
	if ( any( id >= uint2( RibbonView.xy ) ) ) return;
	float2 uv = ( float2( id ) + 0.5 ) / RibbonView.xy;
	float t = RibbonView.z;
	float2 pointer = ( uv - RibbonPointer.xy ) * float2( 3.25, 1.0 );
	float local = exp2( -6.0 * dot( pointer, pointer ) ) * RibbonPointer.z;
	float2 p = uv + float2( 0, 0.075 * local );
	float3 light;
	switch ( int( RibbonPointer.w ) )
	{
		case 1: light = GrainWave( p, t ); break;
		case 2: light = GlowingRidges( p, t ); break;
		case 3: light = ChromaWaves( p, t ); break;
		case 4: light = ColorLoops( p, t ); break;
		case 5: light = SilkWaves( p, t ); break;
		default: light = Aurora( uv, t, local ); break;
	}
	float edge = smoothstep( 0.0, 0.47, uv.x );
	RibbonOut[id] = float4( saturate( float3( 0.098, 0.102, 0.118 ) + light * edge ), 1.0 );
}
