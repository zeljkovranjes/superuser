public static class SBNoiseCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 8, "rng.unit", "seed:int index:int", "number", "Reproducible game sample in [0,1), independent of other modules. Not for secrets." );
		SBCatalog.Pure( 8, "rng.integer", "seed:int index:int low:int high:int", "int", "Deterministic inclusive roll for game logic, maximum span one million." );
		SBCatalog.Pure( 8, "rng.normal", "seed:int index:int mean:number deviation:number", "number", "Deterministic Gaussian variation with nonnegative deviation." );
		SBCatalog.Pure( 8, "noise.perlin", "seed:int x:number y?:number z?:number", "number", "Seeded 1D, 2D or 3D gradient noise with quintic smoothing. Coordinates within ±1 million." );
		SBCatalog.Pure( 8, "noise.simplex", "seed:int x:number y?:number z?:number", "number", "Seeded 1D, 2D or 3D simplex noise. Coordinates within ±1 million." );
		SBCatalog.Pure( 8, "noise.fbm", "seed:int octaves:int x:number y?:number z?:number", "number", "Normalized fractal gradient noise. 1 to 8 octaves, double frequency, half amplitude per octave." );
	}
}
