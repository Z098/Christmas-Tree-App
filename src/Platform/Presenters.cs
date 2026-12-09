using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace ChristmasTree
{
    /// <summary>Gets each rendered frame onto the screen.</summary>
    interface IPresenter : IDisposable
    {
        /// <summary>Set the frame size in physical pixels.</summary>
        void Resize(int width, int height);
        /// <summary>Start a frame: returns a canvas already cleared to transparent, or null if not ready.</summary>
        SKCanvas BeginFrame();
        void EndFrame();
        /// <summary>Alpha (0-255) of the last frame at a physical pixel, for hit testing.</summary>
        int AlphaAt(int x, int y);
    }

    /// <summary>macOS / Linux: draw into a WriteableBitmap shown by an Image in a transparent window.</summary>
    sealed class BitmapPresenter : IPresenter
    {
        readonly Image image;
        WriteableBitmap bitmap;
        ILockedFramebuffer fb;
        SKSurface surface;

        public BitmapPresenter(Image image) { this.image = image; }

        public void Resize(int width, int height)
        {
            if (bitmap != null && bitmap.PixelSize.Width == width && bitmap.PixelSize.Height == height) return;
            var old = bitmap;
            bitmap = new WriteableBitmap(new PixelSize(Math.Max(1, width), Math.Max(1, height)), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            image.Source = bitmap;
            old?.Dispose();
        }

        public SKCanvas BeginFrame()
        {
            if (bitmap == null) return null;
            fb = bitmap.Lock();
            var info = new SKImageInfo(fb.Size.Width, fb.Size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            surface = SKSurface.Create(info, fb.Address, fb.RowBytes);
            surface.Canvas.Clear(SKColors.Transparent);
            return surface.Canvas;
        }

        public void EndFrame()
        {
            surface?.Canvas.Flush();
            surface?.Dispose(); surface = null;
            fb?.Dispose(); fb = null;
            image.InvalidateVisual();
        }

        public int AlphaAt(int x, int y) { return 255; }

        public void Dispose()
        {
            surface?.Dispose();
            fb?.Dispose();
            bitmap?.Dispose();
        }
    }
}
