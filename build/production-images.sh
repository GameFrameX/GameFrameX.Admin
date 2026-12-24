# 仅输出受控的阶段、耗时和退出码，避免回显 BuildKit 原文。
build_image() {
  local service=$1 context=GameFrameX.Admin.Unified.Api
  local dockerfile="$context/Dockerfile.$service" started=$SECONDS result=0
  if [[ $service == web-vue ]]; then
    context=.
    dockerfile=GameFrameX.Admin.Unified.Vue/Dockerfile
  fi
  docker build -f "$dockerfile" -t "$(image_name "$service")" --progress=plain "$context" 2>&1 |
    awk -v service="$service" '
      /^#[0-9]+ / {
        if ($2 == "DONE" && $3 ~ /^[0-9.]+s$/) {
          print service, phase[$1] ? phase[$1] : "step", $1, $3
        } else if ($2 == "CACHED" || $2 == "ERROR:" || $2 == "CANCELED") {
          print service, phase[$1] ? phase[$1] : "step", $1, $2
        } else if ($2 ~ /^\[/ || $2 == "exporting") {
          if (/dotnet restore/) phase[$1]="restore"
          else if (/dotnet publish/) phase[$1]="publish"
          else if (/pnpm install/) phase[$1]="install"
          else if (/pnpm run build/) phase[$1]="vite"
          else if (/load build context/) phase[$1]="context"
          else if (/load metadata| FROM /) phase[$1]="base"
          else if (/exporting to image/) phase[$1]="export"
          else if (/ COPY /) phase[$1]="copy"
        }
      }' || result=$?
  echo "$service build $((SECONDS-started))s exit=$result"
  return "$result"
}

build_images() {
  local service frontend result=0
  build_image web-vue &
  frontend=$!
  for service in web-api client-api hub-api; do
    build_image "$service" || { result=1; break; }
  done
  wait "$frontend" || result=1
  return "$result"
}
