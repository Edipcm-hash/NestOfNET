using System;
using System.Globalization;

namespace NestOfNET
{
    internal static class Fmt
    {
        public static string Bytes(long bytes)
        {
            if (bytes < 0) return "—";
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double value = bytes;
            string[] units = new string[] { "KB", "MB", "GB", "TB" };
            for (int i = 0; i < units.Length; i++)
            {
                value /= 1024.0;
                if (value < 1024 || i == units.Length - 1)
                {
                    if (value >= 100) return value.ToString("0", CultureInfo.InvariantCulture) + " " + units[i];
                    if (value >= 10) return value.ToString("0.0", CultureInfo.InvariantCulture) + " " + units[i];
                    return value.ToString("0.00", CultureInfo.InvariantCulture) + " " + units[i];
                }
            }
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        public static string Rate(long bps) { return Bytes(bps) + "/s"; }

        public static string Duration(long seconds)
        {
            if (seconds <= 0) return "—";
            long h = seconds / 3600;
            long m = (seconds % 3600) / 60;
            long s = seconds % 60;
            if (h > 0) return h + " sa " + m.ToString("00") + " dk";
            if (m > 0) return m + " dk " + s.ToString("00") + " sn";
            return s + " sn";
        }

        public static string Ms(int ms) { return ms > 0 ? ms + " ms" : "—"; }

        public static string Clip(string value, int length)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Length <= length ? value : value.Substring(0, Math.Max(0, length - 1)) + "…";
        }

        public static string Provider(ProviderInfo provider)
        {
            if (provider == null) return "—";
            string name = provider.Name;
            if (string.IsNullOrEmpty(name)) name = provider.Org;
            if (string.IsNullOrEmpty(name)) name = provider.Country;
            if (string.IsNullOrEmpty(name)) return "—";
            if (!string.IsNullOrEmpty(provider.Asn)) return provider.Asn + " · " + Clip(name, 26);
            return Clip(name, 30);
        }
    }
}
