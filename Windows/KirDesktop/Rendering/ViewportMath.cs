using System.Windows;

namespace KirDesktop.Rendering;

public static class ViewportMath
{
    /// <summary>
    /// Computes the actual rendered rectangle of an image using Stretch.Uniform inside a container.
    /// </summary>
    public static Rect ComputeUniformImageRect(double containerWidth, double containerHeight, int pixelWidth, int pixelHeight)
    {
        if (containerWidth <= 0 || containerHeight <= 0)
            return Rect.Empty;

        if (pixelWidth <= 0 || pixelHeight <= 0)
            return new Rect(0, 0, containerWidth, containerHeight);

        double containerAspect = containerWidth / containerHeight;
        double imageAspect = (double)pixelWidth / pixelHeight;

        double renderWidth, renderHeight;
        if (imageAspect > containerAspect)
        {
            renderWidth = containerWidth;
            renderHeight = containerWidth / imageAspect;
        }
        else
        {
            renderHeight = containerHeight;
            renderWidth = containerHeight * imageAspect;
        }

        double offsetX = (containerWidth - renderWidth) / 2.0;
        double offsetY = (containerHeight - renderHeight) / 2.0;
        return new Rect(offsetX, offsetY, renderWidth, renderHeight);
    }

    /// <summary>
    /// Converts a point inside the container into normalized [0, 1] coordinates relative to the rendered video rect.
    /// </summary>
    public static Point ToNormalized(Point containerPoint, Rect imageRect)
    {
        if (imageRect.Width <= 0 || imageRect.Height <= 0)
            return new Point(0.5, 0.5);

        double nx = Math.Clamp((containerPoint.X - imageRect.X) / imageRect.Width, 0.0, 1.0);
        double ny = Math.Clamp((containerPoint.Y - imageRect.Y) / imageRect.Height, 0.0, 1.0);
        return new Point(Math.Round(nx, 4), Math.Round(ny, 4));
    }
}
