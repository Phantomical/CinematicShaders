using System;
using System.Collections.Generic;
using CinematicShaders.Native;
using UnityEngine;

namespace CinematicShaders.Shaders.Starfield
{
    internal static class StarfieldCatalogGenerator
    {
        // ============================================================================
        // Luminosity class enum
        // ============================================================================

        private enum LuminosityClass
        {
            Supergiant = 0,  // Ia, Ib
            Giant = 1,       // II, III
            Subgiant = 2,    // IV
            Dwarf = 3,       // V (Main Sequence) - 90% of stars
            Count = 4
        }

        // ============================================================================
        // Absolute Magnitude lookup tables
        // ============================================================================

        // Absolute Magnitude (M_v) lookup table for Main Sequence (Dwarf) stars by spectral type
        // Spectral types: O=0, B=1, A=2, F=3, G=4, K=5, M=6
        private static readonly float[] AbsMag_MainSequence =
        {
            -4.0f,   // O-type (Blue) - Very luminous
            -1.5f,   // B-type (Blue-white)
            +0.7f,   // A-type (White) - Sirius-like
            +2.5f,   // F-type (Yellow-white)
            +4.8f,   // G-type (Yellow) - Sun-like
            +6.5f,   // K-type (Orange)
            +9.0f    // M-type (Red) - Very dim
        };

        // Absolute Magnitude for Giant stars (luminous evolved stars)
        private static readonly float[] AbsMag_Giant =
        {
            -6.5f,   // O-type giants (rare)
            -4.0f,   // B-type giants
            -0.5f,   // A-type giants
            +1.0f,   // F-type giants
            +2.5f,   // G-type giants
            +4.0f,   // K-type giants
            +5.5f    // M-type giants (very luminous, e.g., Betelgeuse)
        };

        // Absolute Magnitude for Supergiant stars (extremely luminous)
        private static readonly float[] AbsMag_Supergiant =
        {
            -7.5f,   // O-type supergiants
            -6.5f,   // B-type supergiants (e.g., Rigel)
            -3.0f,   // A-type supergiants
            -1.0f,   // F-type supergiants
            +1.0f,   // G-type supergiants
            +2.5f,   // K-type supergiants (e.g., Betelgeuse)
            +4.0f    // M-type supergiants (e.g., Antares)
        };

        // ============================================================================
        // Generation parameters (mirrors StarfieldSettingsNative fields)
        // ============================================================================

        public struct GenerationParams
        {
            public int Seed;
            public int RequestedCount;
            public int HeroCount;
            public float Clustering;
            public float MinMagnitude;
            public float MaxMagnitude;
            public float MagnitudeBias;
            public float PopulationBias;
            public float MainSequenceStrength;
            public float RedGiantFrequency;
            public float ColorSaturation;

            // Galactic structure
            public Vector3 GalacticPlaneNormal;
            public Vector3 BulgeCenterDirection;
            public float GalacticFlatness;
            public float GalacticDiscFalloff;
            public float BandCenterBoost;
            public float BandCoreSharpness;
            public float BulgeIntensity;
            public float BulgeWidth;
            public float BulgeHeight;
            public float BulgeSoftness;
            public float BulgeNoiseScale;
            public float BulgeNoiseStrength;
        }

        public struct GenerationResult
        {
            public StarfieldNative.StarDataNative[] Stars;
            public int HeroCount;
            public int TotalCount;
        }

        // ============================================================================
        // Public API
        // ============================================================================

