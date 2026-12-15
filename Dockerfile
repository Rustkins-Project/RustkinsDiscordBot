FROM rust:1.100.1-slim-bookworm@sha256:e7e97f5b70b6b2ddad4aa07a235d2cf56863618ea254483aebf9e93fbac6f3bc AS build
WORKDIR /workspace
COPY Cargo.toml Cargo.lock build.rs ./
COPY migrations/ ./migrations/
COPY docs/contract.json docs/scalar.html ./docs/
COPY src/ ./src/
RUN --mount=type=cache,target=/usr/local/cargo/registry \
    --mount=type=cache,target=/workspace/target \
    cargo build --locked --release --jobs 4 && \
    cp target/release/rustkins-discord-bot /bot

FROM debian:bookworm-slim@sha256:e67eeead736ff7bbe258ef088bff683635c561b1fcfefad0806c1df4ab49ce0e
COPY --from=build /etc/ssl/certs/ca-certificates.crt /etc/ssl/certs/
RUN mkdir -p /data && chown 10001:10001 /data
COPY --from=build /bot /usr/local/bin/rustkins-discord-bot
WORKDIR /data
USER 10001:10001
ENV RUSTKINS_LISTEN=0.0.0.0:8080
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s CMD ["rustkins-discord-bot","--health-check"]
ENTRYPOINT ["rustkins-discord-bot"]
