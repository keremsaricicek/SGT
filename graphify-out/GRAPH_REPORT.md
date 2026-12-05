# Graph Report - src  (2026-12-03)

## Corpus Check
- 369 files · ~59,682 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 2930 nodes · 8738 edges · 157 communities (125 shown, 32 thin omitted)
- Extraction: 89% EXTRACTED · 11% INFERRED · 0% AMBIGUOUS · INFERRED: 955 edges (avg confidence: 0.83)
- Token cost: 0 input · 0 output

## Community Hubs (Navigation)
- Community 0
- Community 1
- Community 2
- Community 3
- Community 4
- Community 5
- Community 6
- Community 7
- Community 8
- Community 9
- Community 10
- Community 11
- Community 12
- Community 13
- Community 14
- Community 15
- Community 16
- Community 17
- Community 18
- Community 19
- Community 20
- Community 21
- Community 22
- Community 23
- Community 24
- Community 25
- Community 26
- Community 27
- Community 28
- Community 29
- Community 30
- Community 31
- Community 32
- Community 33
- Community 34
- Community 35
- Community 36
- Community 37
- Community 38
- Community 39
- Community 40
- Community 41
- Community 42
- Community 43
- Community 44
- Community 45
- Community 46
- Community 47
- Community 48
- Community 49
- Community 50
- Community 51
- Community 52
- Community 53
- Community 54
- Community 55
- Community 56
- Community 57
- Community 58
- Community 59
- Community 60
- Community 61
- Community 62
- Community 63
- Community 64
- Community 65
- Community 66
- Community 67
- Community 68
- Community 69
- Community 70
- Community 71
- Community 72
- Community 73
- Community 74
- Community 75
- Community 76
- Community 77
- Community 78
- Community 79
- Community 80
- Community 81
- Community 82
- Community 83
- Community 84
- Community 85
- Community 86
- Community 87
- Community 88
- Community 89
- Community 90
- Community 91
- Community 92
- Community 93
- Community 94
- Community 95
- Community 96
- Community 97
- Community 98
- Community 99
- Community 100
- Community 101
- Community 102
- Community 103
- Community 104
- Community 105
- Community 106
- Community 107
- Community 108
- Community 109
- Community 110
- Community 111
- Community 112
- Community 113
- Community 114
- Community 115
- Community 116
- Community 117
- Community 118
- Community 119
- Community 120
- Community 121
- Community 122
- Community 123
- Community 124
- Community 126
- Community 127
- Community 128
- Community 129
- Community 130
- Community 131
- Community 132
- Community 133
- Community 134
- Community 135
- Community 136
- Community 137
- Community 138
- Community 139
- Community 140
- Community 141
- Community 142
- Community 143
- Community 144
- Community 145
- Community 146
- Community 147
- Community 148
- Community 149
- Community 150
- Community 151
- Community 152
- Community 153
- Community 154
- Community 155

## God Nodes (most connected - your core abstractions)
1. `TenantId` - 248 edges
2. `Sgt.BuildingBlocks` - 186 edges
3. `AuditContext` - 137 edges
4. `Result` - 125 edges
5. `UserId` - 69 edges
6. `ICommandHandler` - 64 edges
7. `DemoRun` - 60 edges
8. `IClock` - 60 edges
9. `CashierShift` - 55 edges
10. `Rating` - 49 edges

## Surprising Connections (you probably didn't know these)
- `SlotErrors` --references--> `Error`  [EXTRACTED]
  Modules/GamingFloor/Sgt.Modules.GamingFloor.Domain/Slots/SlotMachine.cs → BuildingBlocks/Sgt.BuildingBlocks/Error.cs
- `DemoClock` --implements--> `IClock`  [EXTRACTED]
  Bootstrapper/Sgt.DemoData/DemoClock.cs → BuildingBlocks/Sgt.BuildingBlocks/IClock.cs
- `DemoOutbox` --references--> `OutboxDrainers`  [EXTRACTED]
  Bootstrapper/Sgt.DemoData/DemoOutbox.cs → BuildingBlocks/Sgt.BuildingBlocks.Infrastructure/Messaging/IOutboxDrainer.cs
- `DemoSeedOptions` --references--> `TenantId`  [EXTRACTED]
  Bootstrapper/Sgt.DemoData/DemoRun.cs → BuildingBlocks/Sgt.BuildingBlocks/Identifiers.cs
- `DemoRun` --references--> `TenantId`  [EXTRACTED]
  Bootstrapper/Sgt.DemoData/DemoRun.cs → BuildingBlocks/Sgt.BuildingBlocks/Identifiers.cs

## Import Cycles
- None detected.

## Communities (157 total, 32 thin omitted)

### Community 0 - "Community 0"
Cohesion: 0.07
Nodes (6): TenantId, OutboxBatchResult, Total, IOutboxStore, Module, RatingRepository

