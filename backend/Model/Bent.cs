using System.Text.Json.Serialization;

namespace PartyTown.Model;

[GenerateSerializer, Alias(nameof(Bent))]
[JsonConverter(typeof(JsonStringEnumConverter<Bent>))]
public enum Bent
{
    Unset = 0,

    Normie = 1,

    Empath = 2,

    Psycho = 3,

    Schizo = 4,

    Narcissist = 5,

    Autist = 6,
}

[GenerateSerializer, Alias(nameof(BentDegree))]
[JsonConverter(typeof(JsonStringEnumConverter<BentDegree>))]
public enum BentDegree
{
    Plain = 0,

    Kinda = 1,

    FullOn = 2,
}

[GenerateSerializer, Alias(nameof(Leanings))]
public sealed record Leanings
{
    [Id(0)] public int Normie { get; init; }
    [Id(1)] public int Empath { get; init; }
    [Id(2)] public int Psycho { get; init; }
    [Id(3)] public int Schizo { get; init; }
    [Id(4)] public int Narcissist { get; init; }
    [Id(5)] public int Autist { get; init; }
}
