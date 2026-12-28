using System.Text.Json;
using PartyTown.Grains.Generation;
using PartyTown.Services.Auth;
using PartyTown.World;

namespace PartyTown.Services.Realtime;

public static class FeedPrivacy
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static bool CanSee(Viewer viewer, RealtimeFrame frame, IReadOnlyCollection<Guid>? privateMembers, IReadOnlySet<Guid> humans) => frame.Data switch
    {
        PartyGenerationDeltaData { Event: LlmGenerationEvent.ReasoningChunk } when !AccessRules.CanSeeMinds(viewer) => false,
        IRoomFrame => AccessRules.CanSeeRoom(viewer, privateMembers),
        PartyWorldEventData { Kind: AccessRules.DiaryApp } => viewer.SignedIn,
        PartyWorldEventData { Kind: "activity" } world => AccessRules.CanSeeActivity(viewer, ActivityOf(world), humans),
        _ => true,
    };

    public static bool HoldsMinds(RealtimeFrame frame) => frame.Data is PartySnapshotData or PartyMessageCreatedData { Message: not null } or PartyUnknownEventData { Message: not null };

    public static RealtimeFrame Shown(Viewer viewer, RealtimeFrame frame) => frame.Data switch
    {
        _ when AccessRules.CanSeeMinds(viewer) => frame,
        PartySnapshotData all => frame with { Data = all with { Messages = all.Messages.Select(m => AccessRules.Shown(viewer, m)).ToList() } },
        PartyMessageCreatedData { Message: { } said } one => frame with { Data = one with { Message = AccessRules.Shown(viewer, said) } },
        PartyUnknownEventData { Message: { } said } other => frame with { Data = other with { Message = AccessRules.Shown(viewer, said) } },
        _ => frame,
    };

    public static WorldActivity ActivityOf(PartyWorldEventData world)
        => world.Payload.Deserialize<WorldActivity>(Web) ?? new WorldActivity();
}
