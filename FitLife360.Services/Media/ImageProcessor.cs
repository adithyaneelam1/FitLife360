using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using FitLife360.Core.Common;
using FitLife360.Core.Foods;

namespace FitLife360.Services.Media
{
    /// <summary>
    /// Validates an uploaded image by its actual content (never by file name or browser-supplied type)
    /// and re-encodes it. Re-encoding onto a fresh bitmap removes EXIF/GPS and any other metadata or
    /// trailing payload. Only JPEG and PNG are accepted (approved decision; WebP is rejected).
    /// </summary>
    public static class ImageProcessor
    {
        public const string JpegContentType = "image/jpeg";
        public const string PngContentType = "image/png";

        private const int ExifOrientationTag = 0x0112;
        private const long JpegQuality = 90L;

        private enum Kind
        {
            Unknown,
            Jpeg,
            Png,
            WebP
        }

        public static OperationResult<ProcessedImage> Process(byte[] content)
        {
            if (content == null || content.Length == 0)
            {
                return OperationResult<ProcessedImage>.Invalid("Choose an image file to upload.");
            }

            if (content.Length > FoodImageRules.MaxBytes)
            {
                return OperationResult<ProcessedImage>.Invalid("The image is larger than 2 MB. Choose a smaller file.");
            }

            var kind = Detect(content);
            if (kind == Kind.WebP)
            {
                return OperationResult<ProcessedImage>.Invalid("WebP images are not accepted. Upload a JPG or PNG image.");
            }

            if (kind == Kind.Unknown)
            {
                return OperationResult<ProcessedImage>.Invalid("The file is not a JPG or PNG image.");
            }

            // Read dimensions from the header BEFORE decoding, so an oversized image never gets decoded.
            var size = kind == Kind.Png ? PngSize(content) : JpegSize(content);
            if (size == null)
            {
                return OperationResult<ProcessedImage>.Invalid("The image is damaged or could not be read.");
            }

            var sizeError = CheckDimensions(size.Value.Width, size.Value.Height);
            if (sizeError != null)
            {
                return OperationResult<ProcessedImage>.Invalid(sizeError);
            }

            try
            {
                using (var input = new MemoryStream(content, false))
                using (var decoded = Image.FromStream(input, false, true))
                {
                    var expectedFormat = kind == Kind.Png ? ImageFormat.Png : ImageFormat.Jpeg;
                    if (!decoded.RawFormat.Equals(expectedFormat) ||
                        decoded.Width != size.Value.Width || decoded.Height != size.Value.Height)
                    {
                        return OperationResult<ProcessedImage>.Invalid("The image is damaged or could not be read.");
                    }

                    var rotate = OrientationTransform(decoded);
                    using (var clean = Redraw(decoded, kind == Kind.Png, rotate))
                    using (var output = new MemoryStream())
                    {
                        if (kind == Kind.Png)
                        {
                            clean.Save(output, ImageFormat.Png);
                        }
                        else
                        {
                            SaveJpeg(clean, output);
                        }

                        var bytes = output.ToArray();
                        if (bytes.Length > FoodImageRules.MaxBytes)
                        {
                            return OperationResult<ProcessedImage>.Invalid("The image is too large after processing. Choose a smaller image.");
                        }

                        return OperationResult<ProcessedImage>.Success(new ProcessedImage
                        {
                            Content = bytes,
                            Extension = kind == Kind.Png ? ".png" : ".jpg",
                            ContentType = kind == Kind.Png ? PngContentType : JpegContentType,
                            Width = clean.Width,
                            Height = clean.Height
                        });
                    }
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is ExternalException || ex is OutOfMemoryException || ex is InvalidOperationException)
            {
                // GDI+ reports corrupt or unsupported data with these exception types.
                return OperationResult<ProcessedImage>.Invalid("The image is damaged or could not be read.");
            }
        }

        /// <summary>Approved limits: long side at least 400, short side at least 300, neither side over 4000.</summary>
        public static string CheckDimensions(int width, int height)
        {
            var longSide = Math.Max(width, height);
            var shortSide = Math.Min(width, height);
            if (longSide > FoodImageRules.MaxSide)
            {
                return "The image is " + width + " x " + height + " pixels. The maximum is 4000 x 4000.";
            }

            if (longSide < FoodImageRules.MinLongSide || shortSide < FoodImageRules.MinShortSide)
            {
                return "The image is " + width + " x " + height + " pixels. The minimum is 400 x 300.";
            }

            return null;
        }

        private static Kind Detect(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
            {
                return Kind.Jpeg;
            }

            if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 &&
                b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A)
            {
                return Kind.Png;
            }

            if (b.Length >= 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F' &&
                b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P')
            {
                return Kind.WebP;
            }

            return Kind.Unknown;
        }

        private static Size? PngSize(byte[] b)
        {
            // Signature (8) + IHDR length (4) + "IHDR" (4) + width (4) + height (4).
            if (b.Length < 24 || b[12] != (byte)'I' || b[13] != (byte)'H' || b[14] != (byte)'D' || b[15] != (byte)'R')
            {
                return null;
            }

            var width = ReadInt32BigEndian(b, 16);
            var height = ReadInt32BigEndian(b, 20);
            return width > 0 && height > 0 ? new Size(width, height) : (Size?)null;
        }

        private static Size? JpegSize(byte[] b)
        {
            var i = 2;
            while (i + 4 <= b.Length)
            {
                if (b[i] != 0xFF)
                {
                    return null;
                }

                var marker = b[i + 1];
                if (marker == 0xFF)
                {
                    i++; // fill byte
                    continue;
                }

                if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
                {
                    i += 2; // markers without a length
                    continue;
                }

                if (marker == 0xD9 || marker == 0xDA)
                {
                    return null; // end of image / start of scan before any frame header
                }

                var length = (b[i + 2] << 8) | b[i + 3];
                if (length < 2)
                {
                    return null;
                }

                var isFrameHeader = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                if (isFrameHeader)
                {
                    if (i + 9 > b.Length)
                    {
                        return null;
                    }

                    var height = (b[i + 5] << 8) | b[i + 6];
                    var width = (b[i + 7] << 8) | b[i + 8];
                    return width > 0 && height > 0 ? new Size(width, height) : (Size?)null;
                }

                i += 2 + length;
            }

            return null;
        }

        private static int ReadInt32BigEndian(byte[] b, int offset)
        {
            return (b[offset] << 24) | (b[offset + 1] << 16) | (b[offset + 2] << 8) | b[offset + 3];
        }

        /// <summary>Applies the EXIF orientation so the image displays upright once metadata is removed.</summary>
        private static RotateFlipType OrientationTransform(Image image)
        {
            if (!image.PropertyIdList.Contains(ExifOrientationTag))
            {
                return RotateFlipType.RotateNoneFlipNone;
            }

            var item = image.GetPropertyItem(ExifOrientationTag);
            if (item?.Value == null || item.Value.Length < 2)
            {
                return RotateFlipType.RotateNoneFlipNone;
            }

            // EXIF SHORT; the byte order follows the TIFF header, but GDI+ normalises to little-endian.
            int orientation = BitConverter.ToUInt16(item.Value, 0);
            switch (orientation)
            {
                case 2: return RotateFlipType.RotateNoneFlipX;
                case 3: return RotateFlipType.Rotate180FlipNone;
                case 4: return RotateFlipType.Rotate180FlipX;
                case 5: return RotateFlipType.Rotate90FlipX;
                case 6: return RotateFlipType.Rotate90FlipNone;
                case 7: return RotateFlipType.Rotate270FlipX;
                case 8: return RotateFlipType.Rotate270FlipNone;
                default: return RotateFlipType.RotateNoneFlipNone;
            }
        }

        /// <summary>Draws the pixels onto a brand-new bitmap: no metadata, no extra chunks, no trailing data.</summary>
        private static Bitmap Redraw(Image source, bool keepTransparency, RotateFlipType rotate)
        {
            var format = keepTransparency ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb;
            var clean = new Bitmap(source.Width, source.Height, format);
            try
            {
                clean.SetResolution(96, 96);
                using (var g = Graphics.FromImage(clean))
                {
                    g.Clear(keepTransparency ? Color.Transparent : Color.White);
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height));
                }

                if (rotate != RotateFlipType.RotateNoneFlipNone)
                {
                    clean.RotateFlip(rotate);
                }

                return clean;
            }
            catch
            {
                clean.Dispose();
                throw;
            }
        }

        private static void SaveJpeg(Image image, Stream output)
        {
            var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            using (var parameters = new EncoderParameters(1))
            {
                parameters.Param[0] = new EncoderParameter(Encoder.Quality, JpegQuality);
                image.Save(output, codec, parameters);
            }
        }
    }
}
