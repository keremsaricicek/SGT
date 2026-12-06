using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Billing;

/// <summary>InvoiceId istemci idempotency anahtarıdır. BillToName/BillToTaxNo serbest metin (kişisel veri olabilir).</summary>
public sealed record IssueInvoiceCommand(TenantId TenantId, Guid InvoiceId, Guid FolioId, string BillToName, string? BillToTaxNo, AuditContext Audit);

public sealed record IssuedInvoice(Guid Id, string Number);

/// <summary>
/// Fatura kesme (Spec 061): kapalı folio için, folio başına tek fatura. Numara tenant + seri (FAT-yıl) kapsamında boşluksuzdur: sayaç, belgeyle aynı işlemde artırılır.
/// </summary>
public sealed class IssueInvoiceHandler(IFolioRepository folios, IInvoiceRepository invoices, IInvoiceNumbering numbering, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<IssueInvoiceCommand, IssuedInvoice>
{
    public async Task<Result<IssuedInvoice>> Handle(IssueInvoiceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await invoices.Get(command.TenantId, command.InvoiceId, ct) is { } existing)
        {
            return existing.Matches(InvoiceKind.Invoice, command.FolioId, null, command.BillToName, command.BillToTaxNo) ? new IssuedInvoice(existing.Id, existing.Number) : HotelErrors.DuplicateRequestMismatch;
        }

        var folio = await folios.Get(command.TenantId, command.FolioId, ct);
        if (folio is null)
        {
            return HotelErrors.FolioNotFound;
        }

        if (await invoices.FindFor(command.TenantId, InvoiceKind.Invoice, folio.Id, null, ct) is not null)
        {
            return HotelErrors.InvoiceExists;
        }

        var invoice = Invoice.PrepareInvoice(command.InvoiceId, folio, command.BillToName, command.BillToTaxNo, clock.LocalToday(), command.Audit, clock.UtcNow);
        if (invoice.IsFailure)
        {
            return invoice.Error;
        }

        invoice.Value.Assign(await numbering.Next(command.TenantId, invoice.Value.Series, ct));
        invoices.Add(invoice.Value);
        await unitOfWork.Commit(ct);
        return new IssuedInvoice(invoice.Value.Id, invoice.Value.Number);
    }
}

/// <summary>Makbuz: folio ödeme satırı için (Cash/Card/BankTransfer). InvoiceId idempotency anahtarıdır; ödeme başına tek makbuz.</summary>
public sealed record IssueReceiptCommand(TenantId TenantId, Guid InvoiceId, Guid FolioId, Guid PaymentEntryId, string? BillToName, AuditContext Audit);

public sealed class IssueReceiptHandler(IFolioRepository folios, IInvoiceRepository invoices, IInvoiceNumbering numbering, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<IssueReceiptCommand, IssuedInvoice>
{
    public async Task<Result<IssuedInvoice>> Handle(IssueReceiptCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await invoices.Get(command.TenantId, command.InvoiceId, ct) is { } existing)
        {
            return existing.Matches(InvoiceKind.Receipt, command.FolioId, command.PaymentEntryId, command.BillToName, null) ? new IssuedInvoice(existing.Id, existing.Number) : HotelErrors.DuplicateRequestMismatch;
        }

        var folio = await folios.Get(command.TenantId, command.FolioId, ct);
        if (folio is null)
        {
            return HotelErrors.FolioNotFound;
        }

        if (await invoices.FindFor(command.TenantId, InvoiceKind.Receipt, folio.Id, command.PaymentEntryId, ct) is not null)
        {
            return HotelErrors.InvoiceExists;
        }

        var receipt = Invoice.PrepareReceipt(command.InvoiceId, folio, command.PaymentEntryId, command.BillToName, clock.LocalToday(), command.Audit, clock.UtcNow);
        if (receipt.IsFailure)
        {
            return receipt.Error;
        }

        receipt.Value.Assign(await numbering.Next(command.TenantId, receipt.Value.Series, ct));
        invoices.Add(receipt.Value);
        await unitOfWork.Commit(ct);
        return new IssuedInvoice(receipt.Value.Id, receipt.Value.Number);
    }
}

public sealed record InvoiceLineView(int No, string Kind, string Description, int Quantity, decimal Gross, decimal TaxRatePercent, decimal Tax, decimal Net);

/// <summary>
/// Yazdırılabilir (PDF'ye hazır) belge verisi: numara, tarih, unvan, konaklama bilgisi, satırlar ve toplamlar. Satır açıklamaları tür kodudur; ekran etiketler.
/// </summary>
public sealed record InvoiceView(
    Guid Id, string Kind, string Number, string Currency, DateOnly BusinessDate, DateTimeOffset IssuedAt, string BillToName, string? BillToTaxNo, Guid FolioId, Guid ReservationId,
    Guid? PaymentEntryId, DateOnly? Arrival, DateOnly? Departure, string? RoomNumber, IReadOnlyList<InvoiceLineView> Lines, decimal Gross, decimal Tax, decimal Net);

public sealed record GetInvoiceQuery(TenantId TenantId, Guid InvoiceId);

public sealed class GetInvoiceHandler(IInvoiceRepository invoices, IReservationRepository reservations, IRoomRepository rooms) : IQueryHandler<GetInvoiceQuery, InvoiceView?>
{
    public async Task<InvoiceView?> Handle(GetInvoiceQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoice = await invoices.Get(query.TenantId, query.InvoiceId, ct);
        if (invoice is null)
        {
            return null;
        }

        var reservation = await reservations.Get(query.TenantId, invoice.ReservationId, ct);
        var room = reservation?.RoomId is { } roomId ? await rooms.Get(query.TenantId, roomId, ct) : null;
        return InvoiceViews.Of(invoice, reservation, room?.Number);
    }
}

public static class InvoiceViews
{
    public static InvoiceView Of(Invoice i, Reservation? reservation, string? roomNumber) => new(
        i.Id, i.Kind.ToString(), i.Number, i.Currency, i.BusinessDate, i.IssuedAt, i.BillToName, i.BillToTaxNo, i.FolioId, i.ReservationId, i.PaymentEntryId,
        reservation?.Arrival, reservation?.Departure, roomNumber,
        i.Lines.Select(l => new InvoiceLineView(l.No, l.Kind, l.Description, l.Quantity, l.Gross, l.TaxRatePercent, l.Tax, l.Net)).ToList(), i.Gross, i.Tax, i.Net);
}

public sealed record ListInvoicesQuery(TenantId TenantId, Guid? FolioId, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record InvoiceSummaryView(Guid Id, string Kind, string Number, string Currency, decimal Gross, DateOnly BusinessDate, DateTimeOffset IssuedAt, string BillToName, Guid FolioId);

public sealed record InvoicePage(IReadOnlyList<InvoiceSummaryView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed class ListInvoicesHandler(IInvoiceRepository invoices) : IQueryHandler<ListInvoicesQuery, InvoicePage>
{
    private const int MaxTake = 100;

    public async Task<InvoicePage> Handle(ListInvoicesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, MaxTake);
        var rows = await invoices.List(query.TenantId, query.FolioId, query.BeforeAt, query.BeforeId, take, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new InvoicePage(
            page.Select(i => new InvoiceSummaryView(i.Id, i.Kind.ToString(), i.Number, i.Currency, i.Gross, i.BusinessDate, i.IssuedAt, i.BillToName, i.FolioId)).ToList(),
            more ? page[^1].IssuedAt : null, more ? page[^1].Id : null);
    }
}
