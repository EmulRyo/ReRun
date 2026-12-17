using System.Globalization;

namespace ReRun.Services;

public static class ByteFormatter
{
    public static string Format(long bytes)
    {
        const double kb = 1024, mb = kb * 1024, gb = mb * 1024;
        var ci = CultureInfo.InvariantCulture;
        double abs = Math.Abs(bytes);
        if (abs >= gb) return (bytes / gb).ToString("0.00", ci) + " GB";
        if (abs >= mb) return (bytes / mb).ToString("0", ci) + " MB";
        if (abs >= kb) return (bytes / kb).ToString("0", ci) + " KB";
        return bytes.ToString(ci) + " B";
    }
}