### Community 1 - "Community 1"
Cohesion: 0.05
Nodes (43): Money, Amount, Currency, CashierShift, CashierId, ClosedAt, ClosingCounts, ClosingNote (+35 more)

### Community 2 - "Community 2"
Cohesion: 0.06
Nodes (25): ISlotMachineRepository, MeterReadingInput, MeterSnapshot, IsValid, MachineWin, ReadingSource, Import, Manual (+17 more)

### Community 3 - "Community 3"
Cohesion: 0.05
Nodes (15): InitialConfiguration, OutboxTenantScope, TenantMarkers, InitialFinance, AddCageAdjustments, OutboxTenantScope, OutboxTenantScope, InitialIdentity (+7 more)

### Community 4 - "Community 4"
Cohesion: 0.09
Nodes (32): IClock, UtcNow, IPermissionChecker, ICommandHandler, EffectiveAccess, PermissionChecker, AdminActorResolver, GetUserAccessHandler (+24 more)

### Community 5 - "Community 5"
Cohesion: 0.05
Nodes (35): PlayerChangedV1, Summary, CardNumber, Value, Player, ActiveCard, Cards, Details (+27 more)

### Community 6 - "Community 6"
Cohesion: 0.09
Nodes (9): Sgt.Modules.Identity.Infrastructure, Sgt.Modules.Identity.Application.Administration, Sgt.Modules.Identity.Infrastructure.Licensing, Sgt.Modules.Identity.Domain, Sgt.Modules.Identity.Application.Ports, Sgt.BuildingBlocks, Sgt.Modules.Identity.Application.Access, AssemblyMarker (+1 more)

### Community 8 - "Community 8"
Cohesion: 0.07
Nodes (18): BusinessCalendar, BusinessDay, Sgt.Modules.Reporting.Application.Daily, CageCurrencyTotals, DailyCageSummary, IDailyCageQuery, DailyCageQuery, DailyFloorSummary (+10 more)

### Community 9 - "Community 9"
Cohesion: 0.07
Nodes (27): AuditContext, FloorChange, FloorChangeKind, RatingCorrected, RatingFinished, RatingStarted, SlotMachineDefined, SlotReadingEntered (+19 more)

### Community 10 - "Community 10"
Cohesion: 0.06
Nodes (39): IdentityDevelopmentSeed, TenantLicenseRow, Product, TenantId, DesignTimeFactory, IdentityDbContext, PermissionChanges, Roles (+31 more)

### Community 11 - "Community 11"
Cohesion: 0.06
Nodes (21): AssemblyMarker, DemoClock, UtcNow, DemoCompletion, DemoOutbox, IDemoStep, Name, Order (+13 more)

### Community 13 - "Community 13"
Cohesion: 0.09
Nodes (9): DemoDataServiceCollectionExtensions, Sgt.Modules.Finance.Application.Ports, Sgt.Modules.CasinoPlayer.Application.Ports, Sgt.Modules.CasinoPlayer.Application.Search, Sgt.Modules.CasinoPlayer.Infrastructure.Persistence, Sgt.BuildingBlocks.Infrastructure.Messaging, Sgt.Modules.Finance.Contracts, Sgt.Modules.Finance.Infrastructure.Persistence (+1 more)

### Community 14 - "Community 14"
Cohesion: 0.07
Nodes (25): FourEyesDecision, DecidedAt, DecidedBy, IsPending, RequestedBy, Status, LoyaltyChange, CompRequest (+17 more)

### Community 15 - "Community 15"
Cohesion: 0.10
Nodes (17): DemoRun, Clock, MidRates, Names, Players, Scale, Slots, Tables (+9 more)

### Community 16 - "Community 16"
Cohesion: 0.09
Nodes (16): Sgt.Modules.GamingFloor.Application.Ratings, Sgt.Modules.GamingFloor.Application.Ports, Sgt.Modules.GamingFloor.Domain.Slots, Sgt.Modules.GamingFloor.Domain, Sgt.DemoData.Steps, Sgt.Modules.GamingFloor.Application.Tables, Sgt.Modules.GamingFloor.Contracts, Sgt.Modules.GamingFloor.Application.Slots (+8 more)

### Community 17 - "Community 17"
Cohesion: 0.11
Nodes (5): DemoDataGenerator, DemoSeedOptions, DemoScale, DemoSeedCommand, DemoSeedDecision

### Community 18 - "Community 18"
Cohesion: 0.12
Nodes (10): IRequestContext, TenantId, UserId, ReasonCode, Value, HttpRequestContext, Http, TenantId (+2 more)

### Community 19 - "Community 19"
Cohesion: 0.12
Nodes (12): BackgroundDrain, Pending, DayPlan, DaySimulator, Name, Order, RatingHolder, Id (+4 more)

