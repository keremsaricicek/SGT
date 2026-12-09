using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Özellik testi (para kodu kontrol listesi): folio bakiyesi her adımda hareketlerin toplamına eşittir; tutar üst sınırı alan katmanında reddedilir.</summary>
public sealed class FolioPropertyTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    [InlineData(2026)]
    public void Balance_equals_signed_sum_of_movements_after_every_random_operation(int seed)
    {
        var random = new Random(seed);
        var folio = Folio.Open(Guid.NewGuid(), T.Tenant, "EUR", T.Audit(), T.Now);
        var requester = T.Audit();
        var kinds = new[] { FolioEntryKind.Spa, FolioEntryKind.Laundry, FolioEntryKind.Other, FolioEntryKind.FoodBeverage };
        var methods = new[] { FolioEntryKind.Cash, FolioEntryKind.Card, FolioEntryKind.BankTransfer };
        var openRequests = new List<Guid>();

        for (var i = 0; i < 300; i++)
        {
            var amount = Math.Round((decimal)random.NextDouble() * 500m, 2) + 0.01m;
            switch (random.Next(5))
            {
                case 0 or 1:
                    folio.PostCharge(Guid.NewGuid(), kinds[random.Next(kinds.Length)], Money.Of(amount, "EUR"), 10m, "x", null, null, null, null, T.Audit(), T.Now);
                    break;
                case 2:
                    folio.TakePayment(Guid.NewGuid(), methods[random.Next(methods.Length)], Money.Of(amount, "EUR"), random.Next(3) == 0, null, null, null, T.Audit(), T.Now);
                    break;
                case 3 when folio.Entries.Count > 0:
                    var target = folio.Entries[random.Next(folio.Entries.Count)];
                    var request = Guid.NewGuid();
                    if (folio.RequestReversal(request, target.Id, "n", requester, T.Now).IsSuccess)
                    {
                        openRequests.Add(request);
                    }

                    break;
                case 4 when openRequests.Count > 0:
                    var id = openRequests[random.Next(openRequests.Count)];
                    openRequests.Remove(id);
                    folio.DecideReversal(id, random.Next(4) != 0, T.Audit(), T.Now);
                    break;
            }

            var expected = folio.Entries.Sum(e => e.Direction == EntryDirection.Debit ? e.Amount.Amount : -e.Amount.Amount);
            Assert.Equal(expected, folio.Balance);
            Assert.Equal(folio.DebitTotal - folio.CreditTotal, folio.Balance);
            // her ters satır orijinalin tam tersidir; bir orijinal en çok bir kez düzeltilir
            foreach (var reversal in folio.Entries.Where(e => e.IsReversal))
            {
                var original = folio.FindEntry(reversal.ReversesEntryId!.Value)!;
                Assert.Equal(original.Amount, reversal.Amount);
                Assert.NotEqual(original.Direction, reversal.Direction);
            }

            Assert.Equal(folio.Entries.Count(e => e.IsReversal), folio.Entries.Where(e => e.IsReversal).Select(e => e.ReversesEntryId).Distinct().Count());
        }
    }

    [Fact]
    public void Amount_above_the_ceiling_is_a_validation_error_not_a_database_error()
    {
        var folio = Folio.Open(Guid.NewGuid(), T.Tenant, "EUR", T.Audit(), T.Now);
        var tooBig = HotelRules.MaxAmount + 0.01m;

        Assert.Equal(HotelErrors.InvalidAmount, folio.PostCharge(Guid.NewGuid(), FolioEntryKind.Spa, Money.Of(tooBig, "EUR"), 0m, "x", null, null, null, null, T.Audit(), T.Now).Error);
        Assert.Equal(HotelErrors.InvalidPayment, folio.TakePayment(Guid.NewGuid(), FolioEntryKind.Cash, Money.Of(tooBig, "EUR"), true, null, null, null, T.Audit(), T.Now).Error);
        Assert.True(folio.PostCharge(Guid.NewGuid(), FolioEntryKind.Spa, Money.Of(HotelRules.MaxAmount, "EUR"), 0m, "x", null, null, null, null, T.Audit(), T.Now).IsSuccess);
    }
}
