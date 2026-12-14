using System.Drawing;
using System.IO;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace AudioSwitch.Shell;

internal static class TrayGlyph
{
    public static Icon Create(bool headphones)
    {
        int[] sizes = [16, 20, 24, 32, 40, 48];
        var images = sizes.Select(size => Png(size, headphones)).ToArray();
        using var stream = new MemoryStream();
        WriteIco(stream, sizes, images);
        stream.Position = 0;
        return new Icon(stream);
    }

    private static byte[] Png(int size, bool headphones)
    {
        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.Clear(Color.Transparent);
            using var background = new SolidBrush(Color.FromArgb(255, 0x5B, 0x8D, 0xFF));
            using var plate = Rounded(0.5f, 0.5f, size - 1f, size - 1f, size * 0.24f);
            graphics.FillPath(background, plate);
            using var white = new SolidBrush(Color.White);
            using var pen = new Pen(Color.White, Math.Max(1.15f, size / 14f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            if (headphones)
                DrawHeadphones(graphics, white, pen, size);
            else
                DrawSpeaker(graphics, white, pen, size);
        }

        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        return output.ToArray();
    }

    private static void DrawSpeaker(Graphics graphics, Brush white, Pen pen, int size)
    {
        float X(float unit) => unit * size;
        graphics.FillRectangle(white, X(0.26f), X(0.40f), X(0.12f), X(0.20f));
        graphics.FillPolygon(white,
        [
            new PointF(X(0.38f), X(0.40f)),
            new PointF(X(0.38f), X(0.60f)),
            new PointF(X(0.56f), X(0.74f)),
            new PointF(X(0.56f), X(0.26f))
        ]);
        graphics.DrawArc(pen, X(0.50f), X(0.36f), X(0.16f), X(0.28f), -55, 110);
        graphics.DrawArc(pen, X(0.56f), X(0.28f), X(0.20f), X(0.44f), -55, 110);
    }

    private static void DrawHeadphones(Graphics graphics, Brush white, Pen pen, int size)
    {
        float X(float unit) => unit * size;
        using var band = new Pen(Color.White, Math.Max(1.4f, size * 0.075f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        graphics.DrawArc(band, X(0.24f), X(0.20f), X(0.52f), X(0.46f), 200, 140);
        FillRounded(graphics, white, X(0.18f), X(0.46f), X(0.18f), X(0.28f), X(0.06f));
        FillRounded(graphics, white, X(0.64f), X(0.46f), X(0.18f), X(0.28f), X(0.06f));
        _ = pen;
    }

    private static void FillRounded(Graphics graphics, Brush brush, float x, float y, float width, float height, float radius)
    {
        using var path = Rounded(x, y, width, height, radius);
        graphics.FillPath(brush, path);
    }

    private static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(width, height));
        path.AddArc(x, y, diameter, diameter, 180, 90);
        path.AddArc(x + width - diameter, y, diameter, diameter, 270, 90);
        path.AddArc(x + width - diameter, y + height - diameter, diameter, diameter, 0, 90);
        path.AddArc(x, y + height - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void WriteIco(Stream stream, int[] sizes, byte[][] images)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)images.Length);
        var offset = 6 + (16 * images.Length);
        for (var index = 0; index < images.Length; index++)
        {
            var size = sizes[index];
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(images[index].Length);
            writer.Write(offset);
            offset += images[index].Length;
        }

        foreach (var image in images)
            writer.Write(image);
    }
}
