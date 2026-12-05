using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// Okuma zamanı için makul aralık. Sınırsız zaman, tek bir ileri tarihli okumanın makinenin son okuma zamanını ileri çekip
/// sonraki tüm gerçek okumaları reddettirmesine (hizmet engelleme) yol açar.
/// </summary>
public static class MeterReadingWindow
{
    public static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(365);

    public static Result Check(DateTimeOffset readAt, DateTimeOffset now)
    {
        if (readAt > now + FutureTolerance)
        {
            return SlotErrors.ReadingInFuture;
        }

        return readAt < now - MaxAge ? SlotErrors.ReadingTooOld : Result.Success();
    }
}
