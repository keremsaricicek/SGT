using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

/// <summary>CasinoPlayer modülünün şeması. Belge numarası ve telefon şifrelidir (ADR-0005).</summary>
public sealed class PlayerDbContext(DbContextOptions<PlayerDbContext> options) : DbContext(options)
{
    public const string Schema = "casino_player";

    internal DbSet<PlayerRow> Players => Set<PlayerRow>();

    internal DbSet<PlayerCardRow> Cards => Set<PlayerCardRow>();

    internal DbSet<EntrySettingsRow> EntrySettings => Set<EntrySettingsRow>();

    internal DbSet<BirthdayNoticeRow> BirthdayNotices => Set<BirthdayNoticeRow>();

    internal DbSet<PlayerHistoryRow> History => Set<PlayerHistoryRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<PlayerRow>(e =>
        {
            e.ToTable("players", t =>
            {
                t.HasCheckConstraint("ck_players_birth_month", "birth_month BETWEEN 1 AND 12");
                t.HasCheckConstraint("ck_players_birth_day", "birth_day BETWEEN 1 AND 31");
            });
            e.HasKey(p => p.Id);
            e.HasIndex(p => new { p.TenantId, p.Number }).IsUnique();
            e.HasIndex(p => new { p.TenantId, p.DocumentType, p.DocumentIndex }).IsUnique();
            e.HasIndex(p => new { p.TenantId, p.LastName });
            e.HasIndex(p => new { p.TenantId, p.FirstName });
            e.HasIndex(p => new { p.TenantId, p.HostId });
            e.HasIndex(p => new { p.TenantId, p.BirthMonth, p.BirthDay }); // günlük doğum günü işi tüm oyuncuları taramaz
            e.Property(p => p.Number).HasMaxLength(10);
            e.Property(p => p.FirstName).HasMaxLength(100);
            e.Property(p => p.LastName).HasMaxLength(100);
            e.Property(p => p.Nationality).HasMaxLength(2);
            e.Property(p => p.DocumentType).HasMaxLength(20);
            e.Property(p => p.DocumentIndex).HasMaxLength(64);
            e.Property(p => p.PrefDrink).HasMaxLength(100);
            e.Property(p => p.PrefTable).HasMaxLength(100);
            e.Property(p => p.PrefDealer).HasMaxLength(100);
            e.Property(p => p.PrefSmoking).HasMaxLength(20);
            e.Property(p => p.Version).IsRowVersion();
            e.HasMany(p => p.Cards).WithOne().HasForeignKey(c => c.PlayerId);
            e.HasMany(p => p.Restrictions).WithOne().HasForeignKey(r => r.PlayerId);
            e.HasMany(p => p.Documents).WithOne().HasForeignKey(d => d.PlayerId).OnDelete(DeleteBehavior.Restrict); // silme tetikleyiciyle de engelli
        });

        modelBuilder.Entity<PlayerCardRow>(e =>
        {
            e.ToTable("player_cards");
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedNever(); // yeni satır gezinme ile eklenir; anahtar uygulamadan gelir
            e.HasIndex(c => new { c.TenantId, c.Number }).IsUnique();
            e.Property(c => c.Number).HasMaxLength(20);
        });

