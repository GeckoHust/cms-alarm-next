using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Control WPF dùng chung Dispatcher của luồng → không chạy song song
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace CmsAlarmNext.Desktop.Tests;

/// <summary>Chạy đoạn mã trên luồng STA (WPF yêu cầu) và ném lại lỗi nếu có.</summary>
internal static class Sta
{
    public static void Run(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    /// <summary>Chạy hết việc đang chờ của Dispatcher (bố cục, vẽ).</summary>
    public static void DoEvents() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}

/// <summary>Ảnh vẽ thử: điểm ảnh BGRA đọc được theo toạ độ.</summary>
internal sealed class Pixels
{
    private readonly byte[] _data;

    public Pixels(BitmapSource source)
    {
        var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        Width = bgra.PixelWidth;
        Height = bgra.PixelHeight;
        _data = new byte[Width * Height * 4];
        bgra.CopyPixels(_data, Width * 4, 0);
        Source = source;
    }

    public int Width { get; }

    public int Height { get; }

    public BitmapSource Source { get; }

    public Color At(int x, int y)
    {
        var i = ((y * Width) + x) * 4;
        return Color.FromArgb(_data[i + 3], _data[i + 2], _data[i + 1], _data[i]);
    }

    /// <summary>Số điểm trong vùng gần màu <paramref name="color"/> (mỗi kênh lệch tối đa <paramref name="tolerance"/>).</summary>
    public int Count(Int32Rect area, System.Drawing.Color color, int tolerance = 24)
    {
        var count = 0;
        for (var y = Math.Max(0, area.Y); y < Math.Min(Height, area.Y + area.Height); y++)
        {
            for (var x = Math.Max(0, area.X); x < Math.Min(Width, area.X + area.Width); x++)
            {
                var c = At(x, y);
                if (Math.Abs(c.R - color.R) <= tolerance && Math.Abs(c.G - color.G) <= tolerance && Math.Abs(c.B - color.B) <= tolerance)
                {
                    count++;
                }
            }
        }

        return count;
    }

    public static Pixels Render(Visual visual, int width, int height)
    {
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return new Pixels(target);
    }

    /// <summary>Lưu ảnh harness khi đặt <c>CMS_UI_PREVIEW_DIR</c>.</summary>
    public void SaveIfRequested(string name)
    {
        if (Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR") is not { Length: > 0 } directory)
        {
            return;
        }

        Directory.CreateDirectory(directory);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Source));
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}

/// <summary>Vẽ thử một đoạn lên mặt vẽ WPF.</summary>
internal static class Drawn
{
    public static Pixels With(int width, int height, Action<CmsAlarmNext.MapView.IMapCanvas> draw, CmsAlarmNext.Desktop.Maps.WpfMapCache? cache = null)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.Black, null, new Rect(0, 0, width, height));
            draw(new CmsAlarmNext.Desktop.Maps.WpfMapCanvas(context, cache ?? new CmsAlarmNext.Desktop.Maps.WpfMapCache()));
        }

        return Pixels.Render(visual, width, height);
    }
}
