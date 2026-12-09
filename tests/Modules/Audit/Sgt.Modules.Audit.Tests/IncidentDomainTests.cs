using Sgt.BuildingBlocks;
using Sgt.Modules.Audit.Domain;

namespace Sgt.Modules.Audit.Tests;

/// <summary>Spec 082: gözetim olayı yaşam döngüsü ve dört göz kapatma.</summary>
public sealed class IncidentDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    private static AuditContext Ctx(UserId user) => new(user, "PC-1", ReasonCode.Of("SURV"), Guid.NewGuid());

    private static SurveillanceIncident NewIncident(UserId opener) =>
        SurveillanceIncident.Open(Guid.NewGuid(), Tenant, " Şüpheli bahis ", IncidentCategory.Cheating, IncidentSeverity.High, "Masa 4", "CAM-3 10:02", "P-100", "Açıklama", Now, Ctx(opener), Now).Value;

    [Fact]
    public void Open_validates_lengths_and_trims()
    {
        var long201 = new string('a', 201);
        Assert.True(SurveillanceIncident.Open(Guid.NewGuid(), Tenant, long201, IncidentCategory.Theft, IncidentSeverity.Low, "x", null, null, "d", Now, Ctx(UserId.New()), Now).IsFailure);
        Assert.True(SurveillanceIncident.Open(Guid.NewGuid(), Tenant, "t", IncidentCategory.Theft, IncidentSeverity.Low, "x", null, null, new string('d', 2001), Now, Ctx(UserId.New()), Now).IsFailure);
        Assert.True(SurveillanceIncident.Open(Guid.NewGuid(), Tenant, "t", (IncidentCategory)99, IncidentSeverity.Low, "x", null, null, "d", Now, Ctx(UserId.New()), Now).IsFailure);
        Assert.Equal("Şüpheli bahis", NewIncident(UserId.New()).Title);
    }

    [Fact]
    public void Close_requires_evidence_and_a_different_approver()
    {
        var a = UserId.New();
        var b = UserId.New();
        var incident = NewIncident(a);

        Assert.Equal(IncidentErrors.EvidenceRequired, incident.RequestClose("Çözüldü", Ctx(a), Now).Error);
        Assert.True(incident.AddNote(Guid.NewGuid(), "Kamera görüntüsü incelendi", Ctx(a), Now).IsSuccess);
        Assert.True(incident.RequestClose("Çözüldü", Ctx(a), Now).IsSuccess);
        Assert.Equal(IncidentStatus.ClosePending, incident.Status);
        Assert.Equal(IncidentErrors.ClosePending, incident.RequestClose("Çözüldü", Ctx(a), Now).Error);

        Assert.Equal(FourEyesDecision.SameUser, incident.DecideClose(true, Ctx(a), Now).Error);
        Assert.Equal(IncidentStatus.ClosePending, incident.Status);
        Assert.True(incident.DecideClose(true, Ctx(b), Now).IsSuccess);
        Assert.Equal(IncidentStatus.Closed, incident.Status);
    }

    [Fact]
    public void Closed_incident_is_immutable_and_rejection_reopens()
    {
        var a = UserId.New();
        var b = UserId.New();
        var incident = NewIncident(a);
        incident.AddNote(Guid.NewGuid(), "not", Ctx(a), Now);
        incident.RequestClose("r", Ctx(a), Now);
        Assert.True(incident.DecideClose(false, Ctx(b), Now).IsSuccess);
        Assert.Equal(IncidentStatus.Open, incident.Status);
        Assert.True(incident.AddNote(Guid.NewGuid(), "yeni kanıt", Ctx(a), Now).IsSuccess);
        Assert.True(incident.RequestClose("r2", Ctx(a), Now).IsSuccess);
        Assert.True(incident.DecideClose(true, Ctx(b), Now).IsSuccess);

        Assert.Equal(IncidentErrors.AlreadyClosed, incident.AddNote(Guid.NewGuid(), "geç", Ctx(a), Now).Error);
        Assert.Equal(IncidentErrors.AlreadyClosed, incident.RequestClose("r3", Ctx(a), Now).Error);
        Assert.Equal(IncidentErrors.AlreadyClosed, incident.DecideClose(true, Ctx(b), Now).Error);
        Assert.Equal(["Opened", "NoteAdded", "CloseRequested", "CloseRejected", "NoteAdded", "CloseRequested", "Closed"], incident.Events.Select(e => e.Kind));
    }

    [Fact]
    public void Note_length_is_limited()
    {
        var incident = NewIncident(UserId.New());
        Assert.True(incident.AddNote(Guid.NewGuid(), new string('n', 1001), Ctx(UserId.New()), Now).IsFailure);
        Assert.True(incident.AddNote(Guid.NewGuid(), "  ", Ctx(UserId.New()), Now).IsFailure);
    }
}