        /// <summary>
        /// Generate a procedural star catalog. Pure C# — no native plugin dependency.
        /// </summary>
        public static GenerationResult Generate(GenerationParams p)
        {
            var tempCatalog = new List<StarfieldNative.StarDataNative>(p.RequestedCount * 2);

            int heroCount = p.HeroCount;

            // Clamp hero count to valid range
            if (heroCount < 16) heroCount = 16;
            if (heroCount > 1024) heroCount = 1024;
            if (heroCount >= p.RequestedCount) heroCount = p.RequestedCount / 4; // Reserve at least 75% for regular stars

            // SPHERICAL SAMPLING: Generate random directions on sphere surface
            // Use seed to initialize random sequence
            uint rngState = (uint)p.Seed * 0x9E3779B9u;

            // PCG random number generator
            float RandFloat()
            {
                rngState = rngState * 747796405u + 2891336453u;
                uint word = ((rngState >> (int)((rngState >> 28) + 4u)) ^ rngState) * 277803737u;
                word = (word >> 22) ^ word;
                return (float)word / 4294967295.0f; // [0, 1)
            }

            float RandFloatRange(float min, float max) => min + RandFloat() * (max - min);

            // Generate uniform random point on sphere (Marsaglia method)
            Vector3 RandomDirection()
            {
                float u, v, s;
                do
                {
                    u = RandFloatRange(-1.0f, 1.0f);
                    v = RandFloatRange(-1.0f, 1.0f);
                    s = u * u + v * v;
                } while (s >= 1.0f || s == 0.0f);

                float sqrtTerm = Mathf.Sqrt(1.0f - s);
                return new Vector3(
                    2.0f * u * sqrtTerm,
                    2.0f * v * sqrtTerm,
                    1.0f - 2.0f * s
                );
            }

            int nextProceduralID = 1; // Sequential IDs for procedural stars

            // ============================================
            // PHASE 1: Generate Hero Stars (indices 0 to heroCount-1)
            // ============================================
            int heroesGenerated = 0;
            int heroAttempts = 0;
            int maxHeroAttempts = heroCount * 100;

            while (heroesGenerated < heroCount && heroAttempts < maxHeroAttempts)
            {
                heroAttempts++;

                // Generate random direction
                Vector3 dir = RandomDirection();

                // Heroes respect galactic density (user request)
                float galacticDensity = GetGalacticDensityCPU(dir,
                    p.GalacticFlatness, p.GalacticDiscFalloff,
                    p.BandCenterBoost, p.BandCoreSharpness,
                    p.GalacticPlaneNormal,
                    p.BulgeIntensity, p.BulgeCenterDirection,
                    p.BulgeWidth, p.BulgeHeight, p.BulgeSoftness,
                    p.BulgeNoiseScale, p.BulgeNoiseStrength);

                if (RandFloat() > galacticDensity) continue;

                // Generate hash for this position
                Vector3 hashInput = new Vector3(dir.x * 1000.0f + p.Seed * 0.01f, dir.y * 1000.0f, dir.z * 1000.0f);
                Vector3 h = Hash33(hashInput);

                // Hero magnitude: brightest range exclusively for heroes
                // Range: minMagnitude to minMagnitude + 1.5 (e.g., -2.0 to -0.5)
                float heroMagRange = 1.5f;
                float heroMag = p.MinMagnitude + h.y * heroMagRange;

                // Determine if this hero is a red giant
                // Inverted logic: Frequency 0=none, 1=many (was Rarity 0=many, 1=none)
                bool isRedGiant = h.x < (1.0f - p.RedGiantFrequency);

                Vector3 heroColor;
                float heroTemp;
                LuminosityClass forcedLumClass = LuminosityClass.Count; // Default (no override)

                if (isRedGiant)
                {
                    // Red giant color - orange-red
                    Vector3 baseColor = new Vector3(1.0f, 0.5f, 0.3f);
                    heroTemp = 3500.0f;
                    heroColor = ApplySaturation(baseColor, p.ColorSaturation);
                }
                else
                {
                    // Regular star - use population bias and main sequence strength
                    // For heroes, we want brighter stars to tend toward blue (higher temp)
                    float brightnessNormalized = (heroMag - p.MinMagnitude) / heroMagRange; // 0=bright, 1=dim
                    float randomComponent = h.z;
                    float sequenceComponent = 1.0f - brightnessNormalized;
                    float tempHash = randomComponent * (1.0f - p.MainSequenceStrength) + sequenceComponent * p.MainSequenceStrength;
                    tempHash = tempHash + p.PopulationBias * 0.3f;
                    tempHash = Mathf.Clamp01(tempHash);

                    // ENFORCE REALISTIC SPECTRAL TYPE FOR MAGNITUDE (Main Sequence Strength)
                    // Brighter stars must be hotter (O, B, A) - dimmer stars can be cooler (G, K, M)
                    // At mainSequenceStrength=1.0: strict correlation
                    // At mainSequenceStrength=0.0: any spectral type at any magnitude

                    // Calculate max realistic spectral type for this magnitude
                    // Mag -4: Type 0 (O), Mag -2: Type 1 (B), Mag 0: Type 2 (A), Mag 2: Type 3 (F)
                    // Mag 4: Type 4 (G), Mag 6: Type 5 (K), Mag 8+: Type 6 (M)
                    float maxRealisticSpectral = (heroMag + 4.0f) / 2.0f;
                    maxRealisticSpectral = Mathf.Clamp(maxRealisticSpectral, 0.0f, 6.0f);

                    // ENFORCE REALISTIC SPECTRAL TYPE FOR MAGNITUDE (Main Sequence Strength)
                    // Bright stars must be hot (O, B, A) - directly set temperature based on magnitude
                    // At mainSequenceStrength=1.0: strict correlation
                    // At mainSequenceStrength=0.0: use randomized tempHash (wild west)

                    // Base temperature from hash
                    float baseTemp;
                    if (tempHash < 0.10f) { baseTemp = 1500.0f; }
                    else if (tempHash < 0.25f) { baseTemp = 3500.0f; }
                    else if (tempHash < 0.45f) { baseTemp = 4500.0f; }
                    else if (tempHash < 0.55f) { baseTemp = 5778.0f; }
                    else if (tempHash < 0.75f) { baseTemp = 7200.0f; }
                    else if (tempHash < 0.90f) { baseTemp = 9500.0f; }
                    else { baseTemp = 20000.0f; }

                    // Target temperature based on magnitude (for main sequence stars)
                    // Mag -2 -> B-type (~20000K), Mag 0 -> A-type (~9500K), Mag 2 -> F-type (~7200K), etc.
                    float targetTemp;
                    if (heroMag < -2.0f) { targetTemp = 25000.0f; }      // O-type
                    else if (heroMag < 0.0f) { targetTemp = 15000.0f; }  // B-type
                    else if (heroMag < 1.5f) { targetTemp = 8500.0f; }   // A-type
                    else if (heroMag < 3.0f) { targetTemp = 6500.0f; }   // F-type
                    else if (heroMag < 5.0f) { targetTemp = 5500.0f; }   // G-type
                    else if (heroMag < 7.0f) { targetTemp = 4000.0f; }   // K-type
                    else { targetTemp = 3000.0f; }                       // M-type

                    // Blend based on mainSequenceStrength
                    heroTemp = baseTemp * (1.0f - p.MainSequenceStrength) + targetTemp * p.MainSequenceStrength;

                    // If we're forcing a hot star (targetTemp > 8000K) with high mainSequenceStrength,
                    // we might need supergiant luminosity
                    if (p.MainSequenceStrength > 0.9f && heroMag < -1.0f)
                    {
                        forcedLumClass = LuminosityClass.Supergiant;
                    }
                    else if (p.MainSequenceStrength > 0.7f && heroMag < 1.0f && heroTemp < 6000.0f)
                    {
                        // Would be impossible dwarf - force at least giant
                        forcedLumClass = LuminosityClass.Giant;
                    }

                    // Apply variation and get blackbody color with saturation
                    heroTemp = heroTemp * (0.9f + h.x * 0.2f);
                    heroTemp = Mathf.Clamp(heroTemp, 1000.0f, 40000.0f);

                    Vector3 blackbody = BlackbodyRGB(heroTemp);
                    heroColor = ApplySaturation(blackbody, p.ColorSaturation);
                }

                // Calculate brightness normalized for hero stars
                float heroBrightnessNormalized = (heroMag - p.MinMagnitude) / heroMagRange;

                // Calculate spectral type and distance
                int spectralType = TemperatureToSpectralType(heroTemp);
                float distancePc = CalculateDistancePc(heroMag, spectralType, h.x, heroBrightnessNormalized, forcedLumClass, heroesGenerated);

                // Add hero to catalog
                tempCatalog.Add(new StarfieldNative.StarDataNative(
                    nextProceduralID++,    // Sequential procedural ID
                    distancePc,
                    spectralType,
                    StarfieldNative.StarDataNative.FLAG_IS_HERO, // Mark as hero (can be named)
                    dir,
                    heroMag,
                    new Color(heroColor.x, heroColor.y, heroColor.z, 1.0f),
                    heroTemp
                ));
                heroesGenerated++;
            }

            // ============================================
            // PHASE 2: Generate Regular Stars (fill remaining slots)
            // ============================================
            int regularGenerated = 0;
            int regularAttempts = 0;
            int regularCount = p.RequestedCount - heroesGenerated;
            int maxRegularAttempts = p.RequestedCount * 100;

            while (regularGenerated < regularCount && regularAttempts < maxRegularAttempts)
            {
                regularAttempts++;

                // Generate random direction
                Vector3 dir = RandomDirection();

                // Calculate galactic density
                float galacticDensity = GetGalacticDensityCPU(dir,
                    p.GalacticFlatness, p.GalacticDiscFalloff,
                    p.BandCenterBoost, p.BandCoreSharpness,
                    p.GalacticPlaneNormal,
                    p.BulgeIntensity, p.BulgeCenterDirection,
                    p.BulgeWidth, p.BulgeHeight, p.BulgeSoftness,
                    p.BulgeNoiseScale, p.BulgeNoiseStrength);

                if (RandFloat() > galacticDensity) continue;

                // Generate clustering noise
                Vector3 clusterPos = new Vector3(dir.x * 100.0f, dir.y * 100.0f, dir.z * 100.0f);
                Vector3 megaCell = new Vector3(
                    Mathf.Floor(clusterPos.x * 0.1f),
                    Mathf.Floor(clusterPos.y * 0.1f),
                    Mathf.Floor(clusterPos.z * 0.1f)
                );
                float clusterNoise = Hash13(megaCell);
                float clusterProb = 0.2f + clusterNoise * p.Clustering * 0.6f;

                if (RandFloat() > clusterProb) continue;

                // Generate star properties
                Vector3 hashInput = new Vector3(dir.x * 1000.0f + p.Seed * 0.01f, dir.y * 1000.0f, dir.z * 1000.0f);
                Vector3 h = Hash33(hashInput);

                // Regular stars: start dimmer than heroes, with ~0.33 magnitude overlap
                // Hero max is minMagnitude + 1.5, so regular min is minMagnitude + 1.5 - 0.33
                float regularMinMag = p.MinMagnitude + 1.17f; // 1.5 - 0.33 overlap

                // Generate magnitude in regular range using power curve
                float normalizedBrightness = Mathf.Pow(h.y, p.MagnitudeBias);
                float magnitude = regularMinMag + (p.MaxMagnitude - regularMinMag) * normalizedBrightness;

                // Determine color based on magnitude and population bias
                // For regular stars, brighter stars tend toward blue
                float brightnessNormalized = (magnitude - regularMinMag) / (p.MaxMagnitude - regularMinMag);
                float randomComponent = h.z;
                float sequenceComponent = 1.0f - brightnessNormalized;
                float tempHash = randomComponent * (1.0f - p.MainSequenceStrength) + sequenceComponent * p.MainSequenceStrength;
                // Apply population bias (shift toward red=-1 or blue=+1) and clamp to [0,1]
                tempHash = tempHash + p.PopulationBias * 0.3f;
                tempHash = Mathf.Clamp01(tempHash);

                Vector3 color;
                float temp;
                LuminosityClass forcedLumClass = LuminosityClass.Count; // Default (no override)

                // Red giants override (rare bright red stars)
                // Inverted logic: Frequency 0=none, 1=many (was Rarity 0=many, 1=none)
                if (h.x < (1.0f - p.RedGiantFrequency) && normalizedBrightness < 0.3f)
                {
                    Vector3 baseColor = new Vector3(1.0f, 0.5f, 0.3f);
                    temp = 3500.0f;
                    color = ApplySaturation(baseColor, p.ColorSaturation);
                }
                else
                {
                    // ENFORCE REALISTIC SPECTRAL TYPE FOR MAGNITUDE (Main Sequence Strength)
                    // Brighter stars must be hotter (O, B, A) - dimmer stars can be cooler (G, K, M)

                    // Calculate max realistic spectral type for this magnitude
                    float maxRealisticSpectral = (magnitude + 4.0f) / 2.0f;
                    maxRealisticSpectral = Mathf.Clamp(maxRealisticSpectral, 0.0f, 6.0f);

                    // Clamp tempHash to realistic range based on mainSequenceStrength
                    float maxAllowedHash = maxRealisticSpectral / 6.0f;
                    float clampedTempHash = Mathf.Min(tempHash, maxAllowedHash);
                    bool wasClamped = tempHash > maxAllowedHash;
                    tempHash = tempHash * (1.0f - p.MainSequenceStrength) + clampedTempHash * p.MainSequenceStrength;
                    tempHash = Mathf.Clamp01(tempHash);

                    // If clamped and mainSequenceStrength is high, force giant/supergiant luminosity
                    if (wasClamped && p.MainSequenceStrength > 0.7f)
                    {
                        forcedLumClass = (p.MainSequenceStrength > 0.9f && magnitude < 0.0f)
                            ? LuminosityClass.Supergiant
                            : LuminosityClass.Giant;
                    }

                    // Calculate temperature - symmetric distribution for PopulationBias effect
                    // Young/blue (high bias) vs Old/red (low bias) - extremes at +/- 1.0
                    if (tempHash < 0.10f) { temp = 1500.0f; }       // 10% - Deep red (M9 dwarf)
                    else if (tempHash < 0.25f) { temp = 3500.0f; }  // 15% - Red-orange (M-type)
                    else if (tempHash < 0.45f) { temp = 4500.0f; }  // 20% - Orange (K-type)
                    else if (tempHash < 0.55f) { temp = 5778.0f; }  // 10% - Yellow (G-type, Sun)
                    else if (tempHash < 0.75f) { temp = 7200.0f; }  // 20% - White (F-type)
                    else if (tempHash < 0.90f) { temp = 9500.0f; }  // 15% - Blue-white (A-type)
                    else { temp = 20000.0f; }                       // 10% - Deep blue (B/O-type)

                    // Apply variation and get blackbody color with saturation
                    temp = temp * (0.9f + h.x * 0.2f);
                    temp = Mathf.Clamp(temp, 1000.0f, 40000.0f);
                    Vector3 blackbody = BlackbodyRGB(temp);
                    color = ApplySaturation(blackbody, p.ColorSaturation);
                }

                // Regular stars acceptance based on magnitude bias (brighter = more likely)
                float existenceProb = Mathf.Pow(
                    (magnitude - regularMinMag) / (p.MaxMagnitude - regularMinMag),
                    p.MagnitudeBias);
                if (h.x > existenceProb) continue;

                // Calculate spectral type and distance
                int starSpectralType = TemperatureToSpectralType(temp);
                float starDistancePc = CalculateDistancePc(magnitude, starSpectralType, h.x, brightnessNormalized, forcedLumClass);

                // Add regular star to catalog
                tempCatalog.Add(new StarfieldNative.StarDataNative(
                    nextProceduralID++,    // Sequential procedural ID
                    starDistancePc,
                    starSpectralType,
                    0,                     // Not a hero
                    dir,
                    magnitude,
                    new Color(color.x, color.y, color.z, 1.0f),
                    temp
                ));
                regularGenerated++;
            }

            int totalGenerated = heroesGenerated + regularGenerated;

            // Heroes are already at the front (generated first), but sort heroes by magnitude for consistency
            // Sort only the hero portion (indices 0 to heroesGenerated-1)
            if (heroesGenerated > 1)
            {
                tempCatalog.Sort(0, heroesGenerated, Comparer<StarfieldNative.StarDataNative>.Create(
                    (a, b) => a.Magnitude.CompareTo(b.Magnitude)));
            }

            // Sort regular stars by magnitude (indices heroesGenerated to end)
            if (regularGenerated > 1)
            {
                tempCatalog.Sort(heroesGenerated, regularGenerated, Comparer<StarfieldNative.StarDataNative>.Create(
                    (a, b) => a.Magnitude.CompareTo(b.Magnitude)));
            }

            // Trim to requested count
            int finalCount = Mathf.Min(tempCatalog.Count, p.RequestedCount);
            if (finalCount == 0)
            {
                Debug.LogWarning("[StarfieldCatalogGenerator] Generated 0 stars. Check galactic density parameters.");
                return new GenerationResult { Stars = Array.Empty<StarfieldNative.StarDataNative>(), HeroCount = 0, TotalCount = 0 };
            }

            var result = new GenerationResult
            {
                Stars = new StarfieldNative.StarDataNative[finalCount],
                HeroCount = heroesGenerated,
                TotalCount = finalCount
            };
            tempCatalog.CopyTo(0, result.Stars, 0, finalCount);

            Debug.Log($"[StarfieldCatalogGenerator] Catalog generated: {finalCount} stars ({heroesGenerated} heroes, {regularGenerated} regular)");
            return result;
        }

