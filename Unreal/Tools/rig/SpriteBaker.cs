using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>
/// Turns two viewport captures (blue and black backdrop) into a transparent
/// sprite sheet.
///
/// alpha = 1 - (blue.B - black.B) / (backdropBlue.B - backdropBlack.B)
/// the colour comes from the black capture, where the backdrop contributes
/// nothing, so the black capture already holds the premultiplied colour.
///
/// The crop is calibrated from the first black capture: the bounding box of
/// the character gives the pixels per metre, which keeps the framing right no
/// matter how big the editor viewport is.
/// </summary>
public static class SpriteBaker
{
    private sealed class Pixels
    {
        public byte[] Data;
        public int Stride;
    }

    private static Bitmap Load(string path)
    {
        using (FileStream fs = File.OpenRead(path))
        using (MemoryStream ms = new MemoryStream())
        {
            fs.CopyTo(ms);
            ms.Position = 0;
            return new Bitmap(ms);
        }
    }

    private static Pixels Lock(Bitmap bitmap)
    {
        Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = Math.Abs(data.Stride);
        byte[] buffer = new byte[stride * bitmap.Height];
        Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
        bitmap.UnlockBits(data);
        return new Pixels { Data = buffer, Stride = stride };
    }

    private static int[] CharacterBounds(Bitmap blue, Bitmap black)
    {
        Pixels p1 = Lock(blue);
        Pixels p2 = Lock(black);
        int minX = blue.Width, maxX = -1, minY = blue.Height, maxY = -1;
        // only the middle third of the frame: the editor draws the axis widget
        // and the light icons into the corners, and those must not end up in
        // the bounding box
        int x0 = blue.Width / 3;
        int x1 = blue.Width * 2 / 3;
        for (int y = 0; y < blue.Height; y++)
        {
            int row = y * p1.Stride;
            for (int x = x0; x < x1; x++)
            {
                int o = row + x * 4;
                // The character is measured on the black capture: it is the
                // only bright thing in the frame (the editor's grid lines and
                // the axis widget stay far below the threshold).
                int sum = p2.Data[o] + p2.Data[o + 1] + p2.Data[o + 2];
                if (sum > 400)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < 0)
        {
            throw new Exception("no character found in the capture");
        }
        return new int[] { minX, minY, maxX, maxY };
    }

    private static Bitmap Matte(Bitmap blue, Bitmap black, int cx, int cy, int cw, int ch)
    {
        Pixels b1 = Lock(blue);
        Pixels b2 = Lock(black);
        Bitmap result = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
        Rectangle rect = new Rectangle(0, 0, cw, ch);
        BitmapData outData = result.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

        int corner = cy * b1.Stride + cx * 4;
        float denom = b1.Data[corner] - b2.Data[corner];
        if (denom < 100f)
        {
            // the blue capture has to show the blue backdrop, otherwise the
            // two captures do not belong together
            throw new Exception(
                "the blue capture does not show the blue backdrop (difference " +
                denom + ")");
        }

        // The editor draws its floor grid into the viewport.  Those lines
        // survive the difference matte (they cover the backdrop), so the
        // silhouette is found separately: against the blue backdrop the
        // character is warm, the grid and the backdrop are not.  The test
        // does not depend on how bright the scene is.
        int backdropRed = b1.Data[corner + 2];
        bool[] lit = new bool[cw * ch];
        for (int y = 0; y < ch; y++)
        {
            int src = (y + cy) * b1.Stride + cx * 4;
            for (int x = 0; x < cw; x++)
            {
                int s = src + x * 4;
                lit[y * cw + x] = b1.Data[s + 2] - backdropRed > 30;
            }
        }

        bool[] near = new bool[cw * ch];
        for (int y = 0; y < ch; y++)
        {
            for (int x = 0; x < cw; x++)
            {
                bool any = false;
                for (int dy = -4; dy <= 4 && !any; dy++)
                {
                    int yy = y + dy;
                    if (yy < 0 || yy >= ch)
                    {
                        continue;
                    }
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int xx = x + dx;
                        if (xx < 0 || xx >= cw)
                        {
                            continue;
                        }
                        if (lit[yy * cw + xx])
                        {
                            any = true;
                            break;
                        }
                    }
                }
                near[y * cw + x] = any;
            }
        }

        byte[] buffer = new byte[Math.Abs(outData.Stride) * ch];
        for (int y = 0; y < ch; y++)
        {
            int src = (y + cy) * b1.Stride + cx * 4;
            int dst = y * outData.Stride;
            for (int x = 0; x < cw; x++)
            {
                int s = src + x * 4;
                int d = dst + x * 4;
                float diff = b1.Data[s] - b2.Data[s];
                float alpha = 1f - diff / denom;
                if (diff < 6f)
                {
                    alpha = 1f;
                }
                if (alpha < 0f)
                {
                    alpha = 0f;
                }
                else if (alpha > 1f)
                {
                    alpha = 1f;
                }

                byte r = b2.Data[s + 2];
                byte g = b2.Data[s + 1];
                byte b = b2.Data[s];
                if (alpha > 0.05f)
                {
                    r = (byte)Math.Min(255, r / alpha);
                    g = (byte)Math.Min(255, g / alpha);
                    b = (byte)Math.Min(255, b / alpha);
                }
                else
                {
                    r = 0;
                    g = 0;
                    b = 0;
                }

                if (!near[y * cw + x])
                {
                    alpha = 0f;
                    r = 0;
                    g = 0;
                    b = 0;
                }

                buffer[d] = b;
                buffer[d + 1] = g;
                buffer[d + 2] = r;
                buffer[d + 3] = (byte)(alpha * 255f);
            }
        }
        Marshal.Copy(buffer, 0, outData.Scan0, buffer.Length);
        result.UnlockBits(outData);
        return result;
    }

