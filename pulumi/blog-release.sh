#!/usr/bin/env bash
set -euo pipefail

valid_image='^[a-z0-9-]+-docker\.pkg\.dev/[a-z0-9-]+/[a-z0-9_-]+/andymeier-blog@sha256:[a-f0-9]{64}$'
valid_sha='^[a-f0-9]{40}$'
case "$1" in
  accept)
    : "${IMAGE:?Missing staged image}" "${REVISION:?Missing staged revision}"
    [[ "$IMAGE" =~ $valid_image && "$REVISION" == "$GITHUB_SHA" && "$REVISION" =~ $valid_sha ]]
    # TLS must work and each request must stop at the Access login, not at the public origin.
    for path in / /articles /health; do
      response=$(curl --silent --show-error --max-time 15 --retry 3 --output /dev/null \
        --write-out '%{http_code} %{redirect_url}' "https://andymeier.net$path")
      if [[ ! "$response" =~ ^302\ https://[a-z0-9-]+\.cloudflareaccess\.com/cdn-cgi/access/login/andymeier\.net[?] ]]; then
        printf 'Expected a Cloudflare Access login for %s (HTTP %s)\n' "$path" "${response%% *}" >&2
        exit 1
      fi
    done
    mkdir -p .release
    jq -n --arg image "$IMAGE" --arg revision "$REVISION" --arg attempt "$GITHUB_RUN_ATTEMPT" \
      '{image:$image,revision:$revision,attempt:$attempt}' > .release/staging.json
    printf '### Staging review\n[andymeier.net](https://andymeier.net) · Run %s · %s\n' "$GITHUB_RUN_ID" "$IMAGE" >> "$GITHUB_STEP_SUMMARY"
    ;;
  select)
    [[ "$STAGING_RUN_ID" =~ ^[1-9][0-9]*$ ]]
    tmp=$(mktemp -d)
    trap 'rm -rf "$tmp"' EXIT
    gh api "repos/$GITHUB_REPOSITORY/actions/runs/$STAGING_RUN_ID" > "$tmp/run.json"
    jq -e --arg repository "$GITHUB_REPOSITORY" --arg id "$STAGING_RUN_ID" '
      (.id|tostring)==$id and .repository.full_name==$repository and .head_repository.full_name==$repository
      and .path==".github/workflows/deploy.yml" and .head_branch=="main" and .event=="push"
      and .status=="completed" and .conclusion=="success" and .run_attempt>0
    ' "$tmp/run.json" >/dev/null
    attempt=$(jq -er '.run_attempt|tostring' "$tmp/run.json")
    revision=$(jq -er .head_sha "$tmp/run.json")
    gh run download "$STAGING_RUN_ID" --repo "$GITHUB_REPOSITORY" --name "staging-accepted-$attempt" --dir "$tmp/artifact"
    evidence="$tmp/artifact/staging.json"
    jq -e --arg revision "$revision" --arg attempt "$attempt" '.revision==$revision and .attempt==$attempt' "$evidence" >/dev/null
    image=$(jq -er .image "$evidence")
    [[ "$image" =~ $valid_image && "$revision" =~ $valid_sha ]]
    printf 'image=%s\nrevision=%s\n' "$image" "$revision" >> "$GITHUB_OUTPUT"
    ;;
  *) exit 2 ;;
esac
