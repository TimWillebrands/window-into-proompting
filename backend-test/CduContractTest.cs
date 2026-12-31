using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PartyTown.Configuration;
using PartyTown.Grains.Generation;
using PartyTown.World.Work.Cdu;

namespace BackendTest;

public class CduContractTest
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private const string Stint = """
        {"id":"5f0c3a52-6a53-4a3e-9d0a-1f2b3c4d5e6f","world":"w","kind":"build","engineer":{"id":"0b9f1c1e-0000-4000-8000-000000000001","name":"Denise"},
         "ticket":3,"branch":"works/3-shut-the-door","pr":null,"startedAt":1000,"endedAt":61000,"outcome":"handed-in","usd":0.0123,
         "commits":[{"sha":"9f92336","subject":"fix(places): shut the door"}],"stat":{"files":2,"insertions":10,"deletions":3},"said":"Done.","error":null}
        """;

    [Fact]
    public void Status_ReadsBenchesAllowanceAndTrouble()
    {
        var status = JsonSerializer.Deserialize<CduStatus>("""
            {"model":"m","benches":[{"id":"b1","name":"Denise","world":"w","stint":STINT},{"id":"b2","name":"Justin","world":"w","stint":null}],
             "allowance":{"usd":1,"capUsd":1},"trouble":{"status":403,"text":"the subscription has ended","since":5}}
            """.Replace("STINT", Stint), Web)!;

        Assert.Equal(("works/3-shut-the-door", 403, true), (status.Benches[0].Stint!.Branch, status.Trouble!.Status, status.Spent));
        Assert.Null(status.Benches[1].Stint);
    }

    [Fact]
    public void News_BecomesWhatTheTrackerHears()
    {
        var heard = Entries("""
            [{"n":1,"at":9,"kind":"began","text":"","world":"w","data":{"stint":STINT}},
             {"n":2,"at":9,"kind":"handed-in","text":"","data":{"stint":"x","ticket":3,"pr":{"number":7,"url":"u","title":"t","state":"OPEN","draft":true,"checks":"pending","conflicts":false},"title":"Shut it","body":"It shuts."}},
             {"n":3,"at":9,"kind":"reviewed","text":"","data":{"stint":"x","ticket":3,"verdict":"approve","body":"Good."}},
             {"n":4,"at":9,"kind":"word","text":"","data":{"ticket":3,"pr":7,"author":"someone","verdict":"comment","body":"Why?"}},
             {"n":5,"at":9,"kind":"issue","text":"","data":{"number":42,"title":"Ferry","body":"b","url":"u"}},
             {"n":6,"at":9,"kind":"trouble","text":"down","data":{"status":403,"text":"the subscription has ended"}},
             {"n":7,"at":9,"kind":"call","text":"","data":{"id":"c1","tool":"team_say","args":{"point":"hi"}}},
             {"n":8,"at":9,"kind":"something-new","text":"","data":{}}]
            """.Replace("STINT", Stint)).Select(News.Of).ToList();

        Assert.Equal((3, "works/3-shut-the-door", 1, 10), (heard[0]!.Ticket, heard[0]!.Branch, heard[0]!.Stint!.Commits, heard[0]!.Stint!.Insertions));
        Assert.Equal((7, "Shut it"), (heard[1]!.Pr!.Number, heard[1]!.Title));
        Assert.True(heard[2]!.Approves);
        Assert.Equal((false, true, "Why?"), (heard[3]!.Approves, heard[3]!.OnlyComment, heard[3]!.Body));
        Assert.Equal((42, "Ferry"), (heard[4]!.Number, heard[4]!.Title));
        Assert.Equal("the subscription has ended", heard[5]!.Body);
        Assert.Null(heard[6]);
        Assert.Null(heard[7]);
    }

    [Fact]
    public void ACallsArguments_AreRead_HoweverTheNumberIsWritten()
    {
        var call = Entries("""[{"n":1,"at":1,"kind":"call","text":"","data":{"id":"c1","args":{"number":"12","done_when":"it shuts","needs":"the One"},"expiresAt":1700000000000}}]""").Single();
        var args = call.Read<BenchArgs>("args")!;

        Assert.Equal((12, "it shuts", "the One", 1700000000000L), (args.Number, args.DoneWhen, args.Needs, call.Long("expiresAt")));
    }

    [Fact]
    public async Task WhatNeverReachedTheBenches_IsARefusal_AndWhatWasCutOffIsUnknown()
    {
        using var door = new TcpListener(IPAddress.Loopback, 0);
        door.Start();
        var port = ((IPEndPoint)door.LocalEndpoint).Port;
        var cdu = new HttpCdu(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Cdu:Url"] = $"http://127.0.0.1:{port}", ["Cdu:Token"] = "t" }).Build(),
            new Tailnets(new ConfigurationBuilder().Build()));

        var sent = cdu.StopAsync(Guid.NewGuid(), CancellationToken.None);
        using (var heard = await door.AcceptTcpClientAsync()) await heard.GetStream().ReadExactlyAsync(new byte[16]);
        Assert.False((await Assert.ThrowsAsync<CduException>(() => sent)).Refused);

        door.Stop();
        Assert.True((await Assert.ThrowsAsync<CduException>(() => cdu.StopAsync(Guid.NewGuid(), CancellationToken.None))).Refused);
    }

    [Fact]
    public void TheBenchesRole_CannotReadTheRowThatHoldsTheModelKeys()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "CONTEXT.md"))) folder = folder.Parent!;

        Assert.Contains($"USING (graintypestring <> '{LlmProviderConfigGrain.StateName}')", File.ReadAllText(Path.Combine(folder.FullName, "tools/cdu/sql/cdu-role.sql")));
    }

    private static List<CduEntry> Entries(string json) => JsonSerializer.Deserialize<List<CduEntry>>(json, Web)!;
}
