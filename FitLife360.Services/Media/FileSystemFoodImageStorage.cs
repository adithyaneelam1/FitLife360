using System;
using System.IO;
using System.Text.RegularExpressions;
using FitLife360.Core.Interfaces;

namespace FitLife360.Services.Media
{
    /// <summary>
    /// Stores food images at {webRoot}/Uploads/foods/{categoryFolder}/{32-hex random}.{jpg|png}.
    /// Names are random (the uploader's file name is never used), files are created with
    /// FileMode.CreateNew so nothing is ever overwritten, and every path is validated against a strict
    /// pattern and resolved inside the root before use.
    /// </summary>
    public class FileSystemFoodImageStorage : IFoodImageStorage
    {
        public const string RelativeRoot = "Uploads/foods";

        private static readonly Regex FolderPattern = new Regex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant);

        private static readonly Regex PathPattern = new Regex(
            "^Uploads/foods/[a-z0-9]+(-[a-z0-9]+)*/[0-9a-f]{32}\\.(jpg|png)$", RegexOptions.CultureInvariant);

        private readonly string _webRoot;
        private readonly string _imagesRoot;

        /// <param name="webRootPhysicalPath">The site's physical root (e.g. HostingEnvironment.MapPath("~/")).</param>
        public FileSystemFoodImageStorage(string webRootPhysicalPath)
        {
            if (string.IsNullOrWhiteSpace(webRootPhysicalPath))
            {
                throw new ArgumentException("The web root path is required.", nameof(webRootPhysicalPath));
            }

            _webRoot = Path.GetFullPath(webRootPhysicalPath);
            _imagesRoot = Path.GetFullPath(Path.Combine(_webRoot, "Uploads", "foods")) + Path.DirectorySeparatorChar;
        }

        public static bool IsValidFolder(string folder)
        {
            return folder != null && folder.Length <= 50 && FolderPattern.IsMatch(folder);
        }

        public static bool IsValidPath(string relativePath)
        {
            return relativePath != null && relativePath.Length <= 400 && PathPattern.IsMatch(relativePath);
        }

        public string Save(byte[] content, string categoryFolder, string extension)
        {
            if (content == null || content.Length == 0)
            {
                throw new ArgumentException("Image content is required.", nameof(content));
            }

            if (!IsValidFolder(categoryFolder))
            {
                throw new ArgumentException("Invalid image folder.", nameof(categoryFolder));
            }

            if (extension != ".jpg" && extension != ".png")
            {
                throw new ArgumentException("Only .jpg and .png are stored.", nameof(extension));
            }

            var directory = Resolve(RelativeRoot + "/" + categoryFolder, true);
            Directory.CreateDirectory(directory);

            for (var attempt = 0; attempt < 5; attempt++)
            {
                var name = Guid.NewGuid().ToString("N") + extension;
                var relative = RelativeRoot + "/" + categoryFolder + "/" + name;
                var physical = Resolve(relative, false);
                try
                {
                    using (var stream = new FileStream(physical, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(content, 0, content.Length);
                        stream.Flush(true);
                    }

                    return relative;
                }
                catch (IOException) when (File.Exists(physical))
                {
                    // Name collision (practically impossible with 128-bit names): never overwrite; try another name.
                }
            }

            throw new IOException("Could not create a unique image file name.");
        }

        public string CopyToFolder(string relativePath, string categoryFolder)
        {
            var source = Resolve(relativePath, false);
            var content = File.ReadAllBytes(source);
            return Save(content, categoryFolder, Path.GetExtension(source).ToLowerInvariant());
        }

        public void Delete(string relativePath)
        {
            if (!IsValidPath(relativePath))
            {
                return; // never delete anything outside the image store
            }

            var physical = Resolve(relativePath, false);
            if (File.Exists(physical))
            {
                File.Delete(physical);
            }
        }

        public bool Exists(string relativePath)
        {
            return IsValidPath(relativePath) && File.Exists(Resolve(relativePath, false));
        }

        private string Resolve(string relativePath, bool isFolder)
        {
            if (!isFolder && !IsValidPath(relativePath))
            {
                throw new ArgumentException("Invalid image path.", nameof(relativePath));
            }

            var physical = Path.GetFullPath(Path.Combine(_webRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            var check = isFolder ? physical + Path.DirectorySeparatorChar : physical;
            if (!check.StartsWith(_imagesRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Image paths must stay inside the image folder.", nameof(relativePath));
            }

            return physical;
        }
    }
}
