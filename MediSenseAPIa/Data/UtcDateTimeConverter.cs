using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MediSenseAPIa.Data
{
    // SQLite مش بيحفظ إذا كان التاريخ UTC ولا لأ، فبنعلّمه UTC وهو راجع من قاعدة البيانات
    // عشان الـ JSON يطلع آخره Z والفرونت يحوّله لتوقيت المستخدم صح
    public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(
                v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v,
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }
}
