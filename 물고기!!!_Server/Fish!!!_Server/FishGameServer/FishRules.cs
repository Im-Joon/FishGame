using System;

internal static class FishRules
{
    public const int FoodCount = 22;
    public const int FoodPoints = 10;
    public const int PixelWidth = 128;
    public const int PixelHeight = 80;
    public const float PixelsPerUnit = 80f;
    public const float FoodRadius = 0.14f;

    public static float ScaleForScore(int score) => Math.Min(1.2f, 0.216f + score * 0.003f) / 0.36f;

    public static bool TouchesFood(float dx, float dy, float scale, bool facingLeft)
    {
        float pixelsPerUnit = PixelsPerUnit / scale;
        float centerX = (facingLeft ? -dx : dx) * pixelsPerUnit + PixelWidth * 0.5f;
        float centerY = dy * pixelsPerUnit + PixelHeight * 0.5f;
        float radius = FoodRadius * pixelsPerUnit;
        int minX = Math.Max(0, (int)Math.Floor(centerX - radius));
        int maxX = Math.Min(PixelWidth - 1, (int)Math.Floor(centerX + radius));
        int minY = Math.Max(0, (int)Math.Floor(centerY - radius));
        int maxY = Math.Min(PixelHeight - 1, (int)Math.Floor(centerY + radius));

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float pixelDx = centerX - Math.Max(x, Math.Min(x + 1f, centerX));
                float pixelDy = centerY - Math.Max(y, Math.Min(y + 1f, centerY));
                if (pixelDx * pixelDx + pixelDy * pixelDy <= radius * radius
                    && CoversPixel((x + 0.5f) / PixelWidth * 2f - 1f, (y + 0.5f) / PixelHeight * 2f - 1f))
                    return true;
            }
        }

        return false;
    }

    private const float HalfWidth = PixelWidth / (PixelsPerUnit * 2f);
    private const float HalfHeight = PixelHeight / (PixelsPerUnit * 2f);
    private static readonly (float X, float Y)[] BodyPixels = BuildBodyPixels();

    internal static bool BoundsOverlap(float dx, float dy, float firstScale, float secondScale) =>
        Math.Abs(dx) < HalfWidth * (firstScale + secondScale)
        && Math.Abs(dy) < HalfHeight * (firstScale + secondScale);

    internal static bool CoversThirtyPercent(float dx, float dy, float eaterScale, bool eaterLeft,
        float victimScale, bool victimLeft)
    {
        if (!BoundsOverlap(dx, dy, eaterScale, victimScale))
            return false;

        int required = (BodyPixels.Length * 3 + 9) / 10;
        int covered = 0;
        float relativeScale = victimScale / eaterScale;
        float offsetX = dx / (HalfWidth * eaterScale);
        float offsetY = dy / (HalfHeight * eaterScale);
        foreach (var pixel in BodyPixels)
        {
            float x = offsetX + (victimLeft ? -pixel.X : pixel.X) * relativeScale;
            float y = offsetY + pixel.Y * relativeScale;
            if (eaterLeft)
                x = -x;
            if (Math.Abs(x) <= 1f && Math.Abs(y) <= 1f && CoversPixel(x, y) && ++covered >= required)
                return true;
        }
        return false;
    }

    private static (float X, float Y)[] BuildBodyPixels()
    {
        var pixels = new System.Collections.Generic.List<(float X, float Y)>();
        for (int y = 0; y < PixelHeight; y++)
        {
            for (int x = 0; x < PixelWidth; x++)
            {
                float u = (x + 0.5f) / PixelWidth * 2f - 1f;
                float v = (y + 0.5f) / PixelHeight * 2f - 1f;
                if (CoversPixel(u, v))
                    pixels.Add((u, v));
            }
        }
        return pixels.ToArray();
    }

    private static bool CoversPixel(float x, float y) =>
        InsideEllipse(x - 0.47f, y - 0.17f, 0.152f, 0.23f)
        || InsideEllipse(x - 0.14f, y, 0.77f, 0.69f)
        || (x < -0.42f && Math.Abs(y) < (-x - 0.31f) * 0.9f)
        || InsideEllipse(x + 0.12f, y - 0.49f, 0.31f, 0.39f);

    private static bool InsideEllipse(float x, float y, float halfWidth, float halfHeight) =>
        x * x / (halfWidth * halfWidth) + y * y / (halfHeight * halfHeight) <= 1f;
}
