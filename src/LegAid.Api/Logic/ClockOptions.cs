namespace LegAid.Api.Logic;

public sealed class ClockOptions
{
    public const string SectionName = "Clock";

    // Stała „dzisiejsza” data dla ewaluacji i pokazu, np. dotnet run -- --Clock:Today=2026-12-08.
    // Pusta = prawdziwa data w Polsce. Od niej zależy, które brzmienie przepisu model uzna za obowiązujące.
    public DateOnly? Today { get; set; }
}