        // ============================================================================
        // Utility Functions for Star Generation
        // ============================================================================

        // Calculate spectral type enum from temperature
        private static int TemperatureToSpectralType(float temp)
        {
            if (temp < 3500.0f) return 6;       // M-type (red)
            else if (temp < 4500.0f) return 5;  // K-type (orange)
            else if (temp < 5778.0f) return 4;  // G-type (yellow)
            else if (temp < 7200.0f) return 3;  // F-type (yellow-white)
            else if (temp < 9500.0f) return 2;  // A-type (white)
            else if (temp < 20000.0f) return 1; // B-type (blue-white)
            else return 0;                      // O-type (blue)
        }

        // Assign luminosity class based on random hash and star properties
        // 90% Dwarfs (main sequence), 9% Giants, 1% Supergiants
        private static LuminosityClass AssignLuminosityClass(float randomHash, int spectralType, float normalizedBrightness)
        {
            // Bright red stars are likely giants/supergiants (red giant branch)
            if (spectralType >= 5 && normalizedBrightness < 0.2f)
            {
                // 30% chance of being a giant/supergiant if bright and red
                if (randomHash < 0.3f)
                {
                    return (randomHash < 0.1f) ? LuminosityClass.Supergiant : LuminosityClass.Giant;
                }
            }

            // Standard distribution
            if (randomHash < 0.90f) return LuminosityClass.Dwarf;        // 90% main sequence
            else if (randomHash < 0.99f) return LuminosityClass.Giant;   // 9% giants
            else return LuminosityClass.Supergiant;                       // 1% supergiants
        }

