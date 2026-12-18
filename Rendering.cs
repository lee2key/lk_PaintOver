using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PaintOver
{
    // GDI+ draws directly into the same premultiplied DIB that Windows composites.
    // No full-screen bitmap allocation or conversion is needed for each frame.
    internal sealed class LayeredSurface : IDisposable
    {
        private IntPtr dc, dib, oldBitmap;
        private Bitmap bitmap;
        internal Bitmap Bitmap { get { return bitmap; } }
        public Graphics Graphics { get; private set; }
        public Size Size { get; private set; }

        public LayeredSurface(int width, int height)
        {
            Size = new Size(width, height);
            try
            {
                dc = Native.CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                Native.BITMAPINFO info = new Native.BITMAPINFO();
                info.Header.Size = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                info.Header.Width = width; info.Header.Height = -height;
                info.Header.Planes = 1; info.Header.BitCount = 32;
                IntPtr pixels;
                dib = Native.CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                oldBitmap = Native.SelectObject(dc, dib);
                bitmap = new Bitmap(width, height, checked(width * 4), PixelFormat.Format32bppPArgb, pixels);
                Graphics = Graphics.FromImage(bitmap);
                Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            }
            catch { Dispose(); throw; }
        }

        public unsafe void Present(IntPtr window, Point location, Rectangle dirty)
        {
            dirty.Intersect(new Rectangle(Point.Empty, Size));
            if (dirty.IsEmpty) return;
            Graphics.Flush(FlushIntention.Sync);
            Native.POINT destination = new Native.POINT(location.X, location.Y), source = new Native.POINT(0, 0);
            Native.SIZE size = new Native.SIZE(Size.Width, Size.Height);
            Native.RECT rect = new Native.RECT { Left = dirty.Left, Top = dirty.Top, Right = dirty.Right, Bottom = dirty.Bottom };
            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
            Native.UPDATELAYEREDWINDOWINFO update = new Native.UPDATELAYEREDWINDOWINFO
            {
                Size = (uint)Marshal.SizeOf(typeof(Native.UPDATELAYEREDWINDOWINFO)),
                Destination = new IntPtr(&destination), WindowSize = new IntPtr(&size), SourceDC = dc,
                Source = new IntPtr(&source), Blend = new IntPtr(&blend), Flags = 2, Dirty = new IntPtr(&rect)
            };
            if (!Native.UpdateLayeredWindowIndirect(window, ref update))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        public void Dispose()
        {
            if (Graphics != null) { Graphics.Dispose(); Graphics = null; }
            if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
            if (oldBitmap != IntPtr.Zero) { Native.SelectObject(dc, oldBitmap); oldBitmap = IntPtr.Zero; }
            if (dib != IntPtr.Zero) { Native.DeleteObject(dib); dib = IntPtr.Zero; }
            if (dc != IntPtr.Zero) { Native.DeleteDC(dc); dc = IntPtr.Zero; }
        }
    }

    internal sealed class StrokeEraser : IDisposable
    {
        public const int Diameter = 40;
        public int Size { get { return (int)pen.Width; } set { pen.Width = Math.Max(4, Math.Min(256, value)); } }
        private readonly Graphics graphics;
        private readonly Action<Rectangle> invalidate;
        private readonly Pen pen = new Pen(Color.FromArgb(1, 0, 0, 0), Diameter) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        private readonly SolidBrush brush = new SolidBrush(Color.FromArgb(1, 0, 0, 0));
        public StrokeEraser(Graphics graphics, Action<Rectangle> invalidate) { this.graphics = graphics; this.invalidate = invalidate; }
        public void Erase(Point from, Point to)
        {
            CompositingMode mode = graphics.CompositingMode;
            SmoothingMode smoothing = graphics.SmoothingMode;
            try
            {
                // GDI+ rounds alpha 1 to 0 at antialiased SourceCopy edges,
                // creating holes in the layered window's mouse hit area.
                graphics.SmoothingMode = SmoothingMode.None;
                graphics.CompositingMode = CompositingMode.SourceCopy;
                if (from == to) graphics.FillEllipse(brush, to.X - Size / 2f, to.Y - Size / 2f, Size, Size);
                else graphics.DrawLine(pen, from, to);
            }
            finally { graphics.CompositingMode = mode; graphics.SmoothingMode = smoothing; }
            int pad = Size / 2 + 2;
            invalidate(Rectangle.FromLTRB(Math.Min(from.X, to.X) - pad, Math.Min(from.Y, to.Y) - pad,
                Math.Max(from.X, to.X) + pad, Math.Max(from.Y, to.Y) + pad));
        }
        public void Dispose() { pen.Dispose(); brush.Dispose(); }
    }

    internal sealed class SmoothStroke : IDisposable
    {
        private readonly Graphics graphics;
        private readonly Bitmap target;
        private sealed class MarkerTile : IDisposable
        {
            public Rectangle Bounds;
            public Bitmap Base, Ink;
            public Graphics Drawing;
            public void Dispose() { Drawing.Dispose(); Ink.Dispose(); Base.Dispose(); }
        }
        private readonly Dictionary<long, MarkerTile> markerTiles = new Dictionary<long, MarkerTile>();
        private ImageAttributes markerAlpha;
        private readonly Action<Rectangle> invalidate;
        private readonly Pen pen = new Pen(Color.Red, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        private readonly SolidBrush brush = new SolidBrush(Color.Red);
        private PointF previous, end;
        private bool active;
        private Color color = Color.Red;
        public Color Color { get { return color; } set { color = value; pen.Color = brush.Color = System.Drawing.Color.FromArgb(255, value); } }
        public int Width { get { return (int)pen.Width; } set { pen.Width = Math.Max(1, Math.Min(128, value)); } }

        public SmoothStroke(Graphics graphics, Action<Rectangle> invalidate, Bitmap target)
        {
            this.graphics = graphics; this.invalidate = invalidate; this.target = target;
        }
        public void Begin(Point point)
        {
            Finish(); active = true; previous = end = point;
            if (color.A < 255)
            {
                markerAlpha = new ImageAttributes();
                ColorMatrix matrix = new ColorMatrix(); matrix.Matrix33 = color.A / 255f;
                markerAlpha.SetColorMatrix(matrix);
            }
            Paint(point, point, point, delegate(Graphics g) { g.FillEllipse(brush, point.X - pen.Width / 2, point.Y - pen.Width / 2, pen.Width, pen.Width); });
        }
        public void Add(Point point)
        {
            if (!active || previous == (PointF)point) return;
            PointF midpoint = new PointF((previous.X + point.X) * .5f, (previous.Y + point.Y) * .5f);
            // A quadratic Bezier converted to cubic form; midpoint joins have
            // matching tangents and stay inside the sample points' convex hull.
            PointF c1 = new PointF(end.X + (previous.X - end.X) * 2 / 3, end.Y + (previous.Y - end.Y) * 2 / 3);
            PointF c2 = new PointF(midpoint.X + (previous.X - midpoint.X) * 2 / 3, midpoint.Y + (previous.Y - midpoint.Y) * 2 / 3);
            Paint(end, previous, midpoint, delegate(Graphics g) { g.DrawBezier(pen, end, c1, c2, midpoint); });
            end = midpoint; previous = point;
        }
        public void Finish()
        {
            if (!active) return;
            if (end != previous) Paint(end, previous, previous, delegate(Graphics g) { g.DrawLine(pen, end, previous); });
            active = false;
            ReleaseMarker();
        }
        public void Cancel() { active = false; ReleaseMarker(); }
        private void ReleaseMarker()
        {
            foreach (MarkerTile tile in markerTiles.Values) tile.Dispose();
            markerTiles.Clear();
            if (markerAlpha != null) { markerAlpha.Dispose(); markerAlpha = null; }
        }
        private void Paint(PointF a, PointF b, PointF c, Action<Graphics> draw)
        {
            int pad = (int)Math.Ceiling(pen.Width / 2) + 2;
            Rectangle dirty = Rectangle.FromLTRB(
                (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))) - pad,
                (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))) - pad,
                (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))) + pad,
                (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))) + pad);
            if (markerAlpha == null) draw(graphics);
            else
            {
                Rectangle region = Rectangle.Intersect(dirty, new Rectangle(Point.Empty, target.Size));
                if (region.Width > 0 && region.Height > 0)
                {
                    const int size = 256;
                    graphics.Flush(FlushIntention.Sync);
                    for (int y = region.Top / size; y <= (region.Bottom - 1) / size; y++)
                    for (int x = region.Left / size; x <= (region.Right - 1) / size; x++)
                    {
                        long key = ((long)y << 32) | (uint)x;
                        MarkerTile tile;
                        if (!markerTiles.TryGetValue(key, out tile))
                        {
                            tile = new MarkerTile();
                            tile.Bounds = Rectangle.Intersect(new Rectangle(x * size, y * size, size, size), new Rectangle(Point.Empty, target.Size));
                            tile.Base = new Bitmap(tile.Bounds.Width, tile.Bounds.Height, PixelFormat.Format32bppPArgb);
                            using (Graphics copy = Graphics.FromImage(tile.Base))
                            {
                                copy.CompositingMode = CompositingMode.SourceCopy;
                                copy.DrawImage(target, new Rectangle(Point.Empty, tile.Bounds.Size), tile.Bounds, GraphicsUnit.Pixel);
                            }
                            tile.Ink = new Bitmap(tile.Bounds.Width, tile.Bounds.Height, PixelFormat.Format32bppPArgb);
                            tile.Drawing = Graphics.FromImage(tile.Ink);
                            tile.Drawing.SmoothingMode = SmoothingMode.AntiAlias;
                            tile.Drawing.TranslateTransform(-tile.Bounds.X, -tile.Bounds.Y);
                            markerTiles.Add(key, tile);
                        }
                        draw(tile.Drawing);
                        tile.Drawing.Flush(FlushIntention.Sync);
                        Rectangle part = Rectangle.Intersect(region, tile.Bounds);
                        Rectangle local = new Rectangle(part.X - tile.Bounds.X, part.Y - tile.Bounds.Y, part.Width, part.Height);
                        GraphicsState state = graphics.Save();
                        try
                        {
                            graphics.CompositingMode = CompositingMode.SourceCopy;
                            graphics.DrawImage(tile.Base, part, local, GraphicsUnit.Pixel);
                            graphics.CompositingMode = CompositingMode.SourceOver;
                            graphics.DrawImage(tile.Ink, part, local.X, local.Y, local.Width, local.Height, GraphicsUnit.Pixel, markerAlpha);
                        }
                        finally { graphics.Restore(state); }
                    }
                }
            }
            invalidate(dirty);
        }
        public void Dispose() { ReleaseMarker(); pen.Dispose(); brush.Dispose(); }
    }
}
