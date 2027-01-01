#!/usr/bin/env bash
# 只连接本次创建的本机临时 PostgreSQL。建库沿用正式的 SqlSugar 初始化流程。
set -euo pipefail
cd "$(dirname "$0")/.."
export POSTGRES_PASSWORD
POSTGRES_PASSWORD="$(openssl rand -hex 24)"
container="$(docker run -d --rm --tmpfs /var/lib/postgresql/data -e POSTGRES_PASSWORD -p 127.0.0.1::5432 postgres:16-alpine)"
trap 'docker stop "$container" >/dev/null' EXIT
port="$(docker port "$container" 5432/tcp)"
[[ "$port" =~ ^127\.0\.0\.1:[0-9]+$ ]]
for attempt in {1..60}; do
    if docker exec "$container" pg_isready -h 127.0.0.1 -U postgres -q; then break; fi
    sleep 1
done
docker exec "$container" pg_isready -h 127.0.0.1 -U postgres
export GFX_TEST_PG_CONNECTION_STRING="Host=127.0.0.1;Port=${port##*:};Database=postgres;Username=postgres;Password=$POSTGRES_PASSWORD"
unset POSTGRES_PASSWORD
# 测试宿主共享本轮临时密钥，避免读取开发环境的业务凭据。
export GAMEFRAMEX_SECRET_ENCRYPTION_KEY
GAMEFRAMEX_SECRET_ENCRYPTION_KEY="$(openssl rand -hex 32)"
dotnet test GameFrameX.Core.Tests "$@"
