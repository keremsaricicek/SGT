using System.Globalization;
using System.Reflection;

namespace Sgt.Modules.Reporting.Infrastructure.Rendering;

/// <summary>Kurumsal başlık değerleri: şirket adı, marka yeşili #29A28F ve logo (design/marka, gömülü kaynak).</summary>
internal static class Brand
{
    public const string Company = "Sentez Gaming Technologies";
    public const string AccentHex = "29A28F";
    public const double AccentR = 0x29 / 255.0;
    public const double AccentG = 0xA2 / 255.0;
    public const double AccentB = 0x8F / 255.0;

    private static readonly Lazy<byte[]> LogoBytes = new(() =>
    {
        using var stream = typeof(Brand).Assembly.GetManifestResourceStream("sgt-logo.jpg")!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    });

    public static byte[] LogoJpeg => LogoBytes.Value;

    public static string Period(Application.Reports.ReportTable t) =>
        string.Create(CultureInfo.InvariantCulture, $"{t.From:yyyy-MM-dd} - {t.To:yyyy-MM-dd}");

    public static string Generated(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, Sgt.BuildingBlocks.BusinessCalendar.TimeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>JPEG başlığından (SOF) en, boy ve bileşen sayısı.</summary>
    public static (int Width, int Height, int Components) JpegInfo(byte[] jpeg)
    {
        var i = 2;
        while (i + 9 < jpeg.Length)
        {
            if (jpeg[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marker = jpeg[i + 1];
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                return ((jpeg[i + 7] << 8) | jpeg[i + 8], (jpeg[i + 5] << 8) | jpeg[i + 6], jpeg[i + 9]);
            }

            i += 2 + ((jpeg[i + 2] << 8) | jpeg[i + 3]);
        }

        throw new InvalidOperationException("Logo JPEG başlığı okunamadı.");
    }
}
