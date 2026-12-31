using System;

namespace Wimpeltal.Render;

internal static class VillageWeather
{
    // One brief shower per four-minute window, with a rainbow after some showers.
    internal static (float Rain, float Rainbow) At(float seconds, uint seed)
    {
        uint window = (uint)(seconds / 240);
        uint hash = unchecked((seed * 17 + window + 1) * 2654435761u);
        float age = seconds % 240 - (78 + (hash >> 24) % 107);
        float rain = Math.Clamp(Math.Min(age, 16 - age) / 3, 0, 1);
        float rainbow = (hash >> 16) % 4 == 0 ? Math.Clamp(Math.Min(age - 16, 30 - age) / 4, 0, 1) : 0;
        return (rain, rainbow);
    }
}

