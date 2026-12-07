using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace WinSeasonFX;

/// <summary>
/// Pure C# Windows RIFF .ani animated cursor encoder.
/// Embeds PNG-encoded 32bpp ARGB .cur frames with exact hotspot coordinates.
/// </summary>
public static class AniCursorEncoder
{
    public static byte[] EncodeCurFrame(Bitmap bmp, int hotX, int hotY)
    {
        using var pngMs = new MemoryStream();
        bmp.Save(pngMs, ImageFormat.Png);
        byte[] png = pngMs.ToArray();

        using var ms = new MemoryStream(22 + png.Length);
        using var bw = new BinaryWriter(ms);

        // ICONDIR
        bw.Write((ushort)0); // Reserved
        bw.Write((ushort)2); // Type: 2 = CUR
        bw.Write((ushort)1); // Image count

        // ICONDIRENTRY
        bw.Write((byte)(bmp.Width >= 256 ? 0 : bmp.Width));
        bw.Write((byte)(bmp.Height >= 256 ? 0 : bmp.Height));
        bw.Write((byte)0); // ColorCount
        bw.Write((byte)0); // Reserved
        bw.Write((ushort)Math.Clamp(hotX, 0, Math.Max(0, bmp.Width - 1)));
        bw.Write((ushort)Math.Clamp(hotY, 0, Math.Max(0, bmp.Height - 1)));
        bw.Write((uint)png.Length);
        bw.Write((uint)22); // Offset to image data

        bw.Write(png);
        return ms.ToArray();
    }

    /// <summary>
    /// Writes a RIFF ACON (.ani) file from a sequence of 32bpp bitmaps.
    /// jiffiesPerFrame is in 1/60th of a second (e.g. 4 = 15 fps, 5 = 12 fps).
    /// </summary>
    public static void SaveAniFile(string path, IReadOnlyList<Bitmap> frames, int hotX, int hotY, uint jiffiesPerFrame = 4)
    {
        var curFrames = new List<byte[]>(frames.Count);
        foreach (var f in frames)
            curFrames.Add(EncodeCurFrame(f, hotX, hotY));

        using var framMs = new MemoryStream();
        using (var fbw = new BinaryWriter(framMs, Encoding.ASCII, leaveOpen: true))
        {
            fbw.Write(Encoding.ASCII.GetBytes("fram"));
            foreach (var cur in curFrames)
            {
                fbw.Write(Encoding.ASCII.GetBytes("icon"));
                fbw.Write((uint)cur.Length);
                fbw.Write(cur);
                if ((cur.Length & 1) == 1) fbw.Write((byte)0); // RIFF word alignment
            }
        }
        byte[] framBytes = framMs.ToArray();

        // Total RIFF payload: "ACON"(4) + "anih"(4) + 4 + 36 + "LIST"(4) + 4 + framBytes.Length
        uint riffSize = (uint)(4 + 8 + 36 + 8 + framBytes.Length);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        using var bw = new BinaryWriter(fs, Encoding.ASCII);

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(riffSize);
        bw.Write(Encoding.ASCII.GetBytes("ACON"));

        // anih chunk (36 bytes)
        bw.Write(Encoding.ASCII.GetBytes("anih"));
        bw.Write((uint)36);
        bw.Write((uint)36); // cbSize
        bw.Write((uint)curFrames.Count); // nFrames
        bw.Write((uint)curFrames.Count); // nSteps
        bw.Write((uint)0); // iWidth
        bw.Write((uint)0); // iHeight
        bw.Write((uint)0); // iBitCount
        bw.Write((uint)0); // nPlanes
        bw.Write(jiffiesPerFrame); // iDispRate (1/60s)
        bw.Write((uint)1); // bfAttributes = AF_ICON

        // LIST fram
        bw.Write(Encoding.ASCII.GetBytes("LIST"));
        bw.Write((uint)framBytes.Length);
        bw.Write(framBytes);
    }
}