### Community 20 - "Community 20"
Cohesion: 0.09
Nodes (23): Sgt.Modules.Identity.Contracts, Sgt.Modules.Identity.Application.Roles.CreateRole, Sgt.Modules.Identity.Application.Roles.GrantRolePermission, Sgt.Modules.Identity.Application.Users.DeactivateUser, Sgt.Modules.Identity.Application.Users.RegisterUser, Sgt.Modules.Identity.Application.Users.UndenyUserPermission, Sgt.Modules.Identity.Application.Users.ReactivateUser, Sgt.Modules.Identity.Application.Users.DenyUserPermission (+15 more)

### Community 21 - "Community 21"
Cohesion: 0.07
Nodes (21): FloorChangedV1, Summary, Rating, AverageBet, Corrections, Currency, FinishedAt, HandsPerHour (+13 more)

### Community 22 - "Community 22"
Cohesion: 0.24
Nodes (7): Sgt.Modules.Loyalty.Infrastructure.Persistence.Migrations, Sgt.Modules.Identity.Infrastructure.Persistence, Sgt.Modules.Identity.Infrastructure.Persistence.Migrations, Sgt.Modules.Configuration.Infrastructure.Persistence, Sgt.Modules.Finance.Infrastructure.Persistence.Migrations, Sgt.Modules.Loyalty.Infrastructure.Persistence, Sgt.Modules.Configuration.Infrastructure.Persistence.Migrations

### Community 23 - "Community 23"
Cohesion: 0.15
Nodes (9): AdminActor, Audit, TenantId, PermissionCode, Action, IsView, Screen, PermissionSet (+1 more)

### Community 24 - "Community 24"
Cohesion: 0.14
Nodes (15): IPlayerStatusQuery, DecidePointsAdjustmentCommand, DecidePointsAdjustmentHandler, RequestPointsAdjustmentCommand, RequestPointsAdjustmentHandler, DecideCompCommand, DecideCompHandler, RequestCompCommand (+7 more)

### Community 25 - "Community 25"
Cohesion: 0.09
Nodes (28): AccountRow, Entries, EntryCount, PlayerId, TenantId, Version, AdjustmentRequestRow, CompRequestRow (+20 more)

### Community 26 - "Community 26"
Cohesion: 0.07
Nodes (18): Program, Sgt.Modules.Audit.Infrastructure, Sgt.Modules.GamingFloor.Api, Sgt.Modules.Reporting.Api, Sgt.Modules.GamingFloor.Infrastructure, Sgt.Modules.Loyalty.Infrastructure, Sgt.Api, Sgt.Modules.Loyalty.Api (+10 more)

### Community 27 - "Community 27"
Cohesion: 0.10
Nodes (21): LoyaltyAccount, Balance, Entries, LifetimeEarned, PendingChanges, PlayerId, TenantId, LoyaltyChangeKind (+13 more)

### Community 28 - "Community 28"
Cohesion: 0.14
Nodes (8): DemoCommands, DemoSeedException, DemoSeedGate, DemoSeedPermit, IdentitySeeder, Admin, Name, Order

### Community 29 - "Community 29"
Cohesion: 0.08
Nodes (19): PermissionChangeTarget, Role, User, PermissionChangeLog, Pending, UserAccess, Denied, DisplayName (+11 more)

### Community 30 - "Community 30"
Cohesion: 0.12
Nodes (15): IssuePlayerCardHandler, IPlayerRepository, IPlayerUnitOfWork, PlayerStatusQuery, PlayerRegistered, RegisterPlayerCommand, RegisterPlayerHandler, UpdatePlayerDetailsHandler (+7 more)

### Community 31 - "Community 31"
Cohesion: 0.08
Nodes (22): AdjustmentRequestRow, DecidedAt, DecidedBy, Id, Note, RequestedAt, RequestedBy, ReversalId (+14 more)

### Community 32 - "Community 32"
Cohesion: 0.11
Nodes (13): CreateDefaultRolesCommand, CreateRoleCommand, GrantRolePermissionCommand, RevokeRolePermissionCommand, AssignRoleCommand, DeactivateUserCommand, DenyUserPermissionCommand, GrantUserPermissionCommand (+5 more)

### Community 33 - "Community 33"
Cohesion: 0.09
Nodes (15): Sgt.Modules.Loyalty.Application.Adjustments, Sgt.Modules.Loyalty.Application.Comps, Sgt.Modules.Loyalty.Application.Earning, Sgt.Modules.CasinoPlayer.Contracts, Sgt.Modules.Loyalty.Domain, Sgt.Modules.Loyalty.Application.Ports, Sgt.Modules.Loyalty.Application.Summary, Sgt.Modules.Loyalty.Application.Rules (+7 more)

### Community 34 - "Community 34"
Cohesion: 0.14
Nodes (9): SupportedCurrencies, GetMyMenuHandler, GetMyMenuQuery, MenuItem, GetPermissionChangesHandler, GetPermissionChangesQuery, PermissionChangeView, IPermissionChangeReader (+1 more)

