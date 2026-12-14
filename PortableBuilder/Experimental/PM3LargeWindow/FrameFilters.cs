using System;
using System.Drawing;
using System.Drawing.Imaging;

internal enum FrameFilter { Bicubic, SharpBilinear, Bilinear, Nearest, Crt }

internal sealed class FrameFilters : IDisposable
{
    private struct Tap
    {
        internal int First, Second, Weight, Gain, Halo;
    }

    private Bitmap output;
    private uint[] rows;
    private Tap[] horizontal, vertical;
    private Size source;
    private FrameFilter filter;

    internal unsafe Bitmap Render(Bitmap image, Size destination, FrameFilter mode)
    {
        if (output == null || output.Size != destination || source != image.Size || filter != mode)
        {
            Dispose();
            source = image.Size;
            filter = mode;
            output = new Bitmap(destination.Width, destination.Height, PixelFormat.Format32bppRgb);
            rows = new uint[source.Height * destination.Width];
            double scale = (double)destination.Height / source.Height;
            int preScale = mode == FrameFilter.SharpBilinear ? Math.Max(1, (int)Math.Floor(scale + 0.01)) : 1;
            horizontal = MakeTaps(source.Width, destination.Width, preScale, false, scale);
            vertical = MakeTaps(source.Height, destination.Height, preScale, mode == FrameFilter.Crt, scale);
        }

        BitmapData input = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, image.PixelFormat);
        try
        {
            BitmapData result = output.LockBits(new Rectangle(Point.Empty, output.Size), ImageLockMode.WriteOnly, output.PixelFormat);
            try
            {
                int width = output.Width;
                fixed (uint* lines = rows)
                {
                    for (int y = 0; y < source.Height; y++)
                    {
                        uint* row = (uint*)((byte*)input.Scan0 + y * input.Stride);
                        uint* scaled = lines + y * width;
                        for (int x = 0; x < width; x++)
                        {
                            Tap tap = horizontal[x];
                            scaled[x] = Mix(row[tap.First], row[tap.Second], tap.Weight);
                        }
                    }
                    for (int y = 0; y < output.Height; y++)
                    {
                        Tap tap = vertical[y];
                        uint* a = lines + tap.First * width;
                        uint* b = lines + tap.Second * width;
                        uint* row = (uint*)((byte*)result.Scan0 + y * result.Stride);
                        if (mode != FrameFilter.Crt)
                        {
                            for (int x = 0; x < width; x++) row[x] = Mix(a[x], b[x], tap.Weight);
                            continue;
                        }
                        for (int x = 0; x < width; x++)
                        {
                            uint value = Mix(a[x], b[x], tap.Weight);
                            int left = Math.Max(0, x - 1), right = Math.Min(width - 1, x + 1);
                            uint glow = Mix(Mix(a[left], b[left], tap.Weight), Mix(a[right], b[right], tap.Weight), 128);
                            row[x] = AddGlow(value, glow, tap.Gain, tap.Halo);
                        }
                    }
                }
            }
            finally { output.UnlockBits(result); }
        }
        finally { image.UnlockBits(input); }
        return output;
    }

    // Sharp Bilinear, Themaister (public domain). This is the shader's
    // prescaled texel lookup expressed as two separable CPU passes.
    // https://github.com/libretro/glsl-shaders/blob/master/interpolation/shaders/sharp-bilinear.glsl
    private static Tap[] MakeTaps(int input, int output, int preScale, bool crt, double scale)
    {
        var result = new Tap[output];
        double range = 0.5 - 0.5 / preScale;
        double scanStrength = Math.Max(0, Math.Min(1, (scale - 1.35) / 0.65));
        for (int i = 0; i < result.Length; i++)
        {
            double texel = (i + 0.5) * input / output;
            double cell = Math.Floor(texel);
            double distance = texel - cell - 0.5;
            double limited = Math.Max(-range, Math.Min(range, distance));
            double position = cell + (distance - limited) * preScale;
            int first = (int)Math.Floor(position);
            var tap = new Tap
            {
                First = Math.Max(0, Math.Min(input - 1, first)),
                Second = Math.Max(0, Math.Min(input - 1, first + 1)),
                Weight = (int)Math.Round(256 * (position - first)),
                Gain = 256
            };

            if (crt)
            {
                // CRT-Lottes, Timothy Lottes (public domain): Gaussian falloff and a
                // low-strength adjacent glow. Keep a neutral mask and straight geometry.
                // https://github.com/libretro/glsl-shaders/blob/master/crt/shaders/crt-lottes.glsl
                double scan = Math.Pow(2, -5 * distance * distance);
                tap.Gain = (int)Math.Round(256 * (1 - 0.11 * (1 - scan) * scanStrength));
                tap.Halo = (int)Math.Round(256 * 0.05 * (1 - scan) * scanStrength);
            }
            result[i] = tap;
        }
        return result;
    }

    private static uint Mix(uint a, uint b, int weight)
    {
        uint w = (uint)weight, inverse = 256 - w;
        uint rb = (((a & 0xff00ff) * inverse + (b & 0xff00ff) * w) >> 8) & 0xff00ff;
        uint g = (((a & 0x00ff00) * inverse + (b & 0x00ff00) * w) >> 8) & 0x00ff00;
        return rb | g;
    }

    private static uint AddGlow(uint color, uint glow, int gain, int halo)
    {
        // Gain and halo sum to at most 256 for this mode.
        uint a = (uint)gain, b = (uint)halo;
        uint rb = (((color & 0xff00ff) * a + (glow & 0xff00ff) * b) >> 8) & 0xff00ff;
        uint g = (((color & 0x00ff00) * a + (glow & 0x00ff00) * b) >> 8) & 0x00ff00;
        return rb | g;
    }

    public void Dispose()
    {
        if (output == null) return;
        output.Dispose();
        output = null;
        rows = null;
        horizontal = vertical = null;
    }
}
