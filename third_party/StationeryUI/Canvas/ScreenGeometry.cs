namespace StationeryUI.Canvas;

// Extracted from StationeryUI/Canvas/GridViewport.cs. See LICENSE and README.md.
public readonly record struct ScreenPoint(double X, double Y);
public readonly record struct ScreenRectangle(double X, double Y, double Width, double Height);
