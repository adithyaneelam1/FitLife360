using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.Serialization;
using System.Text;

namespace FitLife360.Tests.Services
{
    /// <summary>Generates throw-away test images in memory (no files from the internet, no real photos).</summary>
    internal static class TestImages
    {
        public const int ExifMake = 0x010F;
        public const int ExifOrientation = 0x0112;
        public const int ExifGpsLatitudeRef = 0x0001;

        /// <summary>Left half green, right half red, so orientation changes are detectable.</summary>
        public static byte[] Make(int width, int height, ImageFormat format, Action<Bitmap> configure = null, bool transparent = false)
        {
            using (var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(transparent ? Color.Transparent : Color.Red);
                    using (var green = new SolidBrush(Color.FromArgb(transparent ? 128 : 255, 0, 160, 0)))
                    {
                        g.FillRectangle(green, 0, 0, width / 2, height);
                    }
                }

                configure?.Invoke(bmp);
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, format);
                    return ms.ToArray();
                }
            }
        }

        public static byte[] Jpeg(int width = 800, int height = 600) => Make(width, height, ImageFormat.Jpeg);

        public static byte[] Png(int width = 800, int height = 600) => Make(width, height, ImageFormat.Png);

        /// <summary>A JPEG carrying camera make, a GPS tag and the given EXIF orientation.</summary>
        public static byte[] JpegWithExif(int width, int height, ushort orientation)
        {
            return Make(width, height, ImageFormat.Jpeg, bmp =>
            {
                bmp.SetPropertyItem(Property(ExifMake, 2, Encoding.ASCII.GetBytes("ZqSecretCamera\0")));
                bmp.SetPropertyItem(Property(ExifOrientation, 3, BitConverter.GetBytes(orientation)));
                bmp.SetPropertyItem(Property(ExifGpsLatitudeRef, 2, Encoding.ASCII.GetBytes("N\0")));
            });
        }

        public static PropertyItem Property(int id, short type, byte[] value)
        {
            // PropertyItem has no public constructor.
            var item = (PropertyItem)FormatterServices.GetUninitializedObject(typeof(PropertyItem));
            item.Id = id;
            item.Type = type;
            item.Len = value.Length;
            item.Value = value;
            return item;
        }

        /// <summary>A minimal RIFF/WEBP header (enough for content sniffing).</summary>
        public static byte[] WebPHeader()
        {
            var bytes = new byte[64];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
            BitConverter.GetBytes(56).CopyTo(bytes, 4);
            Encoding.ASCII.GetBytes("WEBPVP8 ").CopyTo(bytes, 8);
            return bytes;
        }

        public static Image Load(byte[] content)
        {
            return Image.FromStream(new MemoryStream(content));
        }

        public static bool Contains(byte[] haystack, string text)
        {
            var needle = Encoding.ASCII.GetBytes(text);
            for (var i = 0; i <= haystack.Length - needle.Length; i++)
            {
                var match = true;
                for (var j = 0; j < needle.Length && match; j++)
                {
                    match = haystack[i + j] == needle[j];
                }

                if (match)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