        // Get absolute magnitude based on spectral type and luminosity class
        private static float GetAbsoluteMagnitude(int spectralType, LuminosityClass lumClass)
        {
            // Clamp spectral type to valid range
            spectralType = Mathf.Clamp(spectralType, 0, 6);

            switch (lumClass)
            {
                case LuminosityClass.Supergiant:
                    return AbsMag_Supergiant[spectralType];
                case LuminosityClass.Giant:
                    return AbsMag_Giant[spectralType];
                case LuminosityClass.Subgiant:
                    // Subgiants are between dwarfs and giants
                    return (AbsMag_MainSequence[spectralType] + AbsMag_Giant[spectralType]) * 0.5f;
                case LuminosityClass.Dwarf:
                default:
                    return AbsMag_MainSequence[spectralType];
            }
        }

        // Calculate distance in parsecs using the Distance Modulus
        // d = 10^((m - M + 5) / 5)
        // where m = apparent magnitude, M = absolute magnitude
        // forcedLumClass: optional override for luminosity class (for realistic mode)
        private static float CalculateDistancePc(float apparentMag, int spectralType, float randomHash,
            float normalizedBrightness, LuminosityClass forcedLumClass = LuminosityClass.Count, int heroIndex = -1)
        {
            // Assign luminosity class (or use forced class if provided)
            LuminosityClass lumClass = (forcedLumClass != LuminosityClass.Count)
                ? forcedLumClass
                : AssignLuminosityClass(randomHash, spectralType, normalizedBrightness);

            // Get absolute magnitude for this spectral type and luminosity class
            float absoluteMag = GetAbsoluteMagnitude(spectralType, lumClass);

            // Add some random variation to absolute magnitude (stars aren't all identical)
            // +/- 0.5 magnitude scatter
            absoluteMag += (randomHash - 0.5f) * 1.0f;

            // Distance Modulus: m - M = 5 * log10(d) - 5
            // Solving for d: d = 10^((m - M + 5) / 5)
            float distanceModulus = apparentMag - absoluteMag + 5.0f;
            float distance = Mathf.Pow(10.0f, distanceModulus / 5.0f);

            // Clamp to reasonable astronomical range
            // Nearest stars: ~1.3 pc (Proxima), Galaxy: ~50,000 pc
            return Mathf.Clamp(distance, 0.5f, 50000.0f);
        }