        modelBuilder.Entity<PlayerRestrictionRow>(e =>
        {
            e.ToTable("player_restrictions");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Type).HasMaxLength(20);
            e.Property(r => r.Note).HasMaxLength(500);
        });

        modelBuilder.Entity<PlayerDocumentRow>(e =>
        {
            e.ToTable("player_documents", t =>
            {
                t.HasCheckConstraint("ck_player_documents_size_bytes", "size_bytes > 0");
                t.HasCheckConstraint("ck_player_documents_kind", "kind IN ('Identity', 'ProofOfAddress', 'SourceOfFunds', 'Other')");
                t.HasCheckConstraint("ck_player_documents_sha256", "sha256 ~ '^[0-9a-f]{64}$'");
            });
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedNever();
            e.HasIndex(d => new { d.PlayerId, d.TenantId }); // FK indeksini de karşılar
            e.HasIndex(d => d.StorageKey).IsUnique();
            e.Property(d => d.Kind).HasMaxLength(20);
            e.Property(d => d.ContentType).HasMaxLength(50);
            e.Property(d => d.Sha256).HasMaxLength(64);
            e.Property(d => d.StorageKey).HasMaxLength(100);
        });

        modelBuilder.Entity<EntrySettingsRow>(e =>
        {
            e.ToTable("entry_settings", t => t.HasCheckConstraint("ck_entry_settings_minimum_age", "minimum_age BETWEEN 16 AND 30"));
            e.HasKey(x => x.TenantId);
        });

        modelBuilder.Entity<BirthdayNoticeRow>(e =>
        {
            e.ToTable("birthday_notices");
            e.HasKey(n => new { n.TenantId, n.PlayerId, n.Year });
        });

        modelBuilder.Entity<PlayerHistoryRow>(e =>
        {
            e.ToTable("player_history");
            e.HasKey(h => h.Id);
            e.Property(h => h.Id).ValueGeneratedNever();
            e.HasIndex(h => new { h.TenantId, h.PlayerId, h.OccurredAt, h.Id });
            e.Property(h => h.Kind).HasMaxLength(40);
            e.Property(h => h.Detail).HasMaxLength(200);
            e.Property(h => h.Terminal).HasMaxLength(100);
            e.Property(h => h.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<PlayerSequenceRow>(e =>
        {
            e.ToTable("player_sequences");
            e.HasKey(s => s.TenantId);
        });
    }
}

internal sealed class PlayerRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string Number { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public DateOnly BirthDate { get; set; }

    /// <summary>Doğum günü sorgusu için ay/gün (yılsız); BirthDate'ten türetilir.</summary>
    public short BirthMonth { get; set; }

    public short BirthDay { get; set; }

    public string Nationality { get; set; } = string.Empty;

    public string DocumentType { get; set; } = string.Empty;

    /// <summary>Şifreli belge numarası.</summary>
    public string DocumentCipher { get; set; } = string.Empty;

    /// <summary>Belge numarasının kör indeksi; arama ve tekillik için.</summary>
    public string DocumentIndex { get; set; } = string.Empty;

    public string? PhoneCipher { get; set; }

    public string? PrefDrink { get; set; }

    public string? PrefTable { get; set; }

    public string? PrefDealer { get; set; }

    public string PrefSmoking { get; set; } = nameof(Domain.SmokingPreference.NoPreference);

    /// <summary>Şifreli serbest metin notu (kişisel/sağlık verisi girilebilir; ADR-0005).</summary>
    public string? PrefNotesCipher { get; set; }

    /// <summary>Sorumlu host (kullanıcı).</summary>
    public Guid? HostId { get; set; }

    public uint Version { get; set; }

    public List<PlayerCardRow> Cards { get; set; } = [];

    public List<PlayerRestrictionRow> Restrictions { get; set; } = [];

    public List<PlayerDocumentRow> Documents { get; set; } = [];
}

internal sealed class PlayerCardRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    public string Number { get; set; } = string.Empty;

    public DateTimeOffset IssuedAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }
}

internal sealed class PlayerRestrictionRow
{
    public Guid Id { get; set; }

    public Guid PlayerId { get; set; }

    public string Type { get; set; } = string.Empty;

    public string? Note { get; set; }

    public DateTimeOffset? Until { get; set; }

    public Guid AddedBy { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    public Guid? RemovedBy { get; set; }

    public DateTimeOffset? RemovedAt { get; set; }
}

internal sealed class PlayerDocumentRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    public string Kind { get; set; } = string.Empty;

    /// <summary>Şifreli dosya adı (kişisel veri olabilir).</summary>
    public string FileNameCipher { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    public string StorageKey { get; set; } = string.Empty;

    public Guid UploadedBy { get; set; }

    public DateTimeOffset UploadedAt { get; set; }

    public Guid? ArchivedBy { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }
}

internal sealed class EntrySettingsRow
{
    public Guid TenantId { get; set; }

    public int MinimumAge { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid UpdatedBy { get; set; }
}

/// <summary>Yıl başına oyuncu başına tek doğum günü bildirimi (Spec 026 KK5); birleşik anahtar tekrarı engeller.</summary>
internal sealed class BirthdayNoticeRow
{
    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    public int Year { get; set; }

    public Guid EventId { get; set; }

    public DateTimeOffset PublishedAt { get; set; }
}

/// <summary>Oyuncu geçmişi satırı; yalnızca eklenir (DB tetikleyicisi UPDATE/DELETE'i reddeder).</summary>
internal sealed class PlayerHistoryRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Detail { get; set; } = string.Empty;

    public Guid Actor { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}

internal sealed class PlayerSequenceRow
{
    public Guid TenantId { get; set; }

    public long LastValue { get; set; }
}
