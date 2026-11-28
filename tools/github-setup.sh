#!/usr/bin/env bash
# Phase 2: Fossegrim auf GitHub einrichten.
# Jeder Schritt fragt vorher nach – nichts passiert ohne "j".
# Kann mehrfach ausgeführt werden; bereits erledigte Schritte einfach mit Enter überspringen.
set -euo pipefail

REPO_NAME="Fossegrim"
DESCRIPTION="Modern music bot for TeamSpeak – based on TS3AudioBot"
TOPICS=(teamspeak teamspeak3 music-bot dotnet csharp youtube)

cd "$(git rev-parse --show-toplevel)"
OWNER="$(gh api user --jq .login)"
OWNER_ID="$(gh api user --jq .id)"
REPO="$OWNER/$REPO_NAME"

step() { printf '\n\033[1;34m==> %s\033[0m\n' "$1"; shift; printf '    %s\n' "$@"; read -rp "    Ausführen? [j/N] " a; [[ "$a" =~ ^[jJyY]$ ]]; }
ok()   { printf '    \033[32m✓ %s\033[0m\n' "$*"; }
skip() { printf '    – übersprungen\n'; }

echo "GitHub-Konto: $OWNER   Ziel-Repo: https://github.com/$REPO"

# ---------------------------------------------------------------------------
if step "1. Öffentliches Repo anlegen (ohne Push)" \
        "gh repo create $REPO --public, Remote 'origin' wird lokal hinzugefügt"; then
    gh repo create "$REPO" --public --description "$DESCRIPTION" --disable-wiki
    git remote add origin "https://github.com/$REPO.git" 2>/dev/null || git remote set-url origin "https://github.com/$REPO.git"
    ok "Repo angelegt"
else skip; fi

# ---------------------------------------------------------------------------
if step "2. main hochladen" \
        "git push -u origin main  (inkl. der übernommenen TS3AudioBot-Historie)" \
        "Vorher prüfen: git status muss sauber sein, alles Gewollte committet."; then
    git push -u origin main
    ok "main hochgeladen"
else skip; fi

# ---------------------------------------------------------------------------
if step "3. Repo-Einstellungen" \
        "nur Squash-Merge, Branches nach Merge löschen, Wiki/Projects aus, Topics setzen"; then
    gh api -X PATCH "repos/$REPO" --silent \
        -F allow_squash_merge=true -F allow_merge_commit=false -F allow_rebase_merge=false \
        -F delete_branch_on_merge=true -F allow_auto_merge=false -F allow_update_branch=true \
        -F has_wiki=false -F has_projects=false \
        -f squash_merge_commit_title=PR_TITLE -f squash_merge_commit_message=PR_BODY
    gh repo edit "$REPO" $(printf -- '--add-topic %s ' "${TOPICS[@]}")
    ok "Einstellungen gesetzt"
else skip; fi

# ---------------------------------------------------------------------------
if step "4. Sicherheit" \
        "Secret-Scanning + Push-Schutz, Dependabot-Warnungen + Sicherheits-Updates," \
        "private Meldung von Sicherheitslücken"; then
    gh api -X PATCH "repos/$REPO" --silent --input - <<'EOF'
{"security_and_analysis":{"secret_scanning":{"status":"enabled"},"secret_scanning_push_protection":{"status":"enabled"}}}
EOF
    gh api -X PUT "repos/$REPO/vulnerability-alerts" --silent
    gh api -X PUT "repos/$REPO/automated-security-fixes" --silent
    gh api -X PUT "repos/$REPO/private-vulnerability-reporting" --silent
    ok "Sicherheitsfunktionen aktiv"
else skip; fi

# ---------------------------------------------------------------------------
if step "5. GitHub Actions absichern" \
        "Workflows bekommen standardmäßig nur Leserechte;" \
        "PRs von Außenstehenden laufen erst nach deiner Freigabe"; then
    gh api -X PUT "repos/$REPO/actions/permissions/workflow" --silent \
        -f default_workflow_permissions=read -F can_approve_pull_request_reviews=false
    gh api -X PUT "repos/$REPO/actions/permissions/fork-pr-contributor-approval" --silent \
        -f approval_policy=all_external_contributors
    ok "Actions abgesichert"
else skip; fi

# ---------------------------------------------------------------------------
if step "6. Umgebung 'release' mit Freigabe durch dich" \
        "Releases werden erst veröffentlicht, wenn du im Actions-Tab auf 'Approve' klickst;" \
        "nur Tags v* dürfen diese Umgebung nutzen"; then
    gh api -X PUT "repos/$REPO/environments/release" --silent --input - <<EOF
{"reviewers":[{"type":"User","id":$OWNER_ID}],"prevent_self_review":false,
 "deployment_branch_policy":{"protected_branches":false,"custom_branch_policies":true}}
EOF
    gh api -X POST "repos/$REPO/environments/release/deployment-branch-policies" --silent \
        -f name='v*' -f type=tag 2>/dev/null || true
    ok "Umgebung 'release' eingerichtet"
else skip; fi

# ---------------------------------------------------------------------------
if step "7. Schutzregeln aktivieren (zuletzt, sonst blockieren sie Schritt 2)" \
        ".github/rulesets/main.json:          main nur per PR, CI 'ci-ok' muss grün sein" \
        ".github/rulesets/release-tags.json:  Tags v* nur durch dich"; then
    for f in .github/rulesets/main.json .github/rulesets/release-tags.json; do
        name="$(python3 -I -c 'import json,sys;print(json.load(open(sys.argv[1]))["name"])' "$f")"
        id="$(gh api "repos/$REPO/rulesets" --jq ".[] | select(.name==\"$name\") | .id")"
        if [[ -n "$id" ]]; then gh api -X PUT "repos/$REPO/rulesets/$id" --input "$f" --silent; ok "aktualisiert: $name"
        else gh api -X POST "repos/$REPO/rulesets" --input "$f" --silent; ok "angelegt: $name"; fi
    done
else skip; fi

printf '\nFertig. Überblick: https://github.com/%s/settings\n' "$REPO"
