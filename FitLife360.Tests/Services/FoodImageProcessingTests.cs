using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using FitLife360.Core.Foods;
using FitLife360.Services.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>Image content validation, metadata stripping and safe file storage (no database).</summary>
    [TestClass]
    public class FoodImageProcessingTests
    {
        // ------------------------------------------------------------------ accepted formats

        [TestMethod]
        public void Jpeg_IsAccepted_AndReencodedAsJpeg()
        {
            var r = ImageProcessor.Process(TestImages.Jpeg(800, 600));

            Assert.IsTrue(r.Succeeded, r.ToString());
            Assert.AreEqual(".jpg", r.Value.Extension);
            Assert.AreEqual("image/jpeg", r.Value.ContentType);
            Assert.AreEqual(800, r.Value.Width);
            Assert.AreEqual(600, r.Value.Height);
            using (var img = TestImages.Load(r.Value.Content))
            {
                Assert.AreEqual(ImageFormat.Jpeg, img.RawFormat);
            }
        }

        [TestMethod]
        public void Png_IsAccepted_AndKeepsTransparency()
        {
            var r = ImageProcessor.Process(TestImages.Make(500, 400, ImageFormat.Png, transparent: true));

            Assert.IsTrue(r.Succeeded, r.ToString());
            Assert.AreEqual(".png", r.Value.Extension);
            Assert.AreEqual("image/png", r.Value.ContentType);
            using (var img = (Bitmap)TestImages.Load(r.Value.Content))
            {
                Assert.AreEqual(ImageFormat.Png, img.RawFormat);
                Assert.AreEqual(0, img.GetPixel(450, 200).A, "transparent area stays transparent");
            }
        }

        [TestMethod]
        public void MinimumAndPortraitSizes_AreAccepted()
        {
            Assert.IsTrue(ImageProcessor.Process(TestImages.Png(400, 300)).Succeeded, "400 x 300");
            Assert.IsTrue(ImageProcessor.Process(TestImages.Png(300, 400)).Succeeded, "portrait 300 x 400");
        }

        // ------------------------------------------------------------------ rejected content

        [TestMethod]
        public void WebP_IsRejected()
        {
            var r = ImageProcessor.Process(TestImages.WebPHeader());
            Assert.IsFalse(r.Succeeded);
            StringAssert.Contains(r.ToString(), "WebP");
        }

        [TestMethod]
        public void Gif_AndOtherFiles_AreRejected()
        {
            Assert.IsFalse(ImageProcessor.Process(TestImages.Make(500, 400, ImageFormat.Gif)).Succeeded, "gif");
            Assert.IsFalse(ImageProcessor.Process(TestImages.Make(500, 400, ImageFormat.Bmp)).Succeeded, "bmp");
            Assert.IsFalse(ImageProcessor.Process(Encoding.UTF8.GetBytes("<script>alert(1)</script>")).Succeeded, "html renamed to .jpg");
            Assert.IsFalse(ImageProcessor.Process(new byte[0]).Succeeded, "empty");
            Assert.IsFalse(ImageProcessor.Process(null).Succeeded, "null");
        }

        [TestMethod]
        public void JpegSignature_WithoutImageData_IsRejected()
        {
            var fake = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x41, 0x42, 0xFF, 0xD9 };
            var r = ImageProcessor.Process(fake);
            Assert.IsFalse(r.Succeeded);
            StringAssert.Contains(r.ToString(), "damaged");
        }

        [TestMethod]
        public void CorruptPixelData_IsRejected()
        {
            var png = TestImages.Png(500, 400);
            var corrupt = png.Take(60).Concat(Enumerable.Repeat((byte)0x5A, 200)).ToArray(); // valid header, garbage data
            Assert.IsFalse(ImageProcessor.Process(corrupt).Succeeded);
        }

        [TestMethod]
        public void TooSmall_IsRejected()
        {
            StringAssert.Contains(ImageProcessor.Process(TestImages.Png(399, 300)).ToString(), "minimum is 400 x 300");
            StringAssert.Contains(ImageProcessor.Process(TestImages.Png(400, 299)).ToString(), "minimum is 400 x 300");
            StringAssert.Contains(ImageProcessor.Process(TestImages.Png(1000, 200)).ToString(), "minimum is 400 x 300");
        }

        [TestMethod]
        public void TooLarge_IsRejected_BeforeDecoding()
        {
            StringAssert.Contains(ImageProcessor.Process(TestImages.Png(4001, 300)).ToString(), "maximum is 4000 x 4000");

            // A PNG header claiming 30000 x 30000 must be rejected from the header alone (no decode attempt).
            var bomb = TestImages.Png(400, 300);
            WriteInt32BigEndian(bomb, 16, 30000);
            WriteInt32BigEndian(bomb, 20, 30000);
            StringAssert.Contains(ImageProcessor.Process(bomb).ToString(), "maximum is 4000 x 4000");
        }

        [TestMethod]
        public void Over2MB_IsRejected()
        {
            var big = new byte[FoodImageRules.MaxBytes + 1];
            big[0] = 0xFF;
            big[1] = 0xD8;
            big[2] = 0xFF;
            StringAssert.Contains(ImageProcessor.Process(big).ToString(), "larger than 2 MB");
        }

        // ------------------------------------------------------------------ metadata

        [TestMethod]
        public void ExifAndGps_AreStripped()
        {
            var original = TestImages.JpegWithExif(800, 600, 1);
            using (var before = TestImages.Load(original))
            {
                Assert.IsTrue(before.PropertyIdList.Contains(TestImages.ExifMake), "test image really carries EXIF");
            }

            var r = ImageProcessor.Process(original);

            Assert.IsTrue(r.Succeeded, r.ToString());
            Assert.IsFalse(TestImages.Contains(r.Value.Content, "ZqSecretCamera"), "camera make removed");
            Assert.IsFalse(TestImages.Contains(r.Value.Content, "Exif"), "no EXIF segment");
            using (var after = TestImages.Load(r.Value.Content))
            {
                Assert.IsFalse(after.PropertyIdList.Contains(TestImages.ExifMake));
                Assert.IsFalse(after.PropertyIdList.Contains(TestImages.ExifOrientation));
                Assert.IsFalse(after.PropertyIdList.Contains(TestImages.ExifGpsLatitudeRef));
            }
        }

        [TestMethod]
        public void ExifOrientation_IsApplied_ThenRemoved()
        {
            // Orientation 6 = the camera was rotated: display needs a 90 degree clockwise turn.
            var r = ImageProcessor.Process(TestImages.JpegWithExif(800, 600, 6));

            Assert.IsTrue(r.Succeeded, r.ToString());
            Assert.AreEqual(600, r.Value.Width);
            Assert.AreEqual(800, r.Value.Height);
            using (var img = (Bitmap)TestImages.Load(r.Value.Content))
            {
                var top = img.GetPixel(300, 100);
                var bottom = img.GetPixel(300, 700);
                Assert.IsTrue(top.G > top.R, "left (green) half is now on top");
                Assert.IsTrue(bottom.R > bottom.G, "right (red) half is now at the bottom");
            }
        }

        [TestMethod]
        public void TrailingPayload_IsNotCarriedIntoStoredFile()
        {
            var polyglot = TestImages.Jpeg(800, 600).Concat(Encoding.ASCII.GetBytes("<?php system($_GET['c']); ?>")).ToArray();

            var r = ImageProcessor.Process(polyglot);

            Assert.IsTrue(r.Succeeded, r.ToString());
            Assert.IsFalse(TestImages.Contains(r.Value.Content, "<?php"));
        }

        // ------------------------------------------------------------------ licences

        [TestMethod]
        public void LicenseOther_RoundTrips()
        {
            var stored = FoodImageRules.ComposeLicense("Other", " Used with written permission ");
            Assert.AreEqual("Other: Used with written permission", stored);

            FoodImageRules.SplitLicense(stored, out var option, out var other);
            Assert.AreEqual("Other", option);
            Assert.AreEqual("Used with written permission", other);

            FoodImageRules.SplitLicense("CC BY 4.0", out option, out other);
            Assert.AreEqual("CC BY 4.0", option);
            Assert.IsNull(other);
        }

        // ------------------------------------------------------------------ storage

        private string _root;

        [TestInitialize]
        public void CreateRoot()
        {
            _root = Path.Combine(Path.GetTempPath(), "FitLife360-ImageTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TestCleanup]
        public void DeleteRoot()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [TestMethod]
        public void Storage_UsesRandomNames_AndNeverOverwrites()
        {
            var storage = new FileSystemFoodImageStorage(_root);
            var content = new byte[] { 1, 2, 3 };

            var first = storage.Save(content, "fruits", ".jpg");
            var second = storage.Save(content, "fruits", ".jpg");

            Assert.AreNotEqual(first, second);
            StringAssert.Matches(first, new System.Text.RegularExpressions.Regex("^Uploads/foods/fruits/[0-9a-f]{32}\\.jpg$"));
            Assert.IsTrue(storage.Exists(first));
            Assert.IsTrue(storage.Exists(second));
            Assert.IsTrue(File.Exists(Path.Combine(_root, "Uploads", "foods", "fruits", Path.GetFileName(first))));
        }

        [TestMethod]
        public void Storage_RejectsUnsafeFoldersAndExtensions()
        {
            var storage = new FileSystemFoodImageStorage(_root);
            var content = new byte[] { 1 };

            foreach (var folder in new[] { "..", "../x", "a/b", "a\\b", "Fruits", "", null, "fruits.", "-fruits" })
            {
                Assert.ThrowsException<ArgumentException>(() => storage.Save(content, folder, ".jpg"), "folder " + (folder ?? "null"));
            }

            Assert.ThrowsException<ArgumentException>(() => storage.Save(content, "fruits", ".aspx"));
            Assert.ThrowsException<ArgumentException>(() => storage.Save(content, "fruits", ".webp"));
        }

        [TestMethod]
        public void Storage_DeleteAndExists_IgnorePathsOutsideTheImageStore()
        {
            var storage = new FileSystemFoodImageStorage(_root);
            var outside = Path.Combine(_root, "web.config");
            File.WriteAllText(outside, "keep me");

            foreach (var path in new[] { "web.config", "../web.config", "Uploads/foods/fruits/../../../web.config", "Uploads/foods/fruits/x.config", "C:\\Windows\\win.ini" })
            {
                storage.Delete(path);
                Assert.IsFalse(storage.Exists(path), path);
            }

            Assert.IsTrue(File.Exists(outside), "nothing outside the image store was deleted");
        }

        [TestMethod]
        public void Storage_CopyToFolder_LeavesOriginal()
        {
            var storage = new FileSystemFoodImageStorage(_root);
            var original = storage.Save(new byte[] { 9, 8, 7 }, "fruits", ".png");

            var copy = storage.CopyToFolder(original, "vegetables");

            StringAssert.StartsWith(copy, "Uploads/foods/vegetables/");
            StringAssert.EndsWith(copy, ".png");
            Assert.IsTrue(storage.Exists(original));
            Assert.IsTrue(storage.Exists(copy));

            storage.Delete(original);
            Assert.IsFalse(storage.Exists(original));
            Assert.IsTrue(storage.Exists(copy));
        }

        private static void WriteInt32BigEndian(byte[] b, int offset, int value)
        {
            b[offset] = (byte)(value >> 24);
            b[offset + 1] = (byte)(value >> 16);
            b[offset + 2] = (byte)(value >> 8);
            b[offset + 3] = (byte)value;
        }
    }
}
