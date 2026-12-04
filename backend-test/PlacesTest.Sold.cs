using PartyTown.World;
using PartyTown.World.Apps;
using PartyTown.World.Economy;
using PartyTown.World.Places;
using PartyTown.World.Self;

namespace BackendTest;

public partial class PlacesTest
{
    private const string NoModel = "{\"wall\":false,\"parts\":[]}";

    private static readonly Offer Croissant = new("Buy a ham croissant", "how it comes, and what the ham is like", false, Bio.Snack, 4, "a ham croissant");

    [Fact]
    public async Task Hungry_WhereANamedThingIsSold_ItIsOnOfferBesideTheMeal_AndPaidForOncePerGo()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var app = new PlacesApp(_fx.GrainFactory);
        var cafe = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Café");
        var thing = (await places.AddMadeThingAsync(cafe.Id, null, "the pastry case", NoModel, Croissant, "counter"))!;
        Assert.Equal(("Buy a ham croissant (4 credits)", "counter"), (thing.UseLabel, thing.SpotId));
        await places.MoveAsync(denise, cafe.Id, "counter");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        var hungry = await WakeHungryAsync(partyId, denise);
        var wallet = _fx.GrainFactory.GetGrain<IWalletGrain>(WorldKeys.Life(partyId, denise));
        var before = (await wallet.GetAsync()).Balance;

        var ctx = LifeOf(partyId, denise, "Denise", hungry);
        var food = (await app.PerceiveAsync(ctx, default))!.Affordances.Where(a => a.Meets == Bio.Food).ToList();
        Assert.Equal(2, food.Count);
        Assert.Contains(food, a => a.Verb == "eat:order");
        var croissant = Assert.Single(food, a => a.Verb == $"do:{thing.FurniId}");
        Assert.Equal("Buy a ham croissant (4 credits; it's been a good while since you ate)", croissant.Label);

        var done = await app.ActAsync(ctx, croissant, "the ham croissant", null, default);

        Assert.StartsWith("buys a ham croissant at the Café (4 credits)", done!.Summary);
        var paid = await wallet.GetAsync();
        Assert.Equal(before - 4, paid.Balance);
        Assert.Equal(-4, Assert.Single(paid.Ledger, l => l.Reason == "a ham croissant at the Café").Amount);
        Assert.True((await SelfOf(partyId, denise).LiveBodyAsync(false, SelfMath.Alone)).Fed > hungry.Fed + 0.3);

        await places.DoFeatureAsync(denise, cafe.Id, thing.FurniId, "still warm, the ham folded over twice");
        var again = (await app.PerceiveAsync(LifeOf(partyId, denise, "Denise", Felt(fed: 0.25)), default))!.Affordances;
        Assert.DoesNotContain(again, a => a.Verb == $"do:{thing.FurniId}");
        var plain = Assert.Single(again, a => a.Verb == $"eat:thing:{thing.FurniId}");
        Assert.StartsWith("Get a ham croissant at the pastry case (4 credits", plain.Label);

        var second = await app.ActAsync(LifeOf(partyId, denise, "Denise", Felt(fed: 0.25)), plain, "another one", null, default);

        Assert.Equal("gets a ham croissant at the pastry case at the Café (4 credits)", second!.Summary);
        var twice = await wallet.GetAsync();
        Assert.Equal(before - 8, twice.Balance);
        Assert.Equal(2, twice.Ledger.Count(l => l.Reason == "a ham croissant at the Café"));
    }

    [Fact]
    public async Task SomeoneWhoCantPay_IsntOfferedWhatIsSold_GetsNothing_AndIsChargedNothing()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var app = new PlacesApp(_fx.GrainFactory);
        var cafe = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Café");
        var thing = (await places.AddMadeThingAsync(cafe.Id, null, "the pastry case", NoModel, Croissant))!;
        await places.MoveAsync(denise, cafe.Id, "counter");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        var hungry = await WakeHungryAsync(partyId, denise);
        var wallet = _fx.GrainFactory.GetGrain<IWalletGrain>(WorldKeys.Life(partyId, denise));
        Assert.True(await wallet.SpendAsync((await wallet.GetAsync()).Balance - 3, "rent"));

        var seen = (await app.PerceiveAsync(LifeOf(partyId, denise, "Denise", hungry), default))!.Affordances;
        Assert.DoesNotContain(seen, a => a.Verb is { } verb && verb.Contains(thing.FurniId));
        Assert.DoesNotContain(seen, a => a.Verb == "eat:order");

        Assert.Null(await Doing.DoAsync(_fx.GrainFactory, partyId, denise, null, cafe.Id, thing.FurniId, null, "one, please", _fx.Time.GetUtcNow()));

        Assert.Equal(3, (await wallet.GetAsync()).Balance);
        Assert.Empty((await places.GetSnapshotAsync()).Furni.Single(v => v.FurniId == thing.FurniId).Takes);
    }

    [Fact]
    public async Task APlayerAtTheMachine_PaysOnce_AndTheBagComesOutOnce()
    {
        var (partyId, _, pieter) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var cafe = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Café");
        var crisps = new Offer("Get a bag of prawn cocktail crisps from the vending machine", "what the machine does about it", false, Bio.Snack, 2, "a bag of prawn cocktail crisps");
        var machine = (await places.AddMadeThingAsync(cafe.Id, null, "the vending machine", NoModel, crisps))!;
        await places.MoveAsync(pieter, cafe.Id, "sofas");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();
        var wallet = _fx.GrainFactory.GetGrain<IWalletGrain>(WorldKeys.Life(partyId, pieter));
        var before = (await wallet.GetAsync()).Balance;

        var done = await Doing.DoAsync(_fx.GrainFactory, partyId, pieter, null, cafe.Id, machine.FurniId, null, "one bag, the spiral turns once", _fx.Time.GetUtcNow());

        Assert.Equal("gets a bag of prawn cocktail crisps from the vending machine at the Café (2 credits): one bag, the spiral turns once", done!.Summary);
        var after = await wallet.GetAsync();
        Assert.Equal(before - 2, after.Balance);
        Assert.Single(after.Ledger, l => l.Reason == "a bag of prawn cocktail crisps at the Café");
        Assert.Single((await places.GetSnapshotAsync()).Furni.Single(v => v.FurniId == machine.FurniId).Takes);

        Assert.Null(await Doing.DoAsync(_fx.GrainFactory, partyId, pieter, null, Guid.NewGuid(), machine.FurniId, null, "another", _fx.Time.GetUtcNow()));
        Assert.Equal(before - 2, (await wallet.GetAsync()).Balance);
    }
}
