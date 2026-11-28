namespace MediSenseAPIa.Services
{
    // قواعد رفع الملفات: النوع والحجم
    public static class UploadRules
    {
        public const long MaxFileBytes = 10 * 1024 * 1024; // 10 ميجا

        private static readonly Dictionary<string, string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp",
        };

        private static readonly Dictionary<string, string> AudioTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".webm"] = "audio/webm",
            [".wav"] = "audio/wav",
            [".mp3"] = "audio/mpeg",
            [".m4a"] = "audio/mp4",
            [".ogg"] = "audio/ogg",
        };

        // بيرجّع رسالة الخطأ، أو null لو الصورة سليمة
        public static string? ValidateImage(IFormFile? file)
        {
            var sizeError = ValidateSize(file);
            if (sizeError != null)
            {
                return sizeError;
            }

            if (!ImageTypes.ContainsKey(Path.GetExtension(file!.FileName)))
            {
                return "نوع الصورة غير مدعوم. الأنواع المسموحة: JPG و PNG و WEBP.";
            }

            // مش بنثق في امتداد الملف بس: بنقرا أول bytes ونتأكد إنه صورة فعلاً
            if (!HasImageSignature(file))
            {
                return "الملف ده مش صورة سليمة.";
            }

            return null;
        }

        public static string? ValidateAudio(IFormFile? file)
        {
            var sizeError = ValidateSize(file);
            if (sizeError != null)
            {
                return sizeError;
            }

            if (!AudioTypes.ContainsKey(Path.GetExtension(file!.FileName)))
            {
                return "نوع الملف الصوتي غير مدعوم. الأنواع المسموحة: WEBM و WAV و MP3 و M4A و OGG.";
            }

            return null;
        }

        public static string NormalizedExtension(IFormFile file)
        {
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            return extension == ".jpeg" ? ".jpg" : extension;
        }

        public static string ContentTypeFor(string path)
        {
            var extension = Path.GetExtension(path);
            return ImageTypes.TryGetValue(extension, out var image) ? image
                : AudioTypes.TryGetValue(extension, out var audio) ? audio
                : "application/octet-stream";
        }

        private static string? ValidateSize(IFormFile? file)
        {
            if (file == null || file.Length == 0)
            {
                return "لازم ترفع ملف.";
            }

            if (file.Length > MaxFileBytes)
            {
                return "حجم الملف أكبر من 10 ميجا.";
            }

            return null;
        }

        private static bool HasImageSignature(IFormFile file)
        {
            var header = new byte[12];
            using var stream = file.OpenReadStream();
            var read = stream.Read(header, 0, header.Length);

            var isJpeg = read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
            var isPng = read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                        && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A;
            var isWebp = read >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                         && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P';

            return isJpeg || isPng || isWebp;
        }
    }
}