### Community 35 - "Community 35"
Cohesion: 0.13
Nodes (12): DecideCageAdjustmentCommand, DecideCageAdjustmentHandler, RequestCageAdjustmentCommand, RequestCageAdjustmentHandler, GetMyOpenShiftHandler, GetMyOpenShiftQuery, ICageAdjustmentRepository, IFinanceUnitOfWork (+4 more)

### Community 36 - "Community 36"
Cohesion: 0.10
Nodes (14): DemoPlayer, DemoSeedResult, DemoSlot, AssetNumber, CoinIn, CoinOut, Currency, Denomination (+6 more)

### Community 37 - "Community 37"
Cohesion: 0.14
Nodes (7): DemoUser, DemoUsers, DecisionStatus, Approved, Pending, Rejected, UserId

### Community 38 - "Community 38"
Cohesion: 0.09
Nodes (24): ClosingCountRow, Counted, Currency, Expected, Instrument, ShiftId, OpeningAmountRow, Amount (+16 more)

### Community 39 - "Community 39"
Cohesion: 0.15
Nodes (8): Role, Id, Name, PendingChanges, Permissions, TenantId, RoleId, RoleRepository

### Community 40 - "Community 40"
Cohesion: 0.13
Nodes (11): IExchangeRateQuery, CageOperation, Now, CageTransactionResult, DrawerMovement, ChipCommand, RedeemChipsHandler, SellChipsHandler (+3 more)

### Community 41 - "Community 41"
Cohesion: 0.10
Nodes (18): CageAdjustmentRequest, Decision, Id, Note, PendingChanges, RequestedAt, ReversalId, ShiftId (+10 more)

### Community 42 - "Community 42"
Cohesion: 0.10
Nodes (18): MessagingModelBuilderExtensions, FloorDbContext, MeterReadings, Ratings, SlotMachines, Tables, TableRow, Code (+10 more)

### Community 43 - "Community 43"
Cohesion: 0.16
Nodes (8): OutboxAdminEndpoints, ReprocessRequest, PermissionEndpointFilter, Sgt.Modules.Audit.Api, Sgt.BuildingBlocks.Web, AssemblyMarker, ConfigurationEndpoints, SetExchangeRateRequest

### Community 44 - "Community 44"
Cohesion: 0.15
Nodes (9): ICommandHandler, IQueryHandler, IUnitOfWork, GetScreensHandler, GetScreensQuery, ScreenView, ListUsersHandler, ListUsersQuery (+1 more)

### Community 45 - "Community 45"
Cohesion: 0.10
Nodes (13): Sgt.Modules.Identity.Infrastructure.Screens, ScreenCatalogExtensions, ScreenDefinition, Area, DefaultRoleTemplates, RoleTemplate, Product, Core (+5 more)

### Community 46 - "Community 46"
Cohesion: 0.15
Nodes (9): ITableRepository, CloseTableSessionHandler, DefineTableHandler, ListTablesHandler, ListTablesQuery, OpenTableSessionHandler, TableSessionCommand, TableView (+1 more)

### Community 47 - "Community 47"
Cohesion: 0.10
Nodes (21): MeterReadingRow, ActorId, CoinIn, CoinOut, CorrelationId, DeltaCoinIn, DeltaCoinOut, DeltaGamesPlayed (+13 more)

### Community 48 - "Community 48"
Cohesion: 0.15
Nodes (10): IFloorEvents, IFloorInbox, MeterReadingRecorder, EnterMeterReadingHandler, SlotMetersReportedHandler, IPlayerLocationQuery, SlotMetersReportedV1, GamingFloorInfrastructureModule (+2 more)

### Community 49 - "Community 49"
Cohesion: 0.16
Nodes (10): IFloorUnitOfWork, IRatingRepository, CorrectRatingHandler, FinishRatingHandler, ListRunningRatingsHandler, ListRunningRatingsQuery, PlayerLocationQuery, RunningRatingView (+2 more)

### Community 50 - "Community 50"
Cohesion: 0.11
Nodes (14): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk (+6 more)

### Community 51 - "Community 51"
Cohesion: 0.11
Nodes (12): Error, ErrorKind, Conflict, Forbidden, NotFound, Validation, PlayerErrors, ConfigurationErrors (+4 more)

### Community 52 - "Community 52"
Cohesion: 0.16
Nodes (6): IAdvisoryLock, AdvisoryLockServiceCollectionExtensions, PostgresAdvisoryLock, Held, Sgt.BuildingBlocks.Infrastructure.Security, Sgt.BuildingBlocks.Infrastructure.Locking

### Community 53 - "Community 53"
Cohesion: 0.12
Nodes (16): SlotMachineRow, Area, AssetNumber, Currency, Denomination, Id, LastCoinIn, LastCoinOut (+8 more)

### Community 54 - "Community 54"
Cohesion: 0.20
Nodes (10): SetExchangeRateHandler, SetTenantMarkerCommand, SetTenantMarkerHandler, IConfigurationOutbox, IConfigurationUnitOfWork, IExchangeRateStore, ITenantMarkerStore, ConfigurationOutbox (+2 more)