        // ============================================================================
        // Catalog Generation Math (Ported from HLSL)
        // ============================================================================

        private static float Frac(float x) => x - Mathf.Floor(x);

        // Hash functions (must match HLSL exactly)
        private static Vector3 Hash33(Vector3 p)
        {
            Vector3 q = new Vector3(
                Vector3.Dot(p, new Vector3(127.1f, 311.7f, 74.7f)),
                Vector3.Dot(p, new Vector3(269.5f, 183.3f, 246.1f)),
                Vector3.Dot(p, new Vector3(113.5f, 271.9f, 124.6f))
            );

            return new Vector3(
                Frac(Mathf.Sin(q.x) * 43758.5453f),
                Frac(Mathf.Sin(q.y) * 43758.5453f),
                Frac(Mathf.Sin(q.z) * 43758.5453f)
            );
        }

        private static float Hash13(Vector3 p)
        {
            float q = Vector3.Dot(p, new Vector3(12.9898f, 78.233f, 45.164f));
            return Frac(Mathf.Sin(q) * 43758.5453f);
        }

        // Value noise for bulge (simplified fbm)
        private static float ValueNoise(Vector3 p)
        {
            Vector3 i = new Vector3(Mathf.Floor(p.x), Mathf.Floor(p.y), Mathf.Floor(p.z));
            // Simplified - just return hash of integer coords
            return Hash13(i);
        }

