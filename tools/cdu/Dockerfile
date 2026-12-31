# The CDU (ADR 0039): the bench service of The Works, with opencode and what engineers need to build and test this repo.
# Context is the repo root; build from a clean checkout (Kamal does) so no untracked secret reaches the image.
ARG SDK=mcr.microsoft.com/dotnet/nightly/sdk:11.0-preview
FROM node:24-bookworm-slim AS node

FROM ${SDK}
ARG PNPM_VERSION=10.8.0
ARG GH_VERSION=2.100.0

COPY --from=node /usr/local/bin/node /usr/local/bin/node
COPY --from=node /usr/local/lib/node_modules /usr/local/lib/node_modules
RUN ln -s ../lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm \
    && ln -s ../lib/node_modules/npm/bin/npx-cli.js /usr/local/bin/npx \
    && npm install -g pnpm@${PNPM_VERSION} \
    && curl -fsSL https://github.com/cli/cli/releases/download/v${GH_VERSION}/gh_${GH_VERSION}_linux_amd64.tar.gz \
       | tar -xz -C /usr/local --strip-components=1 gh_${GH_VERSION}_linux_amd64/bin/gh \
    && apt-get update && apt-get install -y --no-install-recommends postgresql-client ripgrep jq && rm -rf /var/lib/apt/lists/* \
    && useradd --create-home --shell /bin/bash bench

ENV NUGET_PACKAGES=/opt/nuget \
    npm_config_store_dir=/opt/pnpm-store \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    CDU_BENCH_USER=bench \
    CDU_HOME=/cdu

# Warm caches so a first build doesn't wait on the network; the benches can still add packages.
COPY . /bake
RUN cd /bake && dotnet restore backend-test/backend-test.csproj \
    && cd frontend && pnpm fetch --frozen-lockfile \
    && rm -rf /bake \
    && chown -R bench:bench /opt/nuget /opt/pnpm-store

WORKDIR /app
COPY tools/cdu/package.json tools/cdu/package-lock.json ./
# The postinstall puts the binary for this machine in place; the other builds of it are 270 MB each.
RUN npm ci --omit=dev \
    && node_modules/.bin/opencode --version \
    && rm -rf node_modules/@opencode/cli-linux-*
COPY tools/cdu/src ./src
COPY --chmod=755 tools/cdu/cdu-entry /usr/local/bin/cdu-entry

VOLUME /cdu
EXPOSE 8790
ENTRYPOINT ["cdu-entry"]
