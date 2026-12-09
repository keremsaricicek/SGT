using System.Text;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Printing;
using Sgt.BuildingBlocks.Printing;

namespace Sgt.BuildingBlocks.Infrastructure.Tests;

/// <summary>Yazdırma altyapısı (Spec 070): şablon + PDF üretimi, TR/EN, Türkçe karakterler.</summary>
public sealed class PdfRendererTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 7, 10, 30, 0, TimeSpan.Zero);

    private static ReceiptData Data(string? payer = "Şükrü Ğüneş") => new(
        "MK-0001", At, "Kasiyer İpek", payer, [new ReceiptLine("Çip satışı", Money.Of(1234.5m, "TRY")), new ReceiptLine("Chip sale", Money.Of(10m, "EUR"))]);

    [Fact]
    public void Receipt_renders_a_valid_pdf_with_turkish_characters()
    {
        var doc = ReceiptTemplate.Build(Data(), "tr").Value;

        var pdf = new PdfSharpRenderer().Render(doc);

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5), StringComparison.Ordinal);
        Assert.True(pdf.Length > 2000);
        Assert.Equal("MAKBUZ", doc.Title);
    }

    [Fact]
    public void Receipt_totals_are_per_currency_and_formatted_per_locale()
    {
        var tr = ReceiptTemplate.Build(Data(), "tr").Value;
        var en = ReceiptTemplate.Build(Data(), "en").Value;

        Assert.Contains(tr.Tables[0].Rows, r => r[1] == "1.234,50 TRY");
        Assert.Contains(en.Tables[0].Rows, r => r[1] == "1,234.50 TRY");
        Assert.Equal(4, en.Tables[0].Rows.Count); // 2 satır + 2 para birimi toplamı
        Assert.Equal("RECEIPT", en.Title);
        Assert.Equal("MAKBUZ", ReceiptTemplate.Build(Data(), "de").Value.Title); // bilinmeyen dil → Türkçe
    }

    [Fact]
    public void Local_time_uses_the_business_time_zone()
    {
        Assert.Equal("07.12.2026 12:30", PrintFormat.LocalTime(At, "tr")); // Aralık: UTC+2
    }

    [Theory]
    [InlineData("", "x")]
    [InlineData("MK-1", "")]
    public void Invalid_receipt_is_rejected(string no, string issuer)
    {
        var data = new ReceiptData(no, At, issuer, null, [new ReceiptLine("a", Money.Of(1m, "TRY"))]);

        Assert.True(ReceiptTemplate.Build(data, "tr").IsFailure);
        Assert.True(ReceiptTemplate.Build(new ReceiptData("MK-1", At, "x", null, []), "tr").IsFailure);
    }

    [Fact]
    public void Overlong_free_text_is_rejected()
    {
        Assert.True(ReceiptTemplate.Build(Data(new string('x', 101)), "tr").IsFailure);
        Assert.True(ReceiptTemplate.Build(Data() with { IssuedBy = new string('x', 101) }, "tr").IsFailure);
        Assert.True(ReceiptTemplate.Build(Data(new string('x', 100)), "tr").IsSuccess);
    }

    [Fact]
    public void Renderer_refuses_oversized_documents()
    {
        var rows = Enumerable.Range(0, PdfSharpRenderer.MaxRows + 1).Select(i => (IReadOnlyList<string>)["a", "b"]).ToList();
        var doc = new PrintDocument("T", "tr", PrintPaper.A4, [], [new PrintTable("T", ["x", "y"], rows, [])], []);

        Assert.Throws<InvalidOperationException>(() => new PdfSharpRenderer().Render(doc));
    }

    [Fact]
    public void Dump_for_visual_check()
    {
        var path = Environment.GetEnvironmentVariable("SGT_PDF_DUMP");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        File.WriteAllBytes(path, new PdfSharpRenderer().Render(ReceiptTemplate.Build(Data(), "tr").Value));
    }

    [Fact]
    public void Long_content_paginates_on_a4_without_error()
    {
        var rows = Enumerable.Range(0, 200).Select(i => (IReadOnlyList<string>)[$"Satır {i} çok uzun bir açıklama metni ğüşiöç İĞÜŞÖÇ", i.ToString("N2", System.Globalization.CultureInfo.InvariantCulture)]).ToList();
        var doc = new PrintDocument("Test", "tr", PrintPaper.A4, [new PrintField("A", "B")], [new PrintTable("T", ["Ad", "Tutar"], rows, [1])], ["son"]);

        var pdf = new PdfSharpRenderer().Render(doc);

        Assert.True(pdf.Length > 5000);
    }
}
