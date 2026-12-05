namespace Sgt.Modules.HumanResources.Domain;

public readonly record struct EmployeeId(Guid Value);

/// <summary>Okunabilir personel numarası: E + 6 hane (tenant içinde artan).</summary>
public sealed record EmployeeNumber
{
    private EmployeeNumber(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static EmployeeNumber FromSequence(long sequence) =>
        sequence > 0 ? new($"E{sequence:D6}") : throw new ArgumentOutOfRangeException(nameof(sequence));

    public static EmployeeNumber Restore(string value) => new(value);

    public override string ToString() => Value;
}

public enum IdentityDocumentType
{
    NationalId,
    Passport,
    ResidencePermit,
}

public enum ContractKind
{
    Permanent,
    FixedTerm,
    PartTime,
    Seasonal,
}

public enum EmployeeStatus
{
    Active,
    Terminated,
}
