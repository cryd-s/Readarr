# Runtime image. The application itself is built beforehand with
#   ./build.sh --backend --frontend --packages -r linux-x64 -f net6.0
# which leaves it in _artifacts/linux-x64/net6.0/Readarr.
FROM mcr.microsoft.com/dotnet/runtime-deps:6.0-bookworm-slim

RUN apt-get update \
 && apt-get install -y --no-install-recommends ca-certificates curl gosu libsqlite3-0 tzdata \
 && rm -rf /var/lib/apt/lists/*

COPY _artifacts/linux-x64/net6.0/Readarr /app/bin
COPY docker/entrypoint.sh docker/healthcheck.sh /usr/local/bin/

ARG VERSION=0.0.0.0
ARG BRANCH=develop

# package_info tells the app that updates come with a new image, so it does
# not try to update itself inside the container.
RUN rm -rf /app/bin/Readarr.Update \
 && chmod 755 /app/bin/Readarr /usr/local/bin/entrypoint.sh /usr/local/bin/healthcheck.sh \
 && printf 'PackageVersion=%s\nPackageAuthor=[cryd-s](https://github.com/cryd-s/Readarr)\nUpdateMethod=Docker\nBranch=%s\n' "$VERSION" "$BRANCH" > /app/package_info

ENV PUID=99 \
    PGID=100 \
    UMASK=022 \
    HOME=/tmp \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

EXPOSE 8787
VOLUME /config

HEALTHCHECK --interval=60s --timeout=10s --start-period=120s --retries=3 CMD ["healthcheck.sh"]

ENTRYPOINT ["entrypoint.sh"]
