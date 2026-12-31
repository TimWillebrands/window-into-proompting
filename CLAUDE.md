# CLAUDE.md

Guidance for Claude Code working in this repo.

## Project

Proompting (aka Partytown): Windows XP-themed AI chat where multiple AI personas converse in party groups. C#/.NET backend with Microsoft Orleans (actor model), React 19 frontend styled by its own UI kit, PostgreSQL + Apache AGE for Orleans persistence and the persona memory graph.

The World (ADR 0018) lives in `backend/World/`. It contains the World clock, Persona Life (Initiative) and the `IWorldApp` modes (Rooms, Messenger, Board, Diary). Messenger DMs are two-person Rooms. Frontend apps are in `frontend/src/apps/{world,messenger,board,diary}`; the realtime/World plumbing is in `frontend/src/lib/world.tsx`.

The Works (ADR 0083) is a Company whose product is this repo, and its staff, the Cytheurgists, are the coding agents: a Persona sits down at a bench (opencode as themselves, in their own clone) for one stint: build or review one ticket, sort what came in, or look something up. One ticket is one PR, reviewed by a colleague before the One merges it. `backend/World/Work/Cdu/` holds the World's side: `TrackerGrain.cs` (tickets, stints, the team channel), `WorksScreen.cs` (what they see and may pick), `WorksSite.cs` (the feed and the tools the World answers). `tools/cdu/` is the bench service with the Meter and the image (its own Node tests, `npm test` and `npm run check`). The window is `frontend/src/apps/works/`.

People in Places are Figures: JSON docs an LLM writes, compiled to skinned meshes in `frontend/src/apps/places/figure/` (ADR 0028). Keep `figure/doc.ts`, `backend/World/Places/FigureDesign.cs` and its prompt in step.

Things in Places are models as data (ADR 0049): `backend/World/Places/library.json` and its frontend copy are written by `python3 tools/places/library.py`; edit that, not the JSON. A Feature is something to do there, a Take what someone comes away with.

A Body runs on Reserves (ADR 0060): `backend/World/Self/Reserves.cs` is the math, `backend/World/Places/Sustenance.cs` what a Place gives back; which things feed is `feeds` in `tools/places/library.py`.

A Persona's first-person calls (the Life voicing, a spoken line, a mull) continue one Mind (ADR 0073): `backend/World/Mind/`. No cognitive process tells a Player from a Persona (ADR 0076): no human flag in a Percept, a pull or a prompt. How the cognition fits together is drawn in `.claude/skills/cog-sci-engineer/cognition.md`; keep it in step when a process changes.

What gets to a Persona is their Bent, with a Tack on top (ADR 0075): `backend/World/Self/Bent.cs`. An author sets Leanings, six numbers the Bent and Tack are read off (ADR 0078): `backend/World/Self/Leanings.cs`. It reaches a model only as a Standpoint, a sentence with no label, in the state of what weighs for them; never in a prompt that speaks or thinks as them.

What a Persona carries is weighed, not always on (ADR 0080): a Knot (sore, cover, want) and a Lens are Nature, an Unsaid and Give are per World, in `backend/World/Self/` (`Knot.cs`, `Carried.cs`, `LettingOn.cs`, `Crossing.cs`, `Carrying.cs`). Opening up spends something, so depth stays rare, and a want can be crossed too (ADR 0082). An Aside, the thought before a line, goes to admins only. The Knot is state for System One in the Gravity call and reaches the voice only as a cue when Letting on draws it; never put it in the lived sheet or describe it to the voice. A line in a Place may carry one Gesture (`Gesture.cs`).

Domain terminology and architecture overview: `CONTEXT.md`. Design decisions: `docs/adr/`.

## Running the app

.NET Aspire orchestrates everything in dev: backend (`dotnet watch`), frontend (Vite), Postgres+AGE (container). Both hot-reload; the frontend proxies `/api` to the backend.

```bash
dotnet run --project aspire/Proompting.AppHost   # start everything; dashboard URL printed at startup
```

Prereqs: .NET 10 runtime + .NET 11 preview SDK (AppHost targets `net10.0`, backend `net11.0`), Node 22+ with pnpm, Docker.

Secrets: `.env` at repo root (`POSTGRES_PASSWORD`, `OPENROUTER_API_KEY`). The AppHost reads parameters from `dotnet user-secrets` (set inside `aspire/Proompting.AppHost`) or `PARAMETERS__*` env vars. That includes `clerk-secret-key`; the backend won't start without it. Frontend Clerk keys live in `frontend/.env.local`. PostHog is off unless `POSTHOG_PROJECT_TOKEN` and `POSTHOG_HOST` are in the AppHost's user-secrets or shell; that one switch covers backend and browser. Dev shares the production project, tagged `environment=development`.

URLs: frontend http://localhost:5173 · backend http://localhost:5072 (Swagger at `/swagger`) · Postgres via `psql -h localhost -p 5455 -U partytown -d partytown`.

DB init scripts in `docker-entrypoint-initdb.d/` run on first volume init only. To re-run them: `docker volume rm partytown-pgdata`, then restart the AppHost.

