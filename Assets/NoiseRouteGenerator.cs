using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class NoiseRouteSettings
{
    [Range(6, 128)] public int columns = 57;
    [Range(2, 16)] public int rows = 4;
    [Range(2, 8)] public int minimumStraight = 2;
    [Range(2, 12)] public int maximumStraight = 4;
    [Range(70, 189)] public int steps = 70;
    [Range(0.04f, 0.5f)] public float noiseFrequency = 0.17f;
    [Range(0.5f, 3f)] public float nodeSpacing = 1.92f;

    public void Normalize(int version = NoiseRouteGenerator.Version)
    {
        columns = Mathf.Clamp(columns, 6, 128);
        rows = Mathf.Clamp(rows, 2, 16);
        minimumStraight = Mathf.Clamp(minimumStraight, 2, 8);
        maximumStraight = Mathf.Clamp(maximumStraight, minimumStraight, 12);
        if (version != 1)
        {
            while (columns - 1 + (columns - 3) / minimumStraight < 70)
                columns++;
        }
        int maximumVerticalSteps = (columns - 3) / minimumStraight;
        int minimumSteps = version == 1 ? columns - 1 : Mathf.Max(70, columns - 1);
        steps = Mathf.Clamp(steps, minimumSteps, columns - 1 + maximumVerticalSteps);
        noiseFrequency = float.IsNaN(noiseFrequency) || float.IsInfinity(noiseFrequency)
            ? 0.17f : Mathf.Clamp(noiseFrequency, 0.04f, 0.5f);
        nodeSpacing = float.IsNaN(nodeSpacing) || float.IsInfinity(nodeSpacing)
            ? 1.92f : Mathf.Clamp(nodeSpacing, 0.5f, 3f);
    }
}

public static class NoiseRouteGenerator
{
    public const int Version = 2;

    public static bool SupportsVersion(int version)
    {
        return version == 1 || version == Version;
    }

    public static List<Vector2Int> Generate(int seed, NoiseRouteSettings settings, int version = Version)
    {
        if (settings == null)
            throw new ArgumentNullException(nameof(settings));
        if (!SupportsVersion(version))
            throw new ArgumentOutOfRangeException(nameof(version));

        settings.Normalize(version);
        var route = new List<Vector2Int>(settings.steps + 1);
        int currentRow = SampleRow(seed, 0, settings);
        int remainingVerticalSteps = settings.steps - (settings.columns - 1);
        int nextTurnColumn = version == 1 ? StraightLength(seed, 0, settings)
            : NextTurnColumn(seed, 0, remainingVerticalSteps, settings);
        route.Add(new Vector2Int(0, currentRow));

        for (int column = 1; column < settings.columns; column++)
        {
            route.Add(new Vector2Int(column, currentRow));
            if (column < nextTurnColumn || column >= settings.columns - 2)
                continue;

            int targetRow = SampleRow(seed, column, settings);
            if (targetRow != currentRow || version != 1)
            {
                int direction = targetRow > currentRow ? 1 : -1;
                if (version != 1 && targetRow == currentRow)
                    direction = (Hash(seed, column, 101) & 1u) == 0 ? -1 : 1;
                if (version != 1 && (currentRow + direction < 0 || currentRow + direction >= settings.rows))
                    direction = -direction;
                currentRow += direction;
                route.Add(new Vector2Int(column, currentRow));
                remainingVerticalSteps--;
            }

            nextTurnColumn = version == 1 ? column + StraightLength(seed, column, settings)
                : NextTurnColumn(seed, column, remainingVerticalSteps, settings);
        }

        return route;
    }

    private static int NextTurnColumn(int seed, int previousColumn, int remainingVerticalSteps,
        NoiseRouteSettings settings)
    {
        if (remainingVerticalSteps == 0)
            return int.MaxValue;

        int earliest = previousColumn + settings.minimumStraight;
        int latest = settings.columns - 3 - (remainingVerticalSteps - 1) * settings.minimumStraight;
        int preferred = previousColumn + StraightLength(seed, previousColumn, settings);
        return Mathf.Clamp(preferred, earliest, latest);
    }

    public static int Variant(int seed, int index)
    {
        return (int)(Hash(seed, index, 71) % 3);
    }

    internal static int GetMarkerIndex(int seed, int index, int markerCount)
    {
        return (int)(Hash(seed, index, 113) % (uint)markerCount);
    }

    internal static uint MarkerVariation(int seed, int index)
    {
        return Hash(seed, index, 127);
    }

    private static int SampleRow(int seed, int column, NoiseRouteSettings settings)
    {
        float offsetX = (Hash(seed, 0, 13) & 65535) / 16f;
        float offsetY = (Hash(seed, 0, 29) & 65535) / 16f;
        float coordinate = column * settings.noiseFrequency;
        float noise = Mathf.PerlinNoise(offsetX + coordinate, offsetY) * 0.6f
            + Mathf.PerlinNoise(offsetX + coordinate * 2f, offsetY + 31f) * 0.28f
            + Mathf.PerlinNoise(offsetX + coordinate * 4f, offsetY + 67f) * 0.12f;
        float height = Mathf.Clamp01(0.5f + (noise - 0.5f) * 2.2f);
        return Mathf.RoundToInt(height * (settings.rows - 1));
    }

    private static int StraightLength(int seed, int column, NoiseRouteSettings settings)
    {
        int range = settings.maximumStraight - settings.minimumStraight + 1;
        return settings.minimumStraight + (int)(Hash(seed, column, 43) % (uint)range);
    }

    private static uint Hash(int seed, int index, int channel)
    {
        unchecked
        {
            uint value = (uint)seed ^ (uint)index * 0x9E3779B9u ^ (uint)channel * 0x85EBCA6Bu;
            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            return value ^ (value >> 16);
        }
    }
}
