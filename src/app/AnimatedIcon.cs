using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ImageSource = System.Windows.Media.ImageSource;
using Preview = System.Windows.Controls.Image;

namespace LocalPresence
{
    // Owned by one preview control. All calls run on its dispatcher.
    internal sealed class AnimatedIcon : IDisposable
    {
        readonly Preview target;
        readonly ImageSource original;
        readonly DispatcherTimer timer;
        readonly Stopwatch clock = new Stopwatch();
        string motion;
        bool playing, disposed;
        Stream resource;
        Image gif;
        Bitmap canvas;
        WriteableBitmap preview;
        long[] ends;
        int frame;

        internal AnimatedIcon(Preview target, ImageSource original)
        {
            if (target == null) throw new ArgumentNullException("target");
            this.target = target;
            this.original = original;
            timer = new DispatcherTimer(DispatcherPriority.Background, target.Dispatcher);
            timer.Tick += Tick;
            target.Source = original;
        }

        internal void Show(string motion, bool play)
        {
            if (disposed) return;
            if (motion != "typing" && motion != "thinking" && motion != "sleeping")
            {
                if (this.motion != null) Reset();
                return;
            }
            if (this.motion == motion && playing == play) return;
            Stop();
            try
            {
                this.motion = motion;
                playing = play;
                // GDI+ needs the backing stream for the full lifetime of the image.
                resource = typeof(AnimatedIcon).Assembly.GetManifestResourceStream(motion + ".gif");
                if (resource == null || resource.Length > 8 * 1024 * 1024) throw new InvalidDataException();
                gif = Image.FromStream(resource, false, false);
                if (gif.RawFormat.Guid != ImageFormat.Gif.Guid || gif.Width > 2048 || gif.Height > 2048)
                    throw new InvalidDataException();
                int count = gif.GetFrameCount(FrameDimension.Time);
                if (count < 1 || count > 1024) throw new InvalidDataException();

                // Keep one scaled drawing surface and one WPF bitmap, never a
                // full-resolution bitmap per frame. Allow for high DPI displays.
                double scale = Math.Min(1.0, 256.0 / Math.Max(gif.Width, gif.Height));
                int w = Math.Max(1, (int)Math.Round(gif.Width * scale));
                int h = Math.Max(1, (int)Math.Round(gif.Height * scale));
                canvas = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                preview = new WriteableBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null);
                Draw(0);
                target.Source = preview;
                if (!play || count == 1)
                {
                    // The control retains the pixels. No decoder or timer while hidden.
                    Stop();
                    return;
                }

                ends = FrameEnds(count);
                clock.Restart();
                Schedule(ends[0]);
                timer.Start();
            }
            catch (Exception) { Reset(); }
        }

        long[] FrameEnds(int count)
        {
            byte[] delays = null;
            try { delays = gif.GetPropertyItem(0x5100).Value; }
            catch (ArgumentException) { } // Optional GIF delay table, in hundredths of a second.
            var result = new long[count];
            long total = 0;
            for (int i = 0; i < count; ++i)
            {
                uint delay = delays != null && delays.Length >= 4 * (i + 1)
                    ? BitConverter.ToUInt32(delays, 4 * i) : 0;
                total += delay > 0 && delay <= 65535 ? delay * 10L : 100L;
                result[i] = total;
            }
            return result;
        }

        void Draw(int index)
        {
            // SelectActiveFrame composites the GIF's partial rectangles and
            // disposal modes onto its logical screen before scaling.
            gif.SelectActiveFrame(FrameDimension.Time, index);
            var area = new Rectangle(0, 0, canvas.Width, canvas.Height);
            using (var graphics = Graphics.FromImage(canvas))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                graphics.DrawImage(gif, area, 0, 0, gif.Width, gif.Height, GraphicsUnit.Pixel);
            }
            var pixels = canvas.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                preview.WritePixels(new System.Windows.Int32Rect(0, 0, area.Width, area.Height),
                    pixels.Scan0, pixels.Stride * area.Height, pixels.Stride);
            }
            finally { canvas.UnlockBits(pixels); }
            frame = index;
        }

        void Schedule(long deadline)
        {
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1L, deadline - clock.ElapsedMilliseconds));
        }

        void Tick(object sender, EventArgs e)
        {
            if (disposed || ends == null) return;
            try
            {
                // Deadlines come from elapsed time so a delayed UI tick never
                // shifts the whole animation or triggers a burst of redraws.
                long now = clock.ElapsedMilliseconds;
                long position = now % ends[ends.Length - 1];
                int index = Array.BinarySearch(ends, position);
                index = index < 0 ? ~index : index + 1;
                if (frame != index) Draw(index);
                Schedule(now - position + ends[index]);
            }
            catch (Exception) { Reset(); }
        }

        void Stop()
        {
            timer.Stop();
            clock.Reset();
            ends = null;
            preview = null;
            if (canvas != null) { canvas.Dispose(); canvas = null; }
            if (gif != null) { gif.Dispose(); gif = null; }
            if (resource != null) { resource.Dispose(); resource = null; }
        }

        void Reset()
        {
            Stop();
            motion = null;
            playing = false;
            target.Source = original;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            timer.Tick -= Tick;
            Reset();
        }
    }
}
