using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace SnapLite.Services;

public static class ClipboardService
{
    public static bool TrySetImage(BitmapSource image)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetImage(image);
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(50);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    public static bool TrySetText(string text)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(50);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    public static BitmapSource? GetImage()
    {
        try
        {
            BitmapSource? image = Clipboard.GetImage();
            if (image == null)
                return null;

            // 冻结，避免剪贴板释放后句柄失效
            if (image.CanFreeze)
                image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }
}
