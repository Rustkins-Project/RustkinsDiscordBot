#!/bin/sh
# A private, disposable database and no network access to third-party services.
set -eu
image=${1:-rustkins-discord-bot:ci}
docker run --rm --network none --tmpfs /data:rw,uid=10001,gid=10001,mode=0700 \
  --entrypoint /bin/sh "$image" -eu -c '
    test "$(id -u)" != 0
    export ConnectionStrings__BotDb="Data Source=/data/bot.db"
    rustkins-discord-bot --migrate
    rustkins-discord-bot --migrate
    test -s /data/bot.db
    export DISCORD_ENABLE_GATEWAY=false DISCORD_BOT_TOKEN=test DISCORD_GUILD_ID=1
    export DISCORD_PULL_REQUESTS_CHANNEL_ID=1 DISCORD_AGENT_QUESTIONS_CHANNEL_ID=2
    export DISCORD_CI_ALERTS_CHANNEL_ID=3 DISCORD_INFRASTRUCTURE_CHANNEL_ID=4 DISCORD_ACTIVITIES_CHANNEL_ID=5
    export TEAM_USER_0_DISCORD_ID=10 TEAM_USER_0_GITHUB_LOGIN=alice
    export TEAM_USER_1_DISCORD_ID=20 TEAM_USER_1_GITHUB_LOGIN=bob
    export TEAM_USER_2_DISCORD_ID=30 TEAM_USER_2_GITHUB_LOGIN=carol
    export AI_CLIENT_0_GITHUB_LOGIN=alice AI_CLIENT_0_TOKEN=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa
    export INTERNAL_API_SERVICE_TOKEN=ssssssssssssssssssssssssssssssss
    export GITHUB_APP_ID=1 GITHUB_INSTALLATION_ID=1 GITHUB_PRIVATE_KEY_FILE=/nonexistent
    export GITHUB_ALLOWED_REPOSITORY_0=example/test GITHUB_WEBHOOK_SECRET=test
    export ACTIVITY_SUMMARY_ENABLED=false
    rustkins-discord-bot &
    pid=$!
    for attempt in 1 2 3 4 5; do
      sleep 1
      if rustkins-discord-bot --health-check; then
        kill -TERM "$pid"
        wait "$pid"
        exit 0
      fi
    done
    exit 1
  '
