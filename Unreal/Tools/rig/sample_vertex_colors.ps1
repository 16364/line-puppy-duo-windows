param(
  [Parameter(Mandatory=$true)][string]$Png,
  [Parameter(Mandatory=$true)][string]$UvBin,
  [Parameter(Mandatory=$true)][string]$OutBin
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$code = @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class VertexColorSampler
{
    public static int Sample(string png, string uvBin, string outBin)
    {
        using (Bitmap bmp = new Bitmap(png))
        {
            int w = bmp.Width;
            int h = bmp.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = Math.Abs(data.Stride);
            byte[] px = new byte[stride * h];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            bmp.UnlockBits(data);

            byte[] uv = File.ReadAllBytes(uvBin);
            int n = uv.Length / 8;
            byte[] result = new byte[n * 3];
            for (int i = 0; i < n; i++)
            {
                float u = BitConverter.ToSingle(uv, i * 8);
                float v = BitConverter.ToSingle(uv, i * 8 + 4);
                int x = (int)(u * w);
                int y = (int)(v * h);
                x = ((x % w) + w) % w;
                y = ((y % h) + h) % h;
                if (x >= w) x = w - 1;
                if (y >= h) y = h - 1;
                int o = y * stride + x * 4;
                result[i * 3] = px[o + 2];
                result[i * 3 + 1] = px[o + 1];
                result[i * 3 + 2] = px[o];
            }
            File.WriteAllBytes(outBin, result);
            return n;
        }
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing
$n = [VertexColorSampler]::Sample($Png, $UvBin, $OutBin)
Write-Output ("sampled " + $n + " vertices -> " + $OutBin)