### Community 55 - "Community 55"
Cohesion: 0.12
Nodes (13): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk (+5 more)

### Community 56 - "Community 56"
Cohesion: 0.15
Nodes (7): Sgt.Modules.Finance.Domain, Sgt.Modules.Finance.Application.Cage, CloseShiftCommand, CloseShiftHandler, OpenShiftCommand, OpenShiftHandler, AssemblyMarker

### Community 57 - "Community 57"
Cohesion: 0.15
Nodes (6): Sgt.Modules.CasinoPlayer.Application.Profile, Sgt.Modules.CasinoPlayer.Domain, Sgt.Modules.CasinoPlayer.Application.Cards, Sgt.Modules.CasinoPlayer.Application.Restrictions, UpdatePlayerDetailsCommand, AssemblyMarker

### Community 58 - "Community 58"
Cohesion: 0.21
Nodes (10): IIntegrationEventHandler, IAuditInbox, IAuditLog, IAuditUnitOfWork, RecordAuditEntryHandler, AuditDbContext, Entries, AuditInbox (+2 more)

### Community 59 - "Community 59"
Cohesion: 0.19
Nodes (4): Sgt.Modules.GamingFloor.Infrastructure.Persistence.Migrations, Sgt.Modules.GamingFloor.Infrastructure.Persistence, InitialGamingFloor, AddSlotMachines

### Community 60 - "Community 60"
Cohesion: 0.13
Nodes (13): PlayerCardRow, CancelledAt, Id, IssuedAt, Number, PlayerId, TenantId, PlayerDbContext (+5 more)

### Community 61 - "Community 61"
Cohesion: 0.12
Nodes (12): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk (+4 more)

### Community 62 - "Community 62"
Cohesion: 0.12
Nodes (12): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk (+4 more)

### Community 63 - "Community 63"
Cohesion: 0.16
Nodes (8): GamingFloorEndpoints, CorrectRatingCommand, FinishRatingCommand, StartRatingCommand, DefineSlotMachineCommand, EnterMeterReadingCommand, DefineTableCommand, PlayerLocationDto

### Community 64 - "Community 64"
Cohesion: 0.12
Nodes (17): RatingRow, AverageBet, Corrections, Currency, FinishedAt, HandsPerHour, HouseEdgePercent, Id (+9 more)

### Community 65 - "Community 65"
Cohesion: 0.12
Nodes (12): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk (+4 more)

### Community 66 - "Community 66"
Cohesion: 0.13
Nodes (15): ASPNETCORE_ENVIRONMENT, applicationUrl, commandName, dotnetRunMessages, environmentVariables, launchBrowser, applicationUrl, commandName (+7 more)

### Community 67 - "Community 67"
Cohesion: 0.15
Nodes (9): ExchangeRate, Audit, Buy, Currency, EffectiveFrom, Id, Sell, TenantId (+1 more)

### Community 68 - "Community 68"
Cohesion: 0.27
Nodes (4): ApiResponseMetadata, CreatedId, IssuePlayerCardCommand, RemovePlayerRestrictionCommand

### Community 69 - "Community 69"
Cohesion: 0.12
Nodes (16): CageTransactionRow, ActorId, Amount, CorrelationId, Currency, Entries, Id, OccurredAt (+8 more)

### Community 70 - "Community 70"
Cohesion: 0.23
Nodes (7): GetSlotFloorHandler, GetSlotFloorQuery, GetSlotMachineHandler, GetSlotMachineQuery, ReadingView, SlotFloorRow, SlotMachineView

### Community 71 - "Community 71"
Cohesion: 0.15
Nodes (11): net10.0, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, Microsoft.AspNetCore.Authentication.JwtBearer (10.0.14) (+3 more)

### Community 72 - "Community 72"
Cohesion: 0.13
Nodes (12): net10.0, Npgsql.EntityFrameworkCore.PostgreSQL (10.0.3), Microsoft.NET.Sdk, net10.0, EFCore.NamingConventions (10.0.1), Microsoft.EntityFrameworkCore.Design (10.0.4), Microsoft.NET.Sdk, net10.0 (+4 more)

### Community 73 - "Community 73"
Cohesion: 0.13
Nodes (8): Sgt.Modules.Finance.Api, AssemblyMarker, AdjustmentDecisionRequest, AdjustmentRequest, CageRequest, CloseShiftRequest, FinanceEndpoints, OpenShiftRequest

### Community 74 - "Community 74"
Cohesion: 0.25
Nodes (6): AuditEndpoints, IAuditSearch, AuditEntryView, SearchAuditEntriesHandler, SearchAuditEntriesQuery, AuditSearch

### Community 75 - "Community 75"
Cohesion: 0.14
Nodes (8): PlayerDetailsRequest, DocumentType, DriverLicense, NationalId, Passport, PlayerDetails, MaskedDocumentNumber, PlayerMapping

