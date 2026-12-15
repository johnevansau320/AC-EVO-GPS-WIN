namespace AcEvoGps;

/// <summary>A 2D point in metres: the game's horizontal plane (X, Z) or UTM (Easting, Northing).</summary>
public readonly record struct Vec2(double X, double Y);