        // Galactic density calculation (matches HLSL get_galactic_density)
        private static float GetGalacticDensityCPU(Vector3 rayDir,
            float flatness, float falloff, float bandBoost, float bandSharpness,
            Vector3 planeNormal, float bulgeIntensity, Vector3 bulgeCenter,
            float bulgeWidth, float bulgeHeight, float bulgeSoftness,
            float bulgeNoiseScale, float bulgeNoiseStr)
        {
            if (flatness <= 0.001f) return 1.0f;

            Vector3 n = planeNormal.normalized;
            float sinLatitude = Vector3.Dot(rayDir, n);
            float absSinLat = Mathf.Abs(sinLatitude);
            float cosLatitude = Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - sinLatitude * sinLatitude));

            float exponent = falloff * flatness;
            float baseDensity = Mathf.Pow(Mathf.Max(cosLatitude, 0.0f), exponent);
            float coreDensity = bandBoost * Mathf.Pow(Mathf.Max(cosLatitude, 0.0f), bandSharpness);

            float bulgeDensity = 0.0f;
            if (bulgeIntensity > 0.0f)
            {
                Vector3 projectedRay = rayDir - sinLatitude * n;
                Vector3 centerDir = bulgeCenter.normalized;
                Vector3 projectedCenter = centerDir - Vector3.Dot(centerDir, n) * n;

                float centerLen = projectedCenter.magnitude;
                if (centerLen > 0.001f)
                {
                    Vector3 normProjCenter = projectedCenter / centerLen;
                    Vector3 normProjRay = projectedRay.normalized;

                    float cosLong = Vector3.Dot(normProjRay, normProjCenter);
                    float longDist = 1.0f - cosLong;
                    float latDist = absSinLat;

                    float dx = longDist / bulgeWidth;
                    float dy = latDist / bulgeHeight;
                    float t = Mathf.Sqrt(dx * dx + dy * dy);

                    float softnessCurve = Mathf.Pow(Mathf.Max(bulgeSoftness, 0.0f), 0.1f);
                    float edgeExponent = 20.0f * (1.0f - softnessCurve) + 0.1f * softnessCurve;
                    float baseFalloff = Mathf.Pow(Mathf.Max(0.0f, 1.0f - t), edgeExponent);

                    float noise = ValueNoise(new Vector3(
                        rayDir.x * bulgeNoiseScale * 0.1f,
                        rayDir.y * bulgeNoiseScale * 0.1f,
                        rayDir.z * bulgeNoiseScale * 0.1f));
                    float densityMod = 1.0f - (noise * bulgeNoiseStr);
                    float falloffBulge = baseFalloff * densityMod;

                    bulgeDensity = bulgeIntensity * falloffBulge;
                }
            }