### Community 76 - "Community 76"
Cohesion: 0.13
Nodes (15): PlayerRow, BirthDate, Cards, DocumentCipher, DocumentIndex, DocumentType, FirstName, Id (+7 more)

### Community 77 - "Community 77"
Cohesion: 0.16
Nodes (10): CageShiftChangedV1, Summary, LedgerEntryRow, Account, Amount, Currency, Id, Instrument (+2 more)

### Community 78 - "Community 78"
Cohesion: 0.22
Nodes (6): IntegrationEventType, Name, MessagingServiceCollectionExtensions, OutboxRegistration, OutboxStore, Module

### Community 79 - "Community 79"
Cohesion: 0.14
Nodes (11): OutboxMessage, Attempts, DeadLettered, Id, LastError, NextAttemptAt, OccurredAt, Payload (+3 more)

### Community 80 - "Community 80"
Cohesion: 0.16
Nodes (8): ApprovalRequestRepository, DesignTimeFactory, EarningRuleStore, TrackedLoyalty, Accounts, Adjustments, Comps, ExtraEvents

### Community 81 - "Community 81"
Cohesion: 0.19
Nodes (6): LoyaltyChangedV1, Summary, EarningRule, TenantId, TryPerPoint, LoyaltyUnitOfWork

### Community 82 - "Community 82"
Cohesion: 0.22
Nodes (3): SyntheticNames, NameSet, SyntheticPerson

### Community 83 - "Community 83"
Cohesion: 0.21
Nodes (7): Sgt.Modules.Configuration.Application.ExchangeRates, Sgt.Modules.Configuration.Application.Ports, Sgt.Modules.Configuration.Application.Markers, Sgt.Modules.Configuration.Contracts, ExchangeRateQuery, AssemblyMarker, ConfigurationInfrastructureModule

### Community 84 - "Community 84"
Cohesion: 0.18
Nodes (4): Result, Error, IsFailure, IsSuccess

### Community 85 - "Community 85"
Cohesion: 0.19
Nodes (7): Sgt.Modules.Audit.Application.Search, Sgt.Modules.Audit.Domain, Sgt.Modules.Audit.Application.Ports, Sgt.Modules.Audit.Application.Recording, AssemblyMarker, AuditInfrastructureModule, DesignTimeFactory

### Community 87 - "Community 87"
Cohesion: 0.15
Nodes (11): ExchangeRateRow, ActorId, Buy, CorrelationId, Currency, EffectiveFrom, Id, ReasonCode (+3 more)

### Community 88 - "Community 88"
Cohesion: 0.18
Nodes (11): ConfigurationDbContext, ExchangeRates, TenantMarkers, TenantMarkerRow, ActorId, Code, CorrelationId, ReasonCode (+3 more)

### Community 89 - "Community 89"
Cohesion: 0.22
Nodes (4): PlayerRatedV1, Summary, PlayerRatedHandler, LoyaltyAccountRepository

### Community 90 - "Community 90"
Cohesion: 0.17
Nodes (8): TableKind, DefineTableRequest, GameType, Baccarat, Blackjack, Other, Poker, Roulette

### Community 92 - "Community 92"
Cohesion: 0.20
Nodes (8): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk

### Community 93 - "Community 93"
Cohesion: 0.26
Nodes (5): Sgt.Modules.Identity.Application.Panel, ListRolesHandler, ListRolesQuery, RoleView, PanelFormat

### Community 94 - "Community 94"
Cohesion: 0.18
Nodes (8): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk

### Community 95 - "Community 95"
Cohesion: 0.33
Nodes (5): BalanceView, ClosingCountView, GetShiftSummaryHandler, GetShiftSummaryQuery, ShiftSummary

### Community 96 - "Community 96"
Cohesion: 0.17
Nodes (12): RatingCorrectionRow, ActorId, At, AverageBet, CorrelationId, Id, PlayerResult, PreviousAverageBet (+4 more)

### Community 97 - "Community 97"
Cohesion: 0.17
Nodes (12): PointsEntryRow, ActorId, At, CorrelationId, Id, Kind, PlayerId, Points (+4 more)

### Community 98 - "Community 98"
Cohesion: 0.18
Nodes (7): IAuditableEvent, Audit, Summary, TenantMarkerSetV1, Summary, PermissionChangedV1, Summary

### Community 99 - "Community 99"
Cohesion: 0.25
Nodes (4): Sgt.Modules.Audit.Infrastructure.Persistence, Sgt.Modules.Audit.Infrastructure.Persistence.Migrations, InitialAudit, OutboxTenantScope

### Community 100 - "Community 100"
Cohesion: 0.20
Nodes (6): Sgt.Modules.Loyalty.Contracts, PlayerTierQuery, AssemblyMarker, IDailyLoyaltyQuery, IPlayerTierQuery, DailyLoyaltyQuery

