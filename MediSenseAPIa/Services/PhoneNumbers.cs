using System.Text;
using System.Text.RegularExpressions;

namespace MediSenseAPIa.Services
{
    // أرقام الموبايل المصرية: 010 / 011 / 012 / 015 وبعدها 8 أرقام.
    // بتتخزّن دايمًا بصيغة واحدة (01xxxxxxxxx)، فـ +20 1x... و ٠١x... (أرقام عربي) بيتقبلوا
    public static partial class PhoneNumbers
    {
        public const string InvalidMessage = "رقم الموبايل لازم يكون مصري، زي 01012345678.";

        public static string? Normalize(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return null;
            }

            var digits = new StringBuilder();
            foreach (var c in input)
            {
                if (char.IsDigit(c))
                {
                    digits.Append((int)char.GetNumericValue(c)); // بيحوّل ٠١٢ لـ 012
                }
            }

            var number = digits.ToString();
            if (number.StartsWith("0020"))
            {
                number = "0" + number[4..];
            }
            else if (number.StartsWith("20") && number.Length == 12)
            {
                number = "0" + number[2..];
            }

            return EgyptianMobile().IsMatch(number) ? number : null;
        }

        public static bool LooksLikeEmail(string value) => value.Contains('@');

        [GeneratedRegex("^01[0125][0-9]{8}$")]
        private static partial Regex EgyptianMobile();
    }
}