            return baseDensity + coreDensity + bulgeDensity;
        }

        // Blackbody color calculation (Tanner Helland algorithm)
        // Returns RGB in range [0, 1] for given temperature in Kelvin
        private static Vector3 BlackbodyRGB(float temperature)
        {
            float t = Mathf.Clamp(temperature, 1000.0f, 40000.0f);
            float tmp = t / 100.0f;

            float r, g, b;

            // Red
            if (tmp <= 66.0f)
            {
                r = 255.0f;
            }
            else
            {
                r = 329.698727446f * Mathf.Pow(tmp - 60.0f, -0.1332047592f);
                r = Mathf.Clamp(r, 0.0f, 255.0f);
            }

            // Green
            if (tmp <= 66.0f)
            {
                g = 99.4708025861f * Mathf.Log(tmp) - 161.1195681661f;
                g = Mathf.Clamp(g, 0.0f, 255.0f);
            }
            else
            {
                g = 288.1221695283f * Mathf.Pow(tmp - 60.0f, -0.0755148492f);
                g = Mathf.Clamp(g, 0.0f, 255.0f);
            }

            // Blue
            if (tmp >= 66.0f)
            {
                b = 255.0f;
            }
            else if (tmp <= 19.0f)
            {
                b = 0.0f;
            }
            else
            {
                b = 138.5177312231f * Mathf.Log(tmp - 10.0f) - 305.0447927307f;
                b = Mathf.Clamp(b, 0.0f, 255.0f);
            }

            return new Vector3(r / 255.0f, g / 255.0f, b / 255.0f);
        }

        // Apply saturation to color: 0.5=realistic, 1.0=natural, 4.0=hyper-vivid
        private static Vector3 ApplySaturation(Vector3 baseColor, float sliderValue)
        {
            // Map slider to effective saturation with curve
            // Keep exact: 0.5 -> 0.5 (realistic), 1.0 -> 1.0 (natural)
            // Curve above 1.0: 2.0 -> 1.6, 3.0 -> 2.2, 4.0 -> 2.8
            // This prevents abrupt clamping while keeping low-end linear
            float t;
            if (sliderValue <= 1.0f)
            {
                // Linear from 0 to 1 (0.5 stays exactly 0.5 for realistic)
                t = sliderValue;
            }
            else
            {
                // Curve above 1.0: t = 1 + (slider-1)^0.8
                // This compresses the high end so each slider step gives similar visual change
                t = 1.0f + Mathf.Pow(sliderValue - 1.0f, 0.8f);
            }

            // Calculate color: move away from white by factor t
            float r = 1.0f + (baseColor.x - 1.0f) * t;
            float g = 1.0f + (baseColor.y - 1.0f) * t;
            float b = 1.0f + (baseColor.z - 1.0f) * t;

            // Clamp to valid range
            return new Vector3(
                Mathf.Clamp01(r),
                Mathf.Clamp01(g),
                Mathf.Clamp01(b)
            );
        }
    }
}