### Community 101 - "Community 101"
Cohesion: 0.18
Nodes (6): Sgt.Modules.CasinoPlayer.Api, AssemblyMarker, AddRestrictionRequest, CasinoPlayerEndpoints, IssueCardRequest, PlayerReasonRequest

### Community 102 - "Community 102"
Cohesion: 0.20
Nodes (8): AuditEntry, Audit, EventType, Id, OccurredAt, RecordedAt, Summary, TenantId

### Community 103 - "Community 103"
Cohesion: 0.18
Nodes (11): AuditEntryRow, ActorId, CorrelationId, EventType, Id, OccurredAt, ReasonCode, RecordedAt (+3 more)

### Community 104 - "Community 104"
Cohesion: 0.29
Nodes (4): GetCurrentRatesHandler, GetCurrentRatesQuery, SetExchangeRateCommand, ExchangeRateDto

### Community 105 - "Community 105"
Cohesion: 0.18
Nodes (8): net10.0, Microsoft.NET.Sdk, net10.0, Microsoft.NET.Sdk, net10.0, EFCore.NamingConventions (10.0.1), Microsoft.EntityFrameworkCore.Design (10.0.4), Microsoft.NET.Sdk

### Community 106 - "Community 106"
Cohesion: 0.18
Nodes (11): PermissionChangeKind, PermissionDenied, PermissionGranted, PermissionRevoked, PermissionUndenied, RoleAssigned, RoleCreated, RoleUnassigned (+3 more)

### Community 107 - "Community 107"
Cohesion: 0.24
Nodes (5): IIntegrationEvent, CorrelationId, EventId, OccurredAt, TenantId

### Community 108 - "Community 108"
Cohesion: 0.31
Nodes (5): IOutboxDrainer, Module, OutboxDrainer, Module, OutboxDrainResult

### Community 109 - "Community 109"
Cohesion: 0.24
Nodes (3): Sgt.Modules.CasinoPlayer.Infrastructure.Persistence.Migrations, InitialCasinoPlayer, OutboxTenantScope

### Community 110 - "Community 110"
Cohesion: 0.22
Nodes (4): Sgt.Modules.Configuration.Domain, IsTenantMarkerSetHandler, IsTenantMarkerSetQuery, AssemblyMarker

### Community 111 - "Community 111"
Cohesion: 0.33
Nodes (3): PlayerSummary, SearchPlayersHandler, SearchPlayersQuery

### Community 112 - "Community 112"
Cohesion: 0.20
Nodes (10): PlayerRestrictionRow, AddedAt, AddedBy, Id, Note, PlayerId, RemovedAt, RemovedBy (+2 more)

### Community 113 - "Community 113"
Cohesion: 0.22
Nodes (6): TenantMarker, Audit, Code, SetAt, TenantId, TenantMarkerStore

### Community 114 - "Community 114"
Cohesion: 0.36
Nodes (4): ImportLineError, ImportMeterReadingsCommand, ImportMeterReadingsHandler, ImportReport

### Community 115 - "Community 115"
Cohesion: 0.20
Nodes (8): TableSessionRow, ClosedAt, ClosedBy, Id, OpenedAt, OpenedBy, TableId, FloorMapping

### Community 117 - "Community 117"
Cohesion: 0.22
Nodes (4): DesignTimeFactory, DesignTimeFactory, DesignTimeFactory, DesignTimeFactory

### Community 118 - "Community 118"
Cohesion: 0.44
Nodes (4): GetPlayerHandler, GetPlayerQuery, PlayerView, RestrictionView

### Community 119 - "Community 119"
Cohesion: 0.44
Nodes (4): GetLoyaltySummaryHandler, GetLoyaltySummaryQuery, LoyaltySummary, PointsEntryView

### Community 120 - "Community 120"
Cohesion: 0.25
Nodes (7): Tier, Tier, Bronze, Gold, Platinum, Silver, Tiers

### Community 121 - "Community 121"
Cohesion: 0.29
Nodes (3): IntegrationEventDispatcher, OutboxDispatcherService, OutboxProcessor

### Community 123 - "Community 123"
Cohesion: 0.32
Nodes (4): EfInbox, IInbox, ILoyaltyInbox, LoyaltyInbox

### Community 124 - "Community 124"
Cohesion: 0.25
Nodes (7): AuditDbContextModelSnapshot, PlayerDbContextModelSnapshot, ConfigurationDbContextModelSnapshot, FinanceDbContextModelSnapshot, FloorDbContextModelSnapshot, IdentityDbContextModelSnapshot, LoyaltyDbContextModelSnapshot

### Community 126 - "Community 126"
Cohesion: 0.25
Nodes (7): FloorUnitOfWork, TrackedFloor, ExtraChanges, Machines, Ratings, Readings, Tables

### Community 127 - "Community 127"
Cohesion: 0.38
Nodes (4): DemoTimeline, FirstDay, PastDays, SetupStart