    public static int[] Calibrate(string bluePath, string blackPath, double charHeightMeters, int size,
                                  int charHeightPx, int groundPx)
    {
        using (Bitmap blue = Load(bluePath))
        using (Bitmap black = Load(blackPath))
        {
            int[] b = CharacterBounds(blue, black);
            int bboxHeight = b[3] - b[1] + 1;
            double k = (double)bboxHeight / charHeightPx;
            int side = (int)Math.Round(size * k);
            int left = (int)Math.Round((b[0] + b[2]) * 0.5 - side * 0.5);
            int bottom = (int)Math.Round(b[3] + groundPx * k);
            int top = bottom - side;
            // keep the crop inside the capture
            if (top < 0)
            {
                bottom -= top;
                top = 0;
            }
            if (bottom > black.Height)
            {
                top -= bottom - black.Height;
                bottom = black.Height;
            }
            if (left < 0)
            {
                left = 0;
            }
            if (left + side > black.Width)
            {
                left = black.Width - side;
            }
            return new int[] { left, top, side, side };
        }
    }

    public static void Bake(string[] bluePaths, string[] blackPaths, int[] crops, int size, string outPath)
    {
        int count = bluePaths.Length;
        using (Bitmap strip = new Bitmap(size * count, size, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(strip))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            for (int i = 0; i < count; i++)
            {
                using (Bitmap blue = Load(bluePaths[i]))
                using (Bitmap black = Load(blackPaths[i]))
                {
                    // The two captures of a frame have to match: the editor
                    // window may have been resized in between, and then the
                    // matte is garbage.
                    if (blue.Width != black.Width || blue.Height != black.Height)
                    {
                        throw new Exception(
                            "frame " + i + ": the two captures have different sizes (" +
                            blue.Width + "x" + blue.Height + " and " +
                            black.Width + "x" + black.Height + ")");
                    }

                    using (Bitmap matte = Matte(blue, black, crops[0], crops[1], crops[2], crops[3]))
                    {
                        if (i == 0)
                        {
                            Console.WriteLine("probe matte centre alpha = " +
                                matte.GetPixel(matte.Width / 2, matte.Height / 2).A +
                                " corner = " + matte.GetPixel(1, 1).A);
                        }
                        g.DrawImage(matte, new Rectangle(i * size, 0, size, size),
                                    0, 0, matte.Width, matte.Height, GraphicsUnit.Pixel);
                    }
                }
            }
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            strip.Save(outPath, ImageFormat.Png);
        }
    }
}
