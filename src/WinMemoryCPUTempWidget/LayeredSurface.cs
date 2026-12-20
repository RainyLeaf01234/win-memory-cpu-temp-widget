using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WinMemoryCPUTempWidget.Native;

namespace WinMemoryCPUTempWidget;

/// <summary>
/// Per-pixel-alpha layered window surface: renders into a 32bpp premultiplied bitmap and
/// presents it with <c>UpdateLayeredWindow</c> (which lets the DWM blur show through
/// transparent/semi-transparent pixels). All unmanaged buffers are reused across frames.
/// </summary>
internal sealed class LayeredSurface : IDisposable
{
    private readonly IntPtr _screenDc;
    private IntPtr _memDc;
    private IntPtr _dib;
    private IntPtr _oldDib;
    private IntPtr _bits;
    private Bitmap? _bitmap;
    private Graphics? _graphics;
    private bool _disposed;

    public int Width { get; private set; }
    public int Height { get; private set; }

    public LayeredSurface()
    {
        _screenDc = NativeMethods.GetDC(IntPtr.Zero);
        _memDc = NativeMethods.CreateCompatibleDC(_screenDc);
    }

    /// <summary>Ensures the backing store matches the given pixel size and returns a cleared Graphics.</summary>
    public Graphics BeginFrame(int width, int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));

        if (width != Width || height != Height)
            Resize(width, height);

        var g = _graphics!;
        g.ResetTransform();
        g.ResetClip();
        g.Clear(Color.Transparent);
        return g;
    }

    /// <summary>Presents the rendered bitmap at the given window position.</summary>
    public unsafe void EndFrame(IntPtr hwnd, int x, int y)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_bitmap is null || _graphics is null || _bits == IntPtr.Zero)
            return;

        int width = Width;
        int height = Height;
        var data = _bitmap.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppPArgb);
        try
        {
            int rowBytes = width * 4;
            for (int row = 0; row < height; row++)
            {
                IntPtr src = data.Stride > 0
                    ? data.Scan0 + row * data.Stride
                    : data.Scan0 + (height - 1 - row) * -data.Stride;
                IntPtr dst = _bits + row * rowBytes;
                Buffer.MemoryCopy((void*)src, (void*)dst, rowBytes, rowBytes);
            }
        }
        finally
        {
            _bitmap.UnlockBits(data);
        }

        var dstPoint = new NativeMethods.POINT(x, y);
        var size = new NativeMethods.SIZE(width, height);
        var srcPoint = new NativeMethods.POINT(0, 0);
        var blend = new NativeMethods.BLENDFUNCTION
        {
            BlendOp = NativeMethods.AC_SRC_OVER,
            BlendFlags = 0,
            SourceConstantAlpha = 255,
            AlphaFormat = NativeMethods.AC_SRC_ALPHA,
        };
        if (!NativeMethods.UpdateLayeredWindow(
                hwnd, _screenDc, ref dstPoint, ref size, _memDc, ref srcPoint, 0, ref blend, NativeMethods.ULW_ALPHA))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private void Resize(int width, int height)
    {
        ReleaseBacking();

        Bitmap? bitmap = null;
        Graphics? graphics = null;
        IntPtr dib = IntPtr.Zero;
        IntPtr oldDib = IntPtr.Zero;
        IntPtr bits = IntPtr.Zero;
        try
        {
            bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            graphics = Graphics.FromImage(bitmap);

            var bmi = new NativeMethods.BITMAPINFO
            {
                BmiHeader = new NativeMethods.BITMAPINFOHEADER
                {
                    BiSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
                    BiWidth = width,
                    BiHeight = -height, // top-down
                    BiPlanes = 1,
                    BiBitCount = 32,
                    BiCompression = NativeMethods.BI_RGB,
                },
            };
            dib = NativeMethods.CreateDIBSection(_memDc, ref bmi, NativeMethods.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            oldDib = NativeMethods.SelectObject(_memDc, dib);
            if (oldDib == IntPtr.Zero || oldDib == new IntPtr(-1))
            {
                oldDib = IntPtr.Zero;
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            // Commit only after every native resource exists, so a failed resize leaves the
            // surface at 0x0 and the next BeginFrame retries instead of dereferencing nulls.
            _bitmap = bitmap;
            _graphics = graphics;
            _dib = dib;
            _oldDib = oldDib;
            _bits = bits;
            Width = width;
            Height = height;
            bitmap = null;
            graphics = null;
            dib = IntPtr.Zero;
            oldDib = IntPtr.Zero;
        }
        catch
        {
            graphics?.Dispose();
            bitmap?.Dispose();
            if (oldDib != IntPtr.Zero)
                NativeMethods.SelectObject(_memDc, oldDib);
            if (dib != IntPtr.Zero)
                NativeMethods.DeleteObject(dib);
            _bits = IntPtr.Zero;
            Width = 0;
            Height = 0;
            throw;
        }
    }

    private void ReleaseBacking()
    {
        _graphics?.Dispose();
        _graphics = null;
        _bitmap?.Dispose();
        _bitmap = null;

        if (_oldDib != IntPtr.Zero)
        {
            NativeMethods.SelectObject(_memDc, _oldDib);
            _oldDib = IntPtr.Zero;
        }
        if (_dib != IntPtr.Zero)
        {
            NativeMethods.DeleteObject(_dib);
            _dib = IntPtr.Zero;
        }
        _bits = IntPtr.Zero;
        Width = 0;
        Height = 0;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ReleaseBacking();
        if (_memDc != IntPtr.Zero)
        {
            NativeMethods.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
        if (_screenDc != IntPtr.Zero)
            NativeMethods.ReleaseDC(IntPtr.Zero, _screenDc);
    }
}
