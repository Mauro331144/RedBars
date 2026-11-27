using Stopbars.Pilot.Core;

namespace Stopbars.Pilot.Tests;

public class SunTests
{
    // Munich 48.35 N, 11.79 E
    [Fact] public void MidsummerNoon_IsHighInTheSky() => Assert.InRange(Sun.ElevationDeg(48.35, 11.79, 172, 11 * 3600 + 7 * 60), 60, 67);   // local solar noon ~11:12 UTC
    [Fact] public void MidwinterNoon_IsLow() => Assert.InRange(Sun.ElevationDeg(48.35, 11.79, 355, 11 * 3600 + 15 * 60), 15, 20);
    [Fact] public void Midnight_IsBelowTheHorizon() => Assert.True(Sun.ElevationDeg(48.35, 11.79, 172, 23 * 3600 + 7 * 60) < -10);
    [Fact] public void AtTheEquatorOnTheEquinox_NoonIsAlmostOverhead() => Assert.InRange(Sun.ElevationDeg(0, 0, 80, 12 * 3600), 85, 91);
}