## Commands

- Frontend (from `frontend/`): `pnpm test` (Vitest), `pnpm check` (Biome lint + format), `pnpm build`
- Backend (from `backend/`): `dotnet build`
- Backend tests (from `backend-test/`): `dotnet test`; needs Docker: integration tests get a Testcontainers Postgres+AGE with the init scripts baked in (`Infrastructure/AgeDb.cs`), rebuilt only when `docker-entrypoint-initdb.d/` changes. `PARTYTOWN_TEST_CONN` points them at another database.

### Generated API client

After any change to the backend HTTP surface (routes, DTOs, status codes, OpenAPI metadata), run `pnpm api-generate` from `frontend/`. It builds the backend with `OPENAPI_GENERATE=1` to emit `backend/openapi.json`, then runs orval; the backend does not need to be running. Never hand-edit `backend/openapi.json`, `frontend/src/api/party-zone.ts`, or `frontend/src/api/model/**` — they are generated from the backend controllers.

## Gotchas

- **Orleans serialization:** never use C# collection expressions (`[]`, `[.. x]`) for grain interface args/returns or serialized state — it compiles fine but throws `CodecNotFoundException` at runtime. Use `Array.Empty<T>()` or `.ToList()`.
- **Grain storage JSON includes defaults** (configured in `Program.cs`). Don't remove that: `DriverKind.User == 0` and `IsEnabled=false` were silently dropped and resurrected by property initializers.
- Vite listens on `[::1]:8080` only. Browser tools that resolve `localhost` to IPv4 may get stale or cached pages; use `http://[::1]:8080`.
- Realtime is a custom raw-WebSocket hub (`PartyRealtimeHub`), not SignalR.
- **Auth is closed by default** (ADR 0029): new endpoints need sign-in unless marked `[AllowAnonymous]`, and only GETs may be. Take the acting Participant from `Actors`, never from the request. New realtime payloads naming a Room must implement `IRoomFrame`.
- **Players on auto** (ADR 0037) are `DriverKind.LLM`. For "is this a real person's", use `AccessRules.Humans`, not the Driver.
- **PostHog:** one person per Clerk id on both sides. API-reaching actions are captured by the backend (`posthog.Track`), UI-only ones by `frontend/src/lib/analytics.ts`; never both. Without the `analytics_consent=1` cookie the browser loads no PostHog and the backend only sends anonymized counts: random id, personless, no ids but `party_id`, so new `*_id` properties get dropped for free. The browser reaches PostHog through `/party-line` (`frontend/src/lib/posthog-proxy.ts`). Every signed-in API write without its own `Track` becomes an `api_action`; Error logs with an exception go to error tracking; every LLM call is an `$ai_generation` with tokens and timing (`LlmGeneration`).
- **Player MCP** (ADR 0046) at `/api/mcp`: tools in `backend/Mcp/` mirror controller actions and go through `Actors`. Agents use Clerk OAuth tokens, which the Clerk scheme accepts only on that path.
- `PartyGrain` is event-sourced (`JournaledGrain`); the root registry grains are keyed `Guid.Empty`.
- **Stopped Worlds** (ADR 0056) refuse writes through `StoppedWorldFilter`, which finds the World in the `partyId` route value (`id` on `PartyController`): name it that on new World routes. Background loops over Parties skip `WorldEntry.Stopped`. The root Party isn't always the one in use; ask `GetCurrentAsync` when there's no route to go by.

## Code style

Frontend uses Biome (4-space indent, single quotes, trailing commas) — no Prettier/ESLint. Generated React Query hooks default to `useSuspenseQuery`.

## Git

Commit straight to `master`, no feature branches (unless asked).

## UI kit

The look is 80% Windows XP Luna, 20% Liquid Glass (ADR 0067). Every visual lives in `frontend/ui/` (`@partytown/ui`): tokens, parts, icons, fonts, skins. Apps compose parts and do layout only. Load the `partytown-ui` skill before any frontend visual work.

## UI components (Storybook MCP)

The Storybook MCP serves the kit Storybook (port 6006); the app Storybook runs on 6007 and refs it. When working on UI components, verify component properties through the `proompting-party-sb-mcp` MCP tools (`list-all-documentation`, `get-documentation`) before using them — never assume props from naming conventions or other libraries; if a prop isn't documented, check with the user. Fetch `get-storybook-story-instructions` before creating or updating stories, and verify with `run-story-tests`.

## Deployment

Kamal (`config/deploy.yml`, `config/deploy.frontend.yml`) deploys to proompting.party. Production builds `backend/Dockerfile` and `frontend/Dockerfile` directly — the Aspire AppHost is dev-only.

## Agent docs

- Issue tracker: GitHub Issues on `TimWillebrands/window-into-proompting`, via the `gh` CLI — see `docs/agents/issue-tracker.md`
- Triage labels: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix` — see `docs/agents/triage-labels.md`
- Domain docs: `CONTEXT.md` + `docs/adr/` — see `docs/agents/domain.md`
