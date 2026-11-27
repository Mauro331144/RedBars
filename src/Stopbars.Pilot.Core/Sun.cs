namespace Stopbars.Pilot.Core;

/// <summary>Height of the sun above the horizon from simulator time and position (NOAA approximation, good to a fraction of a degree).</summary>
public static class Sun
{
    public static double ElevationDeg(double latDeg, double lonDeg, int dayOfYear, double utcSeconds)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var hours = utcSeconds / 3600.0;
        var g = 2 * Math.PI / 365 * (dayOfYear - 1 + (hours - 12) / 24);
        var eqTimeMin = 229.18 * (0.000075 + 0.001868 * Math.Cos(g) - 0.032077 * Math.Sin(g) - 0.014615 * Math.Cos(2 * g) - 0.040849 * Math.Sin(2 * g));
        var decl = 0.006918 - 0.399912 * Math.Cos(g) + 0.070257 * Math.Sin(g) - 0.006758 * Math.Cos(2 * g) + 0.000907 * Math.Sin(2 * g)
                 - 0.002697 * Math.Cos(3 * g) + 0.00148 * Math.Sin(3 * g);
        var trueSolarMin = utcSeconds / 60.0 + eqTimeMin + 4 * lonDeg;
        var hourAngle = Rad(trueSolarMin / 4 - 180);
        var sin = Math.Sin(Rad(latDeg)) * Math.Sin(decl) + Math.Cos(Rad(latDeg)) * Math.Cos(decl) * Math.Cos(hourAngle);
        return Math.Asin(Math.Clamp(sin, -1, 1)) * 180 / Math.PI;
    }
}
