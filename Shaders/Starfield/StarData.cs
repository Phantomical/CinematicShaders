using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace CinematicShaders.Shaders.Starfield
{
    [Flags]
    public enum StarFlags : uint
    {
        IsHero = 0x1
    }

    public enum SpectralType : int
    {
        O = 0,
        B = 1,
        A = 2,
        F = 3,
        G = 4,
        K = 5,
        M = 6,
        L = 7,
        Unknown = 255
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 48)]
    public struct StarData
    {
        public int HipparcosID;    // Hipparcos catalog ID (0 if procedural)
        public float DistancePc;   // Distance in parsecs (0 if unknown)
        public SpectralType SpectralType;
        public StarFlags Flags;         // Bit 0=IsHero (can be named/important)

        public float DirectionX;
        public float DirectionY;
        public float DirectionZ;
        public float Magnitude;

        public float ColorR;
        public float ColorG;
        public float ColorB;
        public float Temperature;

        public StarData(int hipparcosID, float distancePc, SpectralType spectralType, StarFlags flags, Vector3 direction, float magnitude, Color color, float temperature)
        {
            HipparcosID = hipparcosID;
            DistancePc = distancePc;
            SpectralType = spectralType;
            Flags = flags;
            DirectionX = direction.x;
            DirectionY = direction.y;
            DirectionZ = direction.z;
            Magnitude = magnitude;
            ColorR = color.r;
            ColorG = color.g;
            ColorB = color.b;
            Temperature = temperature;
        }

        public Vector3 Direction => new Vector3(DirectionX, DirectionY, DirectionZ);
        public Color Color => new Color(ColorR, ColorG, ColorB, 1.0f);
        public bool IsHero => Flags.HasFlag(StarFlags.IsHero);
    }
}
