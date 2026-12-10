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
