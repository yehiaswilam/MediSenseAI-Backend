using MediSenseAPIa.Options;
using Microsoft.Extensions.Options;

namespace MediSenseAPIa.Services
{
    // بيحفظ الملفات (صور الجلد، الكارنيهات، الصوت) على الديسك باسم عشوائي (GUID).
    // الداتابيز فيها المسار بس، فبتفضل صغيرة وسريعة.
    // الفولدر برّه wwwroot، فمفيش ملف بيتفتح غير عن طريق endpoint بيتشيك على الصلاحية.
    public class FileStorage
    {
        private readonly string _root;

        public FileStorage(IOptions<StorageOptions> options, IWebHostEnvironment environment)
        {
            _root = Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.RootPath));
            Directory.CreateDirectory(_root);
        }

        // بيرجّع المسار اللي بيتخزّن في الداتابيز، زي skin/3f2a....jpg
        public async Task<string> SaveAsync(Stream content, string folder, string extension, CancellationToken cancellationToken)
        {
            var relativePath = $"{folder}/{Guid.NewGuid():N}{extension}";
            var fullPath = GetFullPath(relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

            await using var file = File.Create(fullPath);
            await content.CopyToAsync(file, cancellationToken);
            return relativePath;
        }

        public Task<string> SaveAsync(byte[] content, string folder, string extension, CancellationToken cancellationToken)
        {
            return SaveAsync(new MemoryStream(content), folder, extension, cancellationToken);
        }

        public bool Exists(string relativePath) => File.Exists(GetFullPath(relativePath));

        public Stream OpenRead(string relativePath) => File.OpenRead(GetFullPath(relativePath));

        public void Delete(string? relativePath)
        {
            if (string.IsNullOrEmpty(relativePath))
            {
                return;
            }

            var fullPath = GetFullPath(relativePath);
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }

        private string GetFullPath(string relativePath)
        {
            var fullPath = Path.GetFullPath(Path.Combine(_root, relativePath));

            // حماية: المسار لازم يفضل جوه فولدر الملفات (ميطلعش بـ ../)
            if (!fullPath.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Invalid file path.");
            }

            return fullPath;
        }
    }
}
