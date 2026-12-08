using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Domain;

public enum GameType
{
    Blackjack,
    Roulette,
    Poker,
    Baccarat,
    Other,
}

public enum FloorChangeKind
{
    TableDefined,
    TableOpened,
    TableClosed,
    TableUpdated,
    TableDeactivated,
    TableActivated,
    RatingStarted,
    RatingFinished,
    RatingCorrected,
    SlotMachineDefined,
    SlotReadingEntered,
    SlotReadingsImported,
    TerminalRegistered,
    TerminalRevoked,
    TerminalKeyRotated,
    DeviceRejected,
    DeviceLocked,
    DealerAssigned,
    DealerReleased,
}

public sealed record FloorChange(Guid Id, FloorChangeKind Kind, string Detail, AuditContext Audit, DateTimeOffset OccurredAt);
