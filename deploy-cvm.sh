#!/usr/bin/env bash
set -euo pipefail

project_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
cd -- "$project_dir"

for command in docker curl; do
    if ! command -v "$command" >/dev/null 2>&1; then
        printf '未找到 %s，请在 CVM 上安装后再执行。\n' "$command" >&2
        exit 1
    fi
done

compose_file=docker-compose.cvm.yml
if [[ ! -f "$compose_file" ]]; then
    printf '请把此脚本放到 %s 同一目录。\n' "$compose_file" >&2
    exit 1
fi

compose=(docker compose)
if [[ -f "$project_dir/.env" ]]; then
    compose+=(--env-file "$project_dir/.env")
fi
compose+=(-f "$compose_file")
configured_keys=$("${compose[@]}" config --environment | cut -d= -f1)
previous_container=$("${compose[@]}" ps --all --quiet server)

# Recover settings previously supplied only in the shell that created this container.
if [[ -n "$previous_container" ]]; then
    previous_environment=$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$previous_container")
    while IFS='=' read -r key value; do
        case "$key" in
            ET_OUTER_IP|ET_WECHAT_APP_ID|ET_WECHAT_APP_SECRET)
                if [[ -n "$value" ]] && ! grep -Fxq "$key" <<< "$configured_keys"; then
                    export "$key=$value"
                fi
                ;;
        esac
    done <<< "$previous_environment"
    unset previous_environment key value
fi

show_server_state() {
    "${compose[@]}" ps --all server >&2 || true
    "${compose[@]}" logs --no-color --tail 80 server >&2 || true
}

printf '正在拉取游戏服镜像…\n'
if ! "${compose[@]}" pull server; then
    printf '拉取失败。请检查镜像标签和 CVM 的镜像仓库登录状态。\n' >&2
    exit 1
fi

printf '正在应用游戏服镜像和配置…\n'
if ! "${compose[@]}" up --detach --no-deps --no-build --pull never server; then
    show_server_state
    exit 1
fi

printf '正在等待游戏服路由接口…\n'
router_url=http://127.0.0.1:30300/get_router
deadline=$((SECONDS + 60))
while ((SECONDS < deadline)); do
    if router_info=$(curl --fail --silent --max-time 2 --noproxy '*' "$router_url") &&
        grep -Eq '"Realms"[[:space:]]*:[[:space:]]*\[[[:space:]]*"' <<< "$router_info" &&
        grep -Eq '"Routers"[[:space:]]*:[[:space:]]*\[[[:space:]]*"' <<< "$router_info"; then
        running_container=$("${compose[@]}" ps --status running --quiet server)
        if [[ -n "$running_container" ]]; then
            image=$(docker inspect --format '{{.Config.Image}} ({{.Image}})' "$running_container")
            printf '游戏服已就绪\n运行镜像 %s\n路由响应 %s\n' "$image" "$router_info"
            exit 0
        fi
    fi
    sleep 2
done

printf '等待游戏服路由接口超时。\n' >&2
show_server_state
exit 1
