using PartyTown.Services.ResponsePipeline;

namespace BackendTest.Infrastructure;

public static class Invited
{
    public static IReadOnlyList<Angle> Angles(string guidance, string name, bool inPerson = false)
        => Enum.GetValues<Angle>().Where(a => guidance.Contains(MindSpeech.MayThinkFirst(name, inPerson, a))).ToList();
}
