using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Tests;

/// <summary>Spec 040: oyun yasağı/kara liste dört göz, aday aşama makinesi, doğrulamalar.</summary>
public sealed class CasinoTests
{
    private static Employee NewEmployee() =>
        Employee.Hire(new EmployeeId(Guid.NewGuid()), T.Tenant, EmployeeNumber.FromSequence(1), T.Details().Normalize(T.Today).Value, new DateOnly(2026, 1, 1), T.Today, T.Audit(), T.Now).Value;

    private static Candidate NewCandidate() => Candidate.Create(Guid.NewGuid(), T.Tenant, "Ece", "Aday", "ece@example.test", "Krupiye", T.Audit(), T.Now).Value;

    [Fact]
    public void Gaming_ban_can_only_be_removed_once_by_someone_else_than_the_adder()
    {
        var adder = UserId.New();
        var ban = GamingBan.Add(Guid.NewGuid(), NewEmployee(), "Personel oyun yasağı", T.Audit(adder), T.Now).Value;

        Assert.True(ban.IsActive);
        Assert.Equal(FourEyesDecision.SameUser, ban.Remove(T.Audit(adder), T.Now).Error);
        Assert.True(ban.IsActive);
        Assert.True(ban.Remove(T.Audit(), T.Now).IsSuccess);
        Assert.False(ban.IsActive);
        Assert.Equal(HrErrors.AlreadyRemoved, ban.Remove(T.Audit(), T.Now).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    public void Ban_and_blacklist_need_a_reason(string reason)
    {
        Assert.Equal(HrErrors.InvalidReason, GamingBan.Add(Guid.NewGuid(), NewEmployee(), reason, T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.InvalidReason, StaffBlacklistEntry.Add(Guid.NewGuid(), T.Tenant, IdentityDocumentType.NationalId, "T123", "Ad", "Soyad", reason, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void Blacklist_normalizes_the_document_and_masks_it()
    {
        var entry = StaffBlacklistEntry.Add(Guid.NewGuid(), T.Tenant, IdentityDocumentType.Passport, " ab-12 3456 ", "Ad", "Soyad", "Güvenlik ihlali", T.Audit(), T.Now).Value;
        Assert.Equal("AB123456", entry.DocumentNumber);
        Assert.Equal("****3456", entry.MaskedDocumentNumber);
        Assert.Equal(HrErrors.DocumentRequired, StaffBlacklistEntry.Add(Guid.NewGuid(), T.Tenant, IdentityDocumentType.Passport, "--", "Ad", "Soyad", "Güvenlik ihlali", T.Audit(), T.Now).Error);
    }

    [Fact]
    public void Candidate_follows_the_stage_machine_and_records_every_step()
    {
        var c = NewCandidate();
        Assert.Equal(CandidateStage.Applied, c.Stage);
        Assert.Equal(HrErrors.InvalidStageTransition, c.MoveTo(CandidateStage.Offer, T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.HireRequiresCommand, c.MoveTo(CandidateStage.Hired, T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.CandidateNotInOffer, c.Hire(Guid.NewGuid(), T.Audit(), T.Now).Error);

        var toInterview = c.MoveTo(CandidateStage.Interview, T.Audit(), T.Now).Value;
        Assert.Equal((2, CandidateStage.Applied, CandidateStage.Interview), (toInterview.Seq, toInterview.From!.Value, toInterview.To));
        Assert.Equal(3, c.MoveTo(CandidateStage.Offer, T.Audit(), T.Now).Value.Seq);
        var employee = Guid.NewGuid();
        var hired = c.Hire(employee, T.Audit(), T.Now).Value;
        Assert.Equal((4, CandidateStage.Hired), (hired.Seq, c.Stage));
        Assert.Equal(employee, c.HiredEmployeeId);
        Assert.Equal(HrErrors.InvalidStageTransition, c.MoveTo(CandidateStage.Rejected, T.Audit(), T.Now).Error);
    }

    [Theory]
    [InlineData(CandidateStage.Rejected)]
    [InlineData(CandidateStage.Withdrawn)]
    public void Closed_candidates_cannot_move_again(CandidateStage terminal)
    {
        var c = NewCandidate();
        Assert.True(c.MoveTo(terminal, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(HrErrors.InvalidStageTransition, c.MoveTo(CandidateStage.Interview, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void Candidate_requires_names_and_position()
    {
        Assert.Equal(HrErrors.InvalidCandidate, Candidate.Create(Guid.NewGuid(), T.Tenant, "", "Aday", null, "Krupiye", T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.InvalidCandidate, Candidate.Create(Guid.NewGuid(), T.Tenant, "Ece", "Aday", null, " ", T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.InvalidCandidate, Candidate.Create(Guid.NewGuid(), T.Tenant, "Ece", "Aday", new string('x', 101), "Krupiye", T.Audit(), T.Now).Error);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Performance_score_is_one_to_five(int score, bool ok) =>
        Assert.Equal(ok, PerformanceReview.Record(Guid.NewGuid(), NewEmployee(), new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30), score, "iyi", T.Today, T.Audit(), T.Now).IsSuccess);

    [Fact]
    public void Performance_and_discipline_validate_dates_and_text()
    {
        var e = NewEmployee();
        Assert.True(PerformanceReview.Record(Guid.NewGuid(), e, new DateOnly(2026, 7, 1), new DateOnly(2026, 6, 1), 3, null, T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(PerformanceReview.Record(Guid.NewGuid(), e, new DateOnly(2026, 1, 1), T.Today.AddDays(1), 3, null, T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(DisciplineRecord.Record(Guid.NewGuid(), e, DisciplineKind.Verbal, T.Today.AddDays(1), "gecikme", T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(DisciplineRecord.Record(Guid.NewGuid(), e, DisciplineKind.Verbal, T.Today, "x", T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(DisciplineRecord.Record(Guid.NewGuid(), e, (DisciplineKind)99, T.Today, "gecikme", T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(DisciplineRecord.Record(Guid.NewGuid(), e, DisciplineKind.Written, T.Today, "gecikme", T.Today, T.Audit(), T.Now).IsSuccess);
    }

    [Fact]
    public void Background_check_subject_and_validity_are_validated()
    {
        var e = NewEmployee();
        Assert.True(BackgroundCheck.ForEmployee(Guid.NewGuid(), e, BackgroundCheckKind.Criminal, BackgroundCheckResult.Passed, T.Today.AddDays(30), T.Today, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(HrErrors.InvalidBackgroundCheck, BackgroundCheck.ForEmployee(Guid.NewGuid(), e, BackgroundCheckKind.Criminal, BackgroundCheckResult.Passed, T.Today.AddDays(-1), T.Today, T.Audit(), T.Now).Error);
        Assert.True(BackgroundCheck.ForCandidate(Guid.NewGuid(), NewCandidate(), BackgroundCheckKind.Reference, BackgroundCheckResult.Pending, null, T.Today, T.Audit(), T.Now).IsSuccess);
    }
}
