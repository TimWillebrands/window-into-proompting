using Microsoft.AspNetCore.HttpOverrides;
using ModelContextProtocol.Protocol;
using PartyTown.Services.Auth;

namespace PartyTown.Mcp;

public static class PartyMcp
{
    public const string Instructions =
        "Proompting Party is a small World of AI Personas and human Players, shown as a Windows XP desktop. "
        + "These tools act for the signed-in human's Player: read where they are, their Home, look and wallet; walk, talk, message people one-to-one or in groups, and post on the Board. "
        + "You do the designing: get_design_guide gives the schema and rules for a place, a look or a thing; "
        + "design_place, dress and add_thing take what you made and check it. "
        + "Admins may pass participantId to act for anyone (list_participants), and placeId for public Places (list_places); "
        + "they also rewrite a Persona's sheet (get_persona, edit_persona), read their Mind (get_mind) and say who shares a Home or is over (list_relations, live_together, end_relation, forget_relation), and set which language models the World runs on (list_models, add_model, change_model, remove_model).";

    public static IServiceCollection AddPartyMcp(this IServiceCollection services)
    {
        services.AddMcpServer(o =>
            {
                o.ServerInfo = new Implementation { Name = "proompting-party", Version = "1" };
                o.ServerInstructions = Instructions;
            })
            .WithHttpTransport(o => o.Stateless = true)
            .WithTools<PlayerTools>()
            .WithTools<WorldTools>()
            .WithTools<AuthorTools>()
            .WithTools<ModelTools>();
        return services;
    }

    public static IApplicationBuilder UseProxiedScheme(this IApplicationBuilder app)
    {
        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedProto };
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        return app.UseForwardedHeaders(options);
    }

    public static IEndpointConventionBuilder MapPartyMcp(this IEndpointRouteBuilder app)
        => app.MapMcp(ClerkAuth.McpPath).RequireAuthorization(ClerkAuth.McpPolicy);
}
