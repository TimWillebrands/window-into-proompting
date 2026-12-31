# The CDU

The bench service of The Works. An engineer there (a Persona) sits down at a **bench**: opencode, running as them, in their own clone, for one bounded **stint**: to build or review one **ticket**, to sort what came in, or to look something up. One ticket is one branch (`works/<number>-<slug>`) and one PR. The World owns tickets, the channel and the people; this service owns benches, stints, branches, PRs and money.

```
World (backend) --HTTP--> CDU --> opencode, one per stint --> Meter --> OpenRouter
                 <-feed--   |        |
                            |        +-- MCP `works` on loopback: tickets, channel, hand in, verdict
                            +-- gh, git push --> GitHub
```

## Pieces

| | |
|---|---|
| `src/api.ts`, `order.ts` | The HTTP API for the World, and what an order has to look like |
| `src/works.ts` | Who sits where; ids, limits and refusals; the feed; putting right what a crash left |
| `src/sitting.ts` | One stint from sitting down to getting up: limits, nudge, hand-in, verdict |
| `src/frame.ts` | What an engineer is told about the work, after the World's words on who they are |
| `src/opencode.ts`, `transcript.ts` | The opencode process, its config for a stint, and its messages as lines |
| `src/tools.ts`, `mcp.ts`, `calls.ts` | The tools at the bench, and the ones the World answers |
| `src/hub.ts`, `clone.ts` | Git: the service's own bare repo, and an engineer's clone |
| `src/watch.ts`, `github.ts` | PRs and labelled issues, and what is live |
| `src/pulse.ts` | Whether the model can be reached |
| `src/meter.ts` | Holds the key; the daily allowance, what each stint spent, the last lasting refusal |
| `sql/cdu-role.sql` | The read-only `cdu` role for the live database; it can't see the row with the World's model keys |

## Who can touch what

- The service has `GH_TOKEN` and `CDU_TOKEN`. opencode gets an allow-listed environment without them, and in the image it runs as the user `bench`, who can't read the service's.
- An engineer owns their clone, hooks and git config included, so the service never runs git in it as itself. Work comes out as a bundle into `hub.git`, which fetches from and pushes to GitHub.
- All benches run as the same user. The token per bench keeps them apart by accident, not against someone who goes looking.
- Only what the repo's owner, members and collaborators write on GitHub comes in, issues included. An outsider's PR is never taken for a ticket's, whatever its branch is called.
- A verdict is on the commit that was read. When the PR has moved on, the new commits are checked out and the reviewer looks again.
- What lay uncommitted at the end of a stint is kept as a `wip:` commit in `hub.git` and laid back uncommitted at the next. A `wip:` commit never goes to GitHub.

## On disk (`CDU_HOME`)

`benches/<engineer>/{repo,home}` (opencode sessions are in `home`), `conf/<engineer>`, `hub.git`, and `works/` with the state, news and lines. `.lock` is held by the running service: during a deploy the new container waits until the old one has stopped.

## Settings

| CDU | |
|---|---|
| `CDU_TOKEN` | What the World sends |
| `CDU_METER_TAB`, `CDU_METER_URL` | The tab on the Meter; default `http://cdu-meter:8788/v1` |
| `GH_TOKEN` | Fine-grained: this repo, contents, issues (read) and pull requests, no workflows |
| `CDU_BENCHES` | How many at once, default 2 |
| `CDU_BENCH_USER` | The user opencode runs as; `bench` in the image, the service's own when unset |
| `CDU_DATABASE_URL` | Optional: the live database, read-only |
| `PARTYTOWN_TEST_CONN` | The scratch Postgres the tests use |
| `CDU_ORIGIN`, `CDU_GITHUB_REPO`, `CDU_BASE` | Defaults: this repo on GitHub, `master` |
| `CDU_HOME`, `CDU_BIND`, `CDU_PORT` | `/cdu`, `0.0.0.0`, `8790` |
| `CDU_WATCH_SECONDS`, `CDU_PROBE_SECONDS`, `CDU_CALL_SECONDS` | 60, 600, 60 |
| `CDU_COMMAND_SECONDS` | 120: how long one git or `gh` command may take |

| Meter | |
|---|---|
| `METER_UPSTREAM_URL`, `METER_UPSTREAM_KEY` | Any OpenAI-compatible `/v1` |
| `METER_SECRET` | Admin port; the CDU never has it |
| `METER_TAB_TOKEN`, `METER_TAB_DAILY_USD` | The CDU's daily allowance |
| `METER_STATE` | Where tallies are kept across restarts |
| `METER_MODELS` | Default `/app/models.json`: allowed models with prices per million. The first is the one everyone works with |

## Run

- Dev: set `CDU_UPSTREAM_URL` (and `CDU_UPSTREAM_KEY`, `CDU_GITHUB_TOKEN`) in the AppHost's user-secrets; the AppHost then builds and starts the CDU, the Meter and a scratch Postgres, and points the backend at it.
- Without the image: `npm ci`, a Meter (`npm run meter`), then `npm start` with `CDU_HOME` somewhere you can write.
- Production: `kamal deploy -c config/deploy.cdu.yml` and, once, `kamal accessory boot all -c config/deploy.cdu.yml`. A deploy leaves the Meter as it is: after a change to `meter.ts`, `models.json` or its settings, `kamal accessory reboot meter -c config/deploy.cdu.yml`. After a change to `sql/cdu-role.sql`, run it on the live database as its owner, before the deploy: `psql -v cdu_password=… -f tools/cdu/sql/cdu-role.sql`. The entry script restarts a service that dies, so a deploy looks healthy either way: check the log for `CDU up`. Secrets: `CDU_TOKEN`, `CDU_METER_TAB`, `CDU_METER_SECRET`, `CDU_OPENROUTER_KEY`, `CDU_GITHUB_TOKEN`, `CDU_DATABASE_URL`. `config/deploy.yml` gives the backend `Cdu__Url` and `Cdu__Token` (from `CDU_TOKEN`).
- The image bakes NuGet and pnpm caches. Build with `--pull`: a stale local SDK tag is an older preview than CI's.

## Tests

`npm test` and `npm run check`. The tests run the service as a process, with the pinned opencode, real git in temp dirs, a fake `gh` and a scripted model behind the real Meter: no Docker, no network, no money.