### Community 130 - "Community 130"
Cohesion: 0.33
Nodes (4): AddPlayerRestrictionCommand, RestrictionType, Banned, SelfExcluded

### Community 132 - "Community 132"
Cohesion: 0.40
Nodes (4): net10.0, Microsoft.NET.Sdk, Microsoft.CodeAnalysis.BannedApiAnalyzers (3.3.4), Microsoft.Extensions.Logging.Abstractions (10.0.4)

### Community 134 - "Community 134"
Cohesion: 0.50
Nodes (3): OutboxDrainers, All, OutboxDrainerRegistration

### Community 135 - "Community 135"
Cohesion: 0.40
Nodes (4): InboxMessage, EventId, Handler, ProcessedAt

## Knowledge Gaps
- **715 isolated node(s):** `net10.0`, `Microsoft.AspNetCore.Authentication.JwtBearer (10.0.14)`, `Microsoft.AspNetCore.OpenApi (10.0.14)`, `Microsoft.Extensions.Hosting.WindowsServices (10.0.4)`, `Microsoft.NET.Sdk.Web` (+710 more)
  These have ≤1 connection - possible missing edges. (Counts symbols only; 1043 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **32 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `Sgt.BuildingBlocks` connect `Community 6` to `Community 1`, `Community 130`, `Community 2`, `Community 4`, `Community 5`, `Community 8`, `Community 136`, `Community 138`, `Community 11`, `Community 139`, `Community 13`, `Community 9`, `Community 16`, `Community 17`, `Community 20`, `Community 21`, `Community 24`, `Community 26`, `Community 27`, `Community 28`, `Community 30`, `Community 33`, `Community 34`, `Community 35`, `Community 36`, `Community 37`, `Community 40`, `Community 41`, `Community 43`, `Community 44`, `Community 46`, `Community 48`, `Community 49`, `Community 51`, `Community 52`, `Community 54`, `Community 56`, `Community 57`, `Community 58`, `Community 59`, `Community 70`, `Community 73`, `Community 74`, `Community 75`, `Community 77`, `Community 80`, `Community 83`, `Community 84`, `Community 85`, `Community 90`, `Community 91`, `Community 93`, `Community 95`, `Community 98`, `Community 100`, `Community 101`, `Community 104`, `Community 107`, `Community 110`, `Community 111`, `Community 118`, `Community 119`, `Community 122`?**
  _High betweenness centrality (0.124) - this node is a cross-community bridge._
- **Are the 8 inferred relationships involving `TenantId` (e.g. with `DemoSeedCommand.Evaluate()` and `PlayerMapping.ToDomain()`) actually correct?**
  _`TenantId` has 8 INFERRED edges - model-reasoned connections that need verification._
- **What connects `net10.0`, `Microsoft.AspNetCore.Authentication.JwtBearer (10.0.14)`, `Microsoft.AspNetCore.OpenApi (10.0.14)` to the rest of the system?**
  _715 weakly-connected nodes found - possible missing edges._
- **Should `Community 0` be split into smaller, more focused modules?**
  _Cohesion score 0.06545114539504442 - nodes in this community are weakly interconnected._
- **Why does `TenantId` connect `Community 0` to `Community 128`, `Community 1`, `Community 130`, `Community 131`, `Community 2`, `Community 133`, `Community 5`, `Community 7`, `Community 136`, `Community 9`, `Community 138`, `Community 8`, `Community 12`, `Community 4`, `Community 10`, `Community 15`, `Community 14`, `Community 17`, `Community 18`, `Community 21`, `Community 23`, `Community 24`, `Community 27`, `Community 28`, `Community 29`, `Community 30`, `Community 32`, `Community 34`, `Community 35`, `Community 37`, `Community 39`, `Community 40`, `Community 41`, `Community 44`, `Community 46`, `Community 48`, `Community 49`, `Community 53`, `Community 54`, `Community 56`, `Community 57`, `Community 63`, `Community 67`, `Community 68`, `Community 70`, `Community 74`, `Community 77`, `Community 81`, `Community 86`, `Community 89`, `Community 90`, `Community 93`, `Community 95`, `Community 98`, `Community 102`, `Community 104`, `Community 107`, `Community 110`, `Community 111`, `Community 113`, `Community 114`, `Community 116`, `Community 118`, `Community 119`, `Community 125`, `Community 126`?**
  _High betweenness centrality (0.094) - this node is a cross-community bridge._
- **Should `Community 1` be split into smaller, more focused modules?**
  _Cohesion score 0.05348101265822785 - nodes in this community are weakly interconnected._
- **Why does `OutboxMessage` connect `Community 79` to `Community 0`, `Community 129`, `Community 36`, `Community 133`, `Community 135`, `Community 42`, `Community 107`, `Community 12`, `Community 77`, `Community 81`, `Community 116`, `Community 21`, `Community 122`?**
  _High betweenness centrality (0.028) - this node is a cross-community bridge._